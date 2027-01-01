using System.Text.Json;
using RdpBridge.Protocol;
using RdpBridge.Worker;

namespace RdpBridge.Tests;

/// <summary>
/// Locks the execute contract: the status tells what the Worker could do
/// (completed | timed_out | cancelled | error) and never derives from the exit code.
/// Runs real processes from C:\Windows\System32.
/// </summary>
public class WorkerDispatcherTests
{
    private const string LongRun = "ping -n 60 127.0.0.1 > nul";

    private static WorkerDispatcher Create(int graceSeconds = 5) => new(
        new WorkerConfig
        {
            AllowedDirectories    = [Environment.GetFolderPath(Environment.SpecialFolder.System)],
            DefaultTimeoutSeconds = 60,
            MaxTimeoutSeconds     = 120,
            ExecuteGraceSeconds   = graceSeconds,
        },
        log: _ => { });

    private static RbEnvelope Execute(string id, params string[] args) =>
        RbEnvelope.Request("execute", id, new { executable = "cmd.exe", arguments = args });

    private static JsonElement Payload(RbEnvelope response) => response.Payload!.Value;

    private static int Int(JsonElement payload, string name) => payload.GetProperty(name).GetInt32();

    [Fact]
    public async Task ExitZero_IsCompleted()
    {
        using var dispatcher = Create();

        var response = await dispatcher.HandleAsync(Execute("exit0", "/c", "exit 0"));

        Assert.Equal(RbStatus.Completed, response.Status);
        Assert.Equal("completed", Payload(response).GetProperty("status").GetString());
        Assert.Equal(0, Int(Payload(response), "exit_code"));
        Assert.Equal("exit0", Payload(response).GetProperty("task_id").GetString());
    }

    [Fact]
    public async Task NonZeroExit_IsCompletedWithTheExitCode()
    {
        using var dispatcher = Create();

        var response = await dispatcher.HandleAsync(Execute("exit3", "/c", "exit 3"));

        Assert.Equal(RbStatus.Completed, response.Status);
        Assert.Equal("completed", Payload(response).GetProperty("status").GetString());
        Assert.Equal(3, Int(Payload(response), "exit_code"));
        Assert.False(Payload(response).GetProperty("timed_out").GetBoolean());
        Assert.False(Payload(response).GetProperty("cancelled").GetBoolean());
    }

    [Fact]
    public async Task NonZeroExit_KeepsStdoutAndStderr()
    {
        using var dispatcher = Create();

        var response = await dispatcher.HandleAsync(
            Execute("evidence", "/c", "echo out-line & echo err-line 1>&2 & exit 3"));

        var payload = Payload(response);
        Assert.Equal(RbStatus.Completed, response.Status);
        Assert.Contains("out-line", payload.GetProperty("stdout").GetString());
        Assert.Contains("err-line", payload.GetProperty("stderr").GetString());
        Assert.Equal(3, Int(payload, "exit_code"));
    }

    [Fact]
    public async Task Timeout_IsTimedOut()
    {
        using var dispatcher = Create();
        var request = RbEnvelope.Request("execute", "slow", new
        {
            executable = "cmd.exe", arguments = new[] { "/c", LongRun }, timeout_seconds = 1,
        });

        var response = await dispatcher.HandleAsync(request);

        Assert.Equal(RbStatus.TimedOut, response.Status);
        Assert.Equal("timed_out", Payload(response).GetProperty("status").GetString());
        Assert.True(Payload(response).GetProperty("timed_out").GetBoolean());
        Assert.Equal(-1, Int(Payload(response), "exit_code"));
    }

