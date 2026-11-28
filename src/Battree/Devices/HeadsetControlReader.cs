using System.Diagnostics;
using Battree.Core;
using Battree.Infrastructure;

namespace Battree.Devices;

internal static class HeadsetControlReader
{
    public static async Task<IReadOnlyList<BatteryReading>> ReadAsync(IReadOnlyList<WindowsDevice> nodes, CancellationToken ct)
    {
        var executable = Path.Combine(AppContext.BaseDirectory, "Helpers", "headsetcontrol.exe");
        if (!File.Exists(executable)) return [];
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(executable)!
        };
        info.ArgumentList.Add("-b"); info.ArgumentList.Add("-o"); info.ArgumentList.Add("json");
        using var process = Process.Start(info) ?? throw new IOException("Cannot launch the bundled headset reader.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        // Drain both pipes concurrently; a verbose helper must never block the tray.
        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (InvalidOperationException) { }
            if (ct.IsCancellationRequested) throw;
            AppLog.Write("HeadsetControl timed out.");
            return [];
        }
        var json = await stdout;
        var error = await stderr;
        if (string.IsNullOrWhiteSpace(json))
        {
            if (process.ExitCode != 0) AppLog.Write($"HeadsetControl returned {process.ExitCode}: {error.Trim()}");
            return [];
        }
        var result = new List<BatteryReading>();
        foreach (var item in HeadsetJsonParser.Parse(json))
        {
            var hardwareId = $"VID_{item.VendorId:X4}&PID_{item.ProductId:X4}";
            var matches = nodes.Where(n => n.InstanceId.Contains(hardwareId, StringComparison.OrdinalIgnoreCase))
                .DistinctBy(n => n.Identity).ToArray();
            // Don't collapse two identical headsets into a falsely identified unit.
            var identity = matches.Length == 1 ? matches[0].Identity : $"headset:{item.VendorId:X4}:{item.ProductId:X4}:{result.Count}";
            result.Add(new(identity, item.Name, DeviceKind.Headphones, item.Value,
                item.Estimated ? "HeadsetControl (estimated percentage)" : "HeadsetControl (device-reported level)", DateTimeOffset.UtcNow));
        }
        return result;
    }
}
