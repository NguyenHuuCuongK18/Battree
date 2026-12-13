namespace Battree.Core;

public static class PeripheralBatteryProtocols
{
    // Razer 90-byte control payload plus the Windows HID report-ID byte.
    public static byte[] RazerRequest(byte transaction, byte command)
    {
        var report = new byte[91];
        report[2] = transaction; report[6] = 2; report[7] = 7; report[8] = command;
        report[89] = RazerChecksum(report);
        return report;
    }

    public static byte RazerChecksum(ReadOnlySpan<byte> report)
    {
        byte crc = 0;
        if (report.Length != 91) return crc;
        for (var i = 3; i < 89; i++) crc ^= report[i];
        return crc;
    }

    public static byte? RazerResponse(ReadOnlySpan<byte> report, byte transaction, byte command)
        => report.Length == 91 && report[0] == 0 && report[1] == 2 && report[2] == transaction &&
           report[3] == 0 && report[4] == 0 && report[5] == 0 && report[6] == 2 && report[7] == 7 &&
           report[8] == command && report[89] == RazerChecksum(report) ? report[10] : null;

    public static BatteryValue? SteelSeriesSteps(ReadOnlySpan<byte> response, byte command)
    {
        // Byte zero echoes the command. Some receivers echo the base command (92).
        if (response.Length < 2 || (response[0] != command && response[0] != (command & ~0x40))) return null;
        var step = response[1] & 0x7f;
        return step is >= 1 and <= 21 ? new((step - 1) * 5, Charging: (response[1] & 0x80) != 0) : null;
    }

    public static BatteryValue? SteelSeriesRival3(ReadOnlySpan<byte> response)
        => response.Length >= 3 && response[0] <= 100 && response[2] <= 1 &&
           (response[0] != 0 || response[1] != 0 || response[2] != 0)
            ? new(response[0], Charging: response[2] == 1) : null;

    public static BatteryValue? HidStrength(int raw, int minimum, int maximum)
    {
        if (minimum < 0 || maximum <= minimum || raw < minimum || raw > maximum) return null;
        return new((int)Math.Round(100d * ((long)raw - minimum) / ((long)maximum - minimum), MidpointRounding.AwayFromZero));
    }

    public static byte[] CorsairBragiRequest(byte route, bool numbered)
        => numbered ? [route, 2, 0x0F, 0] : [0, route, 2, 0x0F, 0];

    public static BatteryValue? CorsairBragi(ReadOnlySpan<byte> response, byte route)
    {
        // Bragi GET_PROPERTY(02), BATTERY_LEVEL(0F). Result is tenths of a percent.
        if (response.Length < 6 || response[0] != route || response[1] != 2 || response[2] != 0) return null;
        var tenths = response[3] | response[4] << 8 | response[5] << 16;
        return tenths <= 1000 ? new((int)Math.Round(tenths / 10d)) : null;
    }
}
