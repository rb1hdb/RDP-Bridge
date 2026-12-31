using System.Diagnostics;
using RdpBridge.Worker;

namespace RdpBridge.Tests;

/// <summary>
/// Adversarial tests for the security boundary: every way a path could escape the
/// allowed directories (junctions, prefix confusion, traversal, unreadable targets)
/// must be rejected. Junctions are created with `mklink /J`, which needs no admin.
/// </summary>
public sealed class PathValidatorTests : IDisposable
{
    private readonly string _root;
    private readonly string _allowed;      // execution + download root
    private readonly string _upload;       // upload root
    private readonly string _outside;      // nothing under here may be reached
    private readonly WorkerConfig _config;
    private readonly PathValidator _validator;
    private readonly List<string> _junctions = [];

    public PathValidatorTests()
    {
        _root    = Directory.CreateTempSubdirectory("pvtests-").FullName;
        _allowed = Path.Combine(_root, "allowed");
        _upload  = Path.Combine(_root, "upload");
        _outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(_allowed);
        Directory.CreateDirectory(_upload);
        Directory.CreateDirectory(_outside);

        _config = new WorkerConfig
        {
            AllowedDirectories        = [_allowed],
            AllowedUploadDirectories  = [_upload],
        };
        _validator = new PathValidator(_config);
    }

