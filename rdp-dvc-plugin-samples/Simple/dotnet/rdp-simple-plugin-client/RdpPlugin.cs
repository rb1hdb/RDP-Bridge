// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Rdp.Simple.Plugin.Protocol;
using RdpBridge.Protocol;

namespace Rdp.Simple.Plugin.Client;

/// <summary>
/// RDP Dynamic Virtual Channel plugin implementation.
/// Implements IWTSPlugin and IWTSListenerCallback interfaces.
/// </summary>
[ComVisible(true)]
[Guid("D9B80669-C06A-4BD1-9CB1-3B7168C9E3A3")]
internal sealed class RdpPlugin : IWTSPlugin, IWTSListenerCallback
{
    public static readonly Guid PluginClsid = new("D9B80669-C06A-4BD1-9CB1-3B7168C9E3A3");
    private const string ChannelName = "dvc::sample::simpleplugin";

    private IWTSVirtualChannelManager? _channelManager;
    private int _channelCount = 0;

    public RdpPlugin()
    {
        Log("RdpPlugin created");
    }

    #region IWTSPlugin

    public int Initialize(IWTSVirtualChannelManager pChannelMgr)
    {
        Log($"Initialize: creating listener for '{ChannelName}'");
        _channelManager = pChannelMgr ?? throw new ArgumentNullException(nameof(pChannelMgr));
        try
        {
            int hr = pChannelMgr.CreateListener(ChannelName, 0, this, out _);
            if (hr != 0) { Log($"CreateListener failed: 0x{hr:X8}"); return hr; }
            Log("Listener created successfully");
            return 0;
        }
        catch (Exception ex)
        {
            Log($"CreateListener exception: {ex.Message}");
            return unchecked((int)0x80004005);
        }
    }

    public int Connected()   { Log("Connected");   return 0; }
    public int Disconnected(uint dwDisconnectCode) { Log($"Disconnected (code={dwDisconnectCode})"); return 0; }
    public int Terminated()  { Log("Terminated"); _channelManager = null; return 0; }

    #endregion

    #region IWTSListenerCallback

    public int OnNewChannelConnection(
        IWTSVirtualChannel pChannel,
        string data,
        out bool pbAccept,
        out IWTSVirtualChannelCallback ppCallback)
    {
        int channelId = Interlocked.Increment(ref _channelCount);
        Log($"OnNewChannelConnection: channelId={channelId}, data='{data ?? "(null)"}'");
        try
        {
            pbAccept   = true;
            ppCallback = new RdpChannelCallback(pChannel, channelId, Log);
            Log($"Channel {channelId} accepted");
            return 0;
        }
        catch (Exception ex)
        {
            Log($"OnNewChannelConnection exception: {ex.Message}");
            pbAccept   = false;
            ppCallback = null!;
            return unchecked((int)0x80004005);
        }
    }

    #endregion

    private static void Log(string message) => Console.WriteLine($"[RdpPlugin] {message}");
}

/// <summary>
/// Per-channel callback. Hosts the Named Pipe server that bridges
/// MCP Server requests to the DVC channel.
/// </summary>
[ComVisible(true)]
internal sealed class RdpChannelCallback : IWTSVirtualChannelCallback
{
    private const string    PipeName          = "RDPBridge";
    private const int       DvcTimeoutSeconds = 120;
    private const int       MaxPipeInstances  = 10;

    private readonly IWTSVirtualChannel _channel;
    private readonly int                _channelId;
    private readonly Action<string>     _log;
    private readonly List<byte>         _receiveBuffer = new();
    private readonly MessageReassembler _reassembler   = new();
    private readonly RequestTracker     _reqTracker    = new();
    private readonly SemaphoreSlim      _writeLock     = new(1, 1);
    private readonly CancellationTokenSource _cts      = new();

    // Only one Named Pipe server per process (mstsc.exe may create multiple callbacks)
    private static int _pipeServerStarted = 0;

    public RdpChannelCallback(IWTSVirtualChannel channel, int channelId, Action<string> log)
    {
        _channel   = channel;
        _channelId = channelId;
        _log       = log;
        _log($"[Channel-{_channelId}] RdpChannelCallback created");

        if (Interlocked.CompareExchange(ref _pipeServerStarted, 1, 0) == 0)
        {
            _log($"[Channel-{_channelId}] Starting Named Pipe server: \\\\.\\pipe\\{PipeName}");
            _ = Task.Run(() => RunPipeServerAsync(_cts.Token));
        }
    }

    #region IWTSVirtualChannelCallback

