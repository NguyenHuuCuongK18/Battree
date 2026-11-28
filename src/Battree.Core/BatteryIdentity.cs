namespace Battree.Core;

public static class BatteryIdentity
{
    public static string? FromUsbSerial(int vendor, string? serial)
    {
        var value = serial?.Trim().TrimEnd('\0').Trim().ToUpperInvariant();
        return value is { Length: >= 4 and <= 128 } && value.Distinct().Count() > 1 &&
            value is not "12345678" and not "123456789" and not "UNKNOWN" and not "DEFAULT"
            ? $"usb-serial:{vendor:X4}:{value}" : null;
    }

    public static string CanonicalId(BatteryReading reading, IReadOnlyDictionary<string, string> aliases)
    {
        var id = reading.PhysicalId is { Length: > 0 } physical ? "physical:" + physical : reading.Id;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (seen.Add(id) && aliases.TryGetValue(id, out var next) && !string.IsNullOrWhiteSpace(next)) id = next;
        // Corrupt/cyclic settings must not make a battery disappear.
        return id;
    }

    public static IReadOnlyList<BatteryReading> Merge(IEnumerable<BatteryReading> readings, IReadOnlyDictionary<string, string> aliases)
        => readings.GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(r => r.IsStale).ThenByDescending(r => ReadingTracker.Rank(r.Source)).ThenByDescending(r => r.ObservedAt).First())
            .GroupBy(r => CanonicalId(r, aliases), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(r => r.IsStale).ThenByDescending(r => ReadingTracker.Rank(r.Source))
                .ThenByDescending(r => r.ObservedAt).First() with { Id = g.Key })
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id).ToArray();

    public static string? ResolveBluetooth(string? instanceId, ulong address,
        IEnumerable<(string InstanceId, string Identity, bool HasBattery)> nodes)
    {
        var candidates = nodes.ToArray();
        var exact = candidates.Where(n => n.InstanceId.Equals(instanceId, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (exact.Select(n => n.Identity).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() is [var identity]) return identity;
        if (address == 0) return null;
        var remote = candidates.Where(n => n.InstanceId.Contains($"DEV_{address:X12}", StringComparison.OrdinalIgnoreCase)).ToArray();
        var battery = remote.Where(n => n.HasBattery).Select(n => n.Identity).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (battery is [var batteryIdentity]) return batteryIdentity;
        return remote.Select(n => n.Identity).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() is [var remoteIdentity] ? remoteIdentity : null;
    }
}
