namespace Battree.Core;

public static class BatteryPolling
{
    public static IReadOnlyList<byte> LogitechTargets(string receiverId, IEnumerable<BatteryReading> readings)
    {
        var known = readings.Where(r => !r.IsStale &&
                (r.Source.StartsWith("Logitech", StringComparison.Ordinal) || r.Source.StartsWith("G HUB", StringComparison.Ordinal)))
            .Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (known.Contains(receiverId)) return [];
        var targets = new List<byte> { 0xFF };
        for (byte slot = 1; slot <= 6; slot++)
            if (!known.Contains($"{receiverId}/slot:{slot:X2}")) targets.Add(slot);
        return targets;
    }

    public static bool HasDirectReading(string id, IEnumerable<BatteryReading> readings)
        => readings.Any(r => !r.IsStale && r.Id.Equals(id, StringComparison.OrdinalIgnoreCase) &&
            !r.Source.StartsWith("Windows", StringComparison.Ordinal));
}
