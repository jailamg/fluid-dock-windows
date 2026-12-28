using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace FluidDock;

/// <summary>A dark sheet that grows out of the dock and closes when the user goes elsewhere.</summary>
public abstract class Sheet : Window
{
    protected const double Edge = 22; // room for the shadow
    protected readonly Border Body;
    private readonly ScaleTransform _grow = new(0.7, 0.5);
    private bool _leaving;

    /// <summary>False for a sheet that only comes up under the mouse.</summary>
    protected virtual bool TakesFocus => true;
    public bool IsLeaving => _leaving;
    protected virtual void OnLeaving() { }

    protected Sheet(Look look, double radius)
    {
        (WindowStyle, ResizeMode, AllowsTransparency, Background) = (WindowStyle.None, ResizeMode.NoResize, true, Brushes.Transparent);
        (ShowInTaskbar, Topmost, FontSize, ShowActivated) = (false, true, 13, TakesFocus);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        foreach (var (key, colour) in look.Palette()) Resources[key] = new SolidColorBrush(colour);
        SetResourceReference(ForegroundProperty, "Text");
        var line = look.Palette().TryGetValue("Line", out var l) ? l : Color.FromRgb(0x3A, 0x3A, 0x3E);
        // Text needs a calmer background than icons do, so a see-through dock gets a nearly solid sheet.
        Body = new Border { CornerRadius = new(radius), BorderThickness = new(1), BorderBrush = new SolidColorBrush(line), Background = new SolidColorBrush(Color.FromArgb(246, look.Colour.R, look.Colour.G, look.Colour.B)) };
        var shadow = new Border { CornerRadius = new(radius), Background = Body.Background, Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 3, Opacity = 0.35 }, CacheMode = new BitmapCache() };
        Content = new Grid { Margin = new(Edge), Children = { shadow, Body }, RenderTransform = _grow, RenderTransformOrigin = new(0.5, 1), Opacity = 0 };
        Deactivated += (_, _) => Leave();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Leave(); } };
        SourceInitialized += (_, _) => Native.MakeTool(new WindowInteropHelper(this).Handle, neverActive: !TakesFocus);
    }

    /// <summary>Places the sheet inside the screen, with the side that faces the dock at a point in real pixels.</summary>
    protected void MoveTo(Point at, Side side, Box screen)
    {
        var scale = Native.ScaleAt((screen.Left + screen.Right) / 2, (screen.Top + screen.Bottom) / 2);
        int width = (int)Math.Ceiling(Width * scale), height = (int)Math.Ceiling(Height * scale), edge = (int)(Edge * scale);
        var (left, top) = side switch
        {
            Side.Left => (at.X - edge, at.Y - height / 2.0), Side.Right => (at.X - width + edge, at.Y - height / 2.0),
            Side.Top => (at.X - width / 2.0, at.Y - edge), _ => (at.X - width / 2.0, at.Y - height + edge),
        };
        left = Math.Clamp(left, screen.Left - edge + 6, Math.Max(screen.Left - edge + 6, screen.Right - width + edge - 6));
        top = Math.Clamp(top, screen.Top - edge + 6, Math.Max(screen.Top - edge + 6, screen.Bottom - height + edge - 6));
        Native.Place(new WindowInteropHelper(this).Handle, (int)left, (int)top, width, height);
        ((Grid)Content).RenderTransformOrigin = new(Math.Clamp((at.X - left) / Math.Max(1, width), 0, 1), Math.Clamp((at.Y - top) / Math.Max(1, height), 0, 1));
    }

    protected void ShowAt(Point at, Side side, Box screen)
    {
        new WindowInteropHelper(this).EnsureHandle();
        MoveTo(at, side, screen);
        Show();
        MoveTo(at, side, screen); // once more: another screen can have another scale
        if (TakesFocus) Activate();
        Motion.To((Grid)Content, OpacityProperty, 1, 130);
        Bounce(null);
    }

    protected void Bounce(double? from = 0.93)
    {
        Motion.To(_grow, ScaleTransform.ScaleXProperty, 1, 420, Motion.Bouncy, from);
        Motion.To(_grow, ScaleTransform.ScaleYProperty, 1, 420, Motion.Bouncy, from);
    }

    /// <summary>Beside the dock, with the middle of the sheet at a tile.</summary>
    public void ShowBeside(Point tip, Side side, Box screen) => ShowAt(tip, side, screen);

    /// <summary>A picture with a name below it.</summary>
    protected static Button IconTile(string name, Image image, double width)
    {
        image.HorizontalAlignment = HorizontalAlignment.Center;
        var text = new TextBlock { Text = name, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Height = 33, Margin = new(0, 8, 0, 0) };
        var tile = new Button { Content = new StackPanel { Width = width - 10, Children = { image, text } }, Padding = new(3, 12, 3, 5), Width = width, ToolTip = name };
        tile.SetResourceReference(StyleProperty, "FlatButton");
        tile.SetResourceReference(ForegroundProperty, "Text");
        AutomationProperties.SetName(tile, name);
        return tile;
    }

    /// <summary>Lets a tile be dragged to the dock or to another app.</summary>
    protected void LetDrag(Button tile, Func<DataObject> data, DragDropEffects effects, Action after)
    {
        Point? from = null;
        tile.PreviewMouseLeftButtonDown += (_, e) => from = e.GetPosition(this);
        tile.PreviewMouseMove += (_, e) =>
        {
            if (from is not { } start || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - start).Length < 8) return;
            from = null;
            tile.ReleaseMouseCapture();
            try { DragDrop.DoDragDrop(tile, data(), effects); }
            finally { after(); }
        };
    }

    /// <summary>Sinks back into the dock, then closes.</summary>
    public async void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        IsHitTestVisible = false;
        OnLeaving();
        Motion.To((Grid)Content, OpacityProperty, 0, 140);
        Motion.To(_grow, ScaleTransform.ScaleYProperty, 0.75, 160);
        await Task.Delay(SystemParameters.ClientAreaAnimation ? 150 : 1);
        Close();
    }
}

