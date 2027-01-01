using System.Text.Json;
using System.Text.Json.Serialization;

namespace RdpBridge.Protocol;

public static class RbMessageType
{
    public const string Request  = "request";
    public const string Response = "response";
    public const string Event    = "event";
    public const string Fragment = "fragment";
}

/// <summary>
/// Response status. For execute it reports what the Worker could do — never the
/// process exit code, which is the program's own result and travels in the payload.
/// completed = the process ran to termination on its own;
/// timed_out  = the Worker killed it at the deadline;
/// cancelled  = the Worker killed it on request;
/// queued     = the task was accepted and is running; poll rdp_task_status for the result
///              (returned by execute when the process outlives the grace period);
/// error      = nothing ran (validation or launch failure).
/// </summary>
public static class RbStatus
{
    public const string Completed = "completed";
    public const string TimedOut  = "timed_out";
    public const string Cancelled = "cancelled";
    public const string Queued    = "queued";

    /// <summary>Legacy wire status of Workers built before timed_out/cancelled existed.</summary>
    public const string Failed    = "failed";

    public const string Error     = "error";
}

public class RbEnvelope
{
    [JsonPropertyName("protocol_version")]
    public string ProtocolVersion { get; set; } = ProtocolConstants.Version;

    [JsonPropertyName("message_type")]
    public string MessageType { get; set; } = RbMessageType.Request;

    [JsonPropertyName("request_id")]
    public string RequestId { get; set; } = string.Empty;

    [JsonPropertyName("operation")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Operation { get; set; }

    [JsonPropertyName("created_at")]
    public string CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    [JsonPropertyName("status")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Status { get; set; }

    [JsonPropertyName("error_code")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ErrorCode { get; set; }

    [JsonPropertyName("error_message")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ErrorMessage { get; set; }

    [JsonPropertyName("payload")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Payload { get; set; }

    // ── Factory methods ──────────────────────────────────────────────────────

    public static RbEnvelope Request(string operation, string requestId, object? payload = null)
    {
        var e = new RbEnvelope
        {
            MessageType = RbMessageType.Request,
            RequestId   = requestId,
            Operation   = operation,
            CreatedAt   = DateTimeOffset.UtcNow.ToString("O"),
        };
        if (payload != null)
            e.Payload = JsonSerializer.SerializeToElement(payload, ProtocolConstants.JsonOptions);
        return e;
    }

    public static RbEnvelope Response(
        string requestId,
        string status,
        object? payload   = null,
        string? errorCode = null,
        string? errorMsg  = null)
    {
        var e = new RbEnvelope
        {
            MessageType  = RbMessageType.Response,
            RequestId    = requestId,
            Status       = status,
            ErrorCode    = errorCode,
            ErrorMessage = errorMsg,
            CreatedAt    = DateTimeOffset.UtcNow.ToString("O"),
        };
        if (payload != null)
            e.Payload = JsonSerializer.SerializeToElement(payload, ProtocolConstants.JsonOptions);
        return e;
    }
}

// Shared by MessageFragmenter and MessageReassembler
internal sealed record FragmentPayload(
    [property: JsonPropertyName("fragment_index")]  int    Index,
    [property: JsonPropertyName("total_fragments")] int    Total,
    [property: JsonPropertyName("data")]            string Data);
