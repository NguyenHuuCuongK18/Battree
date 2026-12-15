using System.Text.Json;
using Microsoft.Win32;
using Battree.Core;

namespace Battree.Infrastructure;

internal sealed class Settings
{
    public bool AutomaticDiscovery { get; set; } = true;
    public bool AutomaticUpdateChecks { get; set; } = true;
    public bool ShowTaskbarIndicator { get; set; } = true;
    public bool ShowFullscreenOverlay { get; set; }
    public bool DarkIndicatorText { get; set; }
    public int TaskbarOffsetDip { get; set; }
    public int FullscreenOverlayOffsetXDip { get; set; }
    public int FullscreenOverlayOffsetYDip { get; set; }
    public bool ReserveIndicatorSpace { get; set; } = true;
    public Dictionary<string, string> DeviceAliases { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    private int _pollIntervalSeconds = PollingInterval.DefaultSeconds;
    public int PollIntervalSeconds
    {
        get => _pollIntervalSeconds;
        set => _pollIntervalSeconds = PollingInterval.Normalize(value);
    }
    private static string FilePath => Path.Combine(AppLog.DataDirectory, "settings.json");
    public static Settings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
            settings.DeviceAliases = new(settings.DeviceAliases ?? new(), StringComparer.OrdinalIgnoreCase);
            return settings;
        }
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
