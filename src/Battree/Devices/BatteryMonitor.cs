using System.Diagnostics;
using System.Text.Json;
using Battree.Core;
using Battree.Infrastructure;

namespace Battree.Devices;

internal sealed record ScanResult(IReadOnlyList<BatteryReading> Readings, DateTimeOffset CompletedAt, string Status);

internal sealed class BatteryMonitor
{
    private readonly LogitechBatteryReader _logitech = new();
    private readonly BluetoothBatteryReader _bluetooth = new();
    private readonly GHubBatteryReader _ghub = new();
    private readonly ICueBatteryReader _icue = new();
    private readonly ReadingTracker _tracker = new();
    private List<HidEndpoint> _endpoints = [];
    private List<HidEndpoint> _allEndpoints = [];
    private List<WindowsDevice> _nodes = [];
    private bool _discovered;
    private readonly HashSet<string> _knownHeadsets = new(StringComparer.OrdinalIgnoreCase);

    // The tray serializes scans; no overlapping device handles or polling loops.
    public async Task<ScanResult> ScanAsync(bool discover, CancellationToken ct)
    {
        discover |= !_discovered;
        var readings = new List<BatteryReading>();
        var errors = 0;
        var superseded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (discover || !_discovered)
        {
            // Feature indices belong to a paired device, not its receiver slot.
            // Re-resolve after discovery so a newly paired model cannot inherit an old battery index.
            _logitech.ResetDiscovery();
            _nodes = WindowsDeviceCatalog.Enumerate();
            _allEndpoints = HidEndpoint.Enumerate(_nodes);
            _endpoints = _allEndpoints.Where(e => LogitechBatteryReader.Supports(e) || AsusBatteryReader.Supports(e) ||
                    RazerBatteryReader.Supports(e) || SteelSeriesBatteryReader.Supports(e) ||
                    CorsairBatteryReader.Supports(e) || CompXKeyboardBatteryReader.Supports(e) ||
                    KeyboardBatteryReader.Supports(e) || GenericHidBatteryReader.Supports(e))
                .OrderByDescending(e => e.OutputLength).ToList();
            try { if (_nodes.Any(n => n.InstanceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase))) await _bluetooth.DiscoverAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { AppLog.Write("Bluetooth discovery unavailable", ex); errors++; }
            _discovered = true;
        }
        // Property values change without a new device arrival, so reread even in manual discovery mode.
        var currentNodes = WindowsDeviceCatalog.Enumerate();
        var allowed = _nodes.Select(n => n.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);
        readings.AddRange(WindowsDeviceCatalog.ReadBatteries(currentNodes).Where(r => allowed.Contains(r.Id)));
        var ghub = await _ghub.ReadAsync(readings, currentNodes, discover, ct);
        readings.AddRange(ghub);
        var icue = await _icue.ReadAsync(currentNodes, discover, ct);
        readings.AddRange(icue);
        var polledLogitech = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var endpoint in _endpoints)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                // Prefer a receiver's long-report collection; skip duplicate answering collections.
                if (LogitechBatteryReader.Supports(endpoint))
                {
                    if (polledLogitech.Contains(endpoint.Identity)) continue;
                    var targets = BatteryPolling.LogitechTargets(endpoint.Identity, readings);
                    if (targets.Count == 0) continue;
                    var before = readings.Count;
                    readings.AddRange(_logitech.Read(endpoint, targets, ct));
                    if (readings.Count > before) polledLogitech.Add(endpoint.Identity);
                }
                else if (AsusBatteryReader.Supports(endpoint)) readings.AddRange(AsusBatteryReader.Read(endpoint, ct));
                else if (CorsairBatteryReader.Supports(endpoint))
                    readings.AddRange(CorsairBatteryReader.Read(endpoint, readings.ToArray(), ct));
                else if (!readings.Any(r => r.Id.Equals(endpoint.Identity, StringComparison.OrdinalIgnoreCase) && !r.Source.StartsWith("Windows", StringComparison.Ordinal)))
                {
                    if (RazerBatteryReader.Supports(endpoint)) readings.AddRange(RazerBatteryReader.Read(endpoint, ct));
                    else if (SteelSeriesBatteryReader.Supports(endpoint)) readings.AddRange(SteelSeriesBatteryReader.Read(endpoint, ct));
                    else if (CompXKeyboardBatteryReader.Supports(endpoint))
                        readings.AddRange(CompXKeyboardBatteryReader.Read(endpoint, ct));
                    else if (KeyboardBatteryReader.Supports(endpoint)) readings.AddRange(KeyboardBatteryReader.Read(endpoint, ct));
                }
                if (GenericHidBatteryReader.Supports(endpoint) && !readings.Any(r => r.Id == endpoint.Identity))
                    readings.AddRange(GenericHidBatteryReader.Read(endpoint, ct));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException or NotSupportedException)
            { AppLog.Write($"Battery read unavailable: {endpoint.Name}", ex); errors++; }
        }
        try
        {
            var gatt = await _bluetooth.ReadAsync(currentNodes, ct);
            // A GATT device can expose separate earbud batteries plus a Windows summary.
            foreach (var reading in gatt.Where(r => r.Id.Contains("/battery:", StringComparison.Ordinal)))
            {
                var parent = reading.Id[..reading.Id.IndexOf("/battery:", StringComparison.Ordinal)];
                superseded.Add(parent);
                readings.RemoveAll(r => r.Id.Equals(parent, StringComparison.OrdinalIgnoreCase) && r.Source.StartsWith("Windows", StringComparison.Ordinal));
            }
            readings.AddRange(gatt);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { AppLog.Write("Bluetooth polling unavailable", ex); errors++; }
        try
        {
            var headsets = await HeadsetControlReader.ReadAsync(currentNodes, ct);
            if (discover) foreach (var r in headsets) _knownHeadsets.Add(r.Id);
            readings.AddRange(headsets.Where(r => allowed.Contains(r.Id) || _knownHeadsets.Contains(r.Id)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { AppLog.Write("Headset battery polling unavailable", ex); errors++; }
        foreach (var reading in ghub)
        {
            // G HUB's own battery model is preferred over voltage-derived estimates.
            readings.RemoveAll(r => r.Id.Equals(reading.Id, StringComparison.OrdinalIgnoreCase));
            readings.Add(reading);
        }
        foreach (var reading in icue)
        {
            // A positively matched physical identity takes precedence over raw USB/helper reports.
            readings.RemoveAll(r => r.Id.Equals(reading.Id, StringComparison.OrdinalIgnoreCase));
            readings.Add(reading);
        }

        var now = DateTimeOffset.UtcNow;
        var present = currentNodes.Select(n => n.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var allowedIds = readings.Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Remove physically unplugged USB devices immediately; a sleeping receiver target becomes stale.
        foreach (var e in _endpoints.Where(e => present.Contains(e.Identity)))
        {
            allowedIds.Add(e.Identity);
            for (var slot = 1; slot <= 15; slot++) allowedIds.Add($"{e.Identity}/slot:{slot:X2}");
            allowedIds.Add(e.Identity + "/mouse");
            allowedIds.Add(e.Identity + "/keyboard");
            allowedIds.Add(e.Identity + "/left"); allowedIds.Add(e.Identity + "/right"); allowedIds.Add(e.Identity + "/case");
        }
        // Bluetooth cached readings must be from connected nodes; failed GATT readings may show stale briefly.
        foreach (var node in currentNodes.Where(n => n.Connected == true)) allowedIds.Add(node.Identity);
        allowedIds.ExceptWith(superseded);
        var result = _tracker.Update(readings, now, allowedIds);
        return new(result, now, errors == 0 ? "Battery check complete" : $"{errors} reader(s) unavailable; see log");
    }

    public async Task WriteDiagnosticsAsync(string path, CancellationToken ct)
    {
        var timer = Stopwatch.StartNew();
        var scan = await ScanAsync(true, ct);
        var data = new
        {
            App = $"Battree {Program.DisplayVersion}", OS = Environment.OSVersion.VersionString,
            Runtime = Environment.Version.ToString(), Time = DateTimeOffset.Now, ElapsedMs = timer.ElapsedMilliseconds,
            scan.Status, scan.Readings,
            HidDevices = _allEndpoints.Select(e => new { e.Name, VID = $"{e.Device.VendorID:X4}",
                PID = $"{e.Device.ProductID:X4}", Usages = e.Usages.Select(u => $"{u:X8}"), e.InputLength, e.OutputLength, e.FeatureLength,
                BatteryReaderSupported = _endpoints.Contains(e),
                Reports = e.Descriptor.Reports.Select(r => new { r.ReportID, Type = r.ReportType.ToString(), r.Length }),
                StandardBatteryReports = e.Descriptor.Reports.Where(StandardHidBattery.Supports).Select(r => new { r.ReportID, Type = r.ReportType.ToString(), r.Length }) }),
            BluetoothDevices = _nodes.Where(n => n.InstanceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase))
                .Select(n => new { n.Name, n.ClassName, n.Connected, n.Battery, n.BatteryUpdatedAt })
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }), ct);
    }
}
