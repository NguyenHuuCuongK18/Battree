using Battree.Core;

namespace Battree.Infrastructure;

internal static class AppLog
{
    private static readonly object Gate = new();
    public static string DataDirectory { get; } = Environment.GetEnvironmentVariable("BATTREE_DATA_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Battree");
    public static string FilePath => Path.Combine(DataDirectory, "Battree.log");
    private static readonly RollingLog Log = new(FilePath);
    private static readonly RepeatLogFilter Repeats = new();

    public static void Write(string message, Exception? error = null)
    {
        try
        {
            lock (Gate)
            {
                var detail = message + (error is null ? "" : $" [{error.GetType().Name}] {error.Message}");
                if (detail.Length > 4096) detail = detail[..4096];
                var suppressed = 0;
                var tracing = Environment.GetEnvironmentVariable("BATTREE_TRACE_HID") == "1" || Environment.GetEnvironmentVariable("BATTREE_TRACE_INDICATOR") == "1";
                if (!tracing && !Repeats.ShouldWrite(detail, DateTimeOffset.UtcNow, out suppressed)) return;
                Log.Write($"{DateTimeOffset.Now:O} {detail}{(suppressed > 0 ? $" ({suppressed} repeats suppressed)" : "")}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void Clear()
    {
        lock (Gate) { Log.Clear(); Repeats.Clear(); }
    }
}
