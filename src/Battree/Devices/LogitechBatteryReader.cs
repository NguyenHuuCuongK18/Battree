using System.Text;
using Battree.Core;
using Battree.Infrastructure;

namespace Battree.Devices;

internal sealed class LogitechBatteryReader
{
    private sealed record Features(byte Battery, bool Unified, bool Percentage, bool Voltage, string Name, DeviceKind Kind);
    private readonly Dictionary<string, Features> _features = new(StringComparer.OrdinalIgnoreCase);
    private byte _software = 8;

    public void ResetDiscovery() => _features.Clear();

    public static bool Supports(HidEndpoint endpoint) => endpoint.Device.VendorID == 0x046D &&
        endpoint.InputLength >= 7 && endpoint.OutputLength >= 7 &&
        endpoint.Usages.Any(u => u is 0xFF000001 or 0xFF000002 or 0xFF430202);

    public IEnumerable<BatteryReading> Read(HidEndpoint endpoint, CancellationToken cancellationToken)
    {
        using var channel = new HidChannel(endpoint);
        // Most receivers route slot 1; Unifying/Bolt can have six. Direct USB/Bluetooth uses FF.
        byte[] targets = [0xFF, 1, 2, 3, 4, 5, 6];
        foreach (var target in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = $"{endpoint.Identity}/slot:{target:X2}";
            var identity = target == 0xFF ? endpoint.Identity : key;
            var cached = _features.TryGetValue(key, out var features);
            if (!cached)
            {
                var unified = FindFeature(channel, endpoint, target, 0x1004, cancellationToken);
                if (unified is null) continue; // no target / sleeping device / HID++ 1.0
                var isUnified = unified.Value != 0;
                var battery = isUnified ? unified : FindFeature(channel, endpoint, target, 0x1000, cancellationToken);
                var isVoltage = false;
                if (battery == 0)
                {
                    battery = FindFeature(channel, endpoint, target, 0x1001, cancellationToken);
                    isVoltage = battery is > 0;
                }
                if (battery is null or 0) continue;
                var percent = true;
                if (isUnified)
                {
                    var capabilities = Request(channel, endpoint, target, battery.Value, 0, [], cancellationToken);
                    if (capabilities is null || capabilities.Length < 7) continue;
                    // Unified Battery getCapabilities: supported levels, flags (bit 1 = state of charge).
                    percent = (capabilities[5] & 2) != 0;
                }
                var (name, kind) = ReadName(channel, endpoint, target, cancellationToken);
                features = new(battery.Value, isUnified, percent, isVoltage, name, kind);
                _features[key] = features;
            }
            var response = Request(channel, endpoint, target, features!.Battery, features.Unified ? (byte)1 : (byte)0,
                [], cancellationToken);
            if (response is null)
            {
                // Resolve indices again on the next round after receiver re-pairing/firmware change.
                _features.Remove(key);
                continue;
            }
            var payload = response.AsSpan(4);
            var value = features.Voltage ? VoltageBattery.ParseLogitech(payload, out _)
                : features.Unified ? BatteryParsers.LogitechUnified(payload, features.Percentage) : BatteryParsers.LogitechStatus(payload);
            if (value is null) continue;
            yield return new(identity, features.Name, features.Kind, value,
                features.Voltage ? "Logitech HID++ voltage (estimated)" : features.Unified ? "Logitech HID++ Unified Battery"
                    : "Logitech HID++ Battery Status", DateTimeOffset.UtcNow);
            // Direct devices must not also be probed as receiver slots.
            if (target == 0xFF) yield break;
        }
    }

    private byte? FindFeature(HidChannel channel, HidEndpoint endpoint, byte target, ushort feature, CancellationToken ct)
        => Request(channel, endpoint, target, 0, 0, [(byte)(feature >> 8), (byte)feature], ct) is { Length: >= 7 } r
            ? r[4] : null;

    private byte[]? Request(HidChannel channel, HidEndpoint endpoint, byte target, byte feature, byte function,
        byte[] parameters, CancellationToken ct)
    {
        // Rotate software IDs; distinguish our response from G HUB and unsolicited notifications.
        _software = (byte)(_software == 15 ? 8 : _software + 1);
        var functionAndSoftware = (byte)((function << 4) | _software);
        var request = new byte[endpoint.OutputLength >= 20 ? 20 : 7];
        request[0] = request.Length == 20 ? (byte)0x11 : (byte)0x10;
        request[1] = target;
        request[2] = feature;
        request[3] = functionAndSoftware;
        parameters.CopyTo(request, 4);
        return channel.Exchange(request, r => BatteryParsers.IsHidReply(r, target, feature, functionAndSoftware),
            r => BatteryParsers.IsHidError(r, target, feature, functionAndSoftware), ct, target == 0xFF ? 300 : 1500);
    }

    private (string, DeviceKind) ReadName(HidChannel channel, HidEndpoint endpoint, byte target, CancellationToken ct)
    {
        var index = FindFeature(channel, endpoint, target, 5, ct);
        var name = endpoint.Name;
        var kind = DeviceKinds.Guess(name);
        if (index is null or 0) return ($"{name}{(target == 0xFF ? "" : $" · device {target}")}", kind);
        var length = Request(channel, endpoint, target, index.Value, 0, [], ct);
        if (length is { Length: >= 7 } && length[4] is > 0 and <= 128)
        {
            var bytes = new List<byte>();
            while (bytes.Count < length[4])
            {
                var part = Request(channel, endpoint, target, index.Value, 1, [(byte)bytes.Count], ct);
                if (part is null || part.Length <= 4) break;
                bytes.AddRange(part.Skip(4).Take(length[4] - bytes.Count));
            }
            if (bytes.Count == length[4]) name = Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\0');
        }
        var type = Request(channel, endpoint, target, index.Value, 2, [], ct);
        kind = type is { Length: >= 7 } ? type[4] switch
        {
            0 or 1 => DeviceKind.Keyboard, 3 or 4 or 5 => DeviceKind.Mouse,
            7 => DeviceKind.Controller, 8 or 9 => DeviceKind.Headphones, _ => DeviceKinds.Guess(name)
        } : DeviceKinds.Guess(name);
        return (name, kind);
    }
}
