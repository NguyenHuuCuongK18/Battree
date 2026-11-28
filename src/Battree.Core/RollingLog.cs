using System.Text;

namespace Battree.Core;

public sealed class RollingLog(string path, int maximumBytes = 512 * 1024)
{
    private readonly object _gate = new();
    public void Write(string entry)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            // Bound even a pathological exception/driver message before encoding it.
            var limit = Math.Min(8192, maximumBytes / 4);
            if (entry.Length > limit) entry = entry[..(limit - 1)] + "…";
            var bytes = Encoding.UTF8.GetBytes(entry);
            if (File.Exists(path) && new FileInfo(path).Length + bytes.Length > maximumBytes)
            {
                File.Move(path, path + ".1", true);
                if (new FileInfo(path + ".1").Length > maximumBytes)
                    File.WriteAllText(path + ".1", "Previous oversized log removed during rotation.\n");
            }
            using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            stream.Write(bytes);
        }
    }
    public void Clear()
    {
        lock (_gate)
        {
            if (File.Exists(path)) File.WriteAllText(path, "");
            File.Delete(path + ".1");
        }
    }
}

public sealed class RepeatLogFilter
{
    private readonly Dictionary<string, (DateTimeOffset Last, int Suppressed)> _entries = new();
    public bool ShouldWrite(string message, DateTimeOffset now, out int suppressed)
    {
        suppressed = 0;
        if (_entries.TryGetValue(message, out var previous))
        {
            if (now >= previous.Last && now - previous.Last < TimeSpan.FromMinutes(15))
            {
                _entries[message] = (previous.Last, Math.Min(int.MaxValue - 1, previous.Suppressed) + 1);
                return false;
            }
            suppressed = previous.Suppressed;
        }
        else if (_entries.Count >= 256) _entries.Remove(_entries.MinBy(e => e.Value.Last).Key);
        _entries[message] = (now, 0);
        return true;
    }
    public void Clear() => _entries.Clear();
}