    public void Dispose()
    {
        foreach (string j in _junctions)
            Cmd("rmdir", j);                 // removes the junction only, never the target
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private string WriteOutside(string name = "secret.txt")
    {
        string p = Path.Combine(_outside, name);
        File.WriteAllText(p, "outside");
        return p;
    }

    private string WriteInside(string name = "tool.txt")
    {
        string p = Path.Combine(_allowed, name);
        File.WriteAllText(p, "inside");
        return p;
    }

    private string CreateJunction(string link, string target)
    {
        Cmd("mklink", "/J", link, target);
        _junctions.Add(link);
        Assert.True(Directory.Exists(link), $"junction {link} was not created");
        return link;
    }

    private static void Cmd(string arg0, string arg1, string arg2 = "", string arg3 = "")
    {
        var psi = new ProcessStartInfo("cmd.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string a in new[] { "/c", arg0, arg1, arg2, arg3 })
            if (a.Length > 0) psi.ArgumentList.Add(a);
        using Process? p = Process.Start(psi);
        Assert.NotNull(p);
        p.WaitForExit(30_000);
        Assert.Equal(0, p.ExitCode);
    }

    private string AllowedRootInConfig(string casing) => casing == "lower" ? _allowed.ToLowerInvariant() : _allowed;

    // ── the boundary holds ───────────────────────────────────────────────────

    [Fact]
    public void File_inside_allowed_directory_is_accepted()
    {
        string p = WriteInside();
        string canonical = _validator.Validate(p);
        Assert.True(canonical.StartsWith(_allowed, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void File_outside_allowed_directories_is_rejected()
    {
        string p = WriteOutside();
        Assert.Throws<UnauthorizedAccessException>(() => _validator.Validate(p));
    }

    [Fact]
    public void Prefix_confusion_sibling_directory_is_rejected()
    {
        // "Tools" is allowed; "ToolsEvil" must not be covered by the "Tools" prefix.
        string evil = Directory.CreateDirectory(Path.Combine(_root, "ToolsEvil")).FullName;
        string f = Path.Combine(evil, "x.txt");
        File.WriteAllText(f, "x");

        var cfg = new WorkerConfig { AllowedDirectories = [Path.Combine(_root, "Tools")] };
        Directory.CreateDirectory(Path.Combine(_root, "Tools"));
        var v = new PathValidator(cfg);

        Assert.Throws<UnauthorizedAccessException>(() => v.Validate(f));
    }

    [Fact]
    public void DotDot_traversal_out_of_allowed_directory_is_rejected()
    {
        string p = Path.Combine(_allowed, "sub", "..", "..", "secret.txt");
        Assert.Throws<UnauthorizedAccessException>(() => _validator.Validate(p));
    }

    [Fact]
    public void Junction_inside_allowed_pointing_outside_is_rejected()
    {
        string link = CreateJunction(Path.Combine(_allowed, "j-out"), _outside);
        string through = Path.Combine(link, "secret.txt");
        File.WriteAllText(through, "outside");   // written through the junction into _outside

        Assert.Throws<UnauthorizedAccessException>(() => _validator.Validate(through));
    }

    [Fact]
    public void Access_denied_target_is_fail_closed_not_lexically_accepted()
    {
        // A junction whose target cannot be opened must be rejected, not validated
        // from the lexical path (the historical fallback).
        string protectedDir = Path.Combine(_outside, "protected");
        Directory.CreateDirectory(protectedDir);
        string f = Path.Combine(protectedDir, "x.txt");
        File.WriteAllText(f, "x");
        Cmd("icacls", f, "/deny", "*S-1-1-0:(R)");
        try
        {
            string link = CreateJunction(Path.Combine(_allowed, "j-denied"), protectedDir);
            string through = Path.Combine(link, "x.txt");
            Assert.Throws<UnauthorizedAccessException>(() => _validator.Validate(through));
        }
        finally
        {
            Cmd("icacls", f, "/remove:d", "*S-1-1-0");
        }
    }

    [Fact]
    public void Nonexistent_file_inside_allowed_is_returned_for_a_clear_launch_error()
    {
        // Not-found keeps the documented behavior: the prefix check runs on the lexical
        // path (nothing exists to escape through) and the launch fails downstream.
        string p = Path.Combine(_allowed, "missing.exe");
        string canonical = _validator.Validate(p);
        Assert.True(canonical.StartsWith(_allowed, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Nonexistent_path_outside_allowed_is_rejected()
    {
        Assert.Throws<UnauthorizedAccessException>(
            () => _validator.Validate(Path.Combine(_outside, "missing.exe")));
    }

    [Fact]
    public void Prefix_match_is_case_insensitive()
    {
        var cfg = new WorkerConfig { AllowedDirectories = [_allowed.ToLowerInvariant()] };
        var v = new PathValidator(cfg);
        string p = Path.Combine(_allowed.ToUpperInvariant(), "x.txt");
        File.WriteAllText(p, "x");
        v.Validate(p);   // must not throw
    }

    // ── uploads ──────────────────────────────────────────────────────────────

    [Fact]
    public void Upload_destination_inside_upload_root_is_accepted()
    {
        string dest = _validator.ValidateUploadDestination(_upload, "drop.txt");
        Assert.Equal(Path.Combine(_upload, "drop.txt"), dest);
    }

    [Fact]
    public void Upload_destination_outside_upload_roots_is_rejected()
    {
        Assert.Throws<UnauthorizedAccessException>(
            () => _validator.ValidateUploadDestination(_allowed, "drop.txt"));
    }

    [Fact]
    public void Upload_directory_junction_pointing_outside_is_rejected()
    {
        // A junction inside the upload root must resolve to its real target before the
        // prefix check - otherwise every write through it lands outside the root.
        string link = CreateJunction(Path.Combine(_upload, "j-out"), _outside);

        Assert.Throws<UnauthorizedAccessException>(
            () => _validator.ValidateUploadDestination(link, "drop.txt"));
    }

    [Fact]
    public void Upload_file_name_with_traversal_is_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            _validator.ValidateUploadDestination(_upload, "..\\evil.txt"));
    }

    [Fact]
    public void Upload_file_name_with_separator_is_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            _validator.ValidateUploadDestination(_upload, "sub\\evil.txt"));
    }

    // ── downloads ────────────────────────────────────────────────────────────

    [Fact]
    public void Download_from_upload_root_is_allowed()
    {
        string f = Path.Combine(_upload, "keep.txt");
        File.WriteAllText(f, "data");
        string canonical = _validator.ValidateForRead(f);
        Assert.True(canonical.StartsWith(_upload, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Download_from_outside_is_rejected()
    {
        string p = WriteOutside();
        Assert.Throws<UnauthorizedAccessException>(() => _validator.ValidateForRead(p));
    }
}
