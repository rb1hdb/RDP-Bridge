// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Rdp.Simple.Plugin.Protocol;
using RdpBridge.Protocol;
using RdpBridge.Worker;

namespace Rdp.Simple.Plugin.Server;

/// <summary>
/// Simple DVC server that runs inside an RDP session.
/// 
/// Features:
/// - WTS API mode (default): Uses WTSVirtualChannelRead/Write
/// - File handle mode (/filehandle): Uses ReadFile/WriteFile with OVERLAPPED I/O
/// - Ping/echo loop with RTT measurement
/// </summary>
internal class SimpleServer
{
    private const string CHANNEL_NAME = "dvc::sample::simpleplugin";
    private const int PING_INTERVAL_MS = 1000;
    private const int WTS_READ_TIMEOUT_MS = 10000;

    private readonly bool _useFileHandle;
    private IntPtr _channel = IntPtr.Zero;
    private IntPtr _fileHandle = IntPtr.Zero;

    // Events for overlapped I/O
    private IntPtr _readEvent = IntPtr.Zero;
    private IntPtr _writeEvent = IntPtr.Zero;

    // Sequence number (kept for file handle mode ping)
    private uint _sequence = 1;

    // Reassembler (DVC-level)
    private readonly DvcReassembler _reassembler = new();

    // Protocol (application-level) — reassembles fragmented request envelopes
    private readonly MessageReassembler _msgReassembler = new MessageReassembler(msg => Log(msg));

    // Lock for concurrent writes from async dispatch tasks
    private readonly object _writeLock = new();

    // Stop flag
    private volatile bool _stop = false;

    // Write queue for file handle mode
    private readonly Queue<byte[]> _writeQueue = new();
    private readonly object _writeQueueLock = new();
    private readonly AutoResetEvent _writeQueueEvent = new(false);
    private const int MAX_WRITE_QUEUE_SIZE = 100;

    // Threads for file handle mode
    private Thread? _readThread;
    private Thread? _writeThread;

    public SimpleServer(bool useFileHandle)
    {
        _useFileHandle = useFileHandle;
    }

    /// <summary>
    /// Main entry point. Returns exit code.
    /// </summary>
    public int Run()
    {
        Log($"Starting SimpleServer (PID={Environment.ProcessId})");
        Log($"Mode: {(_useFileHandle ? "File Handle" : "WTS API")}");

        // Install Ctrl+C handler
        Console.CancelKeyPress += (s, e) =>
        {
            Log("Ctrl+C received, exiting...");
            e.Cancel = true;
            _stop = true;
            _writeQueueEvent.Set();
        };

        // Open channel
        if (!OpenChannel())
        {
            Log("Failed to open channel");
            return 1;
        }

        try
        {
            if (_useFileHandle)
            {
                RunFileHandleMode();
            }
            else
            {
                RunWtsApiMode();
            }
        }
        finally
        {
            CloseChannel();
        }

        Log("SimpleServer exiting");
        return 0;
    }

    private bool OpenChannel()
    {
        Log($"Opening channel '{CHANNEL_NAME}'...");

        _channel = NativeMethods.WTSVirtualChannelOpenEx(
            NativeMethods.WTS_CURRENT_SESSION,
            CHANNEL_NAME,
            NativeMethods.WTS_CHANNEL_OPTION_DYNAMIC);

        if (_channel == IntPtr.Zero)
        {
            int error = Marshal.GetLastWin32Error();
            Log($"WTSVirtualChannelOpenEx failed: {error}");
            return false;
        }

        Log("Channel opened successfully");

        if (_useFileHandle)
        {
            // Query file handle for overlapped I/O
            if (!NativeMethods.WTSVirtualChannelQuery(
                _channel,
                NativeMethods.WTS_VIRTUAL_CLASS.WTSVirtualFileHandle,
                out IntPtr buffer,
                out uint bytesReturned))
            {
                int error = Marshal.GetLastWin32Error();
                Log($"WTSVirtualChannelQuery failed: {error}");
                return false;
            }

            try
            {
                if (bytesReturned != (uint)IntPtr.Size)
                {
                    Log($"Unexpected query result size: {bytesReturned}");
                    return false;
                }

                _fileHandle = Marshal.ReadIntPtr(buffer);
                Log($"File handle acquired: 0x{_fileHandle:X}");
            }
            finally
            {
                NativeMethods.WTSFreeMemory(buffer);
            }

            // Create events for overlapped I/O
            _readEvent = NativeMethods.CreateEvent(IntPtr.Zero, true, false, null);
            _writeEvent = NativeMethods.CreateEvent(IntPtr.Zero, true, false, null);

            if (_readEvent == IntPtr.Zero || _writeEvent == IntPtr.Zero)
            {
                Log($"CreateEvent failed: {Marshal.GetLastWin32Error()}");
                return false;
            }
        }

        return true;
    }

