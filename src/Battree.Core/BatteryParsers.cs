namespace Battree.Core;

public static class BatteryParsers
{
    // Payloads exclude the four-byte HID++ report header. No voltage-to-% estimates.
    public static BatteryValue? LogitechUnified(ReadOnlySpan<byte> data, bool reportsPercentage)
    {
        if (data.Length < 4 || data[0] > 100 || data[2] > 7) return null;
        bool? charging = data[2] switch { 0 or 3 => false, 1 or 2 => true, _ => null };
        if (reportsPercentage) return new(data[0], Charging: charging);
        var band = data[1] switch { 1 => "Critical", 2 => "Low", 4 => "Good", 8 => "Full", _ => null };
        return band is null ? null : new(null, band, charging);
    }

    public static BatteryValue? LogitechStatus(ReadOnlySpan<byte> data)
    {
        if (data.Length < 3 || data[0] > 100 || data[2] > 7) return null;
        // 0 means "not available" in this legacy feature, rather than a measured 0%.
        return data[0] == 0 ? null : new(data[0], Charging: LogitechCharging(data[2]));
    }

    private static bool? LogitechCharging(byte status) => status switch
    {
        0 => false, 1 or 2 or 4 => true, 3 => false, _ => null
    };

    public static BatteryValue? Asus(ReadOnlySpan<byte> report, byte reportId, byte command,
        int levelOffset = 5, int chargeOffset = 10, bool coarse = false)
    {
        if (report.Length <= Math.Max(levelOffset, chargeOffset) || report[0] != reportId ||
            report[1] != 0x12 || report[2] != command) return null;
        var percent = report[levelOffset];
        var charging = report[chargeOffset] != 0;
        // A sleeping ROG receiver responds with zero. Never call this a flat battery.
        if (percent == 0 && !charging) return null;
        if (coarse)
        {
            var band = percent switch { 0 => "Critical", 1 => "Low", 2 => "Medium", 3 => "Good", 4 => "Full", _ => null };
            return band is null ? null : new(null, band, charging);
        }
        return percent <= 100 ? new(percent, Charging: charging) : null;
    }

    public static bool IsHidReply(ReadOnlySpan<byte> report, byte target, byte feature, byte functionAndSoftware)
        => report.Length >= 7 && report[0] is 0x10 or 0x11 &&
           (report[1] == target || target == 0xFF && report[1] == 0) &&
           report[2] == feature && report[3] == functionAndSoftware;

    public static bool IsHidError(ReadOnlySpan<byte> report, byte target, byte feature, byte functionAndSoftware)
        => report.Length >= 7 && (report[1] == target || target == 0xFF && report[1] == 0) &&
           report[2] is 0x8F or 0xFF && report[3] == feature && report[4] == functionAndSoftware;
}
