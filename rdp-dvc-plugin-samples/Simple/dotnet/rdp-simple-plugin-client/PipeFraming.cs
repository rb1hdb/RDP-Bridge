using System.IO;
using System.Threading;
using System.Threading.Tasks;
using RdpBridge.Protocol;

namespace Rdp.Simple.Plugin.Client;

/// <summary>
/// Read/write RbEnvelopes over a byte-stream pipe using the same
/// length-prefix framing as FrameCodec: [uint32 LE payload length][JSON UTF-8].
/// </summary>
internal static class PipeFraming
{
    public static async Task<RbEnvelope?> ReadEnvelopeAsync(Stream stream, CancellationToken ct)
    {
        byte[] lenBuf = new byte[4];
        if (!await ReadExactAsync(stream, lenBuf, 4, ct)) return null;

        uint payloadLen = BitConverter.ToUInt32(lenBuf, 0);
        if (payloadLen == 0 || payloadLen > ProtocolConstants.MaxMessageBytes) return null;

        byte[] body = new byte[payloadLen];
        if (!await ReadExactAsync(stream, body, (int)payloadLen, ct)) return null;

        // Reconstruct [4-byte-len][body] so FrameCodec.TryDecode can parse it
        byte[] frame = new byte[4 + payloadLen];
        lenBuf.CopyTo(frame, 0);
        body.CopyTo(frame, 4);

        FrameCodec.TryDecode(frame.AsSpan(), out var envelope, out _);
        return envelope;
    }

    public static async Task WriteEnvelopeAsync(Stream stream, RbEnvelope envelope, CancellationToken ct)
    {
        byte[] data = FrameCodec.Encode(envelope); // [uint32 LE len][JSON UTF-8]
        await stream.WriteAsync(data, ct);
        await stream.FlushAsync(ct);
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buf, int count, CancellationToken ct)
    {
        int offset = 0;
        while (offset < count)
        {
            int n = await stream.ReadAsync(buf.AsMemory(offset, count - offset), ct);
            if (n == 0) return false;
            offset += n;
        }
        return true;
    }
}
