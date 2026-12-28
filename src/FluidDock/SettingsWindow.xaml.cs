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
    private readonly Action<string>? _useProfile;
    private Action _explainTheme = () => { };
    private int _page;

    public SettingsWindow(Settings settings, Action changed, Action<string>? useProfile = null)
    {
        InitializeComponent();
        (_settings, _changed, _useProfile) = (settings, changed, useProfile);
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

        Choices(PreviewChoices, [("Show", true), ("Hide", false)], _settings.Previews, v => _settings.Previews = v);
        Choices(FolderChoices, [("Open above the dock", true), ("Open in File Explorer", false)], _settings.FoldersInDock, v => _settings.FoldersInDock = v);
        Choices(NumberChoices, [("Show", true), ("Hide", false)], _settings.Numbers, v => { _settings.Numbers = v; ExplainNumbers(); });
        ExplainNumbers();
        ShowProfiles();
        ShowBirthdays();

        var look = FluidDock.Look.From(_settings);
        Choices(ShapeChoices, [("Dock", BarShape.Dock), ("Round", BarShape.Round), ("Attached to the edge", BarShape.Edge)], look.Shape, v => _settings.BarShape = v.ToString());
        Choices(FinishChoices, [("See-through", BarFinish.Glass), ("Solid", BarFinish.Solid), ("Gradient", BarFinish.Gradient)], look.Finish, v => _settings.BarFinish = v.ToString());
        ShowColours();

        void ExplainTheme()
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var next = Festivals.Next(today) is { } n ? $" Next: {Festivals.Name(n.Theme)}, from {n.From.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}." : "";
            ThemeHelp.Text = _settings.Theme == Festivals.Auto ? $"Today: {(Festivals.BirthdaysOn(_settings.Birthdays, today) is { Count: > 0 } who ? $"birthday of {string.Join(" & ", who)}" : Festivals.On(today) is { } now ? Festivals.Name(now) : "no festival")}.{next}" : "";
            ThemeHelp.Visibility = ThemeHelp.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        ExplainTheme();
        _explainTheme = ExplainTheme;
        Choices(ThemeChoices, [("By the calendar", Festivals.Auto), ("Off", Festivals.Off), .. Enum.GetValues<Theme>().Select(t => (Festivals.Name(t), t.ToString()))],
            _settings.Theme, v => { _settings.Theme = v; ExplainTheme(); });
        Choices(FigureChoices, [("Show", true), ("Hide", false)], _settings.ThemeFigure, v => _settings.ThemeFigure = v);

        Choices(StartupChoices, [("On", true), ("Off", false)], Startup.IsOn, v =>
        {
            try { Startup.Set(v); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            { (StartupStatus.Text, StartupStatus.Visibility) = ("Windows did not allow this change.", Visibility.Visible); }
        });

        Choices(UpdateChoices, [("On", true), ("Off", false)], _settings.CheckForUpdates, v => _settings.CheckForUpdates = v);
        Updater.Changed += ShowUpdate;
        Closed += (_, _) => Updater.Changed -= ShowUpdate;
        ShowUpdate();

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

    public void ShowPage(string name) { foreach (RadioButton page in Pages.Children) if (page.Content as string == name) page.IsChecked = true; }

    // ---- Updates ----

    private void ShowUpdate()
    {
        static Visibility If(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        UpdateStatus.Text = Updater.Status;
        UpdateStatus.Visibility = If(Updater.Status.Length > 0);
        UpdateNotes.Text = Updater.Found?.Notes ?? "";
        UpdateNotes.Visibility = If(UpdateNotes.Text.Length > 0);
        UpdateButton.Content = Updater.Found is { } found ? $"Update to {found.Version}" : "Check for updates";
        UpdateButton.IsEnabled = !Updater.Busy;
        UpdatePage.Visibility = If(Updater.Found is not null);
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (Updater.Found is null) await Updater.CheckAsync(quiet: false);
        else if (await Updater.InstallAsync()) Application.Current.Shutdown();
    }

    private void UpdatePage_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(Updater.Page) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { } // no browser
    }

    private void ExplainNumbers()
    {
        var allowed = Badges.Allowed;
        NumberHelp.Text = allowed == true
            ? "How many notifications an app has waiting. Only the count is used, never what they say."
            : "From apps that write a number in the title of their window. Windows does not let Fluid Dock count notifications yet.";
        NumberAsk.Visibility = allowed != true && _settings.Numbers ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void NumberAsk_Click(object sender, RoutedEventArgs e)
    {
        try { await Windows.UI.Notifications.Management.UserNotificationListener.Current.RequestAccessAsync(); }
        catch (Exception) { } // a Windows without it; the text below stays as it is
        ExplainNumbers();
        if (Badges.Allowed != true) NumberHelp.Text = "Windows said no. It can be changed in Windows Settings, Privacy & security, Notifications.";
        _changed();
    }

    // ---- Profiles ----

    public void ShowProfiles()
    {
        ProfileList.Children.Clear();
        foreach (var profile in _settings.Profiles)
        {
            var current = profile.Name == _settings.Profile;
            var name = new TextBox { Text = profile.Name, MaxLength = 24, Padding = new(6, 5, 6, 5), Style = (Style)FindResource("Field"), Background = (Brush)FindResource("Soft"), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(name, "Name of the profile");
            void Rename() { if (_settings.Profiles.Contains(profile) && name.Text != profile.Name) { name.Text = _settings.RenameProfile(profile.Name, name.Text); _changed(); } }
            name.LostKeyboardFocus += (_, _) => Rename();
            name.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Rename(); };
            var use = new Button { Content = current ? "In use" : "Use", IsEnabled = !current, Margin = new(8, 0, 0, 0), Style = (Style)FindResource("Chip") };
            use.Click += (_, _) => { Rename(); _useProfile?.Invoke(profile.Name); };
            var delete = new Button { Content = "Delete", IsEnabled = !current, Margin = new(8, 0, 0, 0), Style = (Style)FindResource("Chip"), ToolTip = "The apps themselves stay on the PC" };
            delete.Click += (_, _) =>
            {
                if (delete.Content as string == "Delete") { delete.Content = "Really delete?"; return; }
                _settings.RemoveProfile(profile.Name);
                ShowProfiles();
                _changed();
            };
            delete.LostKeyboardFocus += (_, _) => delete.Content = "Delete";
            Row(ProfileList, name, use, delete);
        }
    }

    private static void Row(Panel list, UIElement wide, params UIElement[] right)
    {
        var row = new DockPanel { Margin = new(0, 0, 0, 9) };
        foreach (var part in right.Reverse()) { DockPanel.SetDock(part, Dock.Right); row.Children.Add(part); }
        row.Children.Add(wide);
        list.Children.Add(row);
    }

    private void AddProfile_Click(object sender, RoutedEventArgs e)
    {
        _settings.AddProfile("Profile");
        ShowProfiles();
        _changed();
    }

    // ---- Birthdays ----

    private void ShowBirthdays()
    {
        BirthdayList.Children.Clear();
        foreach (var birthday in _settings.Birthdays.OrderBy(b => b.Month).ThenBy(b => b.Day))
        {
            var text = new TextBlock { Text = $"{birthday.Name}, {new DateTime(2024, birthday.Month, birthday.Day).ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}", VerticalAlignment = VerticalAlignment.Center, Margin = new(2, 0, 0, 0) };
            var remove = new Button { Content = "Remove", Style = (Style)FindResource("Chip") };
            AutomationProperties.SetName(remove, $"Remove {birthday.Name}");
            remove.Click += (_, _) => { _settings.Birthdays.Remove(birthday); ShowBirthdays(); _explainTheme(); _changed(); };
            Row(BirthdayList, text, remove);
        }
    }

    private void AddBirthday_Click(object sender, RoutedEventArgs e)
    {
        if (BirthdayName.Text.Trim() is not { Length: > 0 } name) { BirthdayName.Focus(); return; }
        if (Festivals.ParseDay(BirthdayDay.Text) is not var (day, month)) { BirthdayHelp.Text = "Write the day and then the month, for example 14/3."; BirthdayDay.Focus(); return; }
        _settings.Birthdays.Add(new(name, day, month));
        BirthdayName.Text = BirthdayDay.Text = "";
        ShowBirthdays();
        _explainTheme();
        _changed();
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