    public int OnDataReceived(uint cbSize, IntPtr pBuffer)
    {
        if (cbSize == 0 || pBuffer == IntPtr.Zero) return 0;
        try
        {
            var chunk = new byte[cbSize];
            Marshal.Copy(pBuffer, chunk, 0, (int)cbSize);
            _receiveBuffer.AddRange(chunk);

            var span          = new ReadOnlySpan<byte>(_receiveBuffer.ToArray());
            int totalConsumed = 0;
            while (FrameCodec.TryDecode(span.Slice(totalConsumed), out var envelope, out int consumed))
            {
                totalConsumed += consumed;
                RbEnvelope? complete = _reassembler.Push(envelope!);
                if (complete != null) HandleEnvelope(complete);
            }
            if (totalConsumed > 0) _receiveBuffer.RemoveRange(0, totalConsumed);
            return 0;
        }
        catch (Exception ex)
        {
            _log($"[Channel-{_channelId}] OnDataReceived exception: {ex.Message}");
            return unchecked((int)0x80004005);
        }
    }

    public int OnClose()
    {
        _log($"[Channel-{_channelId}] OnClose — DVC channel closed");
        _cts.Cancel();
        _reqTracker.FailAll(new Exception("DVC channel closed"));
        _reqTracker.Dispose();
        _reassembler.Dispose();
        return 0;
    }

    private void HandleEnvelope(RbEnvelope envelope)
    {
        if (envelope.MessageType == RbMessageType.Response)
        {
            _log($"[Channel-{_channelId}] Response req={envelope.RequestId[..8]} status={envelope.Status}");
            _reqTracker.Complete(envelope);
        }
    }

    #endregion

    #region Named Pipe bridge server

    private async Task RunPipeServerAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try { pipe = CreatePipeServer(); }
            catch (Exception ex) { _log($"[Pipe] Create failed: {ex.Message}"); break; }

            try { await pipe.WaitForConnectionAsync(ct); }
            catch (OperationCanceledException) { pipe.Dispose(); break; }
            catch (Exception ex)
            {
                _log($"[Pipe] WaitForConnection error: {ex.Message}");
                pipe.Dispose();
                await Task.Delay(1000, ct).ConfigureAwait(false);
                continue;
            }

            _ = HandlePipeConnectionAsync(pipe, ct);
        }
        _log("[Pipe] Server stopped");
    }

    private async Task HandlePipeConnectionAsync(NamedPipeServerStream pipe, CancellationToken serverCt)
    {
        using (pipe)
        using (var reqCts = CancellationTokenSource.CreateLinkedTokenSource(serverCt))
        {
            reqCts.CancelAfter(TimeSpan.FromSeconds(DvcTimeoutSeconds + 15));
            var ct = reqCts.Token;
            try
            {
                var request = await PipeFraming.ReadEnvelopeAsync(pipe, ct);
                if (request == null) return;

                _log($"[Pipe] op={request.Operation ?? "?"} req={request.RequestId[..8]}");

                // rdp_status is answered locally without touching the DVC channel
                if (string.Equals(request.Operation, "status", StringComparison.Ordinal))
                {
                    var statusPayload = new { channel_open = true, channel_id = _channelId };
                    var resp = RbEnvelope.Response(request.RequestId, RbStatus.Completed, statusPayload);
                    await PipeFraming.WriteEnvelopeAsync(pipe, resp, ct);
                    return;
                }

                // All other operations forwarded to the DVC Worker
                var pending = _reqTracker.TrackAsync(
                    request.RequestId,
                    TimeSpan.FromSeconds(DvcTimeoutSeconds),
                    ct);

                await _writeLock.WaitAsync(ct);
                try
                {
                    foreach (var frame in MessageFragmenter.Fragment(request))
                        WriteFrame(frame);
                }
                finally { _writeLock.Release(); }

                var response = await pending;
                await PipeFraming.WriteEnvelopeAsync(pipe, response, ct);
            }
            catch (OperationCanceledException)
            {
                _log("[Pipe] Request timed out or cancelled");
            }
            catch (Exception ex)
            {
                _log($"[Pipe] Connection error: {ex.Message}");
            }
        }
    }

    private static NamedPipeServerStream CreatePipeServer()
    {
        var security    = new PipeSecurity();
        var currentUser = WindowsIdentity.GetCurrent().User!;
        security.AddAccessRule(new PipeAccessRule(
            currentUser,
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));

        // NamedPipeServerStreamAcl.Create is the proper .NET 8 way to pass PipeSecurity
        return NamedPipeServerStreamAcl.Create(
            pipeName:                 PipeName,
            direction:                PipeDirection.InOut,
            maxNumberOfServerInstances: MaxPipeInstances,
            transmissionMode:         PipeTransmissionMode.Byte,
            options:                  PipeOptions.Asynchronous,
            inBufferSize:             0,
            outBufferSize:            0,
            pipeSecurity:             security);
    }

    #endregion

    private void WriteFrame(byte[] frame)
    {
        try
        {
            IntPtr buffer = Marshal.AllocHGlobal(frame.Length);
            try
            {
                Marshal.Copy(frame, 0, buffer, frame.Length);
                int hr = _channel.Write((uint)frame.Length, buffer, IntPtr.Zero);
                if (hr != 0) _log($"[Channel-{_channelId}] Write failed: 0x{hr:X8}");
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        catch (Exception ex) { _log($"[Channel-{_channelId}] WriteFrame failed: {ex.Message}"); }
    }
}
