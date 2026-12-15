using System.Runtime.InteropServices;
using System.Text;
using Battree.Core;
using Battree.Infrastructure;

namespace Battree.Tray;

// One transparent, non-activating surface keeps each device and its percentage atomic.
// An optional shell appbar reserves a row above Explorer without changing its internals.
internal sealed class TaskbarIndicator : Form
{
    private readonly Settings _settings;
    private readonly AppBarReservation _reservation = new();
    private readonly bool _persistPosition;
    private readonly System.Windows.Forms.Timer _positionTimer = new() { Interval = 1000 };
    private readonly ToolTip _tooltip = new() { ShowAlways = true, InitialDelay = 350, AutoPopDelay = 12000 };
    private IReadOnlyList<BatteryReading> _readings = [];
    private IndicatorFrame? _frame;
    private float _scale = 1;
    private string? _hovered;
    private Point? _dragStart;
    private int _dragLeft;
    private int _dragTop;
    private bool _draggingFullscreenOverlay;
    private bool _dragged;
    private bool _renderDirty = true;
    public event Action? VisibilityUpdated;

    public TaskbarIndicator(Settings settings, ContextMenuStrip menu, bool persistPosition = true)
    {
        _settings = settings;
        _persistPosition = persistPosition;
        ContextMenuStrip = menu;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AccessibleName = "Battree battery indicators";
        Text = "Battree battery indicators";
        _positionTimer.Tick += (_, _) => UpdatePosition();
        _positionTimer.Start();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00080000 /* WS_EX_LAYERED */ | 0x00000080 /* TOOLWINDOW */ | 0x08000000 /* NOACTIVATE */;
            return cp;
        }
    }

    public void SetReadings(IReadOnlyList<BatteryReading> readings)
    {
        _readings = readings;
        _renderDirty = true;
        UpdatePosition();
    }

    public void RefreshAppearance()
    {
        _renderDirty = true;
        UpdatePosition();
    }

    public void ResetPosition()
    {
        _settings.TaskbarOffsetDip = 0;
        _settings.FullscreenOverlayOffsetXDip = 0;
        _settings.FullscreenOverlayOffsetYDip = 0;
        if (_persistPosition) _settings.Save();
        UpdatePosition();
    }

    private void UpdatePosition()
    {
        if (IsDisposed || _dragStart is not null) return;
        var taskbar = FindWindowW("Shell_TrayWnd", null);
        if (_readings.Count == 0 || !_settings.ShowTaskbarIndicator && !_settings.ShowFullscreenOverlay)
        { _reservation.Release(); SetIndicatorVisible(false); return; }
        var foreground = GetForegroundWindow();
        var foregroundScreen = foreground == IntPtr.Zero ? Rectangle.Empty : Screen.FromHandle(foreground).Bounds;
        if (foregroundScreen != Rectangle.Empty && IsFullscreen(foregroundScreen, taskbar))
        {
            _reservation.Release();
            if (!_settings.ShowFullscreenOverlay)
            { SetIndicatorVisible(false); return; }
            var scaleChanged = UpdateFrame(GetDpiForWindow(foreground));
            var frame = _frame;
            if (frame is null) { SetIndicatorVisible(false); return; }
            var margin = (int)MathF.Round(24 * _scale);
            var overlayLeft = foregroundScreen.Right - margin - frame.Bitmap.Width -
                (int)MathF.Round(_settings.FullscreenOverlayOffsetXDip * _scale);
            var overlayTop = foregroundScreen.Top + margin +
                (int)MathF.Round(_settings.FullscreenOverlayOffsetYDip * _scale);
            overlayLeft = Math.Clamp(overlayLeft, foregroundScreen.Left, Math.Max(foregroundScreen.Left, foregroundScreen.Right - frame.Bitmap.Width));
            overlayTop = Math.Clamp(overlayTop, foregroundScreen.Top, Math.Max(foregroundScreen.Top, foregroundScreen.Bottom - frame.Bitmap.Height));
            Present(new Rectangle(overlayLeft, overlayTop, frame.Bitmap.Width, frame.Bitmap.Height), scaleChanged);
            return;
        }
        if (!_settings.ShowTaskbarIndicator)
        { _reservation.Release(); SetIndicatorVisible(false); return; }
        if (taskbar == IntPtr.Zero || !IsWindowVisible(taskbar) || !GetWindowRect(taskbar, out var native))
        { _reservation.Release(); SetIndicatorVisible(false); return; }
        var bar = native.Rectangle;
        var screen = Screen.FromHandle(taskbar).Bounds;
        var visiblePart = Rectangle.Intersect(bar, screen);
        // Hide with an auto-hidden or vertical taskbar.
        if (bar.Width < bar.Height || visiblePart.Height < bar.Height / 2)
        { _reservation.Release(); SetIndicatorVisible(false); return; }
        var taskbarScaleChanged = UpdateFrame(GetDpiForWindow(taskbar));
        var taskbarFrame = _frame;
        if (taskbarFrame is null) { SetIndicatorVisible(false); return; }
        var notify = FindWindowExW(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        var right = notify != IntPtr.Zero && GetWindowRect(notify, out var tray) ? tray.Left : bar.Right - (int)(240 * _scale);
        var gap = (int)MathF.Round(10 * _scale);
        var left = right - gap - taskbarFrame.Bitmap.Width - (int)MathF.Round(_settings.TaskbarOffsetDip * _scale);
        left = Math.Clamp(left, bar.Left, Math.Max(bar.Left, right - gap - taskbarFrame.Bitmap.Width));
        var top = bar.Top + (bar.Height - taskbarFrame.Bitmap.Height) / 2;
        if (_settings.ReserveIndicatorSpace && _reservation.TryReserve(screen, (int)MathF.Round(28 * _scale), out var row))
            top = row.Top + (row.Height - taskbarFrame.Bitmap.Height) / 2;
        else _reservation.Release();
        var target = new Rectangle(left, top, taskbarFrame.Bitmap.Width, taskbarFrame.Bitmap.Height);
        Trace($"Position: {target}, scale={_scale}");
        Present(target, taskbarScaleChanged);
    }

    private bool UpdateFrame(uint dpi)
    {
        var scale = (dpi == 0 ? 96 : dpi) / 96f;
        var scaleChanged = Math.Abs(scale - _scale) > 0.01;
        _scale = scale;
        if (_frame is null || _renderDirty || scaleChanged)
        {
            _frame?.Dispose();
            _frame = IndicatorRenderer.Render(_readings, _scale, _settings.DarkIndicatorText);
            _renderDirty = false;
        }
        return scaleChanged;
    }

    private void Present(Rectangle target, bool scaleChanged)
    {
        if (_frame is null) return;
        Trace($"Position: {target}, scale={_scale}");
        if (!Visible || Bounds != target || scaleChanged || _lastPaintedFrame != _frame)
        {
            Bounds = target;
            PaintLayer();
            SetIndicatorVisible(true);
            SetWindowPos(Handle, new IntPtr(-1), target.Left, target.Top, target.Width, target.Height, 0x0010 | 0x0040);
            Trace($"Layer: handle={Handle.ToInt64()}, visible={IsWindowVisible(Handle)}");
        }
        // Explorer can raise the taskbar after activation; keep its indicator above it without taking focus.
        if (Visible) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0010 | 0x0001 | 0x0002);
    }

    private IndicatorFrame? _lastPaintedFrame;
    private static void Trace(string message)
    {
        if (Environment.GetEnvironmentVariable("BATTREE_TRACE_INDICATOR") == "1") AppLog.Write(message);
    }
    private void PaintLayer()
    {
        if (_frame is null) return;
        var screenDc = GetDC(IntPtr.Zero);
        var memoryDc = CreateCompatibleDC(screenDc);
        var bitmap = _frame.Bitmap.GetHbitmap(Color.FromArgb(0));
        var original = SelectObject(memoryDc, bitmap);
        try
        {
            var destination = new NativePoint { X = Left, Y = Top };
            var source = new NativePoint();
            var size = new NativeSize { Width = _frame.Bitmap.Width, Height = _frame.Bitmap.Height };
            var blend = new BlendFunction { AlphaFormat = 1, SourceConstantAlpha = 255 };
            if (!UpdateLayeredWindow(Handle, screenDc, ref destination, ref size, memoryDc, ref source, 0, ref blend, 2))
                throw new System.ComponentModel.Win32Exception();
            _lastPaintedFrame = _frame;
        }
        finally
        {
            SelectObject(memoryDc, original); DeleteObject(bitmap); DeleteDC(memoryDc); ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private void SetIndicatorVisible(bool visible)
    {
        if (Visible == visible) return;
        if (visible) Show(); else Hide();
        VisibilityUpdated?.Invoke();
    }

    private bool IsFullscreen(Rectangle screen, IntPtr taskbar)
    {
        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero || foreground == taskbar || IsHandleCreated && foreground == Handle) return false;
        var className = new StringBuilder(128);
        GetClassNameW(foreground, className, className.Capacity);
        if (className.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        return GetWindowRect(foreground, out var r) && r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _dragStart = Cursor.Position;
            _dragLeft = Left;
            _dragTop = Top;
            _draggingFullscreenOverlay = _settings.ShowFullscreenOverlay &&
                IsFullscreen(Screen.FromHandle(Handle).Bounds, FindWindowW("Shell_TrayWnd", null));
            _dragged = false;
            Capture = true;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragStart is { } start)
        {
            var delta = Cursor.Position.X - start.X;
            _dragged |= Math.Abs(delta) > 3;
            if (_dragged) { Left = _dragLeft + delta; PaintLayer(); }
            return;
        }
        var item = _frame?.Items.FirstOrDefault(i => i.Bounds.Contains(e.Location));
        if (item?.Reading.Id != _hovered)
        {
            _hovered = item?.Reading.Id;
            var text = item is null ? "Battree · drag to move · right-click for options" :
                $"{item.Reading.Name}: {item.Reading.Value.Label}{(item.Reading.IsStale ? " (last known; unavailable)" : "")}" +
                $"{(item.Reading.Value.Charging == true ? " · charging" : "")}\n{item.Reading.Source}\nDrag to move · right-click for options";
            _tooltip.SetToolTip(this, text);
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _dragStart is not null)
        {
            _dragStart = null; Capture = false;
            if (_dragged)
            {
                if (_draggingFullscreenOverlay)
                {
                    _settings.FullscreenOverlayOffsetXDip -= (int)MathF.Round((Left - _dragLeft) / _scale);
                    _settings.FullscreenOverlayOffsetYDip += (int)MathF.Round((Top - _dragTop) / _scale);
                }
                else _settings.TaskbarOffsetDip = Math.Max(0, _settings.TaskbarOffsetDip + (int)MathF.Round((_dragLeft - Left) / _scale));
                if (_persistPosition) _settings.Save();
            }
            _draggingFullscreenOverlay = false;
            UpdatePosition();
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hovered = null; _tooltip.Hide(this); base.OnMouseLeave(e); }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _reservation.Dispose(); _positionTimer.Dispose(); _tooltip.Dispose(); _frame?.Dispose(); }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeSize { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect
    { public int Left, Top, Right, Bottom; public readonly Rectangle Rectangle => Rectangle.FromLTRB(Left, Top, Right, Bottom); }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BlendFunction
    { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowW(string className, string? windowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className, string? windowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, StringBuilder className, int count);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDc, ref NativePoint destination,
        ref NativeSize size, IntPtr sourceDc, ref NativePoint source, uint colorKey, ref BlendFunction blend, uint flags);
}
