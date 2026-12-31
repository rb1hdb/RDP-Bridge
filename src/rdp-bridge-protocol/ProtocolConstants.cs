using System.Text.Json;
using System.Text.Json.Serialization;

namespace RdpBridge.Protocol;

public static class ProtocolConstants
{
    public const string Version = "1.0";

    /// <summary>Max application message size (16 MB).</summary>
    public const int MaxMessageBytes = 16 * 1024 * 1024;

    /// <summary>Max fragment payload — below 4096 DVC chunk to leave room for headers.</summary>
    public const int MaxFragmentPayload = 3800;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
