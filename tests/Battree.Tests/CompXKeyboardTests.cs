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
    public void Report8BatteryRequestUsesTheReadOnlyCommandAndChecksum()
    {
        var request = CompXKeyboardProtocol.Report8BatteryRequest();
        Assert.Equal(17, request.Length);
        Assert.Equal(new byte[] { 0x08, 0x04 }, request[..2]);
        Assert.All(request[2..16], b => Assert.Equal(0, b));
        Assert.Equal(0x49, request[16]);
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(43, 0)] [InlineData(100, 1)]
    public void Report8BatteryReplyProvidesPercentageAndCharging(byte percent, byte charging)
    {
        var value = CompXKeyboardProtocol.Report8Battery(Reply8(percent, charging))!;
        Assert.Equal(percent, value.Percent);
        Assert.Equal(charging != 0, value.Charging);
    }

    [Theory]
    [InlineData(0, 0x07)] [InlineData(1, 0x05)] [InlineData(6, 101)]
    public void Report8BatteryReplyRejectsWrongHeadersCommandsAndInvalidLevels(int offset, byte value)
    {
        var response = Reply8(43, 0);
        response[offset] = value;
        CompXChecksum(response);
        Assert.Null(CompXKeyboardProtocol.Report8Battery(response));
    }

    [Fact]
    public void Report8BatteryReplyRejectsTruncationAndChecksumFailure()
    {
        var response = Reply8(43, 0);
        Assert.Null(CompXKeyboardProtocol.Report8Battery(response[..16]));
        response[6] ^= 1;
        Assert.Null(CompXKeyboardProtocol.Report8Battery(response));
    }

    [Fact]
    public void Report13BatteryRequestUsesTheReadOnlyAulaStatusCommand()
    {
        var request = CompXKeyboardProtocol.Report13BatteryRequest();
        Assert.Equal(20, request.Length);
        Assert.Equal(new byte[] { 0x13, 0x4A, 0, 0, 0 }, request[..5]);
        Assert.All(request[5..19], b => Assert.Equal(0, b));
        Assert.Equal(0x5D, request[19]);
        Assert.Null(CompXKeyboardProtocol.Report13Battery(request));
    }

    [Fact]
    public void CapturedHi75cReport13ReplyProvidesTheReportedPercentage()
    {
        var response = Convert.FromHexString("134A0100026301000000000000000000000000C4");
        var value = CompXKeyboardProtocol.Report13Battery(response)!;
        Assert.Equal(99, value.Percent);
        Assert.False(value.Charging);
    }

    [Fact]
    public void Report13CablePowerDoesNotInventAFullOrChargingBattery()
    {
        var response = Reply13(100, 0x10);
        var value = CompXKeyboardProtocol.Report13Battery(response)!;
        Assert.Null(value.Percent);
        Assert.Equal("External power", value.Band);
        Assert.Null(value.Charging);
    }

    [Theory]
    [InlineData(0, 0x12)] [InlineData(1, 0x4B)] [InlineData(2, 0)] [InlineData(3, 1)]
    [InlineData(4, 1)] [InlineData(5, 0)] [InlineData(5, 101)] [InlineData(6, 0)]
    [InlineData(6, 0x11)]
    public void Report13BatteryRejectsMalformedHeadersLevelsAndPowerStates(int offset, byte value)
    {
        var response = Reply13(43, 1);
        response[offset] = value;
        Report13Checksum(response);
        Assert.Null(CompXKeyboardProtocol.Report13Battery(response));
    }

    [Fact]
    public void Report13BatteryRejectsTruncationAndChecksumFailure()
    {
        var response = Reply13(43, 1);
        Assert.Null(CompXKeyboardProtocol.Report13Battery(response[..19]));
        response[5] ^= 1;
        Assert.Null(CompXKeyboardProtocol.Report13Battery(response));
    }

    private static byte[] Reply8(byte percent, byte charging)
    {
        var response = new byte[17];
        response[0] = 0x08;
        response[1] = 0x04;
        response[6] = percent;
        response[7] = charging;
        CompXChecksum(response);
        return response;
    }

    private static void CompXChecksum(byte[] report)
        => report[16] = (byte)((0x55 - report[..16].Sum(b => b)) & 0xFF);

    private static byte[] Reply13(byte percent, byte power)
    {
        var response = new byte[20];
        new byte[] { 0x13, 0x4A, 1, 0, 2, percent, power }.CopyTo(response, 0);
        Report13Checksum(response);
        return response;
    }

    private static void Report13Checksum(byte[] report)
        => report[19] = (byte)(report[..19].Sum(b => b) & 0xFF);
}
