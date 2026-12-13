namespace Battree.Core;

public static class CompXKeyboardProtocol
{
    public static bool IsSupported(int vendor, int product, ReadOnlySpan<uint> usages)
        => vendor == 0x3554 && product == 0xFA09 && usages.Contains(0xFF020002U);

    public static byte[] Report8BatteryRequest()
    {
        var report = new byte[17];
        report[0] = 0x08;
        report[1] = 0x04;
        report[16] = CompXChecksum(report.AsSpan(0, 16));
        return report;
    }

    public static BatteryValue? Report8Battery(ReadOnlySpan<byte> report)
    {
        if (report.Length < 17 || report[0] != 0x08 || report[1] != 0x04 ||
            report[16] != CompXChecksum(report[..16]) || report[6] > 100)
            return null;
        return new(report[6], Charging: report[7] != 0);
    }

    public static byte[] Report13BatteryRequest()
    {
        var report = new byte[20];
        report[0] = 0x13;
        report[1] = 0x4A;
        report[19] = Sum(report.AsSpan(0, 19));
        return report;
    }

    public static BatteryValue? Report13Battery(ReadOnlySpan<byte> report)
    {
        if (report.Length != 20 || report[0] != 0x13 || report[1] != 0x4A ||
            report[2] != 1 || report[3] != 0 || report[4] != 2 ||
            report[19] != Sum(report[..19]) || report[5] is 0 or > 100)
            return null;
        return report[6] switch
        {
            0x01 => new(report[5], Charging: false),
            0x10 => new(null, "External power", Charging: null),
            _ => null
        };
    }

    private static byte CompXChecksum(ReadOnlySpan<byte> bytes)
    {
        var sum = 0;
        foreach (var value in bytes) sum += value;
        return (byte)((0x55 - sum) & 0xFF);
    }

    private static byte Sum(ReadOnlySpan<byte> bytes)
    {
        var sum = 0;
        foreach (var value in bytes) sum += value;
        return (byte)(sum & 0xFF);
    }
}
