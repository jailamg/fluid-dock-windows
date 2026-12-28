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
        if (await Updater.TakePlaceAsync(e.Args)) { Shutdown(); return; } // this copy only came to replace the old one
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
        menu.Items.Add("Check for updates…", null, (_, _) => { _dock.OpenSettings("General"); _ = Updater.CheckAsync(quiet: false); });
        menu.Items.Add("-");
        menu.Items.Add("Exit", null, (_, _) => Shutdown());
        _tray = new System.Windows.Forms.NotifyIcon { Icon = TrayIcon(), Text = "Fluid Dock", ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, a) => { if (a.Button == System.Windows.Forms.MouseButtons.Left) _dock.OpenSettings(); };

        if (e.Args.Contains(Updater.Done)) _tray.ShowBalloonTip(5000, "Fluid Dock", $"Updated to version {Updater.Current}.", System.Windows.Forms.ToolTipIcon.None);
        if (e.Args.Contains(Updater.NotDone)) Ask.Tell("The new version could not be put in place, so this is still the old one. Another program may have been using the file. Try again from Settings, General.", "Fluid Dock");
        _ = Updater.CleanUpAsync();
        _ = LookForUpdatesAsync(settings);
    }

    /// <summary>Once a day, a little after the start. A new version is told once; after that it is in the menu and in Settings.</summary>
    private async Task LookForUpdatesAsync(Settings settings)
    {
        _tray!.BalloonTipClicked += (_, _) => _dock!.OpenSettings("General");
        var last = DateTime.MinValue;
        for (var wait = TimeSpan.FromSeconds(30); ; wait = TimeSpan.FromMinutes(10))
        {
            await Task.Delay(wait);
            if (!settings.CheckForUpdates || DateTime.UtcNow - last < TimeSpan.FromDays(1)) continue;
            last = DateTime.UtcNow;
            await Updater.CheckAsync(quiet: true);
            if (Updater.Found is not { } found || settings.ToldOfVersion == found.Version.ToString()) continue;
            settings.ToldOfVersion = found.Version.ToString();
            settings.Save();
            _tray.ShowBalloonTip(5000, $"Fluid Dock {found.Version} is ready", "Click here to see what is new.", System.Windows.Forms.ToolTipIcon.None);
        }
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
