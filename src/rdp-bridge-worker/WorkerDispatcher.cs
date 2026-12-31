using System.Text.Json;
using RdpBridge.Protocol;

namespace RdpBridge.Worker;

/// <summary>
/// Routes incoming RbEnvelopes to the appropriate handler and returns a response envelope.
/// Operations: execute, inventory, cancel, task_status, upload, download.
/// </summary>
public sealed class WorkerDispatcher : IDisposable
{
    private readonly WorkerConfig        _config;
    private readonly PathValidator       _validator;
    private readonly ProcessExecutor     _executor;
    private readonly ToolInventory       _inventory;
    private readonly TaskManager         _tasks;
    private readonly FileTransferHandler _transfer;
    private readonly Action<string>      _log;

    public WorkerDispatcher(WorkerConfig? config = null, Action<string>? log = null)
    {
        _config    = config ?? WorkerConfig.Default;
        _log       = log ?? Console.WriteLine;
        _validator = new PathValidator(_config);
        _executor  = new ProcessExecutor(_config, _validator, _log);
        _inventory = new ToolInventory(_config, _log);
        _tasks     = new TaskManager();
        _transfer  = new FileTransferHandler(_config, _validator, _log);
    }

    /// <summary>
    /// Handles an incoming envelope asynchronously and returns the response envelope.
    /// </summary>
    public async Task<RbEnvelope> HandleAsync(RbEnvelope request)
    {
        _log($"[Dispatcher] op={request.Operation} req={request.RequestId}");

        return request.Operation switch
        {
            "execute"     => await HandleExecuteAsync(request),
            "inventory"   => HandleInventory(request),
            "cancel"      => HandleCancel(request),
            "task_status" => HandleTaskStatus(request),
            "upload"      => await _transfer.HandleUploadAsync(request),
            "download"    => await _transfer.HandleDownloadAsync(request),
            _             => ErrorResponse(request, "unknown_operation",
                                 $"Unknown operation: {request.Operation}"),
        };
    }

    // ── execute ──────────────────────────────────────────────────────────────

    private async Task<RbEnvelope> HandleExecuteAsync(RbEnvelope req)
    {
        ExecutePayload? ep;
        try { ep = req.Payload?.Deserialize<ExecutePayload>(ProtocolConstants.JsonOptions); }
        catch { ep = null; }

        if (ep is null || string.IsNullOrWhiteSpace(ep.Executable))
            return ErrorResponse(req, "invalid_payload", "execute requires 'executable'.");

        var rec = _tasks.Register(req.RequestId);
        rec.State = TaskState.Running;

        ExecuteResult result;
        try
        {
            result = await _executor.ExecuteAsync(new ExecuteRequest
            {
                Executable        = ep.Executable,
                Arguments         = ep.Arguments ?? [],
                WorkingDirectory  = ep.WorkingDirectory,
                TimeoutSeconds    = ep.TimeoutSeconds > 0 ? ep.TimeoutSeconds : _config.DefaultTimeoutSeconds,
                RequestId         = req.RequestId,
            }, rec.Cts.Token);
        }
        catch (UnauthorizedAccessException ex)
        {
            rec.State = TaskState.Failed;
            rec.FinishedAt = DateTimeOffset.UtcNow;
            return ErrorResponse(req, "path_denied", ex.Message);
        }
        catch (Exception ex)
        {
            rec.State = TaskState.Failed;
            rec.FinishedAt = DateTimeOffset.UtcNow;
            return ErrorResponse(req, "execution_error", ex.Message);
        }

        // The status tells what the Worker could do; the exit code is the program's
        // own result and is reported as is — non-zero does not mean the task failed.
        rec.State = result.TimedOut  ? TaskState.TimedOut
                  : result.Cancelled ? TaskState.Cancelled
                  : TaskState.Completed;
        rec.FinishedAt = DateTimeOffset.UtcNow;

        string status = rec.State switch
        {
            TaskState.TimedOut  => RbStatus.TimedOut,
            TaskState.Cancelled => RbStatus.Cancelled,
            _                   => RbStatus.Completed,
        };

        return RbEnvelope.Response(
            requestId: req.RequestId,
            status:    status,
            payload:   new
            {
                status,              // the record carries its own status: MCP returns the payload as is
                task_id      = req.RequestId,
                exit_code    = result.ExitCode,
                stdout       = result.Stdout,
                stderr       = result.Stderr,
                duration_ms  = result.DurationMs,
                timed_out    = result.TimedOut,
                cancelled    = result.Cancelled,
                truncated    = result.Truncated,
            });
    }

    // ── inventory ────────────────────────────────────────────────────────────

    private RbEnvelope HandleInventory(RbEnvelope req)
    {
        var tools = _inventory.Scan();
        return RbEnvelope.Response(
            requestId: req.RequestId,
            status:    RbStatus.Completed,
            payload:   new { tools, count = tools.Count });
    }

    // ── cancel ───────────────────────────────────────────────────────────────

    private RbEnvelope HandleCancel(RbEnvelope req)
    {
        CancelPayload? cp;
        try { cp = req.Payload?.Deserialize<CancelPayload>(ProtocolConstants.JsonOptions); }
        catch { cp = null; }

        string targetId = cp?.TargetRequestId ?? req.RequestId;
        bool ok = _tasks.Cancel(targetId);

        return RbEnvelope.Response(
            requestId: req.RequestId,
            status:    RbStatus.Completed,
            payload:   new { cancelled = ok, target_request_id = targetId });
    }

    // ── task_status ──────────────────────────────────────────────────────────

    private RbEnvelope HandleTaskStatus(RbEnvelope req)
    {
        StatusPayload? sp;
        try { sp = req.Payload?.Deserialize<StatusPayload>(ProtocolConstants.JsonOptions); }
        catch { sp = null; }

        string targetId = sp?.TargetRequestId ?? "";
        var rec = string.IsNullOrEmpty(targetId) ? null : _tasks.Get(targetId);

        if (rec is null)
            return ErrorResponse(req, "not_found", $"No task with id '{targetId}'.");

        return RbEnvelope.Response(
            requestId: req.RequestId,
            status:    RbStatus.Completed,
            payload:   new { request_id = rec.RequestId, state = rec.State.ToString().ToLowerInvariant() });
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private static RbEnvelope ErrorResponse(RbEnvelope req, string code, string msg) =>
        RbEnvelope.Response(req.RequestId, RbStatus.Error, errorCode: code, errorMsg: msg);

    public void Dispose() => _tasks.Dispose();

    // ── payload DTOs ─────────────────────────────────────────────────────────

    private sealed class ExecutePayload
    {
        [System.Text.Json.Serialization.JsonPropertyName("executable")]
        public string Executable { get; init; } = "";
        [System.Text.Json.Serialization.JsonPropertyName("arguments")]
        public List<string>? Arguments { get; init; }
        [System.Text.Json.Serialization.JsonPropertyName("working_directory")]
        public string? WorkingDirectory { get; init; }
        [System.Text.Json.Serialization.JsonPropertyName("timeout_seconds")]
        public int TimeoutSeconds { get; init; }
    }

    private sealed class CancelPayload
    {
        [System.Text.Json.Serialization.JsonPropertyName("target_request_id")]
        public string TargetRequestId { get; init; } = "";
    }

    private sealed class StatusPayload
    {
        [System.Text.Json.Serialization.JsonPropertyName("target_request_id")]
        public string TargetRequestId { get; init; } = "";
    }
}