public sealed record MenuRow(string Text, string Glyph, Action Do);

/// <summary>The menu of a tile. An own window, because a menu of a window that never takes the focus would not close by itself.</summary>
public sealed class MenuWindow : Sheet
{
    public MenuWindow(IReadOnlyList<MenuRow?> rows, Look look) : base(look, 16)
    {
        var list = new StackPanel { Margin = new(6) };
        KeyboardNavigation.SetDirectionalNavigation(list, KeyboardNavigationMode.Cycle);
        foreach (var row in rows)
        {
            if (row is null)
            {
                var line = new Border { Height = 1, Margin = new(10, 5, 10, 5) };
                line.SetResourceReference(Border.BackgroundProperty, "Line");
                list.Children.Add(line);
                continue;
            }
            var glyph = new TextBlock { Text = row.Glyph, FontSize = 14, Width = 24, VerticalAlignment = VerticalAlignment.Center };
            glyph.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
            var button = new Button
            {
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { glyph, new TextBlock { Text = row.Text, MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center } } },
                HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new(10, 7, 16, 7), FontSize = 13,
            };
            button.SetResourceReference(StyleProperty, "MenuItem");
            AutomationProperties.SetName(button, row.Text);
            button.Click += (_, _) => { Leave(); row.Do(); };
            list.Children.Add(button);
        }
        Body.Child = list;
        Body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        (Width, Height) = (Math.Max(190, Math.Ceiling(Body.DesiredSize.Width)) + 2 * Edge, Math.Ceiling(Body.DesiredSize.Height) + 2 * Edge);
    }
}

