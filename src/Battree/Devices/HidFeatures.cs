using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Battree.Devices;

// Zero-access, shared handle: supports Windows-owned mouse/keyboard collections.
// Vendor adapters use SetFeature for explicit status queries; generic devices only use Get/GetInput.
internal sealed class HidFeatures : IDisposable
{
    private readonly SafeFileHandle _handle;
    public HidFeatures(HidEndpoint endpoint)
    {
        _handle = CreateFileW(endpoint.Device.DevicePath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (_handle.IsInvalid) { _handle.Dispose(); throw new IOException("Cannot open HID feature handle."); }
    }
    public bool Get(byte[] report) => HidD_GetFeature(_handle, report, report.Length);
    public bool GetInput(byte[] report) => HidD_GetInputReport(_handle, report, report.Length);
    public bool Set(byte[] report) => HidD_SetFeature(_handle, report, report.Length);
    public void Dispose() => _handle.Dispose();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] report, int length);
    [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetInputReport(SafeFileHandle handle, [In, Out] byte[] report, int length);
    [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int length);
}
