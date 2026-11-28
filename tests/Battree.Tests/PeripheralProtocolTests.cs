using Battree.Core;
using HidSharp.Reports;

namespace Battree.Tests;

public sealed class PeripheralProtocolTests
{
    [Theory]
    [InlineData(5)] [InlineData(60)] [InlineData(86400)]
    public void CustomIntervalsPreserveValidBoundaries(int seconds) => Assert.Equal(seconds, PollingInterval.Normalize(seconds));
    [Theory]
    [InlineData(-1)] [InlineData(0)] [InlineData(4)] [InlineData(86401)] [InlineData(int.MaxValue)]
    public void BadStoredIntervalsReturnToOneMinute(int seconds) => Assert.Equal(60, PollingInterval.Normalize(seconds));

    [Fact]
    public void RazerQueryIsReadOnlyAndCorrelatesResponse()
    {
        var report = PeripheralBatteryProtocols.RazerRequest(0x1f, 0x80);
        Assert.Equal(91, report.Length);
        Assert.Equal(new byte[] { 0, 0, 0x1f, 0, 0, 0, 2, 7, 0x80 }, report[..9]);
        Assert.Null(PeripheralBatteryProtocols.RazerResponse(report, 0x1f, 0x80)); // request is not a response
        report[1] = 2; report[10] = 255; report[89] = PeripheralBatteryProtocols.RazerChecksum(report);
        Assert.Equal((byte)255, PeripheralBatteryProtocols.RazerResponse(report, 0x1f, 0x80));
        Assert.Null(PeripheralBatteryProtocols.RazerResponse(report, 0x3f, 0x80));
        Assert.Null(PeripheralBatteryProtocols.RazerResponse(report, 0x1f, 0x84));
        report[10] ^= 1;
        Assert.Null(PeripheralBatteryProtocols.RazerResponse(report, 0x1f, 0x80));
    }

    [Theory]
    [InlineData(1, 0, false)] [InlineData(20, 95, false)] [InlineData(149, 100, true)]
    public void SteelSeriesStepsRetainChargingAndFullRange(byte raw, int percent, bool charging)
    {
        var battery = PeripheralBatteryProtocols.SteelSeriesSteps([0xd2, raw], 0xd2)!;
        Assert.Equal(percent, battery.Percent); Assert.Equal(charging, battery.Charging);
    }
    [Fact]
    public void SleepingOrUnrelatedSteelSeriesReportsAreRejected()
    {
        Assert.Null(PeripheralBatteryProtocols.SteelSeriesSteps([0xd2, 0], 0xd2));
        Assert.Null(PeripheralBatteryProtocols.SteelSeriesSteps([0xd2, 255], 0xd2));
        Assert.Null(PeripheralBatteryProtocols.SteelSeriesSteps([0x91, 15], 0xd2));
        Assert.Null(PeripheralBatteryProtocols.SteelSeriesRival3([0, 0, 0]));
        Assert.Null(PeripheralBatteryProtocols.SteelSeriesRival3([255, 0, 0]));
    }
    [Fact]
    public void CorsairBatteryUsesLittleEndianTenthsAndRejectsOtherRoutesAndErrors()
    {
        Assert.Equal(93, PeripheralBatteryProtocols.CorsairBragi([9, 2, 0, 0xa2, 3, 0], 9)!.Percent);
        Assert.Equal(0, PeripheralBatteryProtocols.CorsairBragi([8, 2, 0, 0, 0, 0], 8)!.Percent);
        Assert.Null(PeripheralBatteryProtocols.CorsairBragi([9, 2, 1, 0xa2, 3, 0], 9));
        Assert.Null(PeripheralBatteryProtocols.CorsairBragi([9, 2, 0, 0xa2, 3, 0], 10));
        Assert.Null(PeripheralBatteryProtocols.CorsairBragi([9, 2, 0, 0xff, 3, 0], 9));
    }

    private static Report StrengthReport(byte maximum, bool numbered = true, bool nullState = false)
    {
        var descriptor = new List<byte> { 5, 1, 9, 2, 0xa1, 1 };
        if (numbered) descriptor.AddRange([0x85, 5]);
        descriptor.AddRange([5, 6, 9, 0x20, 0x15, 0, 0x25, maximum, 0x75, 8, 0x95, 1, 0xb1, (byte)(nullState ? 0x42 : 2), 0xc0]);
        return new ReportDescriptor(descriptor.ToArray()).FeatureReports.Single();
    }

    [Fact]
    public void GenericStrengthUsesDescriptorRangeRatherThanAssumingPercent()
    {
        Assert.Equal(50, StandardHidBattery.Parse(StrengthReport(255), [5, 128])!.Percent);
        Assert.Equal(100, StandardHidBattery.Parse(StrengthReport(20, false), [0, 20])!.Percent);
        Assert.Equal(0, StandardHidBattery.Parse(StrengthReport(20), [5, 0])!.Percent);
        Assert.Null(StandardHidBattery.Parse(StrengthReport(100, nullState: true), [5, 255]));
        Assert.Null(StandardHidBattery.Parse(StrengthReport(100), [6, 50]));
        Assert.Null(StandardHidBattery.Parse(StrengthReport(100), [5]));
    }

    [Fact]
    public void GenericStrengthCanFollowBitPackedPaddingAndOtherFields()
    {
        var descriptor = new ReportDescriptor(new byte[] { 5, 1, 9, 2, 0xa1, 1, 0x85, 7,
            0x75, 3, 0x95, 1, 0xb1, 1, // constant padding: three bits
            5, 6, 9, 0x20, 0x15, 0, 0x25, 20, 0x75, 5, 0x95, 1, 0xb1, 2, 0xc0 });
        Assert.Equal(75, StandardHidBattery.Parse(descriptor.FeatureReports.Single(), [7, 15 << 3])!.Percent);
    }

    [Fact]
    public void RelativeStateOfChargeIsAlreadyPercent()
    {
        var descriptor = new ReportDescriptor(new byte[] { 5, 1, 9, 2, 0xa1, 1, 5, 0x85, 9, 0x64,
            0x15, 0, 0x26, 0xff, 0, 0x75, 8, 0x95, 1, 0xb1, 2, 0xc0 });
        Assert.Equal(93, StandardHidBattery.Parse(descriptor.FeatureReports.Single(), [0, 93])!.Percent);
        Assert.Null(StandardHidBattery.Parse(descriptor.FeatureReports.Single(), [0, 255]));
    }

    [Fact]
    public void GenericVendorFieldsAndAbsoluteStateOfChargeAreNotAssumedToBePercentRemaining()
    {
        Assert.False(StandardHidBattery.IsBatteryUsage(0xff000020));
        Assert.False(StandardHidBattery.IsBatteryUsage(0x00850065));
    }
}
