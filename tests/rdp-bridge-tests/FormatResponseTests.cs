using System.Text.Json;
using RdpBridge.Mcp;
using RdpBridge.Protocol;

namespace RdpBridge.Tests;

/// <summary>
/// Locks what the MCP tools return: only an error collapses to code + message;
/// every other status returns the record as is, so the exit code and output survive.
/// </summary>
public class FormatResponseTests
{
    private static string Format(RbEnvelope response) => RdpBridgeTools.FormatResponse(response);

    [Fact]
    public void Error_ReportsCodeAndMessage()
    {
        var json = Format(
            RbEnvelope.Response("r1", RbStatus.Error, errorCode: "path_denied", errorMsg: "outside"));

        Assert.Equal("error", JsonDocument.Parse(json).RootElement.GetProperty("status").GetString());
        Assert.Contains("\"error_code\":\"path_denied\"", json);
        Assert.Contains("\"error_message\":\"outside\"", json);
    }

    [Theory]
    [InlineData(RbStatus.Completed, 0)]
    [InlineData(RbStatus.Completed, 3)]
    [InlineData(RbStatus.TimedOut, -1)]
    [InlineData(RbStatus.Cancelled, -1)]
    public void RecordStatuses_ReturnTheRecordAsIs(string status, int exitCode)
    {
        var response = RbEnvelope.Response("r2", status, new { status, task_id = "r2", exit_code = exitCode });

        Assert.Equal(response.Payload!.Value.GetRawText(), Format(response));
    }

    [Fact]
    public void LegacyWorkerFailedWithRecord_ReturnsTheRecord()
    {
        // Worker built before timed_out/cancelled: exit != 0, timeout and cancel all arrive as "failed".
        var response = RbEnvelope.Response(
            "r3", RbStatus.Failed, new { task_id = "r3", exit_code = 2, stderr = "usage" });

        Assert.Equal(response.Payload!.Value.GetRawText(), Format(response));
    }

    [Fact]
    public void QueuedTask_ReturnsTheQueuedPayloadAsIs()
    {
        var response = RbEnvelope.Response("r5", RbStatus.Queued,
            new { status = RbStatus.Queued, task_id = "r5", poll_with = "rdp_task_status" });

        Assert.Equal(response.Payload!.Value.GetRawText(), Format(response));
    }

    [Fact]
    public void NoRecord_ReturnsStatusOnly()
    {
        Assert.Equal("{\"status\":\"completed\"}", Format(RbEnvelope.Response("r4", RbStatus.Completed)));
    }
}
