using System.Runtime.InteropServices;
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
    public async Task DiscoverAsync(CancellationToken ct)
    {
        if (await BluetoothAdapter.GetDefaultAsync().AsTask(ct) is null) { _devices = []; return; }
        var devices = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true),
            ["System.Devices.ContainerId"]).AsTask(ct);
        _devices = devices.ToArray();
    }

    public async Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        foreach (var info in _devices)
        {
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
                            var identity = WindowsDeviceCatalog.Identity(container, info.Id);
                            // Preserve multiple exposed batteries rather than silently replacing one earbud with another.
                            if (services.Services.Count > 1 || characteristics.Characteristics.Count > 1)
                                identity += $"/battery:{service.AttributeHandle}:{characteristic.AttributeHandle}";
                            readings.Add(new(identity, device.Name + (services.Services.Count > 1 ? $" · battery {i + 1}" : ""),
                                DeviceKinds.Guess(device.Name), new(percent), "Bluetooth GATT Battery Service", DateTimeOffset.UtcNow));
                        }
                    }
                }
                finally { foreach (var service in services.Services) service.Dispose(); }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { AppLog.Write($"Bluetooth read timed out: {info.Name}"); }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException or ArgumentException)
            { AppLog.Write($"Bluetooth battery unavailable: {info.Name}", ex); }
        }
        return readings;
    }
}
