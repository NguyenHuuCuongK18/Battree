using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Battree.Core;

namespace Battree.Tray;

internal sealed record IndicatorItem(Rectangle Bounds, BatteryReading Reading);
internal sealed record IndicatorFrame(Bitmap Bitmap, IReadOnlyList<IndicatorItem> Items) : IDisposable
{
    public void Dispose() => Bitmap.Dispose();
}

internal static class IndicatorRenderer
{
    public static IndicatorFrame Render(IReadOnlyList<BatteryReading> readings, float scale, bool darkText = false)
    {
        scale = Math.Clamp(scale, 0.75f, 4f);
        using var font = new Font("Segoe UI", 12 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        var iconSize = (int)MathF.Round(14 * scale);
        var iconGap = (int)MathF.Round(5 * scale);
        var itemGap = (int)MathF.Round(16 * scale);
        var padding = (int)MathF.Round(4 * scale);
        var height = (int)MathF.Round(22 * scale);
        using var measureBitmap = new Bitmap(1, 1);
        using var measure = Graphics.FromImage(measureBitmap);
        var labels = readings.Select(r => r.IsStale ? "--%" : r.Value.Label).ToArray();
        var sizes = labels.Select(label => TextRenderer.MeasureText(measure, label, font, new Size(4096, 4096),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix)).ToArray();
        var width = padding * 2 + sizes.Sum(s => iconSize + iconGap + s.Width) + Math.Max(0, readings.Count - 1) * itemGap;
        var bitmap = new Bitmap(Math.Max(1, width), height, PixelFormat.Format32bppPArgb);
        var items = new List<IndicatorItem>();
        using var g = Graphics.FromImage(bitmap);
        // Nearly transparent pixels make the whole device group easy to right-click or drag.
        // The taskbar/wallpaper remains visible; there is no opaque panel behind the readings.
        g.Clear(Color.FromArgb(1, 0, 0, 0));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var x = padding;
        for (var i = 0; i < readings.Count; i++)
        {
            var reading = readings[i];
            var foreground = darkText ? Color.FromArgb(25, 25, 28) : Color.White;
            if (reading.IsStale) foreground = Color.FromArgb(160, foreground);
            var shadow = darkText ? Color.FromArgb(130, 255, 255, 255) : Color.FromArgb(170, 0, 0, 0);
            var iconTop = (height - iconSize) / 2;
            DrawDevice(g, reading.Kind, new(x, iconTop + scale, iconSize, iconSize), shadow);
            DrawDevice(g, reading.Kind, new(x, iconTop, iconSize, iconSize), foreground);
            var textTop = (height - sizes[i].Height) / 2;
            DrawLabel(g, labels[i], font, sizes[i], new(x + iconSize + iconGap, textTop), foreground, shadow, (int)Math.Max(1, MathF.Round(scale)));
            var itemWidth = iconSize + iconGap + sizes[i].Width;
            items.Add(new(new(x - padding, 0, itemWidth + padding * 2, height), reading));
            x += itemWidth + itemGap;
        }
        return new(bitmap, items);
    }

    public static void DrawDevice(Graphics graphics, DeviceKind kind, RectangleF bounds, Color color)
    {
        var state = graphics.Save();
        graphics.TranslateTransform(bounds.X, bounds.Y);
        graphics.ScaleTransform(bounds.Width / 16f, bounds.Height / 16f);
        using var brush = new SolidBrush(color);
        using var pen = new Pen(color, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var cutout = new Pen(Color.FromArgb(color.A * 3 / 4, color.R > 128 ? Color.Black : Color.White), 1.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        switch (kind)
        {
            case DeviceKind.Headphones:
                graphics.DrawArc(pen, 2, 1.5f, 12, 12, 180, 180);
                graphics.FillRectangle(brush, 1, 7, 3.5f, 7);
                graphics.FillRectangle(brush, 11.5f, 7, 3.5f, 7);
                break;
            case DeviceKind.Mouse:
                using (var body = Rounded(new(3, 0.5f, 10, 15), 5)) graphics.FillPath(brush, body);
                graphics.DrawLine(cutout, 8, 3, 8, 6);
                break;
            case DeviceKind.Earbuds:
                graphics.FillEllipse(brush, 1, 1, 5, 6); graphics.FillRectangle(brush, 3, 5, 2.5f, 9);
                graphics.FillEllipse(brush, 10, 1, 5, 6); graphics.FillRectangle(brush, 10.5f, 5, 2.5f, 9);
                break;
            case DeviceKind.Keyboard:
                using (var body = Rounded(new(0.5f, 3, 15, 10), 1.5f)) graphics.FillPath(brush, body);
                for (var key = 3; key <= 13; key += 3) { graphics.DrawLine(cutout, key, 6, key, 7); }
                graphics.DrawLine(cutout, 4, 10, 12, 10);
                break;
            case DeviceKind.Controller:
                using (var body = Rounded(new(0.5f, 3, 15, 10), 4)) graphics.FillPath(brush, body);
                graphics.DrawLine(cutout, 3, 8, 7, 8); graphics.DrawLine(cutout, 5, 6, 5, 10);
                graphics.DrawEllipse(cutout, 11, 6, 1, 1); graphics.DrawEllipse(cutout, 12, 9, 1, 1);
                break;
            default:
                using (var body = Rounded(new(0.5f, 4, 13, 9), 1.5f)) graphics.FillPath(brush, body);
                graphics.FillRectangle(brush, 14, 6, 1.5f, 5);
                graphics.DrawLine(cutout, 4, 7, 4, 10); graphics.DrawLine(cutout, 8, 7, 8, 10);
                break;
        }
        graphics.Restore(state);
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90); path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure(); return path;
    }

    private static void DrawLabel(Graphics destination, string text, Font font, Size size, Point point, Color foreground, Color shadow, int shadowOffset)
    {
        // Draw at the final pixel size using greyscale antialiasing, then convert coverage
        // to per-pixel alpha. ClearType's coloured subpixels cannot be composited on glass.
        using var mask = new Bitmap(size.Width + 2, size.Height + 2, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(mask))
        {
            g.Clear(Color.Black);
            var face = CreateFontW(-(int)MathF.Round(font.Size), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
            if (face == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            var dc = g.GetHdc(); var saved = SaveDC(dc);
            try
            {
                SelectObject(dc, face); SetBkMode(dc, 1); SetTextColor(dc, 0xFFFFFF);
                var rect = new NativeRect { Left = 0, Top = 0, Right = mask.Width, Bottom = mask.Height };
                DrawTextW(dc, text, text.Length, ref rect, 0x0020 | 0x0800);
            }
            finally { RestoreDC(dc, saved); g.ReleaseHdc(dc); DeleteObject(face); }
        }
        using var shadowImage = Tint(mask, shadow);
        using var image = Tint(mask, foreground);
        destination.DrawImageUnscaled(shadowImage, point.X, point.Y + shadowOffset);
        destination.DrawImageUnscaled(image, point);
    }

    private static unsafe Bitmap Tint(Bitmap mask, Color color)
    {
        var result = new Bitmap(mask.Width, mask.Height, PixelFormat.Format32bppPArgb);
        var source = mask.LockBits(new(0, 0, mask.Width, mask.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var target = result.LockBits(new(0, 0, result.Width, result.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            for (var y = 0; y < mask.Height; y++)
            {
                var src = (byte*)source.Scan0 + y * source.Stride;
                var dst = (byte*)target.Scan0 + y * target.Stride;
                for (var x = 0; x < mask.Width; x++)
                {
                    var alpha = src[x * 4 + 2] * color.A / 255;
                    dst[x * 4] = (byte)(color.B * alpha / 255); dst[x * 4 + 1] = (byte)(color.G * alpha / 255);
                    dst[x * 4 + 2] = (byte)(color.R * alpha / 255); dst[x * 4 + 3] = (byte)alpha;
                }
            }
        }
        finally { mask.UnlockBits(source); result.UnlockBits(target); }
        return result;
    }

    public static void SavePreview(string path)
    {
        var now = DateTimeOffset.UtcNow;
        BatteryReading[] readings = [new("headphones", "Headphones", DeviceKind.Headphones, new(30), "Preview", now),
            new("mouse", "Mouse", DeviceKind.Mouse, new(93), "Preview", now)];
        using var frame = Render(readings, 1);
        using var image = new Bitmap(428, 50, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(image)) { g.Clear(Color.FromArgb(31, 31, 31)); g.DrawImageUnscaled(frame.Bitmap, 42, (50 - frame.Bitmap.Height) / 2); }
        image.Save(path, ImageFormat.Png);
        using var transparent = Render(readings, 2);
        transparent.Bitmap.Save(Path.ChangeExtension(path, ".transparent.png"), ImageFormat.Png);
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateFontW(int h, int w, int escape, int orientation, int weight, uint italic, uint underline, uint strike, uint charset, uint precision, uint clip, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] private static extern int SaveDC(IntPtr dc);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool RestoreDC(IntPtr dc, int state);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr dc, uint color);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int DrawTextW(IntPtr dc, string text, int count, ref NativeRect rect, uint format);
}