/// <summary>All installed apps, with a search box. A click opens one; the round button keeps it in the dock.</summary>
public sealed class LauncherWindow : Sheet
{
    private const double TileWidth = 104;
    private readonly WrapPanel _grid = new() { Margin = new(12, 0, 6, 12) };
    private readonly TextBox _search = new();
    private readonly TextBlock _nothing = new() { Text = "No app with that name", HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 60, 0, 0), Visibility = Visibility.Collapsed };
    private readonly List<(InstalledApp App, FrameworkElement Tile)> _tiles = [];
    private readonly Func<string, bool> _isKept;
    private readonly Action<InstalledApp> _keep;

    public LauncherWindow(Look look, Func<string, bool> isKept, Action<InstalledApp> keep) : base(look, 26)
    {
        (_isKept, _keep, Title) = (isKept, keep, "All apps");
        (Width, Height) = (TileWidth * 6 + 40 + 2 * Edge, 520 + 2 * Edge);
        _search.SetResourceReference(StyleProperty, "Field");
        _search.SetResourceReference(BackgroundProperty, "Raised");
        _search.SetResourceReference(TextBox.CaretBrushProperty, "Text");
        (_search.FontSize, _search.Padding, _search.Margin) = (15, new(6, 4, 6, 4), new(18, 18, 18, 10));
        AutomationProperties.SetName(_search, "Search apps");
        var hint = new TextBlock { Text = "Search apps", FontSize = 15, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new(33, 8, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        _nothing.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        _search.TextChanged += (_, _) => { hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Filter(); };
        _search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (_tiles.FirstOrDefault(t => t.Tile.Visibility == Visibility.Visible).App is { } first) Open(first);
        };
        var layout = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() } };
        layout.Children.Add(_search);
        layout.Children.Add(hint);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new(6, 0, 6, 12), Content = new Grid { Children = { _grid, _nothing } } };
        Grid.SetRow(scroll, 1);
        layout.Children.Add(scroll);
        Body.Child = layout;
        Loaded += async (_, _) => { _search.Focus(); await Fill(await Apps.ListAsync()); var fresh = await Apps.ListAsync(again: true); if (!fresh.SequenceEqual(_tiles.Select(t => t.App))) await Fill(fresh); };
    }

    public new void ShowBeside(Point inner, Side side, Box screen)
    {
        var scale = Native.ScaleAt((screen.Left + screen.Right) / 2, (screen.Top + screen.Bottom) / 2);
        var room = side switch { Side.Bottom => inner.Y - screen.Top, Side.Top => screen.Bottom - inner.Y, _ => screen.Height };
        Height = Math.Min(Height, room / scale);
        var gap = side switch { Side.Bottom => new Vector(0, -8), Side.Top => new(0, 8), Side.Left => new(8, 0), _ => new(-8, 0) };
        ShowAt(inner + gap, side, screen);
    }

    /// <summary>A few rows at a time, so that the sheet can move while it fills.</summary>
    private async Task Fill(IReadOnlyList<InstalledApp> apps)
    {
        _grid.Children.Clear();
        _tiles.Clear();
        foreach (var app in apps)
        {
            var tile = Tile(app);
            _tiles.Add((app, tile));
            _grid.Children.Add(tile);
            if (_tiles.Count % 12 == 0) await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        }
        Filter();
        _ = LoadPictures([.. _tiles]);
    }

    /// <summary>From the top down, in small groups, so that the sheet stays quick.</summary>
    private async Task LoadPictures((InstalledApp App, FrameworkElement Tile)[] tiles)
    {
        var pixels = (int)Math.Round(48 * VisualTreeHelper.GetDpi(this).DpiScaleX);
        foreach (var (app, tile) in tiles)
        {
            if (!IsLoaded) return;
            var picture = await Apps.PictureAsync(app.Id, pixels);
            if (picture is not null) ((Image)tile.Tag).Source = picture;
        }
    }

    private FrameworkElement Tile(InstalledApp app)
    {
        var image = new Image { Width = 48, Height = 48 };
        var open = IconTile(app.Name, image, TileWidth - 4);
        open.Click += (_, _) => Open(app);

        var keep = new Button { Width = 26, Height = 26, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 5, 7, 0) };
        keep.SetResourceReference(StyleProperty, "IconButton");
        void ShowKept()
        {
            var kept = _isKept(app.Id);
            keep.Content = kept ? "\uE73E" : "\uE710";
            keep.SetResourceReference(BackgroundProperty, kept ? "Accent" : "Soft");
            keep.SetResourceReference(ForegroundProperty, kept ? "OnAccent" : "Text");
            keep.Tag = kept;
            keep.ToolTip = kept ? "Remove from Dock" : "Keep in Dock";
            AutomationProperties.SetName(keep, $"{keep.ToolTip}: {app.Name}");
        }
        ShowKept();
        keep.Click += (_, _) => { _keep(app); ShowKept(); };

        var tile = new Grid { Width = TileWidth, Margin = new(0, 0, 0, 4), Tag = image, Children = { open, keep } };
        void ShowButton() => Motion.To(keep, OpacityProperty, tile.IsMouseOver || keep.IsKeyboardFocused || open.IsKeyboardFocused || keep.Tag is true ? 1 : 0, 140);
        keep.Opacity = keep.Tag is true ? 1 : 0;
        tile.MouseEnter += (_, _) => ShowButton();
        tile.MouseLeave += (_, _) => ShowButton();
        keep.IsKeyboardFocusedChanged += (_, _) => ShowButton();
        open.IsKeyboardFocusedChanged += (_, _) => ShowButton();

        LetDrag(open, () => { var data = new DataObject(); data.SetData(DockWindow.AppFormat, app.Id); return data; }, DragDropEffects.Copy, () => { ShowKept(); ShowButton(); });
        return tile;
    }

    private void Filter()
    {
        var words = _search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var any = false;
        foreach (var (app, tile) in _tiles)
        {
            var fits = words.All(w => app.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase));
            tile.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
            any |= fits;
        }
        _nothing.Visibility = any || _tiles.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void Open(InstalledApp app)
    {
        Leave();
        if (await Apps.OpenAsync(app.Id) is { } problem) Ask.Tell(problem, $"Could not open {app.Name}");
    }
}
