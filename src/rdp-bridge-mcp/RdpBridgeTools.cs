using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using ModelContextProtocol.Server;
using RdpBridge.Protocol;

namespace RdpBridge.Mcp;

[McpServerToolType]
public sealed class RdpBridgeTools(PipeClient pipe)
{
    // ── rdp_execute ──────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_execute")]
    [Description(
        "Execute a command-line tool inside the VM via the RDP DVC channel. " +
        "Returns exit_code, stdout, stderr, duration_ms, timed_out, cancelled, truncated. " +
        "The tool must be in an allowed directory (e.g. C:\\AIRedTeam\\Tools or C:\\Windows\\System32).")]
    public async Task<string> ExecuteAsync(
        [Description("Executable name (e.g. nmap.exe) or absolute path in the VM")]
        string executable,
        [Description("List of individual arguments — do NOT pre-join with spaces")]
        string[]? arguments = null,
        [Description("Working directory inside the VM (optional)")]
        string? working_directory = null,
        [Description("Timeout in seconds (default 300, max 1800)")]
        int timeout_seconds = 300,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            executable,
            arguments        = arguments ?? Array.Empty<string>(),
            working_directory,
            timeout_seconds,
        };
        var response = await pipe.SendAsync("execute", payload, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_inventory ────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_inventory")]
    [Description(
        "Return the list of executable tools available in allowed directories on the VM. " +
        "Each entry includes name, path, extension, size and last-modified date.")]
    public async Task<string> InventoryAsync(CancellationToken cancellationToken = default)
    {
        var response = await pipe.SendAsync("inventory", null, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_task_status ──────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_task_status")]
    [Description(
        "Query the status of a previously started task. " +
        "Returns status: queued | running | completed | failed | timed_out | cancelled | unknown.")]
    public async Task<string> TaskStatusAsync(
        [Description("task_id returned by rdp_execute")]
        string task_id,
        CancellationToken cancellationToken = default)
    {
        var response = await pipe.SendAsync("task_status", new { target_request_id = task_id }, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_cancel ───────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_cancel")]
    [Description("Request cancellation of a running task. Returns confirmation or error.")]
    public async Task<string> CancelAsync(
        [Description("task_id to cancel")]
        string task_id,
        CancellationToken cancellationToken = default)
    {
        var response = await pipe.SendAsync("cancel", new { target_request_id = task_id }, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_status ───────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_status")]
    [Description(
        "Report the connection status of the RDP DVC channel. " +
        "Call this first to verify the bridge is operational before running other tools.")]
    public async Task<string> StatusAsync(CancellationToken cancellationToken = default)
    {
        var response = await pipe.SendAsync("status", null, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_upload ───────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_upload")]
    [Description(
        "Upload a local file to an authorized directory on the VM. " +
        "The destination directory must be in the Worker's AllowedUploadDirectories (default: C:\\AIRedTeam\\Workspace). " +
        "Returns destination, size_bytes, sha256_hex, sha256_verified.")]
    public async Task<string> UploadAsync(
        [Description("Absolute path of the file on the host to upload")]
        string local_path,
        [Description("Destination directory on the VM")]
        string remote_directory,
        [Description("Destination file name on the VM (optional — defaults to the source file name)")]
        string? remote_filename = null,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(local_path))
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "file_not_found",
                error_message = $"Local file not found: {local_path}",
            });

        byte[] data;
        try { data = await File.ReadAllBytesAsync(local_path, cancellationToken); }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "read_error",
                error_message = ex.Message,
            });
        }

        string fileName = remote_filename ?? Path.GetFileName(local_path);
        if (string.IsNullOrWhiteSpace(fileName))
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "invalid_path",
                error_message = "Cannot determine file name from local_path.",
            });

        var payload = new
        {
            destination_directory = remote_directory,
            file_name             = fileName,
            sha256_hex            = ComputeSha256Hex(data),
            data_base64           = Convert.ToBase64String(data),
        };

        var response = await pipe.SendAsync("upload", payload, cancellationToken);
        return FormatResponse(response);
    }

    // ── rdp_download ─────────────────────────────────────────────────────────

    [McpServerTool(Name = "rdp_download")]
    [Description(
        "Download a file from the VM to a local directory on the host. " +
        "The remote file must be in the Worker's AllowedDirectories. " +
        "SHA-256 is verified locally after transfer. " +
        "Returns local_path, size_bytes, sha256_hex, sha256_verified.")]
    public async Task<string> DownloadAsync(
        [Description("Absolute path of the file on the VM to download")]
        string remote_path,
        [Description("Local directory on the host where the file will be saved")]
        string local_directory,
        [Description("Local file name (optional — defaults to the remote file name)")]
        string? local_filename = null,
        CancellationToken cancellationToken = default)
    {
        var response = await pipe.SendAsync("download", new { source_path = remote_path }, cancellationToken);

        if (response.Status == RbStatus.Error || response.Status == RbStatus.Failed)
            return FormatResponse(response);

        if (!response.Payload.HasValue)
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "empty_response",
                error_message = "No payload in download response.",
            });

