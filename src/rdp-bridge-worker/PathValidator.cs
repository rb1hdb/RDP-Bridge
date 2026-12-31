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

    private readonly string[] _uploadRoots = config.AllowedUploadDirectories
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
    /// Validates a path for reading (download): checks AllowedDirectories AND AllowedUploadDirectories.
    /// Returns the canonical path or throws UnauthorizedAccessException.
    /// </summary>
    public string ValidateForRead(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Path is empty.");

        string full      = Path.GetFullPath(path);
        string canonical = ResolvePhysicalPath(full);

        foreach (var root in _roots)
            if (canonical.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return canonical;

        foreach (var root in _uploadRoots)
            if (canonical.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return canonical;

        throw new UnauthorizedAccessException(
            $"Path '{canonical}' is outside all allowed directories.");
    }

    /// <summary>
    /// Validates that a destination directory is in AllowedUploadDirectories and that
    /// fileName is a safe plain filename (no path separators, no traversal).
    /// Returns the full destination path.
    /// </summary>
    public string ValidateUploadDestination(string directory, string fileName)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("Destination directory is empty.");

        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("File name is empty.");

        // Reject path separators, traversal, and other dangerous characters in the file name.
        if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            fileName.Contains("..") ||
            fileName.Length > 255)
            throw new ArgumentException($"File name '{fileName}' is invalid.");

        string canonical = ResolvePhysicalPath(Path.GetFullPath(directory));
        string root = canonical.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        bool allowed = _uploadRoots.Any(r =>
            root.StartsWith(r, StringComparison.OrdinalIgnoreCase) ||
            root.Equals(r, StringComparison.OrdinalIgnoreCase));

        if (!allowed)
            throw new UnauthorizedAccessException(
                $"Upload directory '{canonical}' is not in allowed upload directories.");

        return Path.Combine(canonical, fileName);
    }

    /// <summary>
    /// Resolves symlinks and junctions by opening the path and calling
    /// GetFinalPathNameByHandle. Fail-closed: the only tolerated failure is a missing
    /// path, where nothing exists to escape through and the lexical path is returned so
    /// the caller fails downstream with a clear error. Every other failure (access
    /// denied, sharing violation, directory that cannot be opened) is rejected instead
    /// of trusting the lexical path. Directories are opened with FILE_FLAG_BACKUP_SEMANTICS
    /// so a junction inside an upload root resolves to its real target.
    /// </summary>
    private static string ResolvePhysicalPath(string path)
    {
        bool isDirectory = Directory.Exists(path);

        SafeFileHandle handle;
        try
        {
            if (isDirectory)
            {
                handle = NativeMethods.OpenDirectoryForAttributes(path);
            }
            else
            {
                handle = File.OpenHandle(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete,
                    FileOptions.None);
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return path; // nothing exists at this path - no target to escape through
        }
        catch (Exception ex)
        {
            // Fail closed: the physical target could not be verified, so the lexical
            // path must not be trusted (it may be a junction or symlink to anywhere).
            throw new UnauthorizedAccessException(
                $"Physical resolution failed for '{path}': {ex.Message}", ex);
        }

        using (handle)
        {
            var buf = new char[32768];
            uint len = NativeMethods.GetFinalPathNameByHandle(
                handle, buf,
                (uint)buf.Length,
                NativeMethods.FILE_NAME_NORMALIZED | NativeMethods.VOLUME_NAME_DOS);

            if (len == 0 || len >= buf.Length)
                throw new UnauthorizedAccessException(
                    $"Physical resolution failed for '{path}' (GetFinalPathNameByHandle returned {len}).");

            string result = new string(buf, 0, (int)len);
            // Strip the \\?\ prefix that GetFinalPathNameByHandle may add
            if (result.StartsWith(@"\\?\", StringComparison.Ordinal))
                result = result[4..];
            return result;
        }
    }
}
