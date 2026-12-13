using Battree.Core;

namespace Battree.Tests;

public sealed class KeyboardBatteryTests
{
    [Theory]
    [InlineData(0x260D, 0x0101, "EK75_Keyboard", 0xFF000001U, KeyboardBatteryProtocol.DareuKeyboard)]
    [InlineData(0x260D, 0x0042, "Wireless Receiver", 0xFF000002U, KeyboardBatteryProtocol.DareuReceiver)]
    [InlineData(0x3151, 0x5006, "2.4G Wireless Keyboard", 0xFFFF0002U, KeyboardBatteryProtocol.AkkoReceiver)]
    [InlineData(0x3151, 0x5037, "Wireless Receiver", 0xFFFF0002U, KeyboardBatteryProtocol.AkkoReceiver)]
    [InlineData(0x3151, 0x5038, "Wireless Receiver", 0xFFFF0002U, KeyboardBatteryProtocol.AkkoReceiver)]
    [InlineData(0x3151, 0x503A, "Wireless Receiver", 0xFFFF0002U, KeyboardBatteryProtocol.AkkoReceiver)]
    public void KnownKeyboardControlCollectionsAreRecognized(int vendor, int product, string name, uint usage, KeyboardBatteryProtocol expected)
        => Assert.Equal(expected, KeyboardBatteryProtocols.Identify(vendor, product, name, [usage]));

    [Theory]
    [InlineData(0x3554, 0xF508, "Mouse", 0xFF020002U)]
    [InlineData(0x3554, 0xFA09, "Keyboard", 0x00010006U)]
    [InlineData(0x258A, 0x010C, "AULA F75", 0xFF020002U)] // wired firmware is a different protocol
    [InlineData(0x260D, 0x1074, "DAREU mouse", 0xFF000001U)]
    [InlineData(0x260D, 0x0101, "EK75", 0x00010006U)]
    [InlineData(0x3151, 0x5006, "Akko Air 01", 0xFFFF0002U)] // shared USB ID also used by mice
    [InlineData(0x3151, 0x5038, "Keyboard", 0xFFFF0001U)] // input/event collection, not configuration
    [InlineData(0x3151, 0x5030, "Keyboard", 0xFFFF0002U)] // cable: 83 is polling rate, not battery
    [InlineData(0x3151, 0x502A, "Keyboard bootloader", 0xFFFF0002U)]
    [InlineData(0x9999, 0xFA09, "Keyboard", 0xFF020002U)]
    public void OtherFirmwareAndOsKeyboardCollectionsNeverReceiveVendorQueries(int vendor, int product, string name, uint usage)
        => Assert.Null(KeyboardBatteryProtocols.Identify(vendor, product, name, [usage]));

    [Fact]
    public void DareuRequestsReadPowerAndConnectionsWithoutAProfileWrite()
    {
        var battery = KeyboardBatteryProtocols.DareuBatteryRequest(0x10);
        Assert.Equal(65, battery.Length);
        Assert.Equal(new byte[] { 0, 0x10, 3, 7, 0x80, 0, 0 }, battery[..7]);
        Assert.All(battery[7..], b => Assert.Equal(0, b));
        Assert.Equal(new byte[] { 0, 0, 7, 0, 0xA0, 0, 0 }, KeyboardBatteryProtocols.DareuConnectionsRequest()[..7]);
    }

    [Theory]
    [InlineData(0, 100, 0)] [InlineData(63, 100, 63)] [InlineData(3, 4, 75)] [InlineData(100, 100, 100)]
    public void DareuUsesTheDeviceMaximumAndDoesNotInventCharging(byte level, byte maximum, int percent)
    {
        var response = DareuReply(); response[7] = 1; response[8] = level; response[9] = maximum;
        var value = KeyboardBatteryProtocols.DareuBattery(response)!;
        Assert.Equal(percent, value.Percent); Assert.Null(value.Charging);
    }

    [Fact]
    public void DareuRejectsWrongTargetsCommandsAndUnavailableLevels()
    {
        var response = DareuReply(); response[8] = 53; response[9] = 100;
        Assert.Null(KeyboardBatteryProtocols.DareuBattery(response, 0x10));
        response[1] = 0; Assert.Null(KeyboardBatteryProtocols.DareuBattery(response));
        response[1] = 2; response[4] = 0x82; Assert.Null(KeyboardBatteryProtocols.DareuBattery(response));
        response[4] = 0x80; response[9] = 0; Assert.Null(KeyboardBatteryProtocols.DareuBattery(response));
        response[9] = 50; Assert.Null(KeyboardBatteryProtocols.DareuBattery(response));
        Assert.Null(KeyboardBatteryProtocols.DareuBattery(response[..10]));
    }

