using Battree.Core;

namespace Battree.Tests;

public sealed class CompXKeyboardTests
{
    [Fact]
    public void ReceiverDetectionRequiresItsUsbIdentityAndControlCollection()
    {
        Assert.True(CompXKeyboardProtocol.IsSupported(0x3554, 0xFA09, [0xFF020002U]));
        Assert.False(CompXKeyboardProtocol.IsSupported(0x3554, 0xFA09, [0x00010006U]));
        Assert.False(CompXKeyboardProtocol.IsSupported(0x3554, 0xF523, [0xFF020002U]));
        Assert.False(CompXKeyboardProtocol.IsSupported(0x258A, 0xFA09, [0xFF020002U]));
    }

    [Fact]
    public void BatteryRequestUsesTheReadOnlyReportEightCommandAndChecksum()
    {
        var request = CompXKeyboardProtocol.BatteryRequest();
        Assert.Equal(17, request.Length);
        Assert.Equal(new byte[] { 0x08, 0x04 }, request[..2]);
        Assert.All(request[2..16], b => Assert.Equal(0, b));
        Assert.Equal(0x49, request[16]);
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(43, 0)] [InlineData(100, 1)]
    public void BatteryReplyProvidesPercentageAndCharging(byte percent, byte charging)
    {
        var value = CompXKeyboardProtocol.Battery(Reply(percent, charging))!;
        Assert.Equal(percent, value.Percent);
        Assert.Equal(charging != 0, value.Charging);
    }

    [Theory]
    [InlineData(0, 0x07)] [InlineData(1, 0x05)] [InlineData(6, 101)]
    public void BatteryReplyRejectsWrongHeadersCommandsAndInvalidLevels(int offset, byte value)
    {
        var response = Reply(43, 0);
        response[offset] = value;
        Checksum(response);
        Assert.Null(CompXKeyboardProtocol.Battery(response));
    }

    [Fact]
    public void BatteryReplyRejectsTruncationAndChecksumFailure()
    {
        var response = Reply(43, 0);
        Assert.Null(CompXKeyboardProtocol.Battery(response[..16]));
        response[6] ^= 1;
        Assert.Null(CompXKeyboardProtocol.Battery(response));
    }

    private static byte[] Reply(byte percent, byte charging)
    {
        var response = new byte[17];
        response[0] = 0x08;
        response[1] = 0x04;
        response[6] = percent;
        response[7] = charging;
        Checksum(response);
        return response;
    }

    private static void Checksum(byte[] report)
        => report[16] = (byte)((0x55 - report[..16].Sum(b => b)) & 0xFF);
}
