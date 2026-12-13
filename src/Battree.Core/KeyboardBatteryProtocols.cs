namespace Battree.Core;

public enum KeyboardBatteryProtocol { DareuKeyboard, DareuReceiver, AkkoReceiver }

public static class KeyboardBatteryProtocols
{
    // USB IDs are shared with mice and unrelated firmware. Require the control collection too.
    public static KeyboardBatteryProtocol? Identify(int vendor, int product, string name, ReadOnlySpan<uint> usages)
    {
        var dareuCollection = false;
        foreach (var usage in usages) dareuCollection |= (usage >> 16) == 0xFF00;
        if (vendor == 0x260D && dareuCollection)
            return product switch
            {
                0x0101 => KeyboardBatteryProtocol.DareuKeyboard,
                0x0042 => KeyboardBatteryProtocol.DareuReceiver,
                _ => null
            };
        if (vendor == 0x3151 && usages.Contains(0xFFFF0002U) &&
            (product is 0x5037 or 0x5038 or 0x503A ||
             product == 0x5006 && name.Contains("keyboard", StringComparison.OrdinalIgnoreCase)))
            return KeyboardBatteryProtocol.AkkoReceiver;
        return null;
    }

    public static byte[] DareuBatteryRequest(byte target = 0) => DareuRequest(target, 3, 7, 0x80);
    public static byte[] DareuConnectionsRequest() => DareuRequest(0, 7, 0, 0xA0);

    private static byte[] DareuRequest(byte target, byte size, byte commandClass, byte command)
    {
        var report = new byte[65]; // Windows report-ID zero, then the 64-byte vendor packet.
        report[1] = target; report[2] = size; report[3] = commandClass; report[4] = command;
        return report;
    }

    public static bool IsDareuReply(ReadOnlySpan<byte> report, byte target, byte commandClass, byte command)
        => report.Length == 65 && report[0] == 0 && report[1] == (target | 2) &&
           report[3] == commandClass && report[4] == command && report[5] == 0 && report[6] == 0;

    public static BatteryValue? DareuBattery(ReadOnlySpan<byte> report, byte target = 0)
    {
        if (!IsDareuReply(report, target, 7, 0x80) || report[2] < 3 ||
            report[9] == 0 || report[8] > report[9]) return null;
        // Status/critical bytes have no documented charging meaning. Level is relative to MaxLevel.
        return new((int)Math.Round(100d * report[8] / report[9], MidpointRounding.AwayFromZero));
    }

    public static IReadOnlyList<byte> DareuKeyboardTargets(ReadOnlySpan<byte> report)
    {
        if (!IsDareuReply(report, 0, 0, 0xA0)) return [];
        var count = report[7];
        if (count > 15 || report[2] < 1 + count * 3 || 8 + count * 3 > report.Length) return [];
        var targets = new List<byte>();
        for (var i = 0; i < count; i++)
        {
            var offset = 8 + i * 3;
            // The shared receiver can contain mice. Only route battery reads to a known EK75.
            if (report[offset] == 1 && report[offset + 1] == 1 && report[offset + 2] == 1)
                targets.Add((byte)((i + 1) << 4));
        }
        return targets;
    }

    // GET_USB_VERSION proves the keyboard answered this poll; F7 alone can outlive a sleeping keyboard.
    public static byte[] AkkoVersionRequest() => AkkoRequest(0x8F);
    public static byte[] AkkoCachedResponseRequest() => AkkoRequest(0xFC);
    public static byte[] AkkoStatusRequest() => AkkoRequest(0xF7);

    private static byte[] AkkoRequest(byte command)
    {
        var report = new byte[65];
        report[1] = command; report[8] = (byte)(255 - command);
        return report;
    }

    public static bool IsAkkoVersionReply(ReadOnlySpan<byte> report)
        => report.Length == 65 && report[0] == 0 && report[1] == 0x8F &&
           (report[2] != 0 || report[3] != 0 || report[4] != 0 || report[5] != 0);

    public static BatteryValue? AkkoBattery(ReadOnlySpan<byte> report)
    {
        // F7 has no command echo. Validate the complete dongle status structure, not just the level.
        if (report.Length != 65 || report[0] != 0 || report[1] > 1 || report[2] is 0 or > 100 ||
            report[3] != 0 || report[4] > 1 || report[5] != 1 || report[6] != 1 ||
            report[7] != 1 || report[8] != 0 || report[9] != 1) return null;
        return new(report[2], Charging: report[4] == 1);
    }

}
