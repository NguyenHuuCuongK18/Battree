using System.Runtime.InteropServices;
using System.Text;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using Battree.Core;
using Battree.Infrastructure;

namespace Battree.Devices;

internal sealed class BluetoothBatteryReader
{
    private DeviceInformation[] _devices = [];
    private readonly Dictionary<string, string?> _serials = new();
    public async Task DiscoverAsync(CancellationToken ct)
    {
        if (await BluetoothAdapter.GetDefaultAsync().AsTask(ct) is null) { _devices = []; return; }
        var devices = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true),
            ["System.Devices.ContainerId", "System.Devices.DeviceInstanceId"]).AsTask(ct);
        _devices = devices.ToArray();
        foreach (var key in _serials.Keys.Where(k => !_devices.Any(d => d.Id == k)).ToArray()) _serials.Remove(key);
    }

    public async Task<IReadOnlyList<BatteryReading>> ReadAsync(IReadOnlyList<WindowsDevice> nodes, CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        foreach (var info in _devices)
        {
            var firstReading = readings.Count;
            ct.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            try
            {
                using var device = await BluetoothLEDevice.FromIdAsync(info.Id).AsTask(timeout.Token);
                if (device is null || device.ConnectionStatus != BluetoothConnectionStatus.Connected) continue;
                var services = await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached).AsTask(timeout.Token);
                // Dispose every service even when a characteristic read fails or times out.
                try
                {
                    if (services.Status != GattCommunicationStatus.Success) continue;
                    for (var i = 0; i < services.Services.Count; i++)
                    {
                        var service = services.Services[i];
                        var characteristics = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel,
                            BluetoothCacheMode.Uncached).AsTask(timeout.Token);
                        if (characteristics.Status != GattCommunicationStatus.Success) continue;
                        foreach (var characteristic in characteristics.Characteristics)
                        {
                            var value = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(timeout.Token);
                            if (value.Status != GattCommunicationStatus.Success || value.Value.Length != 1) continue;
                            using var reader = DataReader.FromBuffer(value.Value);
                            var percent = reader.ReadByte();
                            if (percent > 100) continue;
                            Guid? container = info.Properties.TryGetValue("System.Devices.ContainerId", out var id) && id is Guid guid ? guid : null;
                            var instance = info.Properties.TryGetValue("System.Devices.DeviceInstanceId", out var pnp) ? pnp as string : null;
                            var identity = BatteryIdentity.ResolveBluetooth(instance, device.BluetoothAddress,
                                nodes.Select(n => (n.InstanceId, n.Identity, n.Battery.HasValue))) ?? WindowsDeviceCatalog.Identity(container, info.Id);
                            var kind = DeviceKinds.Guess(device.Name,
                                nodes.Where(n => n.Identity.Equals(identity, StringComparison.OrdinalIgnoreCase)).Select(n => n.ClassName));
                            // Preserve multiple exposed batteries rather than silently replacing one earbud with another.
                            if (services.Services.Count > 1 || characteristics.Characteristics.Count > 1)
                                identity += $"/battery:{service.AttributeHandle}:{characteristic.AttributeHandle}";
                            readings.Add(new(identity, device.Name + (services.Services.Count > 1 ? $" · battery {i + 1}" : ""),
                                kind, new(percent), "Bluetooth GATT Battery Service", DateTimeOffset.UtcNow));
                        }
                    }
                }
                finally { foreach (var service in services.Services) service.Dispose(); }
                if (readings.Count > firstReading)
                {
                    if (!_serials.TryGetValue(info.Id, out var serial))
                    {
                        _serials[info.Id] = null;
                        using var metadataTimeout = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                        metadataTimeout.CancelAfter(TimeSpan.FromSeconds(1));
                        serial = await ReadSerialAsync(device, metadataTimeout.Token);
                        _serials[info.Id] = serial;
                    }
                    if (serial is not null)
                        for (var j = firstReading; j < readings.Count; j++)
                        {
                            var battery = readings[j].Id.IndexOf("/battery:", StringComparison.Ordinal);
                            readings[j] = readings[j] with { PhysicalId = serial + (battery < 0 ? "" : readings[j].Id[battery..]) };
                        }
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { AppLog.Write($"Bluetooth read timed out: {info.Name}"); }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException or ArgumentException)
            { AppLog.Write($"Bluetooth battery unavailable: {info.Name}", ex); }
        }
        return readings;
    }

    private async Task<string?> ReadSerialAsync(BluetoothLEDevice device, CancellationToken ct)
    {
        var result = await device.GetGattServicesForUuidAsync(new("0000180a-0000-1000-8000-00805f9b34fb"), BluetoothCacheMode.Cached).AsTask(ct);
        try
        {
            if (result.Status != GattCommunicationStatus.Success) return null;
            foreach (var service in result.Services)
            {
                var serial = await Read(new("00002a25-0000-1000-8000-00805f9b34fb"));
                var pnp = await Read(new("00002a50-0000-1000-8000-00805f9b34fb"));
                if (serial is null || pnp is not { Length: 7 } || pnp[0] != 2) continue;
                return BatteryIdentity.FromUsbSerial(pnp[1] | pnp[2] << 8, Encoding.UTF8.GetString(serial));
                async Task<byte[]?> Read(Guid uuid)
                {
                    var characteristics = await service.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Cached).AsTask(ct);
                    if (characteristics.Status != GattCommunicationStatus.Success || characteristics.Characteristics.Count != 1) return null;
                    var value = await characteristics.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Cached).AsTask(ct);
                    if (value.Status != GattCommunicationStatus.Success || value.Value.Length is 0 or > 128) return null;
                    using var reader = DataReader.FromBuffer(value.Value);
                    var bytes = new byte[value.Value.Length]; reader.ReadBytes(bytes); return bytes;
                }
            }
            return null;
        }
        finally { foreach (var service in result.Services) service.Dispose(); }
    }
}
