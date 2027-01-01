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
            "task_status" => await HandleTaskStatus(request),
            "upload"      => await _transfer.HandleUploadAsync(request),
            "download"    => await _transfer.HandleDownloadAsync(request),
            _             => ErrorResponse(request, "unknown_operation",
                                 $"Unknown operation: {request.Operation}"),
        };
    }

    // ── execute ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Hybrid execution contract: a process that ends within execute_grace_seconds
    /// returns the final result as before; one that is still running when the grace
    /// expires returns queued + task_id immediately, and the client polls
    /// rdp_task_status, which then returns the full record. Exactly one response is
    /// delivered per request, so the pipe protocol is unchanged.
    /// </summary>
    private async Task<RbEnvelope> HandleExecuteAsync(RbEnvelope req)
    {
        ExecutePayload? ep;
        try { ep = req.Payload?.Deserialize<ExecutePayload>(ProtocolConstants.JsonOptions); }
        catch { ep = null; }

        if (ep is null || string.IsNullOrWhiteSpace(ep.Executable))
            return ErrorResponse(req, "invalid_payload", "execute requires 'executable'.");

        var rec = _tasks.Register(req.RequestId);
        rec.State = TaskState.Running;

        Task execution = RunExecution(req, rec, ep);
        int graceMs = Math.Max(0, _config.ExecuteGraceSeconds) * 1000;

        // Fast path: the process ended within the grace period - answer with the final
        // result, exactly as v1.0.1 did. Anything else (grace 0 included) is queued now.
        if (graceMs > 0 && await Task.WhenAny(execution, Task.Delay(graceMs)) == execution)
        {
            return rec.FinalResponse!;     // set by ApplyOutcome / error handling
        }

        // Still running when the grace expired: answer queued now. The client polls
        // rdp_task_status, which returns the full record once RunExecution finishes.
        _log($"[Dispatcher] op=execute req={req.RequestId} queued (still running)");
        return RbEnvelope.Response(
            requestId: req.RequestId,
            status:    RbStatus.Queued,
            payload:   new
            {
                status          = RbStatus.Queued,
                task_id         = req.RequestId,
                timeout_seconds = ep.TimeoutSeconds > 0 ? ep.TimeoutSeconds : _config.DefaultTimeoutSeconds,
                poll_with       = "rdp_task_status",
            });
    }

    /// <summary>Runs the process to its outcome and records the final response on the
    /// task record. Never throws - launch and validation failures become error records.</summary>
    private async Task RunExecution(RbEnvelope req, TaskRecord rec, ExecutePayload ep)
    {
        try
        {
            var result = await _executor.ExecuteAsync(new ExecuteRequest
            {
                Executable        = ep.Executable,
                Arguments         = ep.Arguments ?? [],
                WorkingDirectory  = ep.WorkingDirectory,
                TimeoutSeconds    = ep.TimeoutSeconds > 0 ? ep.TimeoutSeconds : _config.DefaultTimeoutSeconds,
                RequestId         = req.RequestId,
            }, rec.Cts.Token);

            ApplyOutcome(req, rec, result);
        }
        catch (UnauthorizedAccessException ex)
        {
            rec.State = TaskState.Failed;
            rec.FinishedAt = DateTimeOffset.UtcNow;
            rec.FinalResponse = ErrorResponse(req, "path_denied", ex.Message);
        }
        catch (Exception ex)
        {
            rec.State = TaskState.Failed;
            rec.FinishedAt = DateTimeOffset.UtcNow;
            rec.FinalResponse = ErrorResponse(req, "execution_error", ex.Message);
        }
    }

    private static void ApplyOutcome(RbEnvelope req, TaskRecord rec, ExecuteResult result)
    {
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

        rec.FinalResponse = RbEnvelope.Response(
            requestId: req.RequestId,
            status:    status,
            payload:   new
            {
                status,              // the record carries its own status: MCP returns the payload as is
                task_id     = req.RequestId,
                exit_code   = result.ExitCode,
                stdout      = result.Stdout,
                stderr      = result.Stderr,
                duration_ms = result.DurationMs,
                timed_out   = result.TimedOut,
                cancelled   = result.Cancelled,
                truncated   = result.Truncated,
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

    private Task<RbEnvelope> HandleTaskStatus(RbEnvelope req)
    {
        StatusPayload? sp;
        try { sp = req.Payload?.Deserialize<StatusPayload>(ProtocolConstants.JsonOptions); }
        catch { sp = null; }

        string targetId = sp?.TargetRequestId ?? "";
        var rec = string.IsNullOrEmpty(targetId) ? null : _tasks.Get(targetId);

        if (rec is null)
            return Task.FromResult(ErrorResponse(req, "not_found", $"No task with id '{targetId}'."));

        // Finished tasks return their full record, re-stamped with the poller's request id
        // so the MCP client correlates the response. Running tasks report the state only.
        if (rec.FinalResponse is { } final)
            return Task.FromResult(RbEnvelope.Response(
                requestId: req.RequestId,
                status:    final.Status ?? RbStatus.Completed,
                payload:   final.Payload,
                errorCode: final.ErrorCode,
                errorMsg:  final.ErrorMessage));

        return Task.FromResult(RbEnvelope.Response(
            requestId: req.RequestId,
            status:    RbStatus.Completed,
            payload:   new { request_id = rec.RequestId, state = rec.State.ToString().ToLowerInvariant() }));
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
