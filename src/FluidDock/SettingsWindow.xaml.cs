using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace FluidDock;

public partial class SettingsWindow : Window
{
    private readonly Settings _settings;
    private readonly Action _changed;
    private int _page;

    public SettingsWindow(Settings settings, Action changed)
    {
        InitializeComponent();
        (_settings, _changed) = (settings, changed);
        SourceInitialized += (_, _) => Native.DarkTitleBar(new WindowInteropHelper(this).Handle);

        // A slider sends many values while it moves; the disk and the dock need only a few of them.
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        later.Tick += (_, _) => { later.Stop(); _changed(); };
        Closed += (_, _) => { if (later.IsEnabled) { later.Stop(); _changed(); } };
        (SizeSlider.Value, ZoomSlider.Value) = (_settings.IconSize, _settings.Zoom);
        SizeSlider.ValueChanged += (_, e) => { _settings.IconSize = Math.Round(e.NewValue); if (!later.IsEnabled) later.Start(); };
        ZoomSlider.ValueChanged += (_, e) => { _settings.Zoom = Math.Round(e.NewValue, 2); if (!later.IsEnabled) later.Start(); };

        void ExplainShow() => ShowHelp.Text = _settings.When() switch
        {
            ShowWhen.Always => "Other windows stop beside the dock.",
            ShowWhen.Uncovered => "Sinks away when a window needs the room. Move the mouse to that edge of the screen to call it.",
            _ => "Move the mouse to that edge of the screen to call it.",
        };
        ExplainShow();
        Choices(SideChoices, [("Bottom", Side.Bottom), ("Left", Side.Left), ("Right", Side.Right), ("Top", Side.Top)], _settings.Side(), v => _settings.Position = v.ToString());
        Choices(ShowChoices, [("Always", nameof(ShowWhen.Always)), ("When nothing covers it", nameof(ShowWhen.Uncovered)), ("Only when called", nameof(ShowWhen.OnHover))],
            _settings.When().ToString(), v => { _settings.Show = v; ExplainShow(); });
        Choices(OpenChoices, [("Show", true), ("Hide", false)], _settings.ShowOpenApps, v => _settings.ShowOpenApps = v);
        Choices(ScreenChoices, [("Goes where I call it", true), ("Stays on one screen", false)], _settings.FollowMouse, v => _settings.FollowMouse = v);
        Choices(TaskbarChoices, [("Leave as it is", false), ("Hide", true)], _settings.HideTaskbar, v => _settings.HideTaskbar = v);

        var look = FluidDock.Look.From(_settings);
        Choices(ShapeChoices, [("Dock", BarShape.Dock), ("Round", BarShape.Round), ("Attached to the edge", BarShape.Edge)], look.Shape, v => _settings.BarShape = v.ToString());
        Choices(FinishChoices, [("See-through", BarFinish.Glass), ("Solid", BarFinish.Solid), ("Gradient", BarFinish.Gradient)], look.Finish, v => _settings.BarFinish = v.ToString());
        ShowColours();

        void ExplainTheme()
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var next = Festivals.Next(today) is { } n ? $" Next: {Festivals.Name(n.Theme)}, from {n.From.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}." : "";
            ThemeHelp.Text = _settings.Theme == Festivals.Auto ? $"Today: {(Festivals.On(today) is { } now ? Festivals.Name(now) : "no festival")}.{next}" : "";
            ThemeHelp.Visibility = ThemeHelp.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        ExplainTheme();
        Choices(ThemeChoices, [("By the calendar", Festivals.Auto), ("Off", Festivals.Off), .. Enum.GetValues<Theme>().Select(t => (Festivals.Name(t), t.ToString()))],
            _settings.Theme, v => { _settings.Theme = v; ExplainTheme(); });
        Choices(FigureChoices, [("Show", true), ("Hide", false)], _settings.ThemeFigure, v => _settings.ThemeFigure = v);

        Choices(StartupChoices, [("On", true), ("Off", false)], Startup.IsOn, v =>
        {
            try { Startup.Set(v); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            { (StartupStatus.Text, StartupStatus.Visibility) = ("Windows did not allow this change.", Visibility.Visible); }
        });

        var about = FileVersionInfo.GetVersionInfo(Environment.ProcessPath!);
        AboutName.Text = $"Fluid Dock {about.ProductVersion}";
        AboutDeveloper.Text = about.LegalCopyright;
        ((RadioButton)Pages.Children[0]).IsChecked = true;
    }

    private void Choices<T>(Panel panel, (string Text, T Value)[] choices, T now, Action<T> choose)
    {
        foreach (var (text, value) in choices)
        {
            var choice = new RadioButton { Style = (Style)FindResource("Choice"), Content = text, GroupName = panel.Name, IsChecked = Equals(value, now) };
            choice.Checked += (_, _) => { choose(value); _changed(); };
            panel.Children.Add(choice);
        }
    }

    private void ShowColours()
    {
        ColourChoices.Children.Clear();
        var presets = FluidDock.Look.Presets.ToList();
        if (!presets.Any(p => p.Colour.Equals(_settings.BarColour, StringComparison.OrdinalIgnoreCase)) && FluidDock.Look.Parse(_settings.BarColour) is not null) presets.Add(("Your own", _settings.BarColour));
        foreach (var (name, colour) in presets)
        {
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("Swatch"), Background = new SolidColorBrush(FluidDock.Look.Parse(colour)!.Value), ToolTip = name, GroupName = "Colour",
                IsChecked = colour.Equals(_settings.BarColour, StringComparison.OrdinalIgnoreCase),
            };
            AutomationProperties.SetName(swatch, name);
            swatch.Checked += (_, _) => { _settings.BarColour = colour; _changed(); };
            ColourChoices.Children.Add(swatch);
        }
    }

    private void OwnColour_Click(object sender, RoutedEventArgs e)
    {
        var now = FluidDock.Look.Parse(_settings.BarColour) ?? Colors.Black;
        using var ask = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(now.R, now.G, now.B) };
        if (ask.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        _settings.BarColour = FluidDock.Look.Text(Color.FromRgb(ask.Color.R, ask.Color.G, ask.Color.B));
        ShowColours();
        _changed();
    }

    private void Page_Checked(object sender, RoutedEventArgs e)
    {
        var page = Pages.Children.IndexOf((UIElement)sender);
        var down = page >= _page ? 1 : -1;
        _page = page;
        for (var i = 0; i < PageHost.Children.Count; i++) PageHost.Children[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
        Motion.To(PageMove, TranslateTransform.YProperty, page * 38, 420, Motion.Bouncy);
        Motion.Enter(PageHost.Children[page], 0, 22 * down);
    }
}
