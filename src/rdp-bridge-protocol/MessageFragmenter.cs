using System.Text.Json;
using System.Text.Json.Serialization;

namespace RdpBridge.Protocol;

public static class MessageFragmenter
{
    /// <summary>
    /// Encode envelope and split into fragment frames if needed.
    /// Returns one or more framed byte[] ready to send via DVC.
    /// </summary>
    public static IReadOnlyList<byte[]> Fragment(
        RbEnvelope envelope,
        int maxPayload = ProtocolConstants.MaxFragmentPayload)
    {
        byte[] jsonBytes = JsonSerializer.SerializeToUtf8Bytes(envelope, ProtocolConstants.JsonOptions);

        if (jsonBytes.Length <= maxPayload)
            return [FrameCodec.Encode(envelope)];

        int total = (jsonBytes.Length + maxPayload - 1) / maxPayload;
        var frames = new List<byte[]>(total);

        for (int i = 0; i < total; i++)
        {
            int start = i * maxPayload;
            int len   = Math.Min(maxPayload, jsonBytes.Length - start);

            var frag = new RbEnvelope
            {
                MessageType = RbMessageType.Fragment,
                RequestId   = envelope.RequestId,
                CreatedAt   = DateTimeOffset.UtcNow.ToString("O"),
                Payload     = JsonSerializer.SerializeToElement(
                    new FragmentPayload(i, total, Convert.ToBase64String(jsonBytes.AsSpan(start, len))),
                    ProtocolConstants.JsonOptions),
            };

            frames.Add(FrameCodec.Encode(frag));
        }

        return frames;
    }
}
