using System.Text.Json;
using Microsoft.Win32;
using Battree.Core;

namespace Battree.Infrastructure;

internal sealed class Settings
{
    public bool AutomaticDiscovery { get; set; } = true;
    public bool AutomaticUpdateChecks { get; set; } = true;
    public bool ShowTaskbarIndicator { get; set; } = true;
    public bool DarkIndicatorText { get; set; }
    public int TaskbarOffsetDip { get; set; }
    private int _pollIntervalSeconds = PollingInterval.DefaultSeconds;
    public int PollIntervalSeconds
    {
        get => _pollIntervalSeconds;
        set => _pollIntervalSeconds = PollingInterval.Normalize(value);
    }
    private static string FilePath => Path.Combine(AppLog.DataDirectory, "settings.json");
    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { return new(); }
    }
    public void Save()
    {
        Directory.CreateDirectory(AppLog.DataDirectory);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, FilePath, true);
    }
}

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Battree") is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Battree", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("Battree", false);
        }
    }
}