        var pl = response.Payload.Value;

        string? dataBase64, sha256Remote, remoteFileName;
        long sizeBytes;
        try
        {
            dataBase64     = pl.GetProperty("data_base64").GetString();
            sha256Remote   = pl.GetProperty("sha256_hex").GetString();
            remoteFileName = pl.GetProperty("file_name").GetString();
            sizeBytes      = pl.GetProperty("size_bytes").GetInt64();
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "response_parse_error",
                error_message = ex.Message,
            });
        }

        if (string.IsNullOrEmpty(dataBase64))
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "empty_data",
                error_message = "Response missing data_base64.",
            });

        byte[] data;
        try { data = Convert.FromBase64String(dataBase64); }
        catch
        {
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "invalid_base64",
                error_message = "Response data_base64 is not valid base64.",
            });
        }

        string localHash = ComputeSha256Hex(data);
        if (!string.IsNullOrEmpty(sha256Remote) &&
            !localHash.Equals(sha256Remote, StringComparison.OrdinalIgnoreCase))
        {
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "hash_mismatch",
                error_message = $"Hash mismatch: remote={sha256Remote} local={localHash}",
            });
        }

        string fileName = local_filename ?? remoteFileName ?? Path.GetFileName(remote_path);
        if (string.IsNullOrWhiteSpace(fileName))
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "invalid_path",
                error_message = "Cannot determine local file name.",
            });

        if (!Directory.Exists(local_directory))
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "directory_not_found",
                error_message = $"Local directory not found: {local_directory}",
            });

        string localPath = Path.Combine(local_directory, fileName);
        try { await File.WriteAllBytesAsync(localPath, data, cancellationToken); }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new
            {
                status        = "error",
                error_code    = "write_error",
                error_message = ex.Message,
            });
        }

        return JsonSerializer.Serialize(new
        {
            status          = "completed",
            local_path      = localPath,
            size_bytes      = data.Length,
            sha256_hex      = localHash,
            sha256_verified = !string.IsNullOrEmpty(sha256Remote),
        });
    }

    // ── Shared response formatter ────────────────────────────────────────────

    private static string FormatResponse(RbEnvelope response)
    {
        if (response.Status == RbStatus.Error || response.Status == RbStatus.Failed)
        {
            return JsonSerializer.Serialize(new
            {
                status        = response.Status.ToString().ToLowerInvariant(),
                error_code    = response.ErrorCode,
                error_message = response.ErrorMessage,
            });
        }

        if (response.Payload.HasValue)
            return response.Payload.Value.GetRawText();

        return JsonSerializer.Serialize(new { status = (response.Status ?? string.Empty).ToLowerInvariant() });
    }

    private static string ComputeSha256Hex(byte[] data)
    {
        byte[] hash = SHA256.HashData(data);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
