using HidSharp.Reports;

namespace Battree.Core;

public static class StandardHidBattery
{
    public static bool IsBatteryUsage(uint usage) => usage is 0x00060020 or 0x00850064;
    public static bool Supports(Report report) => report.ReportType is ReportType.Feature or ReportType.Input &&
        report.DataItems.Any(i => i.IsVariable && !i.IsConstant && i.IsAbsolute && i.Usages.GetAllValues().Any(IsBatteryUsage));

    public static BatteryValue? Parse(Report report, byte[] bytes)
    {
        if (bytes.Length < report.Length || bytes[0] != report.ReportID || !Supports(report)) return null;
        BatteryValue? result = null;
        report.Read(bytes, 0, (ReportScanCallback)((buffer, bitOffset, item, _) =>
        {
            if (!item.IsVariable || item.IsConstant || !item.IsAbsolute || item.ElementBits > 32 || item.ElementCount != 1) return;
            var usages = item.Usages.GetValuesFromIndex(0).ToArray();
            if (!usages.Any(IsBatteryUsage)) return;
            var raw = item.ReadLogical(buffer, bitOffset, 0);
            if (usages.Contains(0x00850064u))
            {
                // Relative State Of Charge is explicitly percent, never a voltage curve.
                if (raw is >= 0 and <= 100 && raw >= item.LogicalMinimum && raw <= item.LogicalMaximum)
                    result = new(raw);
            }
            else result = PeripheralBatteryProtocols.HidStrength(raw, item.LogicalMinimum, item.LogicalMaximum);
        }));
        return result;
    }
}
