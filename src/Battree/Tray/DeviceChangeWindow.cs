namespace Battree.Tray;

internal sealed class DeviceChangeWindow : NativeWindow, IDisposable
{
    public event Action? DevicesChanged;
    public event Action? AppearanceChanged;
    public event Action? Resumed;
    public DeviceChangeWindow() => CreateHandle(new CreateParams
    {
        Caption = "Battree device notifications", Style = unchecked((int)0x80000000), ExStyle = 0x80
    });
    protected override void WndProc(ref Message message)
    {
        switch (message.Msg)
        {
            case 0x219: DevicesChanged?.Invoke(); break; // WM_DEVICECHANGE
            case 0x31A: // WM_THEMECHANGED
            case 0x02E0: // WM_DPICHANGED
            case 0x007E: // WM_DISPLAYCHANGE
            case 0x1A: AppearanceChanged?.Invoke(); break; // WM_SETTINGCHANGE
            case 0x218 when message.WParam.ToInt64() is 7 or 18: Resumed?.Invoke(); break;
        }
        base.WndProc(ref message);
    }
    public void Dispose() { DestroyHandle(); GC.SuppressFinalize(this); }
}
