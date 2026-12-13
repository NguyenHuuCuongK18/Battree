using Battree.Core;

namespace Battree.Devices;

internal static class CompXKeyboardBatteryReader
{
    public static bool Supports(HidEndpoint e)
        => CompXKeyboardProtocol.IsSupported(e.Device.VendorID, e.Device.ProductID, e.Usages) &&
           e.InputLength >= 17 && e.OutputLength >= 17 &&
           e.Descriptor.InputReports.Any(r => r.ReportID == 0x08 && r.Length >= 17) &&
           e.Descriptor.OutputReports.Any(r => r.ReportID == 0x08 && r.Length >= 17);

    public static IEnumerable<BatteryReading> Read(HidEndpoint e, CancellationToken ct)
    {
        if (!Supports(e)) yield break;

        using var channel = new HidChannel(e);
        var response = channel.Exchange(CompXKeyboardProtocol.BatteryRequest(),
            r => CompXKeyboardProtocol.Battery(r) is not null, null, ct, 750);
        if (response is null) yield break;
        var value = CompXKeyboardProtocol.Battery(response);
        if (value is null) yield break;

        yield return new(e.Identity, "Compx 2.4 GHz keyboard", DeviceKind.Keyboard,
            value, "Compx keyboard receiver", DateTimeOffset.UtcNow);
    }
}
