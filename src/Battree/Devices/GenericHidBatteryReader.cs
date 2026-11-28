using Battree.Core;
using HidSharp.Reports;

namespace Battree.Devices;

internal static class GenericHidBatteryReader
{
    public static bool Supports(HidEndpoint e) => e.Descriptor.Reports.Any(StandardHidBattery.Supports);
    public static IEnumerable<BatteryReading> Read(HidEndpoint e, CancellationToken ct)
    {
        using var handle = new HidFeatures(e);
        foreach (var report in e.Descriptor.Reports.Where(StandardHidBattery.Supports)
            .OrderBy(r => r.ReportType == ReportType.Feature ? 0 : 1))
        {
            ct.ThrowIfCancellationRequested();
            var bytes = new byte[Math.Max(report.Length, report.ReportType == ReportType.Feature ? e.FeatureLength : e.InputLength)];
            bytes[0] = report.ReportID;
            // These control reads query current status; there is no vendor command or passive input capture.
            if (!(report.ReportType == ReportType.Feature ? handle.Get(bytes) : handle.GetInput(bytes))) continue;
            if (StandardHidBattery.Parse(report, bytes) is not { } value) continue;
            var kind = DeviceKinds.Guess(e.Name);
            if (kind == DeviceKind.Device) kind = e.Usages.Contains(0x00010002u) ? DeviceKind.Mouse
                : e.Usages.Contains(0x00010006u) ? DeviceKind.Keyboard : kind;
            yield return new(e.Identity, e.Name, kind, value, "Standard HID battery field", DateTimeOffset.UtcNow, PhysicalId: e.BatterySerialKey);
            yield break;
        }
    }
}
