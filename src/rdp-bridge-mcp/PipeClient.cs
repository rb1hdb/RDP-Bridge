using System.IO.Pipes;
using Microsoft.Extensions.Logging;
using RdpBridge.Protocol;

namespace RdpBridge.Mcp;

/// <summary>
/// Named Pipe client: opens a per-request connection to \\.\pipe\RDPBridge,
/// sends one RbEnvelope and returns the response.
/// </summary>
public sealed partial class PipeClient(ILogger<PipeClient> logger)
{
    private const string PipeName         = "RDPBridge";
    private const int    ConnectTimeoutMs = 5_000;

    [LoggerMessage(Level = LogLevel.Error, Message = "Pipe connect failed: {Error}")]
    private partial void LogConnectFailed(string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Pipe I/O error: {Error}")]
    private partial void LogIoError(string error);

    public async Task<RbEnvelope> SendAsync(
        string      operation,
        object?     payload,
        CancellationToken ct = default)
    {
        string requestId = Guid.NewGuid().ToString("D");
        var    request   = RbEnvelope.Request(operation, requestId, payload);

        using var pipe = new NamedPipeClientStream(
            serverName:  ".",
            pipeName:    PipeName,
            direction:   PipeDirection.InOut,
            options:     PipeOptions.Asynchronous);

        try
        {
            await pipe.ConnectAsync(ConnectTimeoutMs, ct);
        }
        catch (Exception ex)
        {
            LogConnectFailed(ex.Message);
            return ErrorResponse(requestId, "pipe_unavailable",
                $"Named Pipe unavailable — is mstsc.exe running with the DVC plugin loaded? ({ex.Message})");
        }

        try
        {
            await WriteEnvelopeAsync(pipe, request, ct);
            var response = await ReadEnvelopeAsync(pipe, ct);
            return response ?? ErrorResponse(requestId, "empty_response", "No response from pipe server");
        }
        catch (Exception ex)
        {
            LogIoError(ex.Message);
            return ErrorResponse(requestId, "pipe_io_error", ex.Message);
        }
    }

    // ── Framing helpers ─────────────────────────────────────────────────────

    private static async Task WriteEnvelopeAsync(Stream stream, RbEnvelope envelope, CancellationToken ct)
    {
        byte[] data = FrameCodec.Encode(envelope);
        await stream.WriteAsync(data, ct);
        await stream.FlushAsync(ct);
    }

    private static async Task<RbEnvelope?> ReadEnvelopeAsync(Stream stream, CancellationToken ct)
    {
        byte[] lenBuf = new byte[4];
        if (!await ReadExactAsync(stream, lenBuf, 4, ct)) return null;

        uint payloadLen = BitConverter.ToUInt32(lenBuf, 0);
        if (payloadLen == 0 || payloadLen > ProtocolConstants.MaxMessageBytes) return null;

        byte[] body = new byte[payloadLen];
        if (!await ReadExactAsync(stream, body, (int)payloadLen, ct)) return null;

        byte[] frame = new byte[4 + payloadLen];
        lenBuf.CopyTo(frame, 0);
        body.CopyTo(frame, 4);

        FrameCodec.TryDecode(frame.AsSpan(), out var envelope, out _);
        return envelope;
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

    private static RbEnvelope ErrorResponse(string requestId, string errorCode, string errorMessage) =>
        RbEnvelope.Response(requestId, RbStatus.Error, payload: null, errorCode: errorCode, errorMsg: errorMessage);
}
