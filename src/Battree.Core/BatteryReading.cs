namespace Battree.Core;

public enum DeviceKind { Device, Mouse, Headphones, Earbuds, Keyboard, Controller }

public sealed record BatteryValue(int? Percent, string? Band = null, bool? Charging = null, bool Estimated = false)
{
    public string Label => Percent is { } p ? $"{(Estimated ? "≈" : "")}{p}%" : Band ?? "Unknown";
}

public sealed record BatteryReading(
    string Id, string Name, DeviceKind Kind, BatteryValue Value, string Source,
    DateTimeOffset ObservedAt, DateTimeOffset? SourceUpdatedAt = null,
    bool IsStale = false, string? PhysicalId = null);

public static class DeviceKinds
{
    public static DeviceKind FromReportedType(string name, string? reportedType) => reportedType?.ToUpperInvariant() switch
    {
        "KEYBOARD" => DeviceKind.Keyboard,
        "MOUSE" => DeviceKind.Mouse,
        "HEADSET" or "HEADPHONES" => DeviceKind.Headphones,
        "GAMEPAD" or "CONTROLLER" => DeviceKind.Controller,
        _ => Guess(name)
    };

    public static DeviceKind Guess(string name, IEnumerable<string> deviceClasses)
    {
        var kind = Guess(name);
        if (kind != DeviceKind.Device) return kind;
        var classes = deviceClasses.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (classes.Contains("Keyboard")) return DeviceKind.Keyboard;
        if (classes.Contains("Mouse")) return DeviceKind.Mouse;
        return classes.Contains("AudioEndpoint") || classes.Contains("MEDIA") ? DeviceKind.Headphones : kind;
    }

    public static DeviceKind Guess(string name)
    {
        var n = name.ToLowerInvariant();
        if (new[] { "keyboard", "azoth", "falchion", "scope", "mx keys", "mx mechanical", "pop keys", "wave keys",
            "blackwidow", "deathstalker", "joro", "pro x tkl", "pro x 60" }.Any(n.Contains)) return DeviceKind.Keyboard;
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"\bg(?:915|913|715|613|515)(?:x)?\b")) return DeviceKind.Keyboard;
        if (new[] { "earbud", "airpod", "buds", "cetra" }.Any(n.Contains)) return DeviceKind.Earbuds;
        if (new[] { "head", "arctis", "cloud", "wh-", "wf-", "g733", "g935", "g535", "g pro x", "pelta", "delta", "sony", "bose" }.Any(n.Contains)) return DeviceKind.Headphones;
        if (new[] { "mouse", "gladius", "keris", "harpe", "chakram", "spatha", "pugio", "mx master", "mx anywhere", "superlight", "g502", "g305", "g703", "g903", "g pro" }.Any(n.Contains)) return DeviceKind.Mouse;
        if (new[] { "controller", "dualsense", "xbox", "gamepad" }.Any(n.Contains)) return DeviceKind.Controller;
        return DeviceKind.Device;
    }
}
