using Battree.Core;

namespace Battree.Devices;

internal static class AsusBatteryReader
{
    // Deliberate allowlist: the same vendor also manufactures unrelated hardware.
    // Model IDs and read-only 12 07 / 12 01 commands are documented in docs/PROTOCOLS.md.
    private static readonly HashSet<int> Mice = [0x1A72, 0x1A70, 0x1B0C, 0x1B0A, 0x1A94, 0x1A92,
        0x1B67, 0x1B16, 0x1A68, 0x1A66, 0x18E5, 0x18E3, 0x1960, 0x195E, 0x1C69];
    private static readonly HashSet<int> Keyboards = [0x1A83, 0x1A85, 0x1B3F, 0x1CEF, 0x1C24, 0x1C25];
    private static readonly HashSet<int> Coarse = [0x18E5, 0x18E3, 0x1960, 0x195E];
    private static readonly HashSet<int> Headsets = [0x1B84, 0x1AFA, 0x1D41, 0x1AD3];

    public static bool Supports(HidEndpoint e)
    {
        if (e.Device.VendorID != 0x0B05 || e.OutputLength < 12 || e.InputLength < 12 ||
            !e.Usages.Any(u => (u >> 16) >= 0xFF00)) return false;
        var path = e.Device.DevicePath;
        var pid = e.Device.ProductID;
        return Headsets.Contains(pid) && e.Usages.Contains(0xFF000001U) && e.OutputLength >= 64 ||
            pid == 0x1AD0 && path.Contains("mi_02&col03", StringComparison.OrdinalIgnoreCase) ||
            Mice.Contains(pid) && path.Contains("mi_00", StringComparison.OrdinalIgnoreCase) ||
            Keyboards.Contains(pid) && path.Contains("mi_01", StringComparison.OrdinalIgnoreCase) ||
            pid == 0x1ACE && e.Usages.Any(u => u is 0xFF010003 or 0xFF000002);
    }

    public static IReadOnlyList<BatteryReading> Read(HidEndpoint e, CancellationToken ct)
    {
        using var channel = new HidChannel(e);
        var pid = e.Device.ProductID;
        if (Headsets.Contains(pid))
        {
            var battery = channel.Exchange([0xCC, 0x12, 7], r => r.Length > 8 && r[0] == 0xCC && r[1] == 0x12 && r[2] == 7,
                r => r.Length > 6 && (r[1] == 0xFF && r[2] == 0xAA || r[5] == 0xFF && r[6] == 0xAA), ct);
            if (battery is null || battery.Skip(3).All(b => b == 0)) return [];
            var charge = channel.Exchange([0xCC, 0x12, 8], r => r.Length > 5 && r[0] == 0xCC && r[1] == 0x12 && r[2] == 8,
                r => r.Length > 2 && r[1] == 0xFF && r[2] == 0xAA, ct);
            if (pid == 0x1AD3)
            {
                var readings = new List<BatteryReading>();
                var labels = new[] { "left", "right", "case" };
                for (var i = 0; i < labels.Length; i++)
                {
                    if (battery[6 + i] > 100) continue;
                    bool? charging = charge is null || i == 2 ? null : (charge[5] & (1 << i)) != 0;
                    readings.Add(new(e.Identity + "/" + labels[i], e.Name + " · " + labels[i],
                        i == 2 ? DeviceKind.Device : DeviceKind.Earbuds, new(battery[6 + i], Charging: charging),
                        "ASUS ROG Cetra USB battery", DateTimeOffset.UtcNow));
                }
                return readings;
            }
            return battery[6] > 100 ? [] : [new(e.Identity, e.Name, DeviceKind.Headphones,
                new(battery[6], Charging: charge is null ? null : charge[5] == 1), "ASUS ROG USB headset battery", DateTimeOffset.UtcNow)];
        }
        var keyboard = Keyboards.Contains(pid) || pid == 0x1ACE && e.Usages.Contains(0xFF000002U);
        var report = pid == 0x1AD0 ? (byte)3 : pid == 0x1ACE ? keyboard ? (byte)2 : (byte)3 : (byte)0;
        var command = keyboard ? (byte)1 : (byte)7;
        byte[] request = [report, 0x12, command];
        var response = channel.Exchange(request, r => r.Length > 10 && r[0] == report && r[1] == 0x12 && r[2] == command,
            r => r.Length > 2 && r[1] == 0xFF && r[2] == 0xAA, ct);
        if (response is null) return [];
        var value = BatteryParsers.Asus(response, report, command, keyboard ? 6 : 5, keyboard ? 9 : 10, Coarse.Contains(pid));
        if (value is null) return [];
        var identity = e.Identity + (pid == 0x1ACE ? keyboard ? "/keyboard" : "/mouse" : "");
        return [new(identity, e.Name + (pid == 0x1ACE ? keyboard ? " · keyboard" : " · mouse" : ""),
            keyboard ? DeviceKind.Keyboard : DeviceKind.Mouse, value, "ASUS ROG USB battery", DateTimeOffset.UtcNow)];
    }
}
