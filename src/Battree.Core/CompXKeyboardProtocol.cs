namespace Battree.Core;

public static class CompXKeyboardProtocol
{
    public static bool IsSupported(int vendor, int product, ReadOnlySpan<uint> usages)
        => vendor == 0x3554 && product == 0xFA09 && usages.Contains(0xFF020002U);

    public static byte[] BatteryRequest()
    {
        var report = new byte[17];
        report[0] = 0x08;
        report[1] = 0x04;
        report[16] = Checksum(report.AsSpan(0, 16));
        return report;
    }

    public static BatteryValue? Battery(ReadOnlySpan<byte> report)
    {
        if (report.Length < 17 || report[0] != 0x08 || report[1] != 0x04 ||
            report[16] != Checksum(report[..16]) || report[6] > 100)
            return null;
        return new(report[6], Charging: report[7] != 0);
    }

    private static byte Checksum(ReadOnlySpan<byte> bytes)
    {
        var sum = 0;
        foreach (var value in bytes) sum += value;
        return (byte)((0x55 - sum) & 0xFF);
    }
}