    [Fact]
    public async Task Cancel_QueuedTask_IsCancelledWithFullRecord()
    {
        using var dispatcher = Create(graceSeconds: 0);
        var queued = await dispatcher.HandleAsync(Execute("cancelled", "/c", LongRun));

        Assert.Equal(RbStatus.Queued, queued.Status);
        Assert.Equal("cancelled", Payload(queued).GetProperty("task_id").GetString());

        var cancel = await dispatcher.HandleAsync(
            RbEnvelope.Request("cancel", "cancel-1", new { target_request_id = "cancelled" }));
        Assert.True(cancel.Payload!.Value.GetProperty("cancelled").GetBoolean());

        // Poll task_status until the full record arrives (the process was killed).
        var deadline = DateTime.UtcNow.AddSeconds(30);
        RbEnvelope status;
        do
        {
            await Task.Delay(250);
            status = await dispatcher.HandleAsync(
                RbEnvelope.Request("task_status", "status-1", new { target_request_id = "cancelled" }));
        }
        while (status.Payload!.Value.TryGetProperty("state", out _) && DateTime.UtcNow < deadline);

        Assert.Equal(RbStatus.Cancelled, status.Status);
        Assert.Equal("cancelled", Payload(status).GetProperty("status").GetString());
        Assert.True(Payload(status).GetProperty("cancelled").GetBoolean());
        Assert.Equal(-1, Int(Payload(status), "exit_code"));
    }

    [Fact]
    public async Task LongCommand_IsQueuedImmediately_WithZeroGrace()
    {
        using var dispatcher = Create(graceSeconds: 0);
        var queued = await dispatcher.HandleAsync(Execute("long", "/c", LongRun));

        Assert.Equal(RbStatus.Queued, queued.Status);
        Assert.Equal("queued", Payload(queued).GetProperty("status").GetString());
        Assert.Equal("long", Payload(queued).GetProperty("task_id").GetString());
        Assert.Equal("rdp_task_status", Payload(queued).GetProperty("poll_with").GetString());
    }

    [Fact]
    public async Task QueuedTask_TaskStatusReturnsTheFullRecord()
    {
        using var dispatcher = Create(graceSeconds: 0);
        var request = RbEnvelope.Request("execute", "timed", new
        {
            executable = "cmd.exe", arguments = new[] { "/c", LongRun }, timeout_seconds = 2,
        });
        var queued = await dispatcher.HandleAsync(request);
        Assert.Equal(RbStatus.Queued, queued.Status);

        // Poll task_status until the full record arrives (killed at the 2 s deadline).
        var deadline = DateTime.UtcNow.AddSeconds(30);
        RbEnvelope status;
        do
        {
            await Task.Delay(250);
            status = await dispatcher.HandleAsync(
                RbEnvelope.Request("task_status", "poll", new { target_request_id = "timed" }));
        }
        while (status.Payload!.Value.TryGetProperty("state", out _) && DateTime.UtcNow < deadline);

        Assert.Equal(RbStatus.TimedOut, status.Status);
        Assert.Equal("timed_out", Payload(status).GetProperty("status").GetString());
        Assert.True(Payload(status).GetProperty("timed_out").GetBoolean());
        Assert.Equal(-1, Int(Payload(status), "exit_code"));
    }

    [Fact]
    public async Task QueuedTask_DoesNotBlockOtherCalls()
    {
        using var dispatcher = Create(graceSeconds: 0);
        await dispatcher.HandleAsync(Execute("long", "/c", LongRun));

        // Under the old serial model this second call waited for the 60 s command;
        // with the queue contract it is accepted immediately.
        var second = await dispatcher.HandleAsync(Execute("quick", "/c", "exit 7"));
        Assert.Equal(RbStatus.Queued, second.Status);
        Assert.Equal("quick", Payload(second).GetProperty("task_id").GetString());
    }

    [Fact]
    public async Task DeniedExecutable_IsErrorWithCodeAndNoRecord()
    {
        using var dispatcher = Create();
        var explorer = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

        var response = await dispatcher.HandleAsync(
            RbEnvelope.Request("execute", "denied", new { executable = explorer }));

        Assert.Equal(RbStatus.Error, response.Status);
        Assert.Equal("path_denied", response.ErrorCode);
        Assert.False(response.Payload.HasValue);
    }

    [Fact]
    public async Task TaskStatus_ReturnsTheFullRecordForFinishedTasks()
    {
        using var dispatcher = Create();
        await dispatcher.HandleAsync(Execute("task-1", "/c", "echo done & exit 3"));

        var status = await dispatcher.HandleAsync(
            RbEnvelope.Request("task_status", "status-1", new { target_request_id = "task-1" }));

        Assert.Equal(RbStatus.Completed, status.Status);
        Assert.Equal(3, Int(Payload(status), "exit_code"));
        Assert.Contains("done", Payload(status).GetProperty("stdout").GetString());
    }
}
