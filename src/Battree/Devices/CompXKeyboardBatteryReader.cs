using Battree.Core;

namespace Battree.Devices;

internal static class CompXKeyboardBatteryReader
{
    private static bool HasReport13(HidEndpoint e)
        => e.InputLength == 20 && e.OutputLength == 20 &&
           e.Descriptor.InputReports.Any(r => r.ReportID == 0x13 && r.Length == 20) &&
           e.Descriptor.OutputReports.Any(r => r.ReportID == 0x13 && r.Length == 20);

    private static bool HasReport8(HidEndpoint e)
        => e.InputLength >= 17 && e.OutputLength >= 17 &&
           e.Descriptor.InputReports.Any(r => r.ReportID == 0x08 && r.Length >= 17) &&
           e.Descriptor.OutputReports.Any(r => r.ReportID == 0x08 && r.Length >= 17);

    public static bool Supports(HidEndpoint e)
        => CompXKeyboardProtocol.IsSupported(e.Device.VendorID, e.Device.ProductID, e.Usages) &&
           (HasReport13(e) || HasReport8(e));

    public static IEnumerable<BatteryReading> Read(HidEndpoint e, CancellationToken ct)
    {
        if (!Supports(e)) yield break;

        using var channel = new HidChannel(e);
        BatteryValue? value = null;
        if (HasReport13(e))
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var response = channel.Exchange(CompXKeyboardProtocol.Report13BatteryRequest(),
                    r => CompXKeyboardProtocol.Report13Battery(r) is not null, null, ct, 750);
                if (response is null) continue;
                value = CompXKeyboardProtocol.Report13Battery(response);
                break;
            }
        }
        else
        {
            var response = channel.Exchange(CompXKeyboardProtocol.Report8BatteryRequest(),
                r => CompXKeyboardProtocol.Report8Battery(r) is not null, null, ct, 750);
            if (response is not null) value = CompXKeyboardProtocol.Report8Battery(response);
        }
        if (value is null) yield break;

        yield return new(e.Identity, "Compx 2.4 GHz keyboard", DeviceKind.Keyboard,
            value, "Compx keyboard receiver", DateTimeOffset.UtcNow);
    }
}
