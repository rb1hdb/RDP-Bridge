using RdpBridge.Protocol;

namespace RdpBridge.Tests;

public class EnvelopeTests
{
    [Theory]
    [InlineData(RbStatus.Completed)]
    [InlineData(RbStatus.TimedOut)]
    [InlineData(RbStatus.Cancelled)]
    [InlineData(RbStatus.Failed)]
    [InlineData(RbStatus.Error)]
    public void Status_SurvivesFraming(string status)
    {
        var response = RbEnvelope.Response("r1", status, new { status, exit_code = 3 });

        byte[] frame = FrameCodec.Encode(response);

        Assert.True(FrameCodec.TryDecode(frame, out var decoded, out var consumed));
        Assert.Equal(frame.Length, consumed);
        Assert.Equal(status, decoded!.Status);
        Assert.Equal(status, decoded.Payload!.Value.GetProperty("status").GetString());
        Assert.Equal(3, decoded.Payload.Value.GetProperty("exit_code").GetInt32());
    }
}
