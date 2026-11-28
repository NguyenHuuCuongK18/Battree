using Battree.Core;

namespace Battree.Tests;

public sealed class IdentityTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static BatteryReading Mouse(string id, string source, int percent = 100, string? serial = null)
        => new(id, "inphicMouse", DeviceKind.Mouse, new(percent), source, Now, PhysicalId: serial);

    [Fact]
    public void WindowsAndGattReportsOfOneBatteryAreShownOnce()
    {
        var readings = BatteryIdentity.Merge([Mouse("container:one", "Windows Bluetooth (driver cached)", 100),
            Mouse("container:one", "Bluetooth GATT Battery Service", 93)], new Dictionary<string, string>());
        Assert.Equal(93, Assert.Single(readings).Value.Percent);
    }
    [Fact]
    public void GattIdentityUsesWindowsBatteryNodeInsteadOfDifferentInterfaceContainer()
    {
        var result = BatteryIdentity.ResolveBluetooth(null, 0xAABBCCDDEEFF,
            [("BTHLE\\DEV_AABBCCDDEEFF\\root", "container:mouse", true),
             ("BTHLEDEVICE\\DEV_AABBCCDDEEFF\\service", "container:service", false)]);
        Assert.Equal("container:mouse", result);
    }
    [Fact]
    public void ExactPnpIdentityWinsOverAmbiguousAddressMatches()
        => Assert.Equal("exact", BatteryIdentity.ResolveBluetooth("HID\\mouse", 0x123456789ABC,
            [("HID\\mouse", "exact", false), ("BTHLE\\DEV_123456789ABC", "other", true)]));
    [Fact]
    public void AmbiguousBluetoothAddressesDoNotMergeIndependentDevices()
        => Assert.Null(BatteryIdentity.ResolveBluetooth(null, 0xAABBCCDDEEFF,
            [("BTHLE\\DEV_AABBCCDDEEFF\\a", "a", true), ("BTHLE\\DEV_AABBCCDDEEFF\\b", "b", true)]));
    [Fact]
    public void MatchingHardwareSerialMergesReceiverAndBluetoothWithoutMatchingNames()
    {
        var serial = BatteryIdentity.FromUsbSerial(0x1234, "AB123456");
        var result = BatteryIdentity.Merge([Mouse("usb", "Standard HID battery field", 93, serial),
            Mouse("bt", "Bluetooth GATT Battery Service", 93, serial) with { Name = "Bluetooth mouse" }], new Dictionary<string, string>());
        Assert.Single(result);
    }
    [Fact]
    public void SameNamedDevicesAreNotMergedBasedOnNameOrPercentage()
        => Assert.Equal(2, BatteryIdentity.Merge([Mouse("usb", "Standard HID battery field"), Mouse("bt", "Bluetooth GATT Battery Service")], new Dictionary<string, string>()).Count);
    [Fact]
    public void ExplicitConnectionLinksPreferFreshReadingsAndSurviveSourceSwitches()
    {
        var links = new Dictionary<string, string> { ["usb"] = "bt" };
        var merged = Assert.Single(BatteryIdentity.Merge([Mouse("usb", "Standard HID battery field", 93),
            Mouse("bt", "Bluetooth GATT Battery Service", 100) with { IsStale = true }], links));
        Assert.Equal("bt", merged.Id); Assert.Equal(93, merged.Value.Percent); Assert.False(merged.IsStale);
        Assert.Equal("bt", Assert.Single(BatteryIdentity.Merge([Mouse("usb", "Standard HID battery field")], links)).Id);
    }
    [Fact]
    public void NamedBatteriesOnSameDeviceRemainSeparate()
        => Assert.Equal(2, BatteryIdentity.Merge([Mouse("bt/left", "Bluetooth GATT Battery Service", serial: "serial/left"),
            Mouse("bt/right", "Bluetooth GATT Battery Service", serial: "serial/right")], new Dictionary<string, string>()).Count);
    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("00000000")] [InlineData("123456789")] [InlineData("unknown")]
    public void PlaceholderSerialsNeverCauseAutomaticMerges(string? serial) => Assert.Null(BatteryIdentity.FromUsbSerial(0x1234, serial));
    [Fact]
    public void LinkChainsAndCorruptCyclesAreBounded()
    {
        var chain = new Dictionary<string, string> { ["a"] = "b", ["b"] = "c" };
        Assert.Equal("c", Assert.Single(BatteryIdentity.Merge([Mouse("a", "Bluetooth GATT Battery Service")], chain)).Id);
        chain["c"] = "a";
        Assert.NotEmpty(BatteryIdentity.Merge([Mouse("a", "Bluetooth GATT Battery Service")], chain));
    }
}
