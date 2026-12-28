using System.Windows;

namespace FluidDock;

public partial class App : Application
{
    private Mutex? _single;
    private System.Windows.Forms.NotifyIcon? _tray;
    private DockWindow? _dock;

#if DEBUG
    /// <summary>For the checks, which need the styles but not a dock.</summary>
    internal static bool OnlyStyles;
#endif

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
#if DEBUG
        if (OnlyStyles) return;
#endif
#if DEBUG
        const string name = @"Local\FluidDock.Debug"; // can run beside the released app
#else
        const string name = @"Local\FluidDock.App";
#endif
        _single = new Mutex(true, name, out var first);
        if (!first) { Shutdown(); return; }
        // Whatever goes wrong, the taskbar comes back.
        DispatcherUnhandledException += (_, _) => _dock?.PutTaskbarBack();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => _dock?.PutTaskbarBack();
        SessionEnding += (_, _) => _dock?.PutTaskbarBack();

        var settings = Settings.Load();
        var apps = await Apps.ListAsync();
        if (settings.Pins is null)
        {
            settings.Pins = Apps.Defaults(apps);
            settings.Save();
        }
        _dock = new DockWindow(settings);
        _dock.Closed += (_, _) => Shutdown();
        _dock.Show();

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("All apps", null, (_, _) => _dock.OpenLauncher());
        menu.Items.Add("Settings…", null, (_, _) => _dock.OpenSettings());
        menu.Items.Add("-");
        menu.Items.Add("Exit", null, (_, _) => Shutdown());
        _tray = new System.Windows.Forms.NotifyIcon { Icon = TrayIcon(), Text = "Fluid Dock", ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, a) => { if (a.Button == System.Windows.Forms.MouseButtons.Left) _dock.OpenSettings(); };
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _dock?.LetGo();
        _tray?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }

    private static System.Drawing.Icon TrayIcon()
    {
        using var file = GetResourceStream(new Uri("pack://application:,,,/FluidDock;component/app.ico")).Stream;
        return new System.Drawing.Icon(file, System.Windows.Forms.SystemInformation.SmallIconSize);
    }
}
