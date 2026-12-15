using System.Collections.Concurrent;

namespace RdpBridge.Protocol;

/// <summary>
/// Correlates outbound requests with their incoming responses by request_id.
/// Used by the DVC client and later by the MCP server (Sprint 4).
/// </summary>
public sealed class RequestTracker : IDisposable
{
    private readonly ConcurrentDictionary<string, Entry> _map = new();
    private bool _disposed;

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Register a pending request; returns a Task that completes with the response envelope.
    /// Times out automatically after <paramref name="timeout"/>.
    /// </summary>
    public Task<RbEnvelope> TrackAsync(
        string requestId,
        TimeSpan timeout,
        CancellationToken ct = default)
    {
        var entry = new Entry(timeout, ct);

        if (!_map.TryAdd(requestId, entry))
        {
            entry.Dispose();
            return Task.FromException<RbEnvelope>(
                new InvalidOperationException($"Duplicate request_id: {requestId}"));
        }

        entry.LinkedCts.Token.Register(() =>
        {
            if (_map.TryRemove(requestId, out var e))
            {
                e.Tcs.TrySetException(new TimeoutException($"Request {requestId} timed out after {timeout}"));
                e.Dispose();
            }
        });

        return entry.Tcs.Task;
    }

    /// <summary>Complete a pending request with a response envelope.</summary>
    /// <returns>True if the request was found and completed.</returns>
    public bool Complete(RbEnvelope response)
    {
        if (!_map.TryRemove(response.RequestId, out var e)) return false;
        e.Tcs.TrySetResult(response);
        e.Dispose();
        return true;
    }

    /// <summary>Fail all pending requests — call on disconnect.</summary>
    public void FailAll(Exception reason)
    {
        foreach (var key in _map.Keys)
            if (_map.TryRemove(key, out var e)) { e.Tcs.TrySetException(reason); e.Dispose(); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        FailAll(new ObjectDisposedException(nameof(RequestTracker)));
    }

    private sealed class Entry : IDisposable
    {
        public TaskCompletionSource<RbEnvelope> Tcs { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationTokenSource LinkedCts { get; }

        public Entry(TimeSpan timeout, CancellationToken ct)
        {
            LinkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            LinkedCts.CancelAfter(timeout);
        }

        public void Dispose() => LinkedCts.Dispose();
    }
}
