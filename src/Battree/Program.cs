using System.Security.Principal;
using Battree.Devices;
using Battree.Infrastructure;
using Battree.Tray;

namespace Battree;

internal static class Program
{
    internal static string DisplayVersion => typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.3.0";
    private static string UserId => WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
    internal static string StopEventName => @"Local\Battree.Stop." + UserId;
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--stop") || args.Contains("--uninstall-cleanup"))
        {
            if (args.Contains("--uninstall-cleanup")) StartupRegistration.Enabled = false;
            try { using var signal = EventWaitHandle.OpenExisting(StopEventName); signal.Set(); }
            catch (WaitHandleCannotBeOpenedException) { }
            return 0;
        }
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => AppLog.Write("Unhandled tray error", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => AppLog.Write("Unhandled process error", e.ExceptionObject as Exception);
        try
        {
            if (args is ["--preview-icons", var preview]) { IndicatorRenderer.SavePreview(preview); return 0; }
            if (args is ["--preview-taskbar", var duration] && int.TryParse(duration, out var previewSeconds))
            {
                var now = DateTimeOffset.UtcNow;
                using var menu = new ContextMenuStrip();
                using var context = new ApplicationContext();
                using var indicator = new TaskbarIndicator(new Settings(), menu, persistPosition: false);
                menu.Items.Add("Close preview", null, (_, _) => context.ExitThread());
                indicator.SetReadings([new("preview-headphones", "Preview headphones", Core.DeviceKind.Headphones, new(30), "Preview", now),
                    new("preview-mouse", "Preview mouse", Core.DeviceKind.Mouse, new(93), "Preview", now)]);
                using var timer = new System.Windows.Forms.Timer { Interval = Math.Clamp(previewSeconds, 1, 120) * 1000 };
                timer.Tick += (_, _) => context.ExitThread(); timer.Start();
                Application.Run(context);
                return 0;
            }
            if (args is ["--diagnose", var report])
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
                new BatteryMonitor().WriteDiagnosticsAsync(report, timeout.Token).GetAwaiter().GetResult();
                return 0;
            }
            using var mutex = new Mutex(true, @"Local\Battree.Tray." + UserId, out var first);
            if (!first) return 0;
            try
            {
                var smoke = args is ["--smoke-test", var seconds] && int.TryParse(seconds, out var n) ? Math.Clamp(n, 1, 120) : 0;
                using var context = new TrayContext(smoke);
                Application.Run(context);
            }
            finally { mutex.ReleaseMutex(); }
            return 0;
        }
        catch (Exception ex) { AppLog.Write("Startup failed", ex); return 1; }
    }
}
