using System.Globalization;
using System.Text.Json;

namespace Battree.Core;

public sealed record HeadsetBattery(string Name, int VendorId, int ProductId, BatteryValue Value, bool Estimated);

public static class HeadsetJsonParser
{
    public static IReadOnlyList<HeadsetBattery> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("devices", out var devices) || devices.ValueKind != JsonValueKind.Array) return [];
        var result = new List<HeadsetBattery>();
        foreach (var device in devices.EnumerateArray())
        {
            if (!device.TryGetProperty("battery", out var battery)) continue;
            var status = GetString(battery, "status");
            if (status is not ("BATTERY_AVAILABLE" or "BATTERY_CHARGING")) continue;
            if (!battery.TryGetProperty("level", out var level) || !level.TryGetInt32(out var p) || p is < 0 or > 100) continue;
            var vendor = ReadId(device, "id_vendor");
            var product = ReadId(device, "id_product");
            var name = GetString(device, "device") ?? "Wireless headset";
            // Logitech ADC-based headsets and voltage-bearing reports do not expose a true percentage.
            var estimated = battery.TryGetProperty("voltage_mv", out _) || vendor == 0x046D;
            result.Add(new(name, vendor, product, new(p, Charging: status == "BATTERY_CHARGING", Estimated: estimated), estimated));
        }
        return result;
    }

    private static string? GetString(JsonElement value, string property) => value.TryGetProperty(property, out var field)
        && field.ValueKind == JsonValueKind.String ? field.GetString() : null;
    private static int ReadId(JsonElement device, string property)
    {
        if (!device.TryGetProperty(property, out var field)) return 0;
        if (field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var n)) return n;
        var text = field.ValueKind == JsonValueKind.String ? field.GetString() : null;
        if (text is null) return 0;
        return int.TryParse(text.Replace("0x", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber,
            CultureInfo.InvariantCulture, out var hex) ? hex : 0;
    }
}
