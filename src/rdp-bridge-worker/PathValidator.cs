using Microsoft.Win32.SafeHandles;

namespace RdpBridge.Worker;

/// <summary>
/// Validates that a path resolves to within one of the configured allowed directories,
/// following symbolic links and junctions via GetFinalPathNameByHandle.
/// </summary>
public sealed class PathValidator(WorkerConfig config)
{
    // Canonicalized allowed directory roots, computed once.
    private readonly string[] _roots = config.AllowedDirectories
        .Select(d => Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar)
        .ToArray();

    /// <summary>
    /// Returns the canonical absolute path if it is under an allowed directory, or throws.
    /// </summary>
    public string Validate(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Path is empty.");

        // Step 1: lexical normalization — catches .. traversal and relative paths
        string full = Path.GetFullPath(path);

        // Step 2: physical resolution — follows symlinks and junctions
        string canonical = ResolvePhysicalPath(full);

        // Step 3: prefix check against allowed roots
        foreach (var root in _roots)
        {
            if (canonical.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return canonical;
        }

        throw new UnauthorizedAccessException(
            $"Path '{canonical}' is outside all allowed directories.");
    }

    /// <summary>
    /// Resolves symlinks and junctions by opening the file/directory handle and
    /// calling GetFinalPathNameByHandle. Falls back to Path.GetFullPath if the
    /// handle cannot be opened (e.g., file doesn't exist yet — rejected upstream).
    /// </summary>
    private static string ResolvePhysicalPath(string path)
    {
        // We need the target to exist to open a handle.
        // For executables this is always the case; non-existent paths are rejected
        // by ProcessExecutor before reaching here.
        try
        {
            using var handle = File.OpenHandle(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                FileOptions.None);

            var buf = new char[32768];
            uint len = NativeMethods.GetFinalPathNameByHandle(
                handle, buf,
                (uint)buf.Length,
                NativeMethods.FILE_NAME_NORMALIZED | NativeMethods.VOLUME_NAME_DOS);

            if (len == 0 || len >= buf.Length)
                return path; // fallback — treat lexically resolved path as canonical

            string result = new string(buf, 0, (int)len);
            // Strip the \\?\ prefix that GetFinalPathNameByHandle may add
            if (result.StartsWith(@"\\?\", StringComparison.Ordinal))
                result = result[4..];
            return result;
        }
        catch
        {
            // File doesn't exist or access denied — return the lexically resolved path.
            // ProcessExecutor will fail with a clear error when it tries to launch it.
            return path;
        }
    }
}
