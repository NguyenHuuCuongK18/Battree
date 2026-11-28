using System.Runtime.InteropServices;

namespace Battree.Tray;

// A transparent shell appbar reserves a full-width row. The small indicator remains
// a separate layered window; the empty part of the reserved row never intercepts clicks.
internal sealed class AppBarReservation : NativeWindow, IDisposable
{
    private const int Callback = 0x8000 + 0x3a0;
    private readonly uint _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private bool _registered;
    private bool _updating;
    private Rectangle? _last;

    public bool TryReserve(Rectangle screen, int height, out Rectangle rectangle)
    {
        rectangle = default;
        if (Handle == IntPtr.Zero)
        {
            CreateHandle(new CreateParams { Caption = "Battree reserved battery row", Style = unchecked((int)0x80000000),
                ExStyle = 0x00080000 | 0x00000020 | 0x00000080 | 0x08000000 });
            SetLayeredWindowAttributes(Handle, 0, 0, 2);
        }
        var data = Data();
        if (!_registered)
        {
            if (SHAppBarMessage(0, ref data) == UIntPtr.Zero) return false;
            _registered = true;
        }
        _updating = true;
        try
        {
            data.Edge = 3; // ABE_BOTTOM; the shell keeps its taskbar outermost.
            data.Rect = new() { Left = screen.Left, Top = screen.Bottom - height, Right = screen.Right, Bottom = screen.Bottom };
            SHAppBarMessage(2, ref data); // ABM_QUERYPOS excludes this appbar's own reservation.
            data.Rect.Top = data.Rect.Bottom - height;
            rectangle = data.Rect.Rectangle;
            if (_last != rectangle)
            {
                SHAppBarMessage(3, ref data); // ABM_SETPOS adjusts maximized windows' work area.
                rectangle = data.Rect.Rectangle;
                SetWindowPos(Handle, IntPtr.Zero, rectangle.Left, rectangle.Top, rectangle.Width, rectangle.Height, 0x0010 | 0x0040);
                _last = rectangle;
            }
            return rectangle.Width > 0 && rectangle.Height >= height;
        }
        finally { _updating = false; }
    }

    public void Release()
    {
        if (!_registered) return;
        _registered = false; _last = null;
        var data = Data(); SHAppBarMessage(1, ref data);
        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0010 | 0x0001 | 0x0002 | 0x0080);
    }

    protected override void WndProc(ref Message m)
    {
        if ((uint)m.Msg == _taskbarCreated) { _registered = false; _last = null; }
        else if (_registered && !_updating && m.Msg is 0x0047 or 0x0006)
        {
            _updating = true;
            try { var data = Data(); SHAppBarMessage(m.Msg == 0x0047 ? 9u : 6u, ref data); }
            finally { _updating = false; }
        }
        base.WndProc(ref m);
    }

    private AppBarData Data() => new() { Size = (uint)Marshal.SizeOf<AppBarData>(), Window = Handle, CallbackMessage = Callback };
    public void Dispose() { Release(); if (Handle != IntPtr.Zero) DestroyHandle(); }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
        public readonly Rectangle Rectangle => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }
    [StructLayout(LayoutKind.Sequential)] private struct AppBarData
    {
        public uint Size; public IntPtr Window; public uint CallbackMessage; public uint Edge;
        public NativeRect Rect; public IntPtr Parameter;
    }
    [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint color, byte alpha, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