    private void CloseChannel()
    {
        if (_readEvent != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(_readEvent);
            _readEvent = IntPtr.Zero;
        }

        if (_writeEvent != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(_writeEvent);
            _writeEvent = IntPtr.Zero;
        }

        if (_channel != IntPtr.Zero)
        {
            NativeMethods.WTSVirtualChannelClose(_channel);
            _channel = IntPtr.Zero;
            _fileHandle = IntPtr.Zero;
            Log("Channel closed");
        }
    }

    #region WTS API Mode

    private void RunWtsApiMode()
    {
        Log("Entering WTS API mode (Ctrl+C to exit)...");

        using var dispatcher = new WorkerDispatcher(WorkerConfig.LoadFromFile(), Log);

        byte[] buf = new byte[4096];
        uint cb = 0;

        while (!_stop)
        {
            if (_channel == IntPtr.Zero) { Log("Channel closed, exiting"); break; }

            if (!NativeMethods.WTSVirtualChannelRead(_channel, WTS_READ_TIMEOUT_MS, buf, (uint)buf.Length, ref cb))
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 1460 || err == 996) continue; // ERROR_TIMEOUT or ERROR_IO_INCOMPLETE (overlapped timeout) — keep polling
                Log($"WTSVirtualChannelRead failed: {err}");
                break;
            }

            if (cb == 0) { Log("Channel closed (read 0)"); break; }
            if (cb < 8) { Log($"[Protocol] Read too few bytes: {cb}"); continue; }

            uint flags = BitConverter.ToUInt32(buf, 4);
            byte[] payload = new byte[cb - 8];
            Array.Copy(buf, 8, payload, 0, (int)(cb - 8));

