using System.Text.Json.Serialization;

namespace RdpBridge.Worker;

public sealed class WorkerConfig
{
    [JsonPropertyName("allowed_directories")]
    public List<string> AllowedDirectories { get; set; } =
        ["C:\\AIRedTeam\\Tools", "C:\\Windows\\System32", "C:\\Python314"];

    [JsonPropertyName("allowed_upload_directories")]
    public List<string> AllowedUploadDirectories { get; set; } =
        ["C:\\AIRedTeam\\Workspace", "C:\\AIRedTeam\\Tools\\ivy-skills"];

    [JsonPropertyName("max_file_size_bytes")]
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024; // 10 MB

    [JsonPropertyName("working_directory")]
    public string WorkingDirectory { get; set; } = "C:\\AIRedTeam\\Tools";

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

    public static WorkerConfig Default => new();
}
