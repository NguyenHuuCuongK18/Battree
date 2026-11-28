using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Battree.Core;

namespace Battree.Tray;

internal static class IconRenderer
{
    private static readonly Color Badge = Color.FromArgb(20, 24, 32);
    public static Icon SolidDevice(DeviceKind kind, int size)
    {
        using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            IndicatorRenderer.DrawDevice(g, kind, new(1, 1, size - 2, size - 2), Color.White);
        }
        return ToIcon(bitmap);
    }
    public static Color Foreground => Color.FromArgb(247, 249, 252);

    public static int TraySize
    {
        get
        {
            var taskbar = FindWindowW("Shell_TrayWnd", null);
            var dpi = taskbar == IntPtr.Zero ? 96U : GetDpiForWindow(taskbar);
            return Math.Clamp(GetSystemMetricsForDpi(49, dpi == 0 ? 96U : dpi), 16, 128);
        }
    }

    public static Icon Percentage(BatteryReading reading, int size, bool highContrast = true)
    {
        var color = reading.IsStale ? Color.FromArgb(188, 194, 205) : reading.Value.Charging == true ? Color.FromArgb(131, 225, 200)
            : reading.Value.Percent is <= 10 ? Color.FromArgb(255, 173, 173)
            : reading.Value.Percent is <= 20 ? Color.FromArgb(255, 209, 106) : Foreground;
        var text = reading.IsStale ? "-" : reading.Value.Percent is { } p ? (reading.Value.Estimated ? "~" : "") + p.ToString()
            : reading.Value.Band switch { "Critical" => "!", "Low" => "L", "Medium" => "M", "Good" => "G", "Full" => "F", "Charging" => "+", _ => "?" };
        using var bitmap = Canvas(size, out var g);
        using (g)
        {
            PaintBackground(g, size, highContrast);
            // Rasterize text at the actual taskbar resolution, without scaling or colour fringes.
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            using var font = FitFont(g, text, size);
            if (highContrast)
                DrawPixelText(g, text, font, size, color);
            else
            {
                using var path = new GraphicsPath();
                using var format = new StringFormat(StringFormat.GenericTypographic);
                path.AddString(text, font.FontFamily, (int)font.Style, font.Size, Point.Empty, format);
                var bounds = path.GetBounds();
                using var position = new Matrix();
                position.Translate(MathF.Round((size - bounds.Width) / 2 - bounds.Left), MathF.Round((size - bounds.Height) / 2 - bounds.Top));
                path.Transform(position);
                using var outline = new Pen(Badge, Math.Max(2, size / 10f)) { LineJoin = LineJoin.Round };
                using var brush = new SolidBrush(color);
                g.DrawPath(outline, path); g.FillPath(brush, path);
            }
        }
        if (highContrast) FinishBadge(bitmap);
        return ToIcon(bitmap);
    }

    public static Icon Symbol(DeviceKind kind, int size, bool stale = false, bool highContrast = true)
    {
        using var bitmap = Canvas(size, out var g);
        using (g)
        {
            PaintBackground(g, size, highContrast);
            g.ScaleTransform(size / 32f, size / 32f);
            using var pen = new Pen(stale ? Color.FromArgb(188, 194, 205) : Foreground, 2.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            if (!highContrast)
            {
                using var outline = new Pen(Badge, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                DrawSymbol(g, kind, outline);
            }
            DrawSymbol(g, kind, pen);
        }
        if (highContrast) FinishBadge(bitmap);
        return ToIcon(bitmap);
    }

    private static void DrawSymbol(Graphics g, DeviceKind kind, Pen pen)
    {
            switch (kind)
            {
                case DeviceKind.Headphones:
                    g.DrawArc(pen, 5, 4, 22, 23, 180, 180);
                    g.DrawLine(pen, 5, 16, 5, 25); g.DrawLine(pen, 27, 16, 27, 25);
                    Rounded(g, pen, new(5, 17, 6, 11), 2); Rounded(g, pen, new(21, 17, 6, 11), 2);
                    break;
                case DeviceKind.Earbuds:
                    g.DrawEllipse(pen, 3, 5, 9, 9); g.DrawLine(pen, 10, 12, 10, 27);
                    g.DrawEllipse(pen, 20, 5, 9, 9); g.DrawLine(pen, 22, 12, 22, 27); break;
                case DeviceKind.Mouse:
                    Rounded(g, pen, new(7, 3, 18, 26), 9); g.DrawLine(pen, 16, 4, 16, 11); break;
                case DeviceKind.Keyboard:
                    Rounded(g, pen, new(2, 8, 28, 17), 3);
                    for (var x = 7; x <= 25; x += 6) { g.DrawLine(pen, x, 13, x + 1, 13); g.DrawLine(pen, x, 18, x + 1, 18); }
                    g.DrawLine(pen, 11, 22, 22, 22); break;
                case DeviceKind.Controller:
                    Rounded(g, pen, new(3, 8, 26, 18), 6); g.DrawLine(pen, 8, 16, 16, 16); g.DrawLine(pen, 12, 12, 12, 20);
                    g.DrawEllipse(pen, 21, 13, 2, 2); g.DrawEllipse(pen, 24, 18, 2, 2); break;
                default:
                    Rounded(g, pen, new(3, 9, 24, 15), 3); g.DrawLine(pen, 30, 14, 30, 19);
                    g.DrawLine(pen, 8, 14, 8, 19); g.DrawLine(pen, 13, 14, 13, 19); g.DrawLine(pen, 18, 14, 18, 19); break;
            }
    }

    private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
        TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;

    private static Font FitFont(Graphics g, string text, int size)
    {
        // Bahnschrift is a Windows system font; its condensed face keeps 100 readable.
        for (var pixels = size * 1.05f; pixels >= 5; pixels -= 0.5f)
        {
            var font = new Font("Bahnschrift Condensed", pixels, FontStyle.Bold, GraphicsUnit.Pixel);
            var measured = TextRenderer.MeasureText(g, text, font, new Size(1000, 1000),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            // Font line height includes unused ascender/descender space around numerical glyphs.
            if (measured.Width <= size - 2 && measured.Height <= size * 1.35f) return font;
            font.Dispose();
        }
        return new Font("Segoe UI", 5, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    private static void PaintBackground(Graphics g, int size, bool highContrast)
    {
        if (!highContrast) return;
        g.Clear(Badge);
        using var border = new Pen(Color.FromArgb(105, 115, 132));
        g.DrawRectangle(border, 0, 0, size - 1, size - 1);
    }

    private static void DrawPixelText(Graphics g, string text, Font font, int size, Color color)
    {
        // Explicit GDI quality avoids ClearType RGB fringes in an ARGB notification icon.
        var face = CreateFontW(-(int)MathF.Round(font.Size), 0, 0, 0, 700, 0, 0, 0, 1, 0, 0,
            3 /* NONANTIALIASED_QUALITY */, 0, font.Name);
        if (face == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        var dc = g.GetHdc();
        var saved = SaveDC(dc);
        try
        {
            SelectObject(dc, face); SetBkMode(dc, 1);
            SetTextColor(dc, (uint)(color.R | color.G << 8 | color.B << 16));
            var rect = new NativeRect { Left = 1, Top = 0, Right = size - 1, Bottom = size };
            DrawTextW(dc, text, text.Length, ref rect, 0x0001 | 0x0004 | 0x0020 | 0x0800);
        }
        finally { RestoreDC(dc, saved); g.ReleaseHdc(dc); DeleteObject(face); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    private static unsafe void FinishBadge(Bitmap bitmap)
    {
        // GDI's text renderer ignores alpha. Restore opaque pixels for reliable desktop compositing.
        var data = bitmap.LockBits(new(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < bitmap.Height; y++)
            {
                var row = (byte*)data.Scan0 + y * data.Stride;
                for (var x = 0; x < bitmap.Width; x++) row[x * 4 + 3] = 255;
            }
        }
        finally { bitmap.UnlockBits(data); }
        bitmap.SetPixel(0, 0, Color.Transparent); bitmap.SetPixel(bitmap.Width - 1, 0, Color.Transparent);
        bitmap.SetPixel(0, bitmap.Height - 1, Color.Transparent); bitmap.SetPixel(bitmap.Width - 1, bitmap.Height - 1, Color.Transparent);
    }

    private static Bitmap Canvas(int size, out Graphics graphics)
    {
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.Clear(Color.Transparent);
        return bitmap;
    }

    private static void Rounded(Graphics g, Pen pen, RectangleF r, float radius)
    {
        var d = radius * 2;
        using var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90); path.CloseFigure();
        g.DrawPath(pen, path);
    }

    private static Icon ToIcon(Bitmap bitmap)
    {
        var handle = bitmap.GetHicon();
        try { using var borrowed = Icon.FromHandle(handle); return (Icon)borrowed.Clone(); }
        finally { DestroyIcon(handle); }
    }

    public static void SavePreview(string path)
    {
        using var bitmap = new Bitmap(900, 450);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.FromArgb(32, 32, 32));
        using var font = new Font("Segoe UI", 10);
        g.DrawString("Battree · native-size rendering on a light/transparent-taskbar background", font, Brushes.White, 18, 15);
        g.DrawString("Solid badges (default)                      Transparent + outline                         Enlarged pixel view", font, Brushes.LightGray, 160, 46);
        var values = new[] { 30, 99, 100, 15, 0 };
        for (var row = 0; row < 4; row++)
        {
            var size = new[] { 16, 20, 24, 32 }[row];
            var top = 76 + row * 88;
            g.DrawString($"{size}px · {size * 100 / 16}% DPI", font, Brushes.White, 18, top + 14);
            foreach (var contrast in new[] { true, false })
            {
                var left = contrast ? 160 : 375;
                using var background = new LinearGradientBrush(new Rectangle(left - 8, top, 200, 64), Color.FromArgb(247, 245, 240), Color.FromArgb(72, 157, 182), 0f);
                g.FillRectangle(background, left - 8, top, 200, 64);
                for (var i = 0; i < values.Length; i++)
                {
                    var r = new BatteryReading("preview", "Preview", DeviceKind.Mouse, new(values[i]), "Preview", DateTimeOffset.UtcNow);
                    using var percent = Percentage(r, size, contrast);
                    g.DrawIcon(percent, new Rectangle(left + i * 36, top + (64 - size) / 2, size, size));
                    if (contrast && size is 16 or 24)
                    {
                        using var pixels = percent.ToBitmap();
                        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                        var scale = size == 16 ? 3 : 2;
                        g.DrawImage(pixels, new Rectangle(590 + i * 56, top, size * scale, size * scale), 0, 0, size, size, GraphicsUnit.Pixel);
                        g.InterpolationMode = InterpolationMode.Default; g.PixelOffsetMode = PixelOffsetMode.Default;
                    }
                }
            }
        }
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowW(string className, string? windowName);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateFontW(int height, int width, int escape, int orientation, int weight, uint italic, uint underline, uint strike, uint charset, uint precision, uint clip, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] private static extern int SaveDC(IntPtr dc);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool RestoreDC(IntPtr dc, int state);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr dc, uint color);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int DrawTextW(IntPtr dc, string text, int count, ref NativeRect rect, uint format);
}
