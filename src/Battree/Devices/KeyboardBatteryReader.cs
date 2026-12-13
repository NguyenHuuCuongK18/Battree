using Battree.Core;

namespace Battree.Devices;

internal static class KeyboardBatteryReader
{
    private static KeyboardBatteryProtocol? Protocol(HidEndpoint e)
        => KeyboardBatteryProtocols.Identify(e.Device.VendorID, e.Device.ProductID, e.Name, e.Usages);

    public static bool Supports(HidEndpoint e)
    {
        var protocol = Protocol(e);
        return protocol is not null && e.FeatureLength == 65 &&
            e.Descriptor.FeatureReports.Any(r => r.ReportID == 0 && r.Length == 65);
    }

    public static IEnumerable<BatteryReading> Read(HidEndpoint e, CancellationToken ct)
    {
        if (!Supports(e)) yield break;
        switch (Protocol(e))
        {
            case KeyboardBatteryProtocol.DareuKeyboard:
            case KeyboardBatteryProtocol.DareuReceiver:
            {
                using var feature = new HidFeatures(e);
                var receiver = Protocol(e) == KeyboardBatteryProtocol.DareuReceiver;
                IReadOnlyList<byte> targets = [0];
                if (receiver)
                {
                    var connections = Query(feature, KeyboardBatteryProtocols.DareuConnectionsRequest(),
                        r => KeyboardBatteryProtocols.IsDareuReply(r, 0, 0, 0xA0), ct);
                    if (connections is null) yield break;
                    targets = KeyboardBatteryProtocols.DareuKeyboardTargets(connections);
                }
                foreach (var target in targets)
                {
                    var response = Query(feature, KeyboardBatteryProtocols.DareuBatteryRequest(target),
                        r => KeyboardBatteryProtocols.DareuBattery(r, target) is not null, ct);
                    if (response is null) continue;
                    var id = receiver ? $"{e.Identity}/slot:{target >> 4:X2}" : e.Identity;
                    yield return Reading(id, receiver ? $"DAREU EK75 · device {target >> 4}" : e.Name,
                        KeyboardBatteryProtocols.DareuBattery(response, target)!, "DAREU EK75 keyboard battery",
                        receiver ? null : e.BatterySerialKey);
                }
                break;
            }
            case KeyboardBatteryProtocol.AkkoReceiver:
            {
                using var feature = new HidFeatures(e);
                ct.ThrowIfCancellationRequested();
                if (!feature.Set(KeyboardBatteryProtocols.AkkoVersionRequest())) yield break;
                var online = false;
                // The RF round trip is about 220 ms. FC retrieves the reply, never a mode change.
                for (var attempt = 0; attempt < 8; attempt++)
                {
                    Delay(50, ct);
                    if (!feature.Set(KeyboardBatteryProtocols.AkkoCachedResponseRequest())) yield break;
                    var version = new byte[65];
                    if (!feature.Get(version)) yield break;
                    if (!KeyboardBatteryProtocols.IsAkkoVersionReply(version)) continue;
                    online = true;
                    break;
                }
                if (!online) yield break;
                var response = Query(feature, KeyboardBatteryProtocols.AkkoStatusRequest(),
                    r => KeyboardBatteryProtocols.AkkoBattery(r) is not null, ct);
                if (response is not null)
                    yield return Reading(e.Identity, e.Name, KeyboardBatteryProtocols.AkkoBattery(response)!,
                        "Akko / MonsGeek keyboard receiver (cached telemetry)");
                break;
            }
        }
    }

    private static byte[]? Query(HidFeatures feature, byte[] request, Func<byte[], bool> matches, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!feature.Set(request)) return null;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            Delay(10, ct);
            var response = new byte[65];
            if (!feature.Get(response)) return null;
            if (matches(response)) return response;
        }
        return null;
    }

    private static void Delay(int milliseconds, CancellationToken ct)
    {
        if (ct.WaitHandle.WaitOne(milliseconds)) ct.ThrowIfCancellationRequested();
    }

    private static BatteryReading Reading(string id, string name, BatteryValue value, string source, string? physicalId = null)
        => new(id, name, DeviceKind.Keyboard, value, source, DateTimeOffset.UtcNow, PhysicalId: physicalId);
}
