using System.Buffers.Binary;
using System.Text.Json;

namespace RdpBridge.Protocol;

/// <summary>
/// Wire frame format: [payloadLen : uint32 LE][payload : UTF-8 JSON]
/// </summary>
public static class FrameCodec
{
    private const int HeaderSize = 4;

    public static byte[] Encode(RbEnvelope envelope)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(envelope, ProtocolConstants.JsonOptions);
        byte[] buf  = new byte[HeaderSize + json.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), (uint)json.Length);
        json.CopyTo(buf, HeaderSize);
        return buf;
    }

    /// <summary>
    /// Try to extract one complete frame from the buffer.
    /// Returns true  → envelope is valid, consumed = bytes used.
    /// Returns false with consumed=0  → need more data (buffer intact).
    /// Returns false with consumed>0  → malformed frame discarded.
    /// </summary>
    public static bool TryDecode(
        ReadOnlySpan<byte> buffer,
        out RbEnvelope? envelope,
        out int consumed)
    {
        envelope = null;
        consumed = 0;

        if (buffer.Length < HeaderSize)
            return false;

        uint payloadLen = BinaryPrimitives.ReadUInt32LittleEndian(buffer[..4]);

        if (payloadLen > ProtocolConstants.MaxMessageBytes)
        {
            // Cannot find the next frame boundary — discard everything
            consumed = buffer.Length;
            return false;
        }

        int total = HeaderSize + (int)payloadLen;
        if (buffer.Length < total)
            return false; // need more data

        try
        {
            envelope = JsonSerializer.Deserialize<RbEnvelope>(
                buffer.Slice(HeaderSize, (int)payloadLen),
                ProtocolConstants.JsonOptions);
            consumed = total;
            return envelope != null;
        }
        catch (JsonException)
        {
            consumed = total; // discard this frame, let caller continue
            return false;
        }
    }

    /// <summary>
    /// Decode all complete frames from a buffer; malformed frames are logged and skipped.
    /// Returns the successfully decoded envelopes.
    /// </summary>
    public static List<RbEnvelope> DecodeAll(ReadOnlySpan<byte> buffer, Action<string>? log = null)
    {
        var result = new List<RbEnvelope>();
        int offset = 0;

        while (offset < buffer.Length)
        {
            bool ok = TryDecode(buffer[offset..], out var env, out int consumed);

            if (consumed == 0) break; // need more data

            if (ok && env != null)
                result.Add(env);
            else
                log?.Invoke($"[FrameCodec] Discarded malformed frame ({consumed} bytes at offset {offset})");

            offset += consumed;
        }

        return result;
    }
}
