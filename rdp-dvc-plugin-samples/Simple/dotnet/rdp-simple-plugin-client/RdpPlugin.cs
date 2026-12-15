// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Rdp.Simple.Plugin.Protocol;
using RdpBridge.Protocol;

namespace Rdp.Simple.Plugin.Client;

/// <summary>
/// RDP Dynamic Virtual Channel plugin implementation.
/// 
/// Implements IWTSPlugin and IWTSListenerCallback interfaces.
/// </summary>
[ComVisible(true)]
[Guid("D9B80669-C06A-4BD1-9CB1-3B7168C9E3A3")]
internal sealed class RdpPlugin : IWTSPlugin, IWTSListenerCallback
{
    /// <summary>
    /// COM CLSID for the DVC plugin.
    /// </summary>
    public static readonly Guid PluginClsid = new("D9B80669-C06A-4BD1-9CB1-3B7168C9E3A3");

    /// <summary>
    /// Channel name for DVC.
    /// </summary>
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
            if (hr != 0)
            {
                Log($"CreateListener failed: 0x{hr:X8}");
                return hr;
            }
            
            Log("Listener created successfully");
            return 0; // S_OK
        }
        catch (Exception ex)
        {
            Log($"CreateListener exception: {ex.Message}");
            return unchecked((int)0x80004005); // E_FAIL
        }
    }

    public int Connected()
    {
        Log("Connected");
        return 0; // S_OK
    }

    public int Disconnected(uint dwDisconnectCode)
    {
        Log($"Disconnected (code={dwDisconnectCode})");
        return 0; // S_OK
    }

    public int Terminated()
    {
        Log("Terminated");
        _channelManager = null;
        return 0; // S_OK
    }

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
            // Accept the connection and create a callback handler
            pbAccept = true;
            ppCallback = new RdpChannelCallback(pChannel, channelId, Log);

            Log($"Channel {channelId} accepted");
            return 0; // S_OK
        }
        catch (Exception ex)
        {
            Log($"OnNewChannelConnection exception: {ex.Message}");
            pbAccept = false;
            ppCallback = null!;
            return unchecked((int)0x80004005); // E_FAIL
        }
    }

    #endregion

    private static void Log(string message)
    {
        Console.WriteLine($"[RdpPlugin] {message}");
    }
}

/// <summary>
/// Per-channel callback handler.
/// Sprint 3 test harness: sends execute/inventory requests to the Worker.
/// </summary>
[ComVisible(true)]
internal sealed class RdpChannelCallback : IWTSVirtualChannelCallback
{
    private readonly IWTSVirtualChannel _channel;
    private readonly int _channelId;
    private readonly Action<string> _log;
    private readonly List<byte> _receiveBuffer = new List<byte>();
    private readonly MessageReassembler _reassembler = new MessageReassembler();
    private readonly RequestTracker _reqTracker = new RequestTracker();

    public RdpChannelCallback(IWTSVirtualChannel channel, int channelId, Action<string> log)
    {
        _channel = channel;
        _channelId = channelId;
        _log = log;
        _log($"[Channel-{_channelId}] RdpChannelCallback created");
        _ = Task.Run(() => StartTestSessionAsync());
    }

    public int OnDataReceived(uint cbSize, IntPtr pBuffer)
    {
        _log($"[Channel-{_channelId}] OnDataReceived: {cbSize} bytes");

        if (cbSize == 0 || pBuffer == IntPtr.Zero)
            return 0; // S_OK

        try
        {
            var chunk = new byte[cbSize];
            Marshal.Copy(pBuffer, chunk, 0, (int)cbSize);
            _receiveBuffer.AddRange(chunk);

            var span = new ReadOnlySpan<byte>(_receiveBuffer.ToArray());
            int totalConsumed = 0;
            RbEnvelope? envelope;
            int consumed;
            while (FrameCodec.TryDecode(span.Slice(totalConsumed), out envelope, out consumed))
            {
                totalConsumed += consumed;
                RbEnvelope? complete = _reassembler.Push(envelope!);
                if (complete != null)
                    HandleEnvelope(complete);
            }

            if (totalConsumed > 0)
                _receiveBuffer.RemoveRange(0, totalConsumed);

            return 0; // S_OK
        }
        catch (Exception ex)
        {
            _log($"[Channel-{_channelId}] OnDataReceived exception: {ex.Message}");
            return unchecked((int)0x80004005); // E_FAIL
        }
    }

    public int OnClose()
    {
        _log($"[Channel-{_channelId}] OnClose — channel disconnected");
        _reqTracker.FailAll(new Exception("DVC channel closed"));
        _reqTracker.Dispose();
        _reassembler.Dispose();
        return 0; // S_OK
    }

    private void HandleEnvelope(RbEnvelope envelope)
    {
        if (envelope.MessageType == RbMessageType.Response)
        {
            _log($"[Channel-{_channelId}] Response req={envelope.RequestId.Substring(0, 8)} status={envelope.Status}");
            _reqTracker.Complete(envelope);
        }
        else
        {
            _log($"[Channel-{_channelId}] Received {envelope.MessageType} op={envelope.Operation} req={envelope.RequestId.Substring(0, 8)}");
        }
    }

    private async Task StartTestSessionAsync()
    {
        await Task.Delay(600); // give server dispatcher time to initialize

        await SendAndLogAsync("execute", new { executable = "hostname.exe", arguments = Array.Empty<string>() }, "hostname");
        await SendAndLogAsync("execute", new { executable = "whoami.exe",   arguments = Array.Empty<string>() }, "whoami");
        await SendAndLogAsync("inventory", (object?)null, "inventory");
    }

    private async Task SendAndLogAsync(string operation, object? payload, string label)
    {
        string requestId = Guid.NewGuid().ToString("D");
        var req = RbEnvelope.Request(operation, requestId, payload);

        var pending = _reqTracker.TrackAsync(requestId, TimeSpan.FromSeconds(60));

        System.Collections.Generic.IReadOnlyList<byte[]> frames =
            MessageFragmenter.Fragment(req, ProtocolConstants.MaxFragmentPayload);
        foreach (var frame in frames)
            WriteFrame(frame);

        _log($"[Channel-{_channelId}] Sent {label} req={requestId.Substring(0, 8)}");

        try
        {
            var response = await pending;
            if (response.Status == RbStatus.Error || response.Status == RbStatus.Failed)
            {
                _log($"[Channel-{_channelId}] {label}: status={response.Status} error_code={response.ErrorCode} error_msg={response.ErrorMessage}");
            }
            else
            {
                string payloadText = response.Payload.HasValue
                    ? response.Payload.Value.GetRawText()
                    : "(no payload)";
                _log($"[Channel-{_channelId}] {label}: status={response.Status} | {payloadText}");
            }
        }
        catch (Exception ex)
        {
            _log($"[Channel-{_channelId}] {label} error: {ex.Message}");
        }
    }

    private void WriteFrame(byte[] frame)
    {
        try
        {
            IntPtr buffer = Marshal.AllocHGlobal(frame.Length);
            try
            {
                Marshal.Copy(frame, 0, buffer, frame.Length);
                int hr = _channel.Write((uint)frame.Length, buffer, IntPtr.Zero);
                if (hr != 0)
                    _log($"[Channel-{_channelId}] Write failed: 0x{hr:X8}");
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch (Exception ex)
        {
            _log($"[Channel-{_channelId}] WriteFrame failed: {ex.Message}");
        }
    }
}
