namespace Battree.Core;

public sealed class ReadingTracker
{
    private readonly Dictionary<string, BatteryReading> _last = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<BatteryReading> Update(IEnumerable<BatteryReading> incoming, DateTimeOffset now,
        ISet<string>? allowedIds = null)
    {
        var fresh = incoming.GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(r => Rank(r.Source)).First()).ToArray();
        foreach (var r in fresh) _last[r.Id] = r with { IsStale = false };
        var updated = fresh.Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var id in _last.Keys.ToArray())
        {
            var r = _last[id];
            if (now - r.ObservedAt > TimeSpan.FromMinutes(10) || allowedIds is not null && !allowedIds.Contains(id))
                _last.Remove(id);
            else if (!updated.Contains(id)) _last[id] = r with { IsStale = true };
        }
        return _last.Values.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id).ToArray();
    }

    internal static int Rank(string source) => source.StartsWith("G HUB", StringComparison.Ordinal) || source.StartsWith("Corsair iCUE", StringComparison.Ordinal) ? 4
        : source.StartsWith("Windows", StringComparison.Ordinal) ? 0
        : source.StartsWith("Standard HID", StringComparison.Ordinal) ? 1
        : source.StartsWith("HeadsetControl", StringComparison.Ordinal) ? 2 : 3;
}
