using System.Runtime.InteropServices;
using System.Text;
using Battree.Core;
using Battree.Infrastructure;

namespace Battree.Devices;

internal sealed record WindowsDevice(string InstanceId, string Name, string ClassName, string Identity,
    Guid? ContainerId, bool? Connected, byte? Battery, DateTimeOffset? BatteryUpdatedAt);

internal static class WindowsDeviceCatalog
{
    [ThreadStatic] private static byte[]? _propertyBuffer;
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public uint Size;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PropertyKey(Guid format, uint id)
    {
        public readonly Guid Format = format;
        public readonly uint Id = id;
    }

    private static readonly Guid DeviceProperties = new("A45C254E-DF1C-4EFD-8020-67D146A850E0");
    private static readonly PropertyKey FriendlyName = new(DeviceProperties, 14);
    private static readonly PropertyKey Description = new(DeviceProperties, 2);
    private static readonly PropertyKey Class = new(DeviceProperties, 9);
    private static readonly PropertyKey Container = new(new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);
    // Windows' Bluetooth battery property is undocumented; GATT is preferred where available.
    private static readonly PropertyKey Battery = new(new("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);
    private static readonly PropertyKey BatteryTime = new(new("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 7);
    private static readonly PropertyKey IsConnected = new(new("83DA6326-97A6-4088-9453-A1923F573B29"), 15);

    public static List<WindowsDevice> Enumerate()
    {
        var list = new List<WindowsDevice>();
        var set = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, 0x02 | 0x04);
        if (set == new IntPtr(-1)) return list;
        try
        {
            var info = new DeviceInfo { Size = (uint)Marshal.SizeOf<DeviceInfo>() };
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref info); i++)
            {
                var id = new StringBuilder(1024);
                if (!SetupDiGetDeviceInstanceIdW(set, ref info, id, id.Capacity, out _)) continue;
                var name = ReadString(info.DevInst, FriendlyName) ?? ReadString(info.DevInst, Description) ?? id.ToString();
                var containerBytes = Read(info.DevInst, Container, out var containerType);
                Guid? containerId = containerType == 0x0D && containerBytes?.Length == 16 ? new Guid(containerBytes) : null;
                if (containerId == Guid.Empty) containerId = null;
                var battery = Read(info.DevInst, Battery, out var batteryType);
                byte? percent = batteryType == 3 && battery?.Length == 1 && battery[0] <= 100 ? battery[0] : null;
                var connected = Read(info.DevInst, IsConnected, out var connectedType);
                bool? connection = connectedType == 0x11 && connected?.Length == 1 ? connected[0] != 0 : null;
                if (CM_Get_DevNode_Status(out var status, out _, info.DevInst, 0) == 0 && (status & 0x02000000) != 0)
                    connection = false;
                DateTimeOffset? updated = null;
                var time = Read(info.DevInst, BatteryTime, out var timeType);
                if (timeType == 0x10 && time?.Length == 8)
                {
                    try { updated = DateTimeOffset.FromFileTime(BitConverter.ToInt64(time)); }
                    catch (ArgumentOutOfRangeException) { }
                }
                list.Add(new(id.ToString(), name, ReadString(info.DevInst, Class) ?? "",
                    Identity(containerId, id.ToString()), containerId, connection, percent, updated));
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return list;
    }

    public static string Identity(Guid? containerId, string fallback) => containerId is { } c
        ? $"container:{c:D}" : fallback.ToUpperInvariant();

    public static IEnumerable<BatteryReading> ReadBatteries(IEnumerable<WindowsDevice> nodes)
    {
        foreach (var group in nodes.Where(n => n.InstanceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) ||
            n.InstanceId.StartsWith("HID", StringComparison.OrdinalIgnoreCase) || n.InstanceId.StartsWith("USB", StringComparison.OrdinalIgnoreCase)).GroupBy(n => n.Identity))
        {
            // Connection state can live on a sibling service node. Explicit disconnected-only groups are excluded.
            var bluetooth = group.Any(n => n.InstanceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase));
            if (bluetooth ? !group.Any(n => n.Connected == true) : group.All(n => n.Connected == false)) continue;
            var node = group.Where(n => n.Battery.HasValue).OrderByDescending(n => n.BatteryUpdatedAt).FirstOrDefault();
            if (node is null) continue;
            var kind = DeviceKinds.Guess(node.Name);
            if (kind == DeviceKind.Device)
                kind = group.Any(n => n.ClassName == "Mouse") ? DeviceKind.Mouse
                    : group.Any(n => n.ClassName == "Keyboard") ? DeviceKind.Keyboard
                    : group.Any(n => n.ClassName is "AudioEndpoint" or "MEDIA") ? DeviceKind.Headphones : kind;
            yield return new(node.Identity, node.Name, kind, new(node.Battery),
                bluetooth ? "Windows Bluetooth (driver cached)" : "Windows device battery property (driver cached)", DateTimeOffset.UtcNow, node.BatteryUpdatedAt);
        }
    }

    private static string? ReadString(uint node, PropertyKey key)
    {
        var data = Read(node, key, out var type);
        return type == 0x12 && data is not null ? Encoding.Unicode.GetString(data).TrimEnd('\0') : null;
    }

    private static byte[]? Read(uint node, PropertyKey key, out uint type)
    {
        uint size = 2048;
        var data = _propertyBuffer ??= new byte[size];
        if (CM_Get_DevNode_PropertyW(node, in key, out type, data, ref size, 0) != 0) return null;
        return data[..(int)size];
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string? enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DeviceInfo info);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref DeviceInfo info, StringBuilder id, int length, out int required);
    [DllImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_DevNode_PropertyW(uint node, in PropertyKey key, out uint type, [Out] byte[] data, ref uint size, uint flags);
    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);
}
