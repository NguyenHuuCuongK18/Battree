using Battree.Core;

namespace Battree.Tests;

public sealed class BatteryTests
{
    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(30)] [InlineData(93)] [InlineData(100)]
    public void UnifiedPreservesDeviceReportedPercentageIncludingZero(byte level)
        => Assert.Equal((int)level, BatteryParsers.LogitechUnified([level, 4, 0, 0], true)!.Percent);

    [Theory]
    [InlineData(1, "Critical")] [InlineData(2, "Low")] [InlineData(4, "Good")] [InlineData(8, "Full")]
    public void UnifiedNeverTurnsCoarseBandsIntoPrecisePercentages(byte band, string label)
    {
        var battery = BatteryParsers.LogitechUnified([0, band, 0, 0], false)!;
        Assert.Null(battery.Percent); Assert.Equal(label, battery.Band);
    }

    [Fact]
    public void UnifiedChargingErrorIsNotCharging()
        => Assert.Null(BatteryParsers.LogitechUnified([50, 4, 4, 0], true)!.Charging);

    [Theory]
    [InlineData(1)] [InlineData(2)]
    public void UnifiedChargingStates(byte status)
        => Assert.True(BatteryParsers.LogitechUnified([50, 4, status, 0], true)!.Charging);

    [Fact]
    public void LegacyZeroMeansUnavailableAndLegacySlowChargeMeansCharging()
    {
        Assert.Null(BatteryParsers.LogitechStatus([0, 0, 0]));
        Assert.True(BatteryParsers.LogitechStatus([70, 0, 4])!.Charging);
    }

    [Fact]
    public void InvalidAndTruncatedLogitechRepliesAreRejected()
    {
        Assert.Null(BatteryParsers.LogitechUnified([255, 4, 0, 0], true));
        Assert.Null(BatteryParsers.LogitechUnified([50, 4], true));
        Assert.Null(BatteryParsers.LogitechStatus([101, 0, 0]));
        Assert.Null(BatteryParsers.LogitechUnified([0, 0, 0, 0], false));
    }

    [Fact]
    public void ResponsesMustMatchTargetFeatureFunctionAndSoftwareId()
    {
        byte[] valid = [0x11, 1, 9, 0x1C, 93, 4, 0, 0];
        Assert.True(BatteryParsers.IsHidReply(valid, 1, 9, 0x1C));
        Assert.False(BatteryParsers.IsHidReply(valid, 2, 9, 0x1C));
        Assert.False(BatteryParsers.IsHidReply(valid, 1, 8, 0x1C));
        Assert.False(BatteryParsers.IsHidReply(valid, 1, 9, 0x1D));
        Assert.False(BatteryParsers.IsHidReply([0x11, 1, 9, 0x10, 93, 4, 0, 0], 1, 9, 0x1C));
        Assert.True(BatteryParsers.IsHidReply([0x11, 0, 9, 0x1C, 93, 4, 0, 0], 0xFF, 9, 0x1C));
    }

    [Fact]
    public void ProtocolErrorDoesNotBecomeBatteryLevel()
    {
        byte[] error = [0x11, 1, 0xFF, 9, 0x1C, 2, 0];
        Assert.True(BatteryParsers.IsHidError(error, 1, 9, 0x1C));
        Assert.False(BatteryParsers.IsHidReply(error, 1, 9, 0x1C));
        Assert.False(BatteryParsers.IsHidError(error, 2, 9, 0x1C));
    }

    [Fact]
    public void AsusValidatesHeaderAndRejectsStandby()
    {
        byte[] report = [0, 0x12, 7, 0, 0, 53, 0, 0, 0, 0, 0];
        Assert.Equal(53, BatteryParsers.Asus(report, 0, 7)!.Percent);
        Assert.Null(BatteryParsers.Asus(report, 3, 7));
        Assert.Null(BatteryParsers.Asus(report, 0, 1));
        report[5] = 0; Assert.Null(BatteryParsers.Asus(report, 0, 7));
        report[10] = 1; Assert.True(BatteryParsers.Asus(report, 0, 7)!.Charging);
        report[5] = 255; Assert.Null(BatteryParsers.Asus(report, 0, 7));
    }

    [Fact]
    public void AsusOlderMiceExposeBands()
    {
        var value = BatteryParsers.Asus([0, 0x12, 7, 0, 0, 3, 0, 0, 0, 0, 0], 0, 7, coarse: true)!;
        Assert.Equal("Good", value.Band); Assert.Null(value.Percent);
    }

    [Fact]
    public void FailedPollMarksLastValueStaleThenExpiresIt()
    {
        var now = DateTimeOffset.UtcNow;
        var tracker = new ReadingTracker();
        var reading = NewReading(now);
        Assert.False(Assert.Single(tracker.Update([reading], now)).IsStale);
        var stale = Assert.Single(tracker.Update([], now.AddMinutes(1)));
        Assert.True(stale.IsStale); Assert.Equal(now, stale.ObservedAt);
        Assert.Empty(tracker.Update([], now.AddMinutes(11)));
    }

    [Fact]
    public void UnpluggedDevicesAreRemovedImmediately()
    {
        var now = DateTimeOffset.UtcNow;
        var tracker = new ReadingTracker(); tracker.Update([NewReading(now)], now);
        Assert.Empty(tracker.Update([], now.AddSeconds(1), new HashSet<string>()));
    }

    [Fact]
    public void DirectBatteryReadWinsOverCachedWindowsProperty()
    {
        var now = DateTimeOffset.UtcNow;
        var direct = NewReading(now);
        var cached = direct with { Source = "Windows Bluetooth (driver cached)", Value = new(20) };
        var result = Assert.Single(new ReadingTracker().Update([cached, direct], now));
        Assert.Equal(93, result.Value.Percent);
    }

    [Fact]
    public void SameNamedDevicesKeepIndependentReadings()
    {
        var now = DateTimeOffset.UtcNow; var a = NewReading(now); var b = a with { Id = "other", Value = new(34) };
        Assert.Equal(2, new ReadingTracker().Update([a, b], now).Count);
    }

    [Fact]
    public void HeadsetJsonUsesRealApiFieldNamesAndRejectsUnavailableValues()
    {
        const string json = """
        {"api_version":"1.9","devices":[
          {"device":"Logitech G733","id_vendor":"0x046d","id_product":"0x0ab5","battery":{"status":"BATTERY_AVAILABLE","level":73,"voltage_mv":3900}},
          {"device":"Sleeping headset","battery":{"status":"BATTERY_UNAVAILABLE","level":60}},
          {"device":"Invalid headset","battery":{"status":"BATTERY_AVAILABLE","level":255}},
          {"device":"Charging without a reading","battery":{"status":"BATTERY_CHARGING","level":-1}}
        ]}
        """;
        var battery = Assert.Single(HeadsetJsonParser.Parse(json));
        Assert.Equal("Logitech G733", battery.Name); Assert.Equal(0x046D, battery.VendorId);
        Assert.Equal(0x0AB5, battery.ProductId); Assert.Equal(73, battery.Value.Percent); Assert.True(battery.Estimated);
        Assert.Empty(HeadsetJsonParser.Parse("{\"devices\":[]}"));
    }

    [Fact]
    public void RealG502VoltageReplyIsAnExplicitEstimate()
    {
        // Captured from the connected G502: 11 01 06 0B 10 3F 00 ... (4159 mV).
        var value = VoltageBattery.ParseLogitech([0x10, 0x3F, 0], out var voltage)!;
        Assert.Equal(4159, voltage); Assert.True(value.Estimated); Assert.Equal(98, value.Percent);
        Assert.StartsWith("≈", value.Label);
        Assert.Null(VoltageBattery.ParseLogitech([0, 0, 0], out _));
        Assert.Null(VoltageBattery.ParseLogitech([0xFF, 0xFF, 0], out _));
    }

    [Fact]
    public void ChargingVoltageIsNeverReportedAsOneHundredPercent()
    {
        var charging = VoltageBattery.ParseLogitech([0x10, 0xB0, 0x80], out _)!;
        Assert.Null(charging.Percent); Assert.True(charging.Charging); Assert.Equal("Charging", charging.Band);
        var full = VoltageBattery.ParseLogitech([0x10, 0xB0, 0x81], out _)!;
        Assert.Null(full.Percent); Assert.False(full.Charging); Assert.Equal("Full", full.Band);
        var error = VoltageBattery.ParseLogitech([0x10, 0xB0, 0x87], out _)!;
        Assert.Null(error.Percent); Assert.Null(error.Charging);
    }

    private static BatteryReading NewReading(DateTimeOffset now) => new("device-1", "MX Master", DeviceKind.Mouse,
        new(93), "Logitech HID++ Unified Battery", now);
}
