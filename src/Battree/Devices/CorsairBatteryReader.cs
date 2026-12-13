using Battree.Core;

namespace Battree.Devices;

internal static class CorsairBatteryReader
{
    public static bool Supports(HidEndpoint e) => e.Device.VendorID == 0x1b1c &&
        VendorBatteryProfiles.CorsairChannels(e.Device.ProductID).Count > 0 &&
        e.OutputLength >= 64 && e.InputLength >= 64 && e.Usages.Any(u => (u >> 16) >= 0xff00);

    public static IEnumerable<BatteryReading> Read(HidEndpoint e, IReadOnlyList<BatteryReading> existing, CancellationToken ct)
    {
        var channels = VendorBatteryProfiles.CorsairChannels(e.Device.ProductID)
            .Where(c => !BatteryPolling.HasDirectReading(e.Identity + c.Suffix, existing)).ToArray();
        if (channels.Length == 0) yield break;
        using var channel = new HidChannel(e);
        foreach (var (route, kind, suffix) in channels)
        {
            var identity = e.Identity + suffix;
            var numbered = e.Descriptor.ReportsUseID;
            if (numbered && !e.Descriptor.OutputReports.Any(r => r.ReportID == route)) continue;
            var response = channel.Exchange(PeripheralBatteryProtocols.CorsairBragiRequest(route, numbered),
                r => PeripheralBatteryProtocols.CorsairBragi(Payload(r), route) != null, null, ct, 650);
            if (response is null || PeripheralBatteryProtocols.CorsairBragi(Payload(response), route) is not { } battery) continue;
            // Bragi GET replies do not echo the property ID. Confirm a second battery query;
            // reject interleaved responses from another client rather than showing a guessed value.
            var confirmation = channel.Exchange(PeripheralBatteryProtocols.CorsairBragiRequest(route, numbered),
                r => PeripheralBatteryProtocols.CorsairBragi(Payload(r), route)?.Percent == battery.Percent, null, ct, 650);
            if (confirmation is null) continue;
            yield return new(identity, e.Name + (suffix.Length > 0 ? " · " + suffix[1..] : ""),
                kind, battery, "Corsair Bragi USB battery", DateTimeOffset.UtcNow,
                PhysicalId: kind == DeviceKind.Keyboard && route == 8 ? e.BatterySerialKey : null);
            ReadOnlySpan<byte> Payload(byte[] bytes) => bytes.AsSpan(!numbered && bytes.Length > 0 && bytes[0] == 0 ? 1 : 0);
        }
    }
}
