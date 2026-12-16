using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using RdpBridge.Protocol;

namespace RdpBridge.Worker;

/// <summary>
/// Handles upload (host → VM) and download (VM → host) file transfers.
/// Files are embedded as base64 inside the JSON envelope; the existing
/// MessageFragmenter/Reassembler handles large messages transparently.
/// </summary>
public sealed class FileTransferHandler(WorkerConfig config, PathValidator validator, Action<string> log)
{
    public async Task<RbEnvelope> HandleUploadAsync(RbEnvelope req)
    {
        UploadPayload? up;
        try { up = req.Payload?.Deserialize<UploadPayload>(ProtocolConstants.JsonOptions); }
        catch { up = null; }

        if (up is null || string.IsNullOrWhiteSpace(up.FileName) || string.IsNullOrWhiteSpace(up.DataBase64))
            return Error(req, "invalid_payload", "upload requires 'destination_directory', 'file_name' and 'data_base64'.");

        byte[] data;
        try { data = Convert.FromBase64String(up.DataBase64); }
        catch { return Error(req, "invalid_payload", "data_base64 is not valid base64."); }

        if (data.Length > config.MaxFileSizeBytes)
            return Error(req, "file_too_large",
                $"File size {data.Length} bytes exceeds limit {config.MaxFileSizeBytes} bytes.");

        string destPath;
        try { destPath = validator.ValidateUploadDestination(up.DestinationDirectory, up.FileName); }
        catch (UnauthorizedAccessException ex) { return Error(req, "path_denied", ex.Message); }
        catch (ArgumentException ex)           { return Error(req, "invalid_path", ex.Message); }

        string actualHash = ComputeSha256Hex(data);
        if (!string.IsNullOrEmpty(up.Sha256Hex) &&
            !actualHash.Equals(up.Sha256Hex, StringComparison.OrdinalIgnoreCase))
            return Error(req, "hash_mismatch",
                $"Expected {up.Sha256Hex}, computed {actualHash}.");

        // Write to temp file, then atomic rename.
        string tempPath = destPath + ".tmp_" + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            await File.WriteAllBytesAsync(tempPath, data);
            if (File.Exists(destPath)) File.Delete(destPath);
            File.Move(tempPath, destPath);
        }
        catch (Exception ex)
        {
            try { File.Delete(tempPath); } catch { }
            return Error(req, "write_error", ex.Message);
        }

        log($"[Upload] {destPath} ({data.Length} bytes sha256={actualHash})");

        return RbEnvelope.Response(req.RequestId, RbStatus.Completed, new
        {
            destination     = destPath,
            size_bytes      = data.Length,
            sha256_hex      = actualHash,
            sha256_verified = !string.IsNullOrEmpty(up.Sha256Hex),
        });
    }

    public async Task<RbEnvelope> HandleDownloadAsync(RbEnvelope req)
    {
        DownloadPayload? dp;
        try { dp = req.Payload?.Deserialize<DownloadPayload>(ProtocolConstants.JsonOptions); }
        catch { dp = null; }

        if (dp is null || string.IsNullOrWhiteSpace(dp.SourcePath))
            return Error(req, "invalid_payload", "download requires 'source_path'.");

        string canonicalPath;
        try { canonicalPath = validator.ValidateForRead(dp.SourcePath); }
        catch (UnauthorizedAccessException ex) { return Error(req, "path_denied", ex.Message); }

        if (!File.Exists(canonicalPath))
            return Error(req, "file_not_found", $"File not found: '{canonicalPath}'.");

        var fi = new FileInfo(canonicalPath);
        if (fi.Length > config.MaxFileSizeBytes)
            return Error(req, "file_too_large",
                $"File size {fi.Length} bytes exceeds limit {config.MaxFileSizeBytes} bytes.");

        byte[] data;
        try { data = await File.ReadAllBytesAsync(canonicalPath); }
        catch (Exception ex) { return Error(req, "read_error", ex.Message); }

        string sha256 = ComputeSha256Hex(data);
        log($"[Download] {canonicalPath} ({data.Length} bytes sha256={sha256})");

        return RbEnvelope.Response(req.RequestId, RbStatus.Completed, new
        {
            file_name   = Path.GetFileName(canonicalPath),
            source_path = canonicalPath,
            size_bytes  = data.Length,
            sha256_hex  = sha256,
            data_base64 = Convert.ToBase64String(data),
        });
    }

    private static string ComputeSha256Hex(byte[] data)
    {
        byte[] hash = SHA256.HashData(data);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static RbEnvelope Error(RbEnvelope req, string code, string msg) =>
        RbEnvelope.Response(req.RequestId, RbStatus.Error, errorCode: code, errorMsg: msg);

    // ── Payload DTOs ─────────────────────────────────────────────────────────

    private sealed class UploadPayload
    {
        [JsonPropertyName("destination_directory")] public string  DestinationDirectory { get; init; } = "";
        [JsonPropertyName("file_name")]             public string  FileName             { get; init; } = "";
        [JsonPropertyName("sha256_hex")]            public string? Sha256Hex            { get; init; }
        [JsonPropertyName("data_base64")]           public string  DataBase64           { get; init; } = "";
    }

    private sealed class DownloadPayload
    {
        [JsonPropertyName("source_path")] public string SourcePath { get; init; } = "";
    }
}
