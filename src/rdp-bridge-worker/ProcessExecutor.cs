using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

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

/// <summary>
/// Executes a process under a Win32 Job Object so the entire process tree
/// is killed on timeout or cancellation.
/// </summary>
public sealed class ProcessExecutor(WorkerConfig config, PathValidator validator, Action<string> log)
{
    public async Task<ExecuteResult> ExecuteAsync(
        ExecuteRequest request,
        CancellationToken cancellation = default)
    {
        // Resolve and validate executable path
        string exePath = ResolveExecutable(request.Executable);
        string canonical = validator.Validate(exePath);
        log($"[Executor] exec={canonical} args={string.Join(" ", request.Arguments)} req={request.RequestId}");

        int timeoutSec = Math.Clamp(request.TimeoutSeconds, 1, config.MaxTimeoutSeconds);
        using var timeoutCts  = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec));
        using var linkedCts   = CancellationTokenSource.CreateLinkedTokenSource(cancellation, timeoutCts.Token);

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

        using var job     = CreateJobObject();
        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };

        var stdoutBuf = new StringBuilder();
        var stderrBuf = new StringBuilder();
        bool truncated = false;

        if (config.CaptureStdout)
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                if (stdoutBuf.Length + stderrBuf.Length < config.MaxOutputBytes)
                    stdoutBuf.AppendLine(e.Data);
                else
                    truncated = true;
            };

        if (config.CaptureStderr)
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                if (stdoutBuf.Length + stderrBuf.Length < config.MaxOutputBytes)
                    stderrBuf.AppendLine(e.Data);
                else
                    truncated = true;
            };

        var sw = Stopwatch.StartNew();
        process.Start();
        AssignToJob(job, process);

        if (config.CaptureStdout) process.BeginOutputReadLine();
        if (config.CaptureStderr) process.BeginErrorReadLine();

        bool timedOut   = false;
        bool cancelled  = false;

        try
        {
            await process.WaitForExitAsync(linkedCts.Token);
        }
        catch (OperationCanceledException)
        {
            timedOut  = timeoutCts.IsCancellationRequested;
            cancelled = !timedOut;
            TerminateJob(job, process);
        }

        sw.Stop();

        int exitCode = timedOut || cancelled ? -1 : process.ExitCode;
        log($"[Executor] done req={request.RequestId} exit={exitCode} ms={sw.ElapsedMilliseconds} timedOut={timedOut} cancelled={cancelled}");

        return new ExecuteResult
        {
            ExitCode   = exitCode,
            Stdout     = stdoutBuf.ToString(),
            Stderr     = stderrBuf.ToString(),
            DurationMs = sw.ElapsedMilliseconds,
            TimedOut   = timedOut,
            Cancelled  = cancelled,
            Truncated  = truncated,
        };
    }

    /// Pick a working directory that actually exists, with fallbacks.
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

        // Search in PATH environment variable
        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (pathEnv is not null)
        {
            foreach (var dir in pathEnv.Split(Path.PathSeparator))
            {
                string candidate = Path.Combine(dir.Trim(), exe);
                if (File.Exists(candidate)) return candidate;
                // Try adding .exe
                if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    string withExt = candidate + ".exe";
                    if (File.Exists(withExt)) return withExt;
                }
            }
        }

        // Also try C:\Windows\System32 for built-ins like hostname, whoami
        string[] builtinDirs = [@"C:\Windows\System32", @"C:\Windows"];
        foreach (var dir in builtinDirs)
        {
            string candidate = Path.Combine(dir, exe);
            if (File.Exists(candidate)) return candidate;
            string withExt = Path.Combine(dir, exe + ".exe");
            if (File.Exists(withExt)) return withExt;
        }

        // Return as-is — PathValidator or Process.Start will produce a clear error
        return exe;
    }

    private static SafeJobHandle CreateJobObject()
    {
        var job = NativeMethods.CreateJobObject(IntPtr.Zero, null);
        if (job.IsInvalid)
            throw new InvalidOperationException($"CreateJobObject failed: {Marshal.GetLastWin32Error()}");

        // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE — terminate all processes when job handle is closed
        var info = new NativeMethods.JobObjectExtendedLimitInformation();
        info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        NativeMethods.SetInformationJobObject(
            job,
            NativeMethods.JobObjectInfoClass.ExtendedLimitInformation,
            ref info,
            (uint)Marshal.SizeOf<NativeMethods.JobObjectExtendedLimitInformation>());

        return job;
    }

    private static void AssignToJob(SafeJobHandle job, Process process)
    {
        using var handle = process.SafeHandle;
        NativeMethods.AssignProcessToJobObject(job, handle);
    }

    private static void TerminateJob(SafeJobHandle job, Process process)
    {
        try { NativeMethods.TerminateJobObject(job, unchecked((uint)-1)); }
        catch { }
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch { }
    }
}
