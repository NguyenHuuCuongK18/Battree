using Battree.Core;

namespace Battree.Devices;

internal static class CorsairBatteryReader
{
    public static bool Supports(HidEndpoint e) => e.Device.VendorID == 0x1b1c &&
        e.Device.ProductID is 0x1b4c or 0x1b66 or 0x1b80 or 0x1b81 or 0x1b7e or 0x1b7f or 0x1b5e or 0x1b65 or 0x1b62 or 0x1b6e or 0x1ba6 &&
        e.OutputLength >= 64 && e.InputLength >= 64 && e.Usages.Any(u => (u >> 16) >= 0xff00);

    public static IEnumerable<BatteryReading> Read(HidEndpoint e, CancellationToken ct)
    {
        using var channel = new HidChannel(e);
        var dongle = e.Device.ProductID is 0x1b66 or 0x1b81 or 0x1b7f or 0x1b65 or 0x1b62 or 0x1ba6;
        // Bragi receiver child 1 is a mouse; child 2 is a keyboard. Query both on multipoint receivers.
        byte[] routes = e.Device.ProductID == 0x1ba6 ? [9, 10] : dongle ? [(byte)(e.Device.ProductID == 0x1b62 ? 10 : 9)] : [8];
        foreach (var route in routes)
        {
            var numbered = e.Descriptor.ReportsUseID;
            if (numbered && !e.Descriptor.OutputReports.Any(r => r.ReportID == route)) continue;
            var response = channel.Exchange(numbered ? [route, 2, 0x0f, 0] : [0, route, 2, 0x0f, 0],
                r => PeripheralBatteryProtocols.CorsairBragi(Payload(r), route) != null, null, ct, 650);
            if (response is null || PeripheralBatteryProtocols.CorsairBragi(Payload(response), route) is not { } battery) continue;
            // Bragi GET replies do not echo the property ID. Confirm a second battery query;
            // reject interleaved responses from another client rather than showing a guessed value.
            var confirmation = channel.Exchange(numbered ? [route, 2, 0x0f, 0] : [0, route, 2, 0x0f, 0],
                r => PeripheralBatteryProtocols.CorsairBragi(Payload(r), route)?.Percent == battery.Percent, null, ct, 650);
            if (confirmation is null) continue;
            var keyboard = e.Device.ProductID is 0x1b62 or 0x1b6e || route == 10;
            var identity = e.Device.ProductID == 0x1ba6 ? e.Identity + (keyboard ? "/keyboard" : "/mouse") : e.Identity;
            yield return new(identity, e.Name + (e.Device.ProductID == 0x1ba6 ? keyboard ? " · keyboard" : " · mouse" : ""),
                keyboard ? DeviceKind.Keyboard : DeviceKind.Mouse, battery, "Corsair Bragi USB battery", DateTimeOffset.UtcNow);
            ReadOnlySpan<byte> Payload(byte[] bytes) => bytes.AsSpan(!numbered && bytes.Length > 0 && bytes[0] == 0 ? 1 : 0);
        }
    }
}
