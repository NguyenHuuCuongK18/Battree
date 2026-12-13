using Battree.Core;

namespace Battree.Tests;

public sealed class VendorKeyboardTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void GHubMouseDoesNotSuppressKeyboardOnTheSameLogitechReceiver()
    {
        var mouse = Reading("receiver/slot:01", DeviceKind.Mouse, "G HUB battery service");
        var targets = BatteryPolling.LogitechTargets("receiver", [mouse]);
        Assert.Equal(new byte[] { 0xFF, 2, 3, 4, 5, 6 }, targets);
        var keyboard = Reading("receiver/slot:02", DeviceKind.Keyboard, "Logitech HID++ Unified Battery");
        var remaining = BatteryPolling.LogitechTargets("receiver", [mouse, keyboard]);
        Assert.DoesNotContain((byte)1, remaining); Assert.DoesNotContain((byte)2, remaining);
        Assert.Contains((byte)3, remaining);
        var result = new ReadingTracker().Update([mouse, keyboard], Now);
        Assert.Equal(2, result.Count);
        Assert.Single(result, r => r.Kind == DeviceKind.Keyboard);
    }

    [Fact]
    public void WindowsCachedOrStaleReadingsDoNotPreventDirectKeyboardPolling()
    {
        var cached = Reading("receiver/slot:02", DeviceKind.Keyboard, "Windows Bluetooth (driver cached)");
        var stale = cached with { Source = "Logitech HID++ Battery Status", IsStale = true };
        Assert.Contains((byte)2, BatteryPolling.LogitechTargets("receiver", [cached]));
        Assert.Contains((byte)2, BatteryPolling.LogitechTargets("receiver", [stale]));
        Assert.False(BatteryPolling.HasDirectReading(cached.Id, [cached, stale]));
    }

    [Fact]
    public void CompletedLogitechSlotsUseCaseInsensitiveIdentityAndOtherReceiversRemainIndependent()
    {
        var keyboard = Reading("RECEIVER/slot:02", DeviceKind.Keyboard, "Logitech HID++ Unified Battery");
        Assert.DoesNotContain((byte)2, BatteryPolling.LogitechTargets("receiver", [keyboard]));
        Assert.Contains((byte)2, BatteryPolling.LogitechTargets("other", [keyboard]));
    }

    [Fact]
    public void GHubDirectDeviceNeedsNoDuplicateHidProbes()
    {
        var direct = Reading("receiver", DeviceKind.Keyboard, "G HUB battery service");
        Assert.Empty(BatteryPolling.LogitechTargets("receiver", [direct]));
    }

    [Fact]
    public void CorsairMouseReadingDoesNotSuppressTheSlipstreamKeyboardChannel()
    {
        var mouse = Reading("receiver/mouse", DeviceKind.Mouse, "Corsair Bragi USB battery");
        var channels = VendorBatteryProfiles.CorsairChannels(0x1BA6);
        var pending = channels.Where(c => !BatteryPolling.HasDirectReading("receiver" + c.Suffix, [mouse])).ToArray();
        var keyboard = Assert.Single(pending);
        Assert.Equal((byte)10, keyboard.Route); Assert.Equal(DeviceKind.Keyboard, keyboard.Kind);
        Assert.Equal("/keyboard", keyboard.Suffix);
        Assert.False(BatteryPolling.HasDirectReading("receiver/keyboard", [mouse with { Id = "receiver" }]));
    }

    [Fact]
    public void ICueReadingSuppressesOnlyTheMatchingConnection()
    {
        var keyboard = Reading("receiver/keyboard", DeviceKind.Keyboard, "Corsair iCUE SDK");
        Assert.True(BatteryPolling.HasDirectReading("RECEIVER/keyboard", [keyboard]));
        Assert.False(BatteryPolling.HasDirectReading("receiver/mouse", [keyboard]));
    }

    [Theory]
    [InlineData(0x1B62, 10)] [InlineData(0x1B6E, 8)]
    [InlineData(0x2B07, 9)] [InlineData(0x2B10, 8)] [InlineData(0x2B11, 8)] [InlineData(0x2B23, 8)]
    [InlineData(0x1BB6, 8)] [InlineData(0x1BAB, 8)] [InlineData(0x2B02, 8)]
    public void CorsairKeyboardsUseTheirDocumentedRouteRatherThanAssumingChildTwo(int product, byte route)
    {
        var channel = Assert.Single(VendorBatteryProfiles.CorsairChannels(product));
        Assert.Equal(DeviceKind.Keyboard, channel.Kind); Assert.Equal(route, channel.Route);
        Assert.Equal("", channel.Suffix);
        Assert.Equal(new byte[] { route, 2, 0x0F, 0 }, PeripheralBatteryProtocols.CorsairBragiRequest(route, true));
        Assert.Equal(new byte[] { 0, route, 2, 0x0F, 0 }, PeripheralBatteryProtocols.CorsairBragiRequest(route, false));
        Assert.Equal(75, PeripheralBatteryProtocols.CorsairBragi([route, 2, 0, 0xEE, 2, 0], route)!.Percent);
    }

    [Theory]
    [InlineData(0x1B66, 9)] [InlineData(0x1B81, 9)] [InlineData(0x1B7F, 9)] [InlineData(0x1B65, 9)]
    [InlineData(0x1B4C, 8)] [InlineData(0x1B80, 8)] [InlineData(0x1B7E, 8)] [InlineData(0x1B5E, 8)]
    public void ExistingCorsairMouseRoutesKeepTheirType(int product, byte route)
    {
        var channel = Assert.Single(VendorBatteryProfiles.CorsairChannels(product));
        Assert.Equal(DeviceKind.Mouse, channel.Kind); Assert.Equal(route, channel.Route);
    }

    [Theory]
    [InlineData(0x1B50)] [InlineData(0x1B2D)] [InlineData(0xFFFF)]
    public void UnmappedCorsairModelsAreNotGivenAKeyboardBatteryCommand(int product)
        => Assert.Empty(VendorBatteryProfiles.CorsairChannels(product));

    [Theory]
    [InlineData(0x025A, 0x3F, 2)] [InlineData(0x025C, 0x9F, 2)]
    [InlineData(0x0258, 0x1F, 3)] [InlineData(0x0271, 0x9F, 3)]
    [InlineData(0x0290, 0x9F, 2)] [InlineData(0x0292, 0x1F, 3)]
    [InlineData(0x0296, 0x9F, 2)] [InlineData(0x0298, 0x1F, 3)]
    [InlineData(0x02B9, 0x1F, 3)] [InlineData(0x02BA, 0x9F, 3)]
    [InlineData(0x02CD, 0x1F, 3)] [InlineData(0x02D2, 0x9F, 2)]
    [InlineData(0x02D4, 0x1F, 3)] [InlineData(0x02D5, 0x9F, 2)] [InlineData(0x02D7, 0x1F, 3)]
    public void RazerKeyboardsUseModelSpecificBatteryTransactionsAndUsbInterfaces(int product, byte transaction, byte usbInterface)
    {
        var profile = VendorBatteryProfiles.RazerKeyboard(product)!.Value;
        Assert.Equal(transaction, profile.Transaction); Assert.Equal(usbInterface, profile.Interface);
        var response = PeripheralBatteryProtocols.RazerRequest(transaction, 0x80);
        response[1] = 2; response[10] = 153; response[89] = PeripheralBatteryProtocols.RazerChecksum(response);
        Assert.Equal((byte)153, PeripheralBatteryProtocols.RazerResponse(response, transaction, 0x80));
        Assert.Null(PeripheralBatteryProtocols.RazerResponse(response, transaction, 0x84));
        Assert.Null(PeripheralBatteryProtocols.RazerResponse(response, (byte)(transaction ^ 0x80), 0x80));
    }

    [Theory]
    [InlineData(0x0287)] [InlineData(0x028D)] [InlineData(0x0295)] [InlineData(0x00C2)] [InlineData(0xFFFF)]
    public void WiredOnlyRazerKeyboardsAndMiceAreNotAddedToTheWirelessKeyboardAllowlist(int product)
        => Assert.Null(VendorBatteryProfiles.RazerKeyboard(product));

    [Fact]
    public void RazerReceiverChargingReplyMustEchoItsOwnCommandAndTransaction()
    {
        var response = PeripheralBatteryProtocols.RazerRequest(0x9F, 0x84);
        response[1] = 2; response[10] = 1; response[89] = PeripheralBatteryProtocols.RazerChecksum(response);
        Assert.Equal((byte)1, PeripheralBatteryProtocols.RazerResponse(response, 0x9F, 0x84));
        response[1] = 4; Assert.Null(PeripheralBatteryProtocols.RazerResponse(response, 0x9F, 0x84));
    }

    [Theory]
    [InlineData("G PRO X", "KEYBOARD", DeviceKind.Keyboard)]
    [InlineData("G PRO", "keyboard", DeviceKind.Keyboard)]
    [InlineData("G PRO X", "HEADSET", DeviceKind.Headphones)]
    [InlineData("Gaming device", "MOUSE", DeviceKind.Mouse)]
    [InlineData("G915 LIGHTSPEED", null, DeviceKind.Keyboard)]
    [InlineData("G915 X LIGHTSPEED", "UNKNOWN", DeviceKind.Keyboard)]
    public void GHubDeviceTypeTakesPrecedenceOverAmbiguousProductNames(string name, string? reportedType, DeviceKind expected)
        => Assert.Equal(expected, DeviceKinds.FromReportedType(name, reportedType));

    [Theory]
    [InlineData("Logitech G913 TKL")] [InlineData("G613")]
    [InlineData("G715 Wireless Gaming Keyboard")] [InlineData("G515 LIGHTSPEED TKL")]
    [InlineData("MX Mechanical Mini")] [InlineData("POP Keys")]
    [InlineData("Logitech G PRO X TKL LIGHTSPEED")] [InlineData("G PRO X 60 LIGHTSPEED")]
    [InlineData("Razer BlackWidow V3 Pro")] [InlineData("Razer DeathStalker V2 Pro")]
    [InlineData("CORSAIR Gaming Keyboard")]
    public void KeyboardNamesAreNotMistakenForMiceOrHeadsets(string name)
        => Assert.Equal(DeviceKind.Keyboard, DeviceKinds.Guess(name));

    [Theory]
    [InlineData("G PRO X Wireless", DeviceKind.Headphones)]
    [InlineData("G502 LIGHTSPEED", DeviceKind.Mouse)]
    [InlineData("G91500", DeviceKind.Device)]
    public void ExistingHeadsetMouseAndUnknownNamesKeepTheirKinds(string name, DeviceKind expected)
        => Assert.Equal(expected, DeviceKinds.Guess(name));

    [Fact]
    public void AsusKeyboardParserUsesKeyboardOffsetsAndRejectsTheMouseReport()
    {
        byte[] response = [2, 0x12, 1, 0, 0, 0, 67, 0, 0, 1, 0];
        var value = BatteryParsers.Asus(response, 2, 1, 6, 9)!;
        Assert.Equal(67, value.Percent); Assert.True(value.Charging);
        Assert.Null(BatteryParsers.Asus(response, 3, 7));
    }

    private static BatteryReading Reading(string id, DeviceKind kind, string source)
        => new(id, kind == DeviceKind.Keyboard ? "Keyboard" : "Mouse", kind, new(55), source, Now);
}
