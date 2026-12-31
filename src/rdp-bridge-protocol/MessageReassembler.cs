using System.Collections.Concurrent;
using System.Text.Json;

namespace RdpBridge.Protocol;

/// <summary>
/// Reassembles application-level fragment envelopes into the original envelope.
/// Non-fragment envelopes pass through immediately.
/// Stale buffers are pruned after 30 s.
/// </summary>
public sealed class MessageReassembler : IDisposable
{
    private readonly ConcurrentDictionary<string, FragBuf> _map = new();
    private readonly Timer _pruner;
    private readonly Action<string>? _log;
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public MessageReassembler(Action<string>? log = null)
    {
        _log = log;
        _pruner = new Timer(_ => Prune(), null, Ttl, Ttl);
    }

    /// <summary>
    /// Process an envelope.
    /// Non-fragment → returned immediately.
    /// Fragment     → accumulated; complete envelope returned once all fragments arrive, else null.
    /// </summary>
    public RbEnvelope? Push(RbEnvelope incoming)
    {
        if (incoming.MessageType != RbMessageType.Fragment)
            return incoming;

        if (incoming.Payload is not { } pel)
        {
            _log?.Invoke($"[Reassembler] Fragment with no payload for {incoming.RequestId}");
            return null;
        }

        FragmentPayload? fp;
        try { fp = pel.Deserialize<FragmentPayload>(ProtocolConstants.JsonOptions); }
        catch { fp = null; }

        if (fp is null || fp.Total <= 0 || fp.Index < 0 || fp.Index >= fp.Total)
        {
            _log?.Invoke($"[Reassembler] Invalid fragment metadata for {incoming.RequestId}");
            return null;
        }

        var buf = _map.GetOrAdd(incoming.RequestId, _ => new FragBuf(fp.Total));

        if (!buf.Set(fp.Index, fp.Data))
        {
            _log?.Invoke($"[Reassembler] Duplicate fragment {fp.Index}/{fp.Total} for {incoming.RequestId}");
            return null;
        }

        if (!buf.IsComplete) return null;

        _map.TryRemove(incoming.RequestId, out _);

        try
        {
            return JsonSerializer.Deserialize<RbEnvelope>(buf.Build(), ProtocolConstants.JsonOptions);
        }
        catch (JsonException ex)
        {
            _log?.Invoke($"[Reassembler] Reassembled JSON invalid for {incoming.RequestId}: {ex.Message}");
            return null;
        }
    }

    private void Prune()
    {
        var cutoff = DateTimeOffset.UtcNow - Ttl;
        foreach (var kv in _map)
            if (kv.Value.CreatedAt < cutoff && _map.TryRemove(kv.Key, out _))
                _log?.Invoke($"[Reassembler] Pruned stale buffer for {kv.Key}");
    }

    public void Dispose() => _pruner.Dispose();

    private sealed class FragBuf(int total)
    {
        private readonly string?[] _chunks = new string?[total];
        private int _count;
        public DateTimeOffset CreatedAt { get; } = DateTimeOffset.UtcNow;
        public bool IsComplete => _count == _chunks.Length;

        public bool Set(int i, string data)
        {
            if (_chunks[i] is not null) return false;
            _chunks[i] = data;
            _count++;
            return true;
        }

        public byte[] Build()
        {
            var parts = new byte[_chunks.Length][];
            int total = 0;
            for (int i = 0; i < _chunks.Length; i++) { parts[i] = Convert.FromBase64String(_chunks[i]!); total += parts[i].Length; }
            var out_ = new byte[total];
            int off = 0;
            foreach (var p in parts) { p.CopyTo(out_, off); off += p.Length; }
            return out_;
        }
    }
}
