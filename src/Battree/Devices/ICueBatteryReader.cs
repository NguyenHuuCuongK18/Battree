using System.Runtime.InteropServices;
using System.Text;
using Battree.Core;
using Battree.Infrastructure;

namespace Battree.Devices;

// Official iCUE 4.x SDK ABI. Uses an existing installed SDK; does not redistribute Corsair's DLL.
// Only Connect, GetDevices, ReadDeviceProperty, FreeProperty and Disconnect are imported.
internal sealed class ICueBatteryReader
{
    private const string DllName = "iCUESDK.x64_2019.dll";
    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly StateHandler _callback;
    private volatile int _state;
    private DateTimeOffset _nextSearch;
    private bool _loaded;
    public ICueBatteryReader() => _callback = (_, data) => { if (data != IntPtr.Zero) _state = Marshal.ReadInt32(data); };

    public async Task<IReadOnlyList<BatteryReading>> ReadAsync(IReadOnlyList<WindowsDevice> nodes, bool discover, CancellationToken ct)
    {
        if (!nodes.Any(n => n.InstanceId.Contains("VID_1B1C", StringComparison.OrdinalIgnoreCase))) return [];
        if (!_loaded && !Load()) return [];
        var result = new List<BatteryReading>();
        try
        {
            _state = 0;
            if (CorsairConnect(_callback, IntPtr.Zero) != 0) return [];
            try
            {
                for (var i = 0; i < 30 && _state != 6; i++) await Task.Delay(100, ct);
                if (_state != 6) return [];
                var filter = 1 | 2 | 8 | 0x1000; // keyboard, mouse, headset, controller
                var devices = new DeviceInfo[64];
                if (CorsairGetDevices(ref filter, devices.Length, devices, out var count) != 0) return [];
                foreach (var device in devices.Take(Math.Clamp(count, 0, devices.Length)))
                {
                    ct.ThrowIfCancellationRequested();
                    var id = Utf8(device.Id);
                    if (id.Length == 0) continue;
                    if (discover) _known.Add(id);
                    if (!_known.Contains(id)) continue;
                    var property = new Property();
                    if (CorsairReadDeviceProperty(id, 9, 0, ref property) != 0) continue;
                    try
                    {
                        if (property.Type != 1 || property.Int32 is < 0 or > 100) continue;
                        var name = Utf8(device.Model);
                        var serial = Utf8(device.Serial);
                        var matches = serial.Length >= 4 ? nodes.Where(n => n.InstanceId.Contains("VID_1B1C", StringComparison.OrdinalIgnoreCase) &&
                            n.InstanceId.Contains(serial, StringComparison.OrdinalIgnoreCase)).DistinctBy(n => n.Identity).ToArray() : [];
                        var identity = matches.Length == 1 ? matches[0].Identity : "icue:" + id;
                        var kind = device.Type switch { 1 => DeviceKind.Keyboard, 2 => DeviceKind.Mouse, 8 => DeviceKind.Headphones, 0x1000 => DeviceKind.Controller, _ => DeviceKind.Device };
                        result.Add(new(identity, name.Length > 0 ? name : "Corsair device", kind,
                            new(property.Int32), "Corsair iCUE SDK", DateTimeOffset.UtcNow));
                    }
                    finally { CorsairFreeProperty(ref property); }
                }
            }
            finally { CorsairDisconnect(); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { AppLog.Write("iCUE SDK unavailable", ex); }
        GC.KeepAlive(_callback);
        return result;
    }

    private bool Load()
    {
        if (DateTimeOffset.UtcNow < _nextSearch) return false;
        _nextSearch = DateTimeOffset.UtcNow.AddMinutes(5);
        var candidates = new List<string> { Path.Combine(AppContext.BaseDirectory, "Helpers", DllName) };
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }.Distinct())
        {
            var directory = Path.Combine(root, "Corsair");
            if (!Directory.Exists(directory)) continue;
            try { candidates.AddRange(Directory.EnumerateFiles(directory, DllName, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true })); }
            catch (IOException) { }
        }
        foreach (var path in candidates.Where(File.Exists))
        {
            if (!NativeLibrary.TryLoad(path, out var handle)) continue;
            NativeLibrary.SetDllImportResolver(typeof(ICueBatteryReader).Assembly,
                (name, _, _) => name == DllName ? handle : IntPtr.Zero);
            _loaded = true;
            AppLog.Write("Loaded installed iCUE SDK: " + path);
            return true;
        }
        return false;
    }

    private static string Utf8(byte[]? data) => data is null ? "" : Encoding.UTF8.GetString(data.AsSpan(0, Array.IndexOf(data, (byte)0) is var n && n >= 0 ? n : data.Length));
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public int Type;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)] public byte[] Id;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)] public byte[] Serial;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)] public byte[] Model;
        public int LedCount, ChannelCount;
    }
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct Property { [FieldOffset(0)] public int Type; [FieldOffset(8)] public int Int32; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void StateHandler(IntPtr context, IntPtr data);
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)] private static extern int CorsairConnect(StateHandler handler, IntPtr context);
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)] private static extern int CorsairDisconnect();
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)] private static extern int CorsairGetDevices(ref int filter, int maximum, [Out] DeviceInfo[] devices, out int count);
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)] private static extern int CorsairReadDeviceProperty([MarshalAs(UnmanagedType.LPUTF8Str)] string id, int property, uint index, ref Property value);
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)] private static extern int CorsairFreeProperty(ref Property value);
}
