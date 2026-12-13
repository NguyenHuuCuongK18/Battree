namespace Battree.Core;

public static class VendorBatteryProfiles
{
    // OpenRazer's keyboard battery allowlist. Interface numbers are USB interfaces, not report IDs.
    public static (byte Transaction, byte Interface)? RazerKeyboard(int product) => product switch
    {
        0x025A => (0x3F, 2), // BlackWidow V3 Pro, cable
        0x025C or 0x0290 or 0x0296 or 0x02D2 or 0x02D5 => (0x9F, 2), // receivers
        0x0271 or 0x02BA => (0x9F, 3), // BlackWidow V3/V4 Mini receivers
        0x0258 or 0x0292 or 0x0298 or 0x02B9 or 0x02CD or 0x02D4 or 0x02D7 => (0x1F, 3),
        _ => null
    };

    public static IReadOnlyList<(byte Route, DeviceKind Kind, string Suffix)> CorsairChannels(int product) => product switch
    {
        0x1BA6 => [(9, DeviceKind.Mouse, "/mouse"), (10, DeviceKind.Keyboard, "/keyboard")],
        0x1B62 => [(10, DeviceKind.Keyboard, "")], // K57 receiver
        0x2B07 => [(9, DeviceKind.Keyboard, "")], // K65 Plus receiver uses child 1
        0x1B6E or 0x1BB6 or 0x1BAB or 0x2B02 or 0x2B10 or 0x2B11 or 0x2B23
            => [(8, DeviceKind.Keyboard, "")], // K57, K70 Pro Mini, K100 Air, K70 Core TKL, K65 Plus cables
        0x1B66 or 0x1B81 or 0x1B7F or 0x1B65 => [(9, DeviceKind.Mouse, "")],
        0x1B4C or 0x1B80 or 0x1B7E or 0x1B5E => [(8, DeviceKind.Mouse, "")],
        _ => []
    };
}
