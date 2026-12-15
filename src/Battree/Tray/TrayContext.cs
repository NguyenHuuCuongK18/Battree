using System.Diagnostics;
using Battree.Core;
using Battree.Devices;
using Battree.Infrastructure;

namespace Battree.Tray;

internal sealed class TrayContext : ApplicationContext
{
    private readonly Settings _settings = Settings.Load();
    private readonly BatteryMonitor _monitor = new();
    private readonly UpdateChecker _updates = new();
    private readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 60_000 };
    private bool _checkingUpdates;
    private readonly ContextMenuStrip _menu = new() { ShowImageMargin = false };
    private readonly NotifyIcon _idle = new();
    private readonly TaskbarIndicator _indicator;
    private readonly System.Windows.Forms.Timer _poll = new();
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 1200 };
    private readonly DeviceChangeWindow _window = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly EventWaitHandle _stopEvent;
    private readonly RegisteredWaitHandle _stopWait;
    private readonly Control _dispatcher = new();
    private readonly System.Windows.Forms.Timer? _smokeTimer;
    private IReadOnlyList<BatteryReading> _readings = [];
    private IReadOnlyList<BatteryReading> _rawReadings = [];
    private DateTimeOffset? _lastScan;
    private bool _busy;
    private bool _pendingDiscovery;
    private bool _exiting;
    private string _status = "Checking connected devices…";

    public TrayContext(int smokeSeconds = 0)
    {
        _dispatcher.CreateControl();
        _stopEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.StopEventName);
        _stopWait = ThreadPool.RegisterWaitForSingleObject(_stopEvent, (_, _) => Post(ExitThread), null, Timeout.Infinite, true);
        _idle.Icon = IconRenderer.SolidDevice(DeviceKind.Device, IconSize);
        _idle.Text = "Battree · checking batteries";
        _idle.ContextMenuStrip = _menu;
        _idle.Visible = true;
        _indicator = new TaskbarIndicator(_settings, _menu);
        _indicator.VisibilityUpdated += () => { if (!_exiting) _idle.Visible = !_indicator.Visible; };
        _menu.Opening += (_, _) => BuildMenu();
        _idle.BalloonTipClicked += (_, _) => { OpenUpdatePage(); Render(); };
        _idle.BalloonTipClosed += (_, _) => Render();
        _updateTimer.Tick += (_, _) => { if (_settings.AutomaticUpdateChecks && _updates.IsDue) CheckUpdates(false); };
        _updateTimer.Start();
        _poll.Interval = _settings.PollIntervalSeconds * 1000;
        _poll.Tick += (_, _) => { if (!_busy) Refresh(_settings.AutomaticDiscovery); };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Refresh(true); };
        _window.DevicesChanged += () => { if (_settings.AutomaticDiscovery) { _debounce.Stop(); _debounce.Start(); } };
        _window.AppearanceChanged += Render;
        _window.Resumed += () => Refresh(_settings.AutomaticDiscovery);
        _poll.Start();
        if (smokeSeconds > 0)
        {
            _smokeTimer = new() { Interval = smokeSeconds * 1000 };
            _smokeTimer.Tick += (_, _) => ExitThread();
            _smokeTimer.Start();
        }
        Post(() => Refresh(true));
        Post(() => { if (_settings.AutomaticUpdateChecks && _updates.IsDue) CheckUpdates(false); });
        AppLog.Write($"Battree started; polling every {_settings.PollIntervalSeconds} seconds.");
    }

    private static int IconSize => IconRenderer.TraySize;

    private void Post(Action action)
    {
        if (_exiting || _dispatcher.IsDisposed) return;
        try { _dispatcher.BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    private async void Refresh(bool discover)
    {
        if (_exiting) return;
        if (_busy) { _pendingDiscovery |= discover; return; }
        _busy = true;
        try
        {
            var result = await Task.Run(() => _monitor.ScanAsync(discover, _stop.Token));
            if (_exiting) return;
            _rawReadings = result.Readings;
            _lastScan = result.CompletedAt;
            _status = result.Status;
            Render();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Write("Battery scan failed", ex); _status = "Scan failed · open log for details"; }
        finally
        {
            _busy = false;
            if (!_exiting && _pendingDiscovery) { _pendingDiscovery = false; Post(() => Refresh(true)); }
        }
    }

    private void Render()
    {
        if (_exiting) return;
        _settings.DeviceAliases ??= new(StringComparer.OrdinalIgnoreCase);
        _readings = BatteryIdentity.Merge(_rawReadings, _settings.DeviceAliases);
        _indicator.SetReadings(_readings);
        var summary = _readings.Count == 0 ? "Battree · no battery-reporting devices detected"
            : "Battree · " + string.Join(" · ", _readings.Select(r => $"{r.Name}: {r.Value.Label}"));
        _idle.Text = summary.Length > 127 ? summary[..127] : summary;
        _idle.Visible = !_indicator.Visible;
    }

    private void BuildMenu()
    {
        foreach (var item in _menu.Items.Cast<ToolStripItem>().ToArray()) item.Dispose();
        _menu.Items.Clear();
        Add("Battree", enabled: false);
        Add(_busy ? "Checking batteries…" : _lastScan is { } t ? $"Checked {t.ToLocalTime():HH:mm:ss} · every {PollingInterval.Label(_settings.PollIntervalSeconds)}" : "Waiting for first reading", enabled: false);
        _menu.Items.Add(new ToolStripSeparator());
        if (_readings.Count == 0) Add("No battery-reporting devices detected", enabled: false);
        foreach (var r in _readings)
        {
            var item = Add($"{r.Name}   {(r.IsStale ? "Unavailable" : r.Value.Label)}{(r.Value.Charging == true && !r.IsStale ? " · charging" : "")}");
            item.DropDownItems.Add($"Device type: {r.Kind}").Enabled = false;
            item.DropDownItems.Add($"Source: {r.Source}").Enabled = false;
            item.DropDownItems.Add($"Last read: {r.ObservedAt.ToLocalTime():HH:mm:ss}").Enabled = false;
            if (r.IsStale) item.DropDownItems.Add($"Last known level: {r.Value.Label} (stale)").Enabled = false;
            if (r.Value.Percent is null) item.DropDownItems.Add("Device does not expose a percentage").Enabled = false;
            if (r.Value.Estimated) item.DropDownItems.Add("≈ Estimated from voltage; may differ from vendor software").Enabled = false;
            if (r.SourceUpdatedAt is { } sourceTime) item.DropDownItems.Add($"Driver updated: {sourceTime.ToLocalTime():g}").Enabled = false;
            var link = new ToolStripMenuItem("Link duplicate connection");
            foreach (var other in _readings.Where(other => other.Id != r.Id))
            {
                var target = other;
                link.DropDownItems.Add($"{target.Name} · {target.Source}", null, (_, _) => TryChange(() =>
                {
                    _settings.DeviceAliases[r.Id] = target.Id;
                    _settings.Save(); Render();
                }));
            }
            link.Enabled = link.DropDownItems.Count > 0;
            item.DropDownItems.Add(link);
            var connections = _rawReadings.Where(raw => BatteryIdentity.CanonicalId(raw, _settings.DeviceAliases).Equals(r.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (connections.Length > 1)
            {
                var sources = new ToolStripMenuItem($"Connections: {connections.Length}");
                foreach (var connection in connections) sources.DropDownItems.Add($"{connection.Name} · {connection.Source}").Enabled = false;
                item.DropDownItems.Add(sources);
            }
        }
        _menu.Items.Add(new ToolStripSeparator());
        var startupEnabled = StartupRegistration.Enabled;
        var start = Add($"Start with Windows ({(startupEnabled ? "enabled" : "disabled")})",
            () => TryChange(() => StartupRegistration.Enabled = !StartupRegistration.Enabled));
        start.Checked = startupEnabled;
        var auto = Add("Automatically discover devices", () => TryChange(() =>
        {
            _settings.AutomaticDiscovery = !_settings.AutomaticDiscovery;
            _settings.Save();
            if (_settings.AutomaticDiscovery) Refresh(true); else _debounce.Stop();
        }));
        auto.Checked = _settings.AutomaticDiscovery;
        Add("Scan for new devices", () => Refresh(true), !_settings.AutomaticDiscovery && !_busy);
        Add("Refresh battery levels now", () => Refresh(false), !_busy);
        var interval = Add($"Update interval: {PollingInterval.Label(_settings.PollIntervalSeconds)}");
        foreach (var seconds in new[] { 15, 30, 60, 300, 900, 3600 })
        {
            var preset = new ToolStripMenuItem(PollingInterval.Label(seconds)) { Checked = seconds == _settings.PollIntervalSeconds };
            preset.Click += (_, _) => TryChange(() => SetInterval(seconds));
            interval.DropDownItems.Add(preset);
        }
        interval.DropDownItems.Add(new ToolStripSeparator());
        interval.DropDownItems.Add("Custom…", null, (_, _) =>
        {
            using var prompt = new IntervalPrompt(_settings.PollIntervalSeconds);
            if (prompt.ShowDialog() == DialogResult.OK) TryChange(() => SetInterval(prompt.Seconds));
        });
        var indicator = Add("Show device + percentage on taskbar", () => TryChange(() =>
        { _settings.ShowTaskbarIndicator = !_settings.ShowTaskbarIndicator; _settings.Save(); Render(); }));
        indicator.Checked = _settings.ShowTaskbarIndicator;
        var fullscreenOverlay = Add("Show battery overlay over fullscreen apps", () => TryChange(() =>
        { _settings.ShowFullscreenOverlay = !_settings.ShowFullscreenOverlay; _settings.Save(); _indicator.RefreshAppearance(); }));
        fullscreenOverlay.Checked = _settings.ShowFullscreenOverlay;
        var dark = Add("Dark icons/text (light wallpaper)", () => TryChange(() =>
        { _settings.DarkIndicatorText = !_settings.DarkIndicatorText; _settings.Save(); Render(); }));
        dark.Checked = _settings.DarkIndicatorText;
        Add("Reset indicator position", () => TryChange(_indicator.ResetPosition));
        var reserved = Add("Reserve a battery row above taskbar", () => TryChange(() =>
        {
            _settings.ReserveIndicatorSpace = !_settings.ReserveIndicatorSpace;
            _settings.Save(); _indicator.RefreshAppearance();
        }));
        reserved.Checked = _settings.ReserveIndicatorSpace;
        Add("Reset linked connections", () => TryChange(() => { _settings.DeviceAliases.Clear(); _settings.Save(); Render(); }), _settings.DeviceAliases.Count > 0);
        _menu.Items.Add(new ToolStripSeparator());
        var updateChecks = Add("Check for updates every 6 hours", () => TryChange(() =>
        {
            _settings.AutomaticUpdateChecks = !_settings.AutomaticUpdateChecks;
            _settings.Save();
            if (_settings.AutomaticUpdateChecks && _updates.IsDue) CheckUpdates(false);
        }));
        updateChecks.Checked = _settings.AutomaticUpdateChecks;
        Add(_checkingUpdates ? "Checking for updates…" : "Check for updates now", () => CheckUpdates(true), !_checkingUpdates);
        if (_updates.Available is { } update) Add($"Download Battree {update.Version}…", OpenUpdatePage);
        _menu.Items.Add(new ToolStripSeparator());
        Add("Save device diagnostics…", SaveDiagnostics, !_busy);
        Add("Open log", () => TryChange(() =>
        {
            AppLog.Write("Log opened.");
            Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { AppLog.FilePath }, UseShellExecute = true });
        }));
        Add("Clear logs", () => TryChange(AppLog.Clear));
        Add("About Battree", () => MessageBox.Show(
            $"Battree {Program.DisplayVersion}\nPeripheral batteries · checked every {PollingInterval.Label(_settings.PollIntervalSeconds)}\n\n" +
            "Logitech HID++ / G HUB, Razer, Corsair, SteelSeries, ASUS ROG, AULA, DAREU EK75, selected Akko / MonsGeek keyboards, standard HID / Bluetooth and supported HeadsetControl headsets.\n\n" +
            "Percentages come from devices or drivers. Some firmware reports only battery bands; some headsets estimate from voltage. " +
            "Unavailable devices show a dash. G HUB or other vendor software may hold a device exclusively.\n\n" +
            "Solid white device icons and percentages stay together in a transparent strip beside the tray. " +
            "Drag the strip to reposition it; right-click for options. There is no settings window.\n\n" +
            $"Settings and logs: {AppLog.DataDirectory}", "About Battree", MessageBoxButtons.OK, MessageBoxIcon.Information));
        if (_status.Contains("unavailable", StringComparison.OrdinalIgnoreCase) || _status.StartsWith("Scan failed", StringComparison.Ordinal)) Add(_status, enabled: false);
        _menu.Items.Add(new ToolStripSeparator());
        Add("Exit", ExitThread);
    }

    private ToolStripMenuItem Add(string label, Action? action = null, bool enabled = true)
    {
        var item = new ToolStripMenuItem(label) { Enabled = enabled };
        if (action is not null) item.Click += (_, _) => action();
        _menu.Items.Add(item);
        return item;
    }

    private void SetInterval(int seconds)
    {
        _settings.PollIntervalSeconds = seconds;
        _settings.Save();
        _poll.Stop();
        _poll.Interval = _settings.PollIntervalSeconds * 1000;
        _poll.Start();
        AppLog.Write($"Battery update interval changed to {_settings.PollIntervalSeconds} seconds.");
    }

    private async void CheckUpdates(bool manual)
    {
        if (_exiting || _checkingUpdates) return;
        _checkingUpdates = true;
        try
        {
            var status = await _updates.CheckAsync(_stop.Token);
            if (_exiting) return;
            if (manual)
            {
                if (_updates.Available is { } update)
                {
                    if (MessageBox.Show($"Battree {update.Version} is available. Open its GitHub release page?", "Battree update",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) OpenUpdatePage();
                }
                else MessageBox.Show(status, "Battree updates", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (_updates.TakeNotification() && _updates.Available is { } available)
            {
                _idle.Visible = true;
                _idle.ShowBalloonTip(10000, "Battree update available", $"Version {available.Version} is available. Click to view the GitHub release.", ToolTipIcon.Info);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Write("Update check failed", ex); }
        finally { _checkingUpdates = false; }
    }

    private void OpenUpdatePage() => TryChange(() => Process.Start(new ProcessStartInfo(
        (_updates.Available?.Page ?? ReleaseUpdate.ReleasesPage).AbsoluteUri) { UseShellExecute = true }));

    private static void TryChange(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception)
        { AppLog.Write("Action failed", ex); MessageBox.Show(ex.Message, "Battree", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private async void SaveDiagnostics()
    {
        using var dialog = new SaveFileDialog { FileName = "Battree-diagnostics.json", Filter = "JSON files (*.json)|*.json", AddExtension = true };
        if (dialog.ShowDialog() != DialogResult.OK) return;
        _busy = true;
        try { await Task.Run(() => _monitor.WriteDiagnosticsAsync(dialog.FileName, _stop.Token)); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Write("Diagnostics failed", ex); if (!_exiting) MessageBox.Show(ex.Message, "Battree"); }
        finally { _busy = false; if (_pendingDiscovery && !_exiting) { _pendingDiscovery = false; Refresh(true); } }
    }

    protected override void ExitThreadCore()
    {
        if (_exiting) return;
        _exiting = true;
        _stop.Cancel(); _poll.Stop(); _debounce.Stop(); _updateTimer.Stop();
        _indicator.Dispose();
        var idleIcon = _idle.Icon; _idle.Visible = false; _idle.Dispose(); idleIcon?.Dispose();
        _stopWait.Unregister(null); _stopEvent.Dispose();
        _window.Dispose(); _poll.Dispose(); _debounce.Dispose(); _smokeTimer?.Dispose(); _menu.Dispose();
        _dispatcher.Dispose();
        _updateTimer.Dispose();
        AppLog.Write("Battree stopped.");
        base.ExitThreadCore();
    }
}
