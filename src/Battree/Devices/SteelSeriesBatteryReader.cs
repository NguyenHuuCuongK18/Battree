using Battree.Core;

namespace Battree.Devices;

internal static class SteelSeriesBatteryReader
{
    private static byte Command(int pid) => pid switch
    {
        0x1838 or 0x1878 or 0x1840 or 0x1848 or 0x1852 or 0x185c or 0x1860 or 0x1858 or 0x1874 => 0xd2,
        0x183a or 0x187a or 0x1842 or 0x184a or 0x1854 or 0x185e or 0x1862 or 0x185a or 0x1876 => 0x92,
        0x1830 => 0xaa,
        _ => 0
    };
    public static bool Supports(HidEndpoint e) => e.Device.VendorID == 0x1038 && Command(e.Device.ProductID) != 0 &&
        e.Device.DevicePath.Contains("mi_03", StringComparison.OrdinalIgnoreCase) && e.OutputLength >= 3 && e.InputLength >= 3;

    public static IEnumerable<BatteryReading> Read(HidEndpoint e, CancellationToken ct)
    {
        using var channel = new HidChannel(e);
        var command = Command(e.Device.ProductID);
        var reply = channel.Exchange(command == 0xaa ? [0, 0xaa, 1] : [0, command],
            r => Parse(r) != null, null, ct, 600);
        if (reply is null || Parse(reply) is not { } value) yield break;
        yield return new(e.Identity, e.Name, DeviceKind.Mouse, value,
            command == 0xaa ? "SteelSeries USB battery protocol" : "SteelSeries USB battery (5% steps)", DateTimeOffset.UtcNow);

        BatteryValue? Parse(byte[] bytes)
        {
            // Windows includes a zero report ID for unnumbered collections.
            var data = bytes.AsSpan(bytes.Length > 0 && bytes[0] == 0 ? 1 : 0);
            return command == 0xaa ? PeripheralBatteryProtocols.SteelSeriesRival3(data)
                : PeripheralBatteryProtocols.SteelSeriesSteps(data, command);
        }
    }
}
