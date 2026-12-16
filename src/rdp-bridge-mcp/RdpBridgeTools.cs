using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using RdpBridge.Protocol;

namespace RdpBridge.Mcp;

[McpServerToolType]
public sealed class RdpBridgeTools(PipeClient pipe)
{
    // ── rdp_execute ──────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_execute")]
    [Description(
        "Execute a command-line tool inside the VM via the RDP DVC channel. " +
        "Returns exit_code, stdout, stderr, duration_ms, timed_out, cancelled, truncated. " +
        "The tool must be in an allowed directory (e.g. C:\\AIRedTeam\\Tools or C:\\Windows\\System32).")]
    public async Task<string> ExecuteAsync(
        [Description("Executable name (e.g. nmap.exe) or absolute path in the VM")]
        string executable,
        [Description("List of individual arguments — do NOT pre-join with spaces")]
        string[]? arguments = null,
        [Description("Working directory inside the VM (optional)")]
        string? working_directory = null,
        [Description("Timeout in seconds (default 300, max 1800)")]
        int timeout_seconds = 300,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            executable,
            arguments        = arguments ?? Array.Empty<string>(),
            working_directory,
            timeout_seconds,
        };
        var response = await pipe.SendAsync("execute", payload, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_inventory ────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_inventory")]
    [Description(
        "Return the list of executable tools available in allowed directories on the VM. " +
        "Each entry includes name, path, extension, size and last-modified date.")]
    public async Task<string> InventoryAsync(CancellationToken cancellationToken = default)
    {
        var response = await pipe.SendAsync("inventory", null, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_task_status ──────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_task_status")]
    [Description(
        "Query the status of a previously started task. " +
        "Returns status: queued | running | completed | failed | timed_out | cancelled | unknown.")]
    public async Task<string> TaskStatusAsync(
        [Description("task_id returned by rdp_execute")]
        string task_id,
        CancellationToken cancellationToken = default)
    {
        var response = await pipe.SendAsync("task_status", new { target_request_id = task_id }, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_cancel ───────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_cancel")]
    [Description("Request cancellation of a running task. Returns confirmation or error.")]
    public async Task<string> CancelAsync(
        [Description("task_id to cancel")]
        string task_id,
        CancellationToken cancellationToken = default)
    {
        var response = await pipe.SendAsync("cancel", new { target_request_id = task_id }, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_status ───────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_status")]
    [Description(
        "Report the connection status of the RDP DVC channel. " +
        "Call this first to verify the bridge is operational before running other tools.")]
    public async Task<string> StatusAsync(CancellationToken cancellationToken = default)
    {
        var response = await pipe.SendAsync("status", null, cancellationToken);
        return FormatResponse(response);
    }

    // ── Shared response formatter ────────────────────────────────────────────

    private static string FormatResponse(RbEnvelope response)
    {
        if (response.Status == RbStatus.Error || response.Status == RbStatus.Failed)
        {
            return JsonSerializer.Serialize(new
            {
                status        = response.Status.ToString().ToLowerInvariant(),
                error_code    = response.ErrorCode,
                error_message = response.ErrorMessage,
            });
        }

        if (response.Payload.HasValue)
            return response.Payload.Value.GetRawText();

        return JsonSerializer.Serialize(new { status = response.Status.ToString().ToLowerInvariant() });
    }
}
