using System.Collections.Concurrent;

namespace RdpBridge.Worker;

public enum TaskState { Queued, Running, Completed, Failed, TimedOut, Cancelled }

public sealed class TaskRecord
{
    public string    RequestId { get; init; } = "";
    public TaskState State     { get; set;  } = TaskState.Queued;
    public DateTimeOffset StartedAt  { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedAt { get; set; }

    public CancellationTokenSource Cts { get; } = new();
}

/// <summary>
/// Tracks in-flight and recently completed tasks; prunes entries older than the retention window.
/// </summary>
public sealed class TaskManager : IDisposable
{
    private readonly ConcurrentDictionary<string, TaskRecord> _tasks = new();
    private readonly TimeSpan _retention = TimeSpan.FromMinutes(30);
    private readonly Timer _pruner;

    public TaskManager()
    {
        _pruner = new Timer(_ => Prune(), null, _retention, _retention);
    }

    public TaskRecord Register(string requestId)
    {
        var rec = new TaskRecord { RequestId = requestId };
        _tasks[requestId] = rec;
        return rec;
    }

    public TaskRecord? Get(string requestId) =>
        _tasks.TryGetValue(requestId, out var r) ? r : null;

    public bool Cancel(string requestId)
    {
        if (!_tasks.TryGetValue(requestId, out var rec)) return false;
        rec.Cts.Cancel();
        return true;
    }

    private void Prune()
    {
        var cutoff = DateTimeOffset.UtcNow - _retention;
        foreach (var kv in _tasks)
            if (kv.Value.FinishedAt < cutoff)
                _tasks.TryRemove(kv.Key, out _);
    }

    public void Dispose() => _pruner.Dispose();
}
