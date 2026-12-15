using System.Diagnostics;
using System.Text;

namespace RdpBridge.Worker;

public sealed class ExecuteRequest
{
    public string Executable        { get; init; } = "";
    public List<string> Arguments   { get; init; } = [];
    public string? WorkingDirectory { get; init; }
    public int TimeoutSeconds       { get; init; } = 300;
    public string RequestId         { get; init; } = "";
}

public sealed class ExecuteResult
{
    public int    ExitCode    { get; init; }
    public string Stdout      { get; init; } = "";
    public string Stderr      { get; init; } = "";
    public long   DurationMs  { get; init; }
    public bool   TimedOut    { get; init; }
    public bool   Cancelled   { get; init; }
    public bool   Truncated   { get; init; }
}

public sealed class ProcessExecutor(WorkerConfig config, PathValidator validator, Action<string> log)
{
    public async Task<ExecuteResult> ExecuteAsync(
        ExecuteRequest request,
        CancellationToken cancellation = default)
    {
        string exePath   = ResolveExecutable(request.Executable);
        string canonical = validator.Validate(exePath);
        log($"[Executor] exec={canonical} args={string.Join(" ", request.Arguments)} req={request.RequestId}");

        int timeoutSec = Math.Clamp(request.TimeoutSeconds, 1, config.MaxTimeoutSeconds);
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec));
        using var linkedCts  = CancellationTokenSource.CreateLinkedTokenSource(cancellation, timeoutCts.Token);

        string workDir = PickWorkingDirectory(request.WorkingDirectory);
        var psi = new ProcessStartInfo
        {
            FileName               = canonical,
            WorkingDirectory       = workDir,
            RedirectStandardOutput = config.CaptureStdout,
            RedirectStandardError  = config.CaptureStderr,
            UseShellExecute        = false,
            CreateNoWindow         = true,
        };
        foreach (var arg in request.Arguments)
            psi.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = psi };

        var sw = Stopwatch.StartNew();
        process.Start();

        // Read all output concurrently — simpler and more robust than BeginOutputReadLine
        // for fast-exiting processes (hostname, whoami, etc.)
        Task<string> stdoutTask = config.CaptureStdout
            ? process.StandardOutput.ReadToEndAsync(linkedCts.Token)
            : Task.FromResult(string.Empty);
        Task<string> stderrTask = config.CaptureStderr
            ? process.StandardError.ReadToEndAsync(linkedCts.Token)
            : Task.FromResult(string.Empty);

        bool timedOut  = false;
        bool cancelled = false;

        try
        {
            await process.WaitForExitAsync(linkedCts.Token);
        }
        catch (OperationCanceledException)
        {
            timedOut  = timeoutCts.IsCancellationRequested;
            cancelled = !timedOut;
            try { process.Kill(entireProcessTree: true); } catch { }
        }

        string stdout = string.Empty;
        string stderr = string.Empty;
        try { stdout = await stdoutTask; } catch { }
        try { stderr = await stderrTask; } catch { }

        sw.Stop();

        // Enforce output size limit
        bool truncated = false;
        if (Encoding.UTF8.GetByteCount(stdout) + Encoding.UTF8.GetByteCount(stderr) > config.MaxOutputBytes)
        {
            stdout    = stdout.Length > 0 ? stdout[..Math.Min(stdout.Length, config.MaxOutputBytes / 2)] : stdout;
            stderr    = string.Empty;
            truncated = true;
        }

        int exitCode = timedOut || cancelled ? -1 : process.ExitCode;
        log($"[Executor] done req={request.RequestId} exit={exitCode} ms={sw.ElapsedMilliseconds} timedOut={timedOut} cancelled={cancelled}");

        return new ExecuteResult
        {
            ExitCode   = exitCode,
            Stdout     = stdout,
            Stderr     = stderr,
            DurationMs = sw.ElapsedMilliseconds,
            TimedOut   = timedOut,
            Cancelled  = cancelled,
            Truncated  = truncated,
        };
    }

    /// <summary>Pick a working directory that actually exists, with fallbacks.</summary>
    private string PickWorkingDirectory(string? requested)
    {
        if (!string.IsNullOrEmpty(requested) && Directory.Exists(requested)) return requested;
        if (Directory.Exists(config.WorkingDirectory)) return config.WorkingDirectory;
        return Path.GetTempPath();
    }

    /// <summary>
    /// Resolves a bare executable name to a full path by searching PATH,
    /// or returns the path as-is if it already looks absolute.
    /// </summary>
    private static string ResolveExecutable(string exe)
    {
        if (Path.IsPathRooted(exe))
            return exe;

        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (pathEnv is not null)
        {
            foreach (var dir in pathEnv.Split(Path.PathSeparator))
            {
                string candidate = Path.Combine(dir.Trim(), exe);
                if (File.Exists(candidate)) return candidate;
                if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    string withExt = candidate + ".exe";
                    if (File.Exists(withExt)) return withExt;
                }
            }
        }

        // Built-in Windows utilities
        foreach (var dir in new[] { @"C:\Windows\System32", @"C:\Windows" })
        {
            string candidate = Path.Combine(dir, exe);
            if (File.Exists(candidate)) return candidate;
            string withExt = Path.Combine(dir, exe + ".exe");
            if (File.Exists(withExt)) return withExt;
        }

        return exe;
    }
}