            if (_reassembler.Push(payload, flags, out byte[] full))
                HandleReceivedPayload(full, dispatcher);
        }
    }

    private bool SendFramesWts(System.Collections.Generic.IReadOnlyList<byte[]> frames)
    {
        foreach (byte[] frame in frames)
        {
            if (!NativeMethods.WTSVirtualChannelWrite(_channel, frame, (uint)frame.Length, out uint _))
            {
                int error = Marshal.GetLastWin32Error();
                Log($"WTSVirtualChannelWrite failed: {error}");
                return false;
            }
        }
        return true;
    }


    #endregion

    #region File Handle Mode

    private void RunFileHandleMode()
    {
        Log("Entering file handle mode (Ctrl+C to exit)...");

        // Start read/write threads
        _readThread = new Thread(FileHandleReadLoop) { IsBackground = true };
        _writeThread = new Thread(FileHandleWriteLoop) { IsBackground = true };
        _readThread.Start();
        _writeThread.Start();

        // Main thread: send pings
        while (!_stop)
        {
            if (_fileHandle == IntPtr.Zero)
                break;

            uint seq = _sequence++;
            byte[] framed = BuildPingFrame(seq);
            if (framed.Length > 0)
            {
                EnqueueWrite(framed);
                Log($"Queued ping seq={seq}");
            }

            Thread.Sleep(PING_INTERVAL_MS);
        }

        // Signal stop and wait for threads
        _stop = true;
        _writeQueueEvent.Set();

        if (_fileHandle != IntPtr.Zero)
        {
            NativeMethods.CancelIoEx(_fileHandle, IntPtr.Zero);
        }

        _readThread?.Join(1000);
        _writeThread?.Join(1000);

        Log("File handle threads stopped");
    }

    private void FileHandleReadLoop()
    {
        Log("Read loop started");

        byte[] buf = new byte[4096];
        var ov = new NativeMethods.OVERLAPPED { hEvent = _readEvent };

        while (!_stop)
        {
            if (_fileHandle == IntPtr.Zero)
                break;

            NativeMethods.ResetEvent(_readEvent);

            bool ok = NativeMethods.ReadFile(_fileHandle, buf, (uint)buf.Length, out uint cb, ref ov);
            if (!ok)
            {
                int error = Marshal.GetLastWin32Error();
                if (error == NativeMethods.ERROR_IO_PENDING)
                {
                    // Wait for completion
                    uint waitResult = NativeMethods.WaitForSingleObject(_readEvent, NativeMethods.INFINITE);
                    if (waitResult != NativeMethods.WAIT_OBJECT_0 || _stop)
                        break;

                    if (!NativeMethods.GetOverlappedResult(_fileHandle, ref ov, out cb, false))
                    {
                        error = Marshal.GetLastWin32Error();
                        if (NativeMethods.IsChannelClosedError(error))
                        {
                            Log("ReadFile: channel closed");
                        }
                        else
                        {
                            Log($"GetOverlappedResult(read) failed: {error}");
                        }
                        break;
                    }
                }
                else
                {
                    if (NativeMethods.IsChannelClosedError(error))
                    {
                        Log("ReadFile: channel closed");
                    }
                    else
                    {
                        Log($"ReadFile failed: {error}");
                    }
                    break;
                }
            }

            if (cb == 0)
            {
                Log("Channel closed (read 0)");
                break;
            }

            // File handle mode: dispatch not wired to Worker; log only
            byte[]? full = _reassembler.PushRead(buf, (int)cb);
            if (full != null && full.Length > 0)
                Log($"[FileHandle] Received {full.Length} bytes (file handle mode not wired to Worker)");
        }

        Log("Read loop exited");
    }

    private void FileHandleWriteLoop()
    {
        Log("Write loop started");

        var ov = new NativeMethods.OVERLAPPED { hEvent = _writeEvent };

        while (!_stop)
        {
            // Wait for data to write
            _writeQueueEvent.WaitOne();

            if (_stop)
                break;

            byte[]? data;
            lock (_writeQueueLock)
            {
                if (_writeQueue.Count == 0)
                    continue;
                data = _writeQueue.Dequeue();
            }

            if (data == null || _fileHandle == IntPtr.Zero)
                continue;

            NativeMethods.ResetEvent(_writeEvent);

            bool ok = NativeMethods.WriteFile(_fileHandle, data, (uint)data.Length, out uint written, ref ov);
            if (!ok)
            {
                int error = Marshal.GetLastWin32Error();
                if (error == NativeMethods.ERROR_IO_PENDING)
                {
                    // Wait for completion
                    uint waitResult = NativeMethods.WaitForSingleObject(_writeEvent, NativeMethods.INFINITE);
                    if (waitResult != NativeMethods.WAIT_OBJECT_0 || _stop)
                        break;

                    if (!NativeMethods.GetOverlappedResult(_fileHandle, ref ov, out written, false))
                    {
                        error = Marshal.GetLastWin32Error();
                        Log($"GetOverlappedResult(write) failed: {error}");
                        break;
                    }
                }
                else
                {
                    Log($"WriteFile failed: {error}");
                    break;
                }
            }
        }

        Log("Write loop exited");
    }

    private void EnqueueWrite(byte[] data)
    {
        lock (_writeQueueLock)
        {
            if (_writeQueue.Count >= MAX_WRITE_QUEUE_SIZE)
            {
                Log("Write queue full, dropping message");
                return;
            }
            _writeQueue.Enqueue(data);
        }
        _writeQueueEvent.Set();
    }

    #endregion

    #region Helpers

    private byte[] BuildPingFrame(uint seq)
    {
        long ticks = DateTime.UtcNow.Ticks;
        var message = PingMessageCodec.CreateMessage(seq, ticks);
        return PingMessageCodec.SerializeWithFraming(message);
    }

    private void HandleReceivedPayload(byte[] data, WorkerDispatcher dispatcher)
    {
        if (data == null || data.Length == 0) return;

        System.Collections.Generic.List<RbEnvelope> frames =
            FrameCodec.DecodeAll(data.AsSpan(), msg => Log(msg));

        foreach (RbEnvelope frame in frames)
        {
            RbEnvelope? complete = _msgReassembler.Push(frame);
            if (complete == null) continue;

            Log($"[Protocol] Received op={complete.Operation ?? "?"} req={complete.RequestId.Substring(0, 8)}");

            // Synchronous dispatch — WTS API does not support concurrent Read+Write
            RbEnvelope response = dispatcher.HandleAsync(complete).GetAwaiter().GetResult();
            System.Collections.Generic.IReadOnlyList<byte[]> responseFrames =
                MessageFragmenter.Fragment(response);
            SendFramesWts(responseFrames);
        }
    }

    private static void Log(string message)
    {
        Console.WriteLine($"[SimpleServer] {message}");
    }

    #endregion
}
