using System.Diagnostics;
using Battree.Infrastructure;
using HidSharp;
using HidSharp.Reports;

namespace Battree.Devices;

internal sealed record HidEndpoint(HidDevice Device, string Name, string Identity, uint[] Usages,
    int InputLength, int OutputLength, int FeatureLength, ReportDescriptor Descriptor, string? BatterySerialKey = null)
{
    public static List<HidEndpoint> Enumerate(IReadOnlyList<WindowsDevice> nodes)
    {
        var result = new List<HidEndpoint>();
        foreach (var device in DeviceList.Local.GetHidDevices())
        {
            try
            {
                var path = device.DevicePath;
                // HID paths encode their PnP instance between the prefix and class GUID.
                var parts = path.TrimStart('\\', '?').Split('#');
                var instance = parts.Length >= 3 ? $"{parts[0]}\\{parts[1]}\\{parts[2]}" : path;
                var node = nodes.FirstOrDefault(n => n.InstanceId.Equals(instance, StringComparison.OrdinalIgnoreCase));
                var descriptor = device.GetReportDescriptor();
                var usages = descriptor.DeviceItems.SelectMany(i => i.Usages.GetAllValues()).ToArray();
                string? serial = null;
                try { serial = Battree.Core.BatteryIdentity.FromUsbSerial(device.VendorID, device.GetSerialNumber()); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { }
                result.Add(new(device, device.GetProductName() ?? $"USB {device.VendorID:X4}:{device.ProductID:X4}",
                    node?.Identity ?? instance, usages, device.GetMaxInputReportLength(), device.GetMaxOutputReportLength(),
                    device.GetMaxFeatureReportLength(), descriptor, serial));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            { AppLog.Write($"Cannot inspect HID {device.VendorID:X4}:{device.ProductID:X4}", ex); }
        }
        return result;
    }
}

// A stream exists only for the short polling transaction. No exclusive open, setting writes, or keep-alive loop.
internal sealed class HidChannel : IDisposable
{
    private readonly HidStream _stream;
    private readonly HidEndpoint _endpoint;
    public HidChannel(HidEndpoint endpoint)
    {
        _endpoint = endpoint;
        _stream = endpoint.Device.Open();
        _stream.ReadTimeout = 400;
        _stream.WriteTimeout = 400;
    }

    public byte[]? Exchange(byte[] request, Func<byte[], bool> matches, Func<byte[], bool>? isError,
        CancellationToken cancellationToken, int timeoutMs = 450)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_endpoint.OutputLength < request.Length) return null;
        // Drain a bounded amount of pre-query traffic, so old queued packets are never treated as new reads.
        var input = new byte[Math.Max(_endpoint.InputLength, 20)];
        _stream.ReadTimeout = 1;
        var drain = Stopwatch.StartNew();
        for (var i = 0; i < 64 && drain.ElapsedMilliseconds < 20; i++)
        {
            try { if (_stream.Read(input, 0, input.Length) == 0) break; }
            catch (TimeoutException) { break; }
        }
        var output = new byte[_endpoint.OutputLength];
        request.CopyTo(output, 0);
        if (Environment.GetEnvironmentVariable("BATTREE_TRACE_HID") == "1")
            AppLog.Write($"HID TX {_endpoint.Device.ProductID:X4}/{_endpoint.OutputLength}: {Convert.ToHexString(output)}");
        _stream.Write(output);
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < timeoutMs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _stream.ReadTimeout = Math.Max(1, timeoutMs - (int)timer.ElapsedMilliseconds);
            int count;
            try { count = _stream.Read(input, 0, input.Length); }
            catch (TimeoutException) { return null; }
            var packet = input[..count];
            if (Environment.GetEnvironmentVariable("BATTREE_TRACE_HID") == "1")
                AppLog.Write($"HID RX {_endpoint.Device.ProductID:X4}/{_endpoint.InputLength}: {Convert.ToHexString(packet)}");
            if (isError?.Invoke(packet) == true) return null;
            if (matches(packet)) return packet;
        }
        return null;
    }

    public void Dispose() => _stream.Dispose();
}
