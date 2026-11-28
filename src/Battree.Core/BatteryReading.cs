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
    public static DeviceKind Guess(string name)
    {
        var n = name.ToLowerInvariant();
        if (new[] { "earbud", "airpod", "buds", "cetra" }.Any(n.Contains)) return DeviceKind.Earbuds;
        if (new[] { "head", "arctis", "cloud", "wh-", "wf-", "g733", "g935", "g535", "g pro x", "pelta", "delta", "sony", "bose" }.Any(n.Contains)) return DeviceKind.Headphones;
        if (new[] { "keyboard", "azoth", "falchion", "scope", "mx keys" }.Any(n.Contains)) return DeviceKind.Keyboard;
        if (new[] { "mouse", "gladius", "keris", "harpe", "chakram", "spatha", "pugio", "mx master", "mx anywhere", "superlight", "g502", "g305", "g703", "g903", "g pro" }.Any(n.Contains)) return DeviceKind.Mouse;
        if (new[] { "controller", "dualsense", "xbox", "gamepad" }.Any(n.Contains)) return DeviceKind.Controller;
        return DeviceKind.Device;
    }
}
