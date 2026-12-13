using Battree.Core;

namespace Battree.Devices;

internal static class RazerBatteryReader
{
    // Explicit USB product IDs; protocol facts documented by OpenRazer.
    private static byte? Transaction(int pid) => VendorBatteryProfiles.RazerKeyboard(pid)?.Transaction ?? pid switch
    {
        0x0059 or 0x005a or 0x0072 or 0x0073 or 0x007c or 0x007d => 0x3f,
        0x001f or 0x0024 or 0x0025 or 0x0032 or 0x003e or 0x003f or 0x0044 or 0x0045 or
        0x007a or 0x007b or 0x0083 => 0xff,
        0x0062 or 0x006f or 0x0070 or 0x0077 or 0x0080 or 0x0086 or 0x0088 or 0x008f or
        0x0090 or 0x0094 or 0x0095 or 0x009a or 0x009c or 0x009e or 0x009f or 0x00a5 or
        0x00a6 or 0x00a7 or 0x00a8 or 0x00aa or 0x00ab or 0x00af or 0x00b0 or 0x00b3 or
        0x00b4 or 0x00b6 or 0x00b7 or 0x00b8 or 0x00b9 or 0x00be or 0x00bf or 0x00c0 or
        0x00c1 or 0x00c2 or 0x00c3 or 0x00c4 or 0x00c5 or 0x00c7 or 0x00c8 or 0x00cb or
        0x00cc or 0x00cd or 0x00d0 or 0x00d1 or 0x00d3 or 0x00d4 or 0x00d6 or 0x00d7 or
        0x00da or 0x00db or 0x00de or 0x00df or 0x00e0 => 0x1f,
        _ => null
    };
    public static bool Supports(HidEndpoint e)
    {
        var usbInterface = VendorBatteryProfiles.RazerKeyboard(e.Device.ProductID)?.Interface ?? 0;
        return e.Device.VendorID == 0x1532 && Transaction(e.Device.ProductID) is not null &&
            e.FeatureLength == 91 && e.Device.DevicePath.Contains($"mi_{usbInterface:X2}", StringComparison.OrdinalIgnoreCase);
    }

    public static IEnumerable<BatteryReading> Read(HidEndpoint e, CancellationToken ct)
    {
        using var feature = new HidFeatures(e);
        var transaction = Transaction(e.Device.ProductID)!.Value;
        var keyboard = VendorBatteryProfiles.RazerKeyboard(e.Device.ProductID) is not null;
        var raw = Query(0x80);
        if (raw is null) yield break;
        var aa = e.Device.ProductID is 0x0062 or 0x0083 or 0x0094 or 0x0095 or 0x009a or 0x009c or 0x00b4 or 0x00b8 or 0x00b9 or 0x00d3 or 0x00d4 or 0x00e0;
        var charging = aa ? (byte?)null : Query(0x84);
        yield return new(e.Identity, e.Name, keyboard ? DeviceKind.Keyboard : DeviceKind.Mouse,
            new((int)Math.Round(raw.Value * 100d / 255), Charging: charging is 0 or 1 ? charging == 1 : null),
            "Razer USB battery protocol", DateTimeOffset.UtcNow, PhysicalId: keyboard ? e.BatterySerialKey : null);

        byte? Query(byte command)
        {
            ct.ThrowIfCancellationRequested();
            if (!feature.Set(PeripheralBatteryProtocols.RazerRequest(transaction, command))) return null;
            // Atheris/Orochi firmware needs 400 ms; other receiver firmware up to 60 ms.
            if (ct.WaitHandle.WaitOne(e.Device.ProductID is 0x0062 or 0x0094 or 0x0095 or 0x00e0 ? 410 : 65)) ct.ThrowIfCancellationRequested();
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var report = new byte[91];
                if (!feature.Get(report)) return null;
                if (PeripheralBatteryProtocols.RazerResponse(report, transaction, command) is { } value) return value;
                if (ct.WaitHandle.WaitOne(35)) ct.ThrowIfCancellationRequested();
            }
            return null;
        }
    }
}
