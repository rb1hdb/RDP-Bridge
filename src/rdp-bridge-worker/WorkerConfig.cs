using System.Text.Json.Serialization;

namespace RdpBridge.Worker;

public sealed class WorkerConfig
{
    [JsonPropertyName("allowed_directories")]
    public List<string> AllowedDirectories { get; set; } =
        ["C:\\Windows\\System32"];

    [JsonPropertyName("allowed_upload_directories")]
    public List<string> AllowedUploadDirectories { get; set; } = [];

    [JsonPropertyName("max_file_size_bytes")]
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024; // 10 MB

    [JsonPropertyName("working_directory")]
    public string WorkingDirectory { get; set; } = "C:\\Windows\\System32";

    [JsonPropertyName("default_timeout_seconds")]
    public int DefaultTimeoutSeconds { get; set; } = 300;

    [JsonPropertyName("max_timeout_seconds")]
    public int MaxTimeoutSeconds { get; set; } = 1800;

    [JsonPropertyName("max_output_bytes")]
    public int MaxOutputBytes { get; set; } = 10 * 1024 * 1024; // 10 MB

    [JsonPropertyName("capture_stdout")]
    public bool CaptureStdout { get; set; } = true;

    [JsonPropertyName("capture_stderr")]
    public bool CaptureStderr { get; set; } = true;

    [JsonPropertyName("scan_depth")]
    public int ScanDepth { get; set; } = 2;

    /// <summary>
    /// How long execute waits for the process before answering queued + task_id.
    /// 0 disables the wait: every execute answers queued immediately and the result
    /// is retrieved with rdp_task_status.
    /// </summary>
    [JsonPropertyName("execute_grace_seconds")]
    public int ExecuteGraceSeconds { get; set; } = 5;

    public static WorkerConfig Default => new();

    /// <summary>
    /// Loads configuration from a JSON file next to the executable.
    /// Falls back to Default if the file is absent or malformed.
    /// </summary>
    public static WorkerConfig LoadFromFile(string? path = null)
    {
        path ??= System.IO.Path.Combine(AppContext.BaseDirectory, "worker-config.json");
        try
        {
            if (!System.IO.File.Exists(path))
                return Default;
            var json = System.IO.File.ReadAllText(path);
            return System.Text.Json.JsonSerializer.Deserialize<WorkerConfig>(json, JsonOptions) ?? Default;
        }
        catch
        {
            return Default;
        }
    }

    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    };
}