    [Fact]
    public void SharedDareuReceiversRouteOnlyConnectedKnownKeyboards()
    {
        var response = new byte[65];
        // Vendor-captured EK75 connection reply, with the Windows report-ID prefix.
        new byte[] { 0, 2, 4, 0, 0xA0, 0, 0, 1, 1, 1, 1 }.CopyTo(response, 0);
        Assert.Equal(new byte[] { 0x10 }, KeyboardBatteryProtocols.DareuKeyboardTargets(response));
        response[8] = 0; Assert.Empty(KeyboardBatteryProtocols.DareuKeyboardTargets(response));
        response[8] = 1; response[10] = 2; Assert.Empty(KeyboardBatteryProtocols.DareuKeyboardTargets(response));
        response[10] = 1; response[7] = 20; Assert.Empty(KeyboardBatteryProtocols.DareuKeyboardTargets(response));
    }

    [Fact]
    public void AkkoQueriesUseReadOnlyCommandsAndComplementChecksums()
    {
        foreach (var (request, command) in new[]
        {
            (KeyboardBatteryProtocols.AkkoVersionRequest(), 0x8F),
            (KeyboardBatteryProtocols.AkkoCachedResponseRequest(), 0xFC),
            (KeyboardBatteryProtocols.AkkoStatusRequest(), 0xF7)
        })
        {
            Assert.Equal(65, request.Length); Assert.Equal(0, request[0]);
            Assert.Equal(command, request[1]); Assert.Equal(255, request[1] + request[8]);
            Assert.All(request[9..], b => Assert.Equal(0, b));
            Assert.Null(KeyboardBatteryProtocols.AkkoBattery(request));
        }
        var version = new byte[65]; version[1] = 0x8F; version[2] = 0x85; version[3] = 0x0B;
        Assert.True(KeyboardBatteryProtocols.IsAkkoVersionReply(version));
        version[1] = 0x84; Assert.False(KeyboardBatteryProtocols.IsAkkoVersionReply(version));
        Assert.False(KeyboardBatteryProtocols.IsAkkoVersionReply(new byte[65]));
    }

    [Theory]
    [InlineData(1, 0)] [InlineData(58, 0)] [InlineData(100, 1)]
    public void AkkoAcceptsPairedReadyReceiverTelemetry(byte percent, byte charging)
    {
        var response = AkkoReply(); response[2] = percent; response[4] = charging;
        var value = KeyboardBatteryProtocols.AkkoBattery(response)!;
        Assert.Equal(percent, value.Percent); Assert.Equal(charging == 1, value.Charging);
    }

    [Theory]
    [InlineData(0, 5)] [InlineData(1, 0xF7)] [InlineData(2, 0)] [InlineData(2, 101)]
    [InlineData(3, 1)] [InlineData(4, 2)] [InlineData(5, 0)] [InlineData(6, 0)]
    [InlineData(7, 0)] [InlineData(8, 1)] [InlineData(9, 0)]
    public void AkkoRejectsColdCachesPairingAndUnrelatedResponses(int offset, byte value)
    {
        var response = AkkoReply(); response[offset] = value;
        Assert.Null(KeyboardBatteryProtocols.AkkoBattery(response));
        Assert.Null(KeyboardBatteryProtocols.AkkoBattery(response[..10]));
    }

    [Theory]
    [InlineData("AULA-F75 5.0 KB")] [InlineData("AKKO 5075B Plus")] [InlineData("DAREU EK871")]
    public void BluetoothKeyboardIconsUseWindowsDeviceClassesWhenNamesAreNotRecognized(string name)
        => Assert.Equal(DeviceKind.Keyboard, DeviceKinds.Guess(name, ["Bluetooth", "HIDClass", "keyboard", "Mouse"]));

    [Fact]
    public void KeyboardFallbackPreservesRecognizedMouseAndHeadsetNames()
    {
        Assert.Equal(DeviceKind.Mouse, DeviceKinds.Guess("MX Master", ["Keyboard"]));
        Assert.Equal(DeviceKind.Headphones, DeviceKinds.Guess("Cloud headset", ["Keyboard"]));
        Assert.Equal(DeviceKind.Device, DeviceKinds.Guess("Unknown receiver", []));
    }

    private static byte[] DareuReply()
    {
        var response = new byte[65];
        new byte[] { 0, 2, 4, 7, 0x80 }.CopyTo(response, 0);
        return response;
    }

    private static byte[] AkkoReply()
    {
        var response = new byte[65];
        new byte[] { 0, 0, 58, 0, 0, 1, 1, 1, 0, 1 }.CopyTo(response, 0);
        return response;
    }
}
