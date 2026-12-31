using System.Text.Json.Serialization;

namespace RdpBridge.Worker;

public sealed class ToolEntry
{
    [JsonPropertyName("name")]      public string Name     { get; init; } = "";
    [JsonPropertyName("path")]      public string Path     { get; init; } = "";
    [JsonPropertyName("extension")] public string Ext      { get; init; } = "";
    [JsonPropertyName("size")]      public long   SizeBytes { get; init; }
    [JsonPropertyName("modified")]  public string Modified { get; init; } = "";
}

public sealed class ToolInventory(WorkerConfig config, Action<string> log)
{
    private static readonly string[] Executable = [".exe", ".com"];

    public List<ToolEntry> Scan()
    {
        var result = new List<ToolEntry>();
        foreach (var dir in config.AllowedDirectories)
        {
            if (!Directory.Exists(dir))
            {
                log($"[Inventory] Directory not found: {dir}");
                continue;
            }
            ScanDir(dir, dir, 0, result);
        }
        log($"[Inventory] Found {result.Count} tools");
        return result;
    }

    private void ScanDir(string root, string current, int depth, List<ToolEntry> result)
    {
        if (depth > config.ScanDepth) return;

        try
        {
            foreach (var file in Directory.EnumerateFiles(current))
            {
                string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
                if (!Executable.Contains(ext)) continue;

                var fi = new FileInfo(file);
                result.Add(new ToolEntry
                {
                    Name      = fi.Name,
                    Path      = fi.FullName,
                    Ext       = ext,
                    SizeBytes = fi.Length,
                    Modified  = fi.LastWriteTimeUtc.ToString("O"),
                });
            }

            if (depth < config.ScanDepth)
                foreach (var sub in Directory.EnumerateDirectories(current))
                    ScanDir(root, sub, depth + 1, result);
        }
        catch (Exception ex)
        {
            log($"[Inventory] Skipping {current}: {ex.Message}");
        }
    }
}
