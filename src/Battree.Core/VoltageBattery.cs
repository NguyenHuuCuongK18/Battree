namespace Battree.Core;

public static class VoltageBattery
{
    // Fallback only. An explicitly labelled estimate; firmware/vendor models can differ.
    private static readonly (int Millivolts, int Percent)[] Curve =
    [(3500, 0), (3579, 2), (3646, 5), (3671, 10), (3717, 20), (3751, 30),
     (3778, 40), (3811, 50), (3859, 60), (3922, 70), (3989, 80), (4067, 90), (4186, 100)];

    public static BatteryValue? ParseLogitech(ReadOnlySpan<byte> payload, out int millivolts)
    {
        millivolts = payload.Length >= 3 ? payload[0] << 8 | payload[1] : 0;
        if (payload.Length < 3 || millivolts is < 3000 or > 4500) return null;
        var flags = payload[2];
        // Bit 7 marks externally supplied voltage; the low 3 bits describe charge state.
        var externallyPowered = (flags & 0x80) != 0;
        var status = flags & 7;
        bool? charging = externallyPowered ? status == 0 ? true : status is 1 or 2 ? false : null : false;
        // USB charging raises terminal voltage. Never translate that into a false 100% reading.
        if (externallyPowered) return new(null, status == 1 ? "Full" : status == 0 ? "Charging" : "Unknown", charging, true);
        return new(Interpolate(millivolts, Curve), Charging: charging, Estimated: true);
    }

    public static int Interpolate(int millivolts, IReadOnlyList<(int Millivolts, int Percent)> curve)
    {
        if (curve.Count == 0) throw new ArgumentException("A voltage curve is required.", nameof(curve));
        if (millivolts <= curve[0].Millivolts) return curve[0].Percent;
        for (var i = 1; i < curve.Count; i++)
        {
            var left = curve[i - 1]; var right = curve[i];
            if (millivolts > right.Millivolts) continue;
            if (right.Millivolts == left.Millivolts) return right.Percent;
            return Math.Clamp((int)Math.Round(left.Percent + (double)(millivolts - left.Millivolts) *
                (right.Percent - left.Percent) / (right.Millivolts - left.Millivolts)), 0, 100);
        }
        return curve[^1].Percent;
    }
}
