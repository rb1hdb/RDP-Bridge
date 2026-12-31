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

    private static WorkerDispatcher Create() => new(
        new WorkerConfig
        {
            AllowedDirectories    = [Environment.GetFolderPath(Environment.SpecialFolder.System)],
            DefaultTimeoutSeconds = 60,
            MaxTimeoutSeconds     = 120,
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
    public async Task Cancel_IsCancelled()
    {
        using var dispatcher = Create();
        var execution = dispatcher.HandleAsync(Execute("cancelled", "/c", LongRun));
        await Task.Delay(500);

        var cancel = await dispatcher.HandleAsync(
            RbEnvelope.Request("cancel", "cancel-1", new { target_request_id = "cancelled" }));
        Assert.True(cancel.Payload!.Value.GetProperty("cancelled").GetBoolean());

        var response = await execution.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(RbStatus.Cancelled, response.Status);
        Assert.Equal("cancelled", Payload(response).GetProperty("status").GetString());
        Assert.True(Payload(response).GetProperty("cancelled").GetBoolean());
        Assert.Equal(-1, Int(Payload(response), "exit_code"));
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
    public async Task TaskStatus_FollowsTheResponseStatus()
    {
        using var dispatcher = Create();
        await dispatcher.HandleAsync(Execute("task-1", "/c", "exit 3"));

        var status = await dispatcher.HandleAsync(
            RbEnvelope.Request("task_status", "status-1", new { target_request_id = "task-1" }));

        Assert.Equal("completed", status.Payload!.Value.GetProperty("state").GetString());
    }
}
