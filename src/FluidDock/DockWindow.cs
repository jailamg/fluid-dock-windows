using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace FluidDock;

/// <summary>The dock on the screen: where it is, when it shows, what is in it, and what happens on a click or a drop.</summary>
public sealed class DockWindow : Window
{
    /// <summary>An app dragged from the list of all apps.</summary>
    public const string AppFormat = "FluidDock.App";

    private readonly Settings _settings;
    private readonly DockView _view = new();
    private readonly Watcher _watcher = new();
    private readonly DispatcherTimer _hover = new();
    private readonly Dictionary<string, Tile> _tiles = [];
    private Seen _seen = new([], 0, false, false, false);
    private nint _hwnd;
    private Box _screen;
    private double _scale = 1;
    private int _picturePixels;
    private bool _engaged, _reserved, _outOfSight, _gone;
    private uint _taskbarCreated;
    private Look _look;
    private MenuWindow? _menu;
    private LauncherWindow? _launcher;
    private SettingsWindow? _settingsWindow;
    private DecorWindow? _decor;
    private PreviewWindow? _preview;
    private Sheet? _sheet; // an open folder or group
    private DateOnly _day;

    public DockWindow(Settings settings)
    {
        _settings = settings;
        _look = Look.From(settings);
        (Title, WindowStyle, ResizeMode, AllowsTransparency, Background) = ("Fluid Dock", WindowStyle.None, ResizeMode.NoResize, true, Brushes.Transparent);
        (ShowInTaskbar, ShowActivated, Topmost, AllowDrop, Content) = (false, false, true, true, _view);
        (Width, Height) = (10, 10);
        System.Windows.Automation.AutomationProperties.SetName(this, "Dock");
        ReadSettings();

        _hover.Tick += (_, _) => { _hover.Stop(); _engaged = MouseHere; ShowOrHide(); };
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); ShowPreview(); };
        _intoTimer.Tick += (_, _) => { _intoTimer.Stop(); if (_dragging && !_view.DraggedOff) _view.Into = _over; };
        MouseEnter += (_, _) => Consider(_view.Risen ? 1 : 130); // a short wait, so that passing the edge does not call it
        MouseLeave += (_, _) => { if (!_pressing) _view.MouseAt(null); WantPreview(null); Consider(420); };
        PreviewMouseMove += OnMove;
        PreviewMouseLeftButtonDown += OnDown;
        PreviewMouseLeftButtonUp += OnUp;
        PreviewMouseRightButtonUp += (_, e) => OpenMenu(_view.TileAt(At(e).X));
        PreviewMouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle && _view.TileAt(At(e).X) is { } t) { if (t.Kind == TileKind.App) Start(t); else if (t.Kind == TileKind.File) Open(t, t.Id); } };
        LostMouseCapture += (_, _) => { if (_dragging) FinishDrag(false); _pressing = false; };
        DragEnter += OnDragOver;
        DragOver += OnDragOver;
        DragLeave += (_, _) => { RemoveGap(); Consider(420); };
        Drop += OnDrop;

        PreviewMouseWheel += (_, e) => { if (_view.TileAt(At(e).X) is { Kind: TileKind.Launcher or TileKind.Profile }) NextProfile(e.Delta < 0 ? 1 : -1); };
        _pictureTimer.Tick += (_, _) => { _pictureTimer.Stop(); _picturePixels = PicturePixels; Load(); };
        SourceInitialized += OnSource;
        Loaded += (_, _) => { ShowTheme(); Sync(); ShowOrHide(); _watcher.Start(); };
#if DEBUG
        if (Environment.GetEnvironmentVariable("DOCK_PAGE") is { } first) Loaded += (_, _) => OpenSettings(first);
#endif
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(PlaceWindow);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

        _watcher.Changed += seen => Dispatcher.BeginInvoke(() => { _seen = seen; Sync(); ShowOrHide(); });
        _watcher.AskedElsewhere += spot => Dispatcher.BeginInvoke(() => { if (_settings.FollowMouse && !_dragging && _menu is null && _launcher is null && _sheet is null) GoTo(spot); });
        _watcher.Tick += () => Dispatcher.BeginInvoke(OnTick);
    }

    // ---- Window ----

    private void OnSource(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        Native.MakeTool(_hwnd, neverActive: true);
        _taskbarCreated = Native.RegisterMessage("TaskbarCreated");
        HwndSource.FromHwnd(_hwnd).AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
        {
            if (message == Native.WmMouseActivate) { handled = true; return Native.MaNoActivate; }
            if (message == _taskbarCreated) { _reserved = false; Dispatcher.BeginInvoke(PlaceWindow); } // Explorer started again and forgot us
            return 0;
        });
        PlaceWindow();
        ApplyTaskbar();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(PlaceWindow);

    private System.Drawing.Point _on; // a point on the screen it is on; the main one starts at 0,0

    private void GoTo(Spot spot)
    {
        _view.Rise(false);
        _view.Settle();
        _on = new(spot.X, spot.Y);
        PlaceWindow();
        _engaged = true;
        ShowOrHide();
        Consider(900);
    }

    private void PlaceWindow()
    {
        if (_hwnd == 0 || _gone) return;
        var screen = System.Windows.Forms.Screen.FromPoint(_on);
        var (all, work) = (screen.Bounds, screen.WorkingArea);
        _screen = new Box { Left = all.Left, Top = all.Top, Right = all.Right, Bottom = all.Bottom };
        _scale = Native.ScaleAt(all.Left + all.Width / 2, all.Top + all.Height / 2);
        _view.WidestBar = (_view.Side is Side.Left or Side.Right ? all.Height : all.Width) / _scale - 40;

        var side = _view.Side;
        if (_reserved && (_settings.When() != ShowWhen.Always || side != _reservedSide))
        {
            Native.Unreserve(_hwnd);
            _reserved = false;
            work = System.Windows.Forms.Screen.FromPoint(_on).WorkingArea;
        }
        _edge = side switch { Side.Left => work.Left, Side.Top => work.Top, Side.Right => work.Right, _ => work.Bottom };
        if (_settings.When() == ShowWhen.Always)
        {
            _edge = Native.Reserve(_hwnd, _screen, side, (int)Math.Ceiling((_view.RestHeight + 4) * _scale), first: !_reserved);
            (_reserved, _reservedSide) = (true, side);
        }
        var depth = (int)Math.Ceiling(_view.NeededDepth * _scale);
        switch (side)
        {
            case Side.Top: Native.Place(_hwnd, all.Left, _edge, all.Width, depth); break;
            case Side.Left: Native.Place(_hwnd, _edge, all.Top, depth, all.Height); break;
            case Side.Right: Native.Place(_hwnd, _edge - depth, all.Top, depth, all.Height); break;
            default: Native.Place(_hwnd, all.Left, _edge - depth, all.Width, depth); break;
        }
        LoadPictures();
        TellWatcher();
        _view.UpdateLayout(); // the decorations go by its new size
        PlaceTheme();
    }

    // ---- Theme ----

    /// <summary>The theme for today. Its window is only made when there is one.</summary>
    private void ShowTheme()
    {
        _day = DateOnly.FromDateTime(DateTime.Now);
        var theme = Festivals.Chosen(_settings.Theme, _day, _settings.Birthdays);
        if (theme is not null && _decor is null)
        {
            _decor = new DecorWindow(_view);
            _decor.Show();
            if (_outOfSight) Native.SetVisible(new WindowInteropHelper(_decor).Handle, false);
            PlaceTheme();
        }
        _decor?.Use(theme, _settings.ThemeFigure, string.Join(" & ", Festivals.BirthdaysOn(_settings.Birthdays, _day)));
    }

    private void PlaceTheme()
    {
        if (_decor is null || _hwnd == 0) return;
        var depth = (int)Math.Ceiling(_view.NeededDepth * _scale);
        _decor.Follow(_hwnd, _view.Side switch
        {
            Side.Top => new Box { Left = _screen.Left, Top = _edge },
            Side.Left => new Box { Left = _edge, Top = _screen.Top },
            Side.Right => new Box { Left = _edge - depth, Top = _screen.Top },
            _ => new Box { Left = _screen.Left, Top = _edge - depth },
        }, _view, _scale);
    }

    /// <summary>The edge the dock lies on: x for left and right, y for top and bottom.</summary>
    private int _edge;
    private Side _reservedSide;

    /// <summary>The inner side of the bar at rest, in the middle of the screen.</summary>
    private Point InnerMiddle
    {
        get
        {
            var deep = (int)(_view.RestHeight * _scale);
            double x = (_screen.Left + _screen.Right) / 2.0, y = (_screen.Top + _screen.Bottom) / 2.0;
            return _view.Side switch { Side.Left => new(_edge + deep, y), Side.Top => new(x, _edge + deep), Side.Right => new(_edge - deep, y), _ => new(x, _edge - deep) };
        }
    }

    private void TellWatcher()
    {
        var half = (int)(_view.RestWidth * _scale / 2);
        var inner = InnerMiddle;
        int x = (int)inner.X, y = (int)inner.Y;
        _watcher.DockIsAt(_view.Side switch
        {
            Side.Left => new Box { Left = _edge, Right = x, Top = y - half, Bottom = y + half },
            Side.Right => new Box { Left = x, Right = _edge, Top = y - half, Bottom = y + half },
            Side.Top => new Box { Left = x - half, Right = x + half, Top = _edge, Bottom = y },
            _ => new Box { Left = x - half, Right = x + half, Top = y, Bottom = _edge },
        }, _screen, _view.Side);
    }

    /// <summary>Where the mouse is, counted along the dock and towards its edge.</summary>
    private Point At(MouseEventArgs? e) => _view.ToDock(e?.GetPosition(_view) ?? Mouse.GetPosition(_view));
    private Point At(DragEventArgs e) => _view.ToDock(e.GetPosition(_view));

    private void OnTick()
    {
        if (_gone) return;
        if (_settings.HideTaskbar) Native.ShowTaskbars(false); // Windows brings it back by itself at times
        if (_menu is null && _launcher is null && _sheet is null && _preview is null && !_outOfSight) { Native.Raise(_hwnd); _decor?.StayBehind(_hwnd); }
        if (_preview is { IsLeaving: false } && !_previewTimer.IsEnabled && !MouseHere && !MouseInPreview) WantPreview(null);
        if (_settings.Numbers && ++_ticks % 15 == 0) CountNotifications();
        if (_day != DateOnly.FromDateTime(DateTime.Now)) ShowTheme();
        if (_engaged && !_hover.IsEnabled && !_pressing && !MouseHere) // it left without a word, as after a drag from another app
        {
            _view.MouseAt(null);
            Consider(200);
        }
    }

    // ---- When it shows ----

    /// <summary>Asks Windows itself: WPF does not notice where the mouse goes during a drag from another app.</summary>
    private bool MouseHere => Native.GetCursorPos(out var mouse) && Native.WindowFromPoint(mouse) == _hwnd;

    private void Consider(int milliseconds)
    {
        _hover.Stop();
        _hover.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _hover.Start();
    }

    private void ShowOrHide()
    {
        if (_hwnd == 0 || _gone) return;
        var busy = _dragging || _gap is not null || _menu is not null || _launcher is not null || _sheet is not null || _preview is not null || _settingsWindow is not null; // changes in Settings can be seen
        // Nothing comes up over a game or a video.
        var away = _seen.FullScreen && !busy;
        if (away != _outOfSight)
        {
            _outOfSight = away;
            _preview?.Leave();
            if (away) { _view.Rise(false); _view.Settle(); }
            Native.SetVisible(_hwnd, !away);
            if (_decor is not null) Native.SetVisible(new WindowInteropHelper(_decor).Handle, !away);
        }
#if DEBUG
        if (Environment.GetEnvironmentVariable("DOCK_TRACE") is { } trace) File.AppendAllText(trace + ".state", $"{DateTime.Now:ss.fff} covered {_seen.Covered} full {_seen.FullScreen} engaged {_engaged} here {MouseHere} drag {_dragging} gap {_gap is not null} menu {_menu is not null} all {_launcher is not null}\n");
#endif
        _view.Rise(!away && !_switching && (busy || _engaged || _settings.When() switch { ShowWhen.Always => true, ShowWhen.Uncovered => !_seen.Covered, _ => false }));
        _decor?.Wake();
    }

    // ---- Settings ----

    private void ReadSettings()
    {
        if (_view.Side != _settings.Side())
        {
            // Gone from the old edge before it comes up at the new one.
            _view.Rise(false);
            _view.Settle();
            _view.Side = _settings.Side();
        }
        _look = Look.From(_settings);
        _view.SetLook(_look);
        (_view.WantedIcon, _view.Zoom) = (_settings.IconSize, _settings.Zoom);
    }

    public void SettingsChanged()
    {
        _settings.Save();
        ReadSettings();
        if (_settings.Numbers) CountNotifications(); else _waiting = [];
        ShowTheme();
        Sync();
        PlaceWindow();
        ApplyTaskbar();
        ShowOrHide();
        _view.Wake();
    }

    private void ApplyTaskbar()
    {
        if (_settings.HideTaskbar)
        {
            if (_settings.TaskbarDidAutoHide is null)
            {
                _settings.TaskbarDidAutoHide = Native.TaskbarAutoHides;
                _settings.Save();
            }
            Native.TaskbarAutoHides = true; // gives its room to other windows
            Native.ShowTaskbars(false);
        }
        else if (_settings.TaskbarDidAutoHide is not null) PutTaskbarBack();
    }

    public void PutTaskbarBack()
    {
        if (_settings.TaskbarDidAutoHide is not { } before) return;
        Native.ShowTaskbars(true);
        Native.TaskbarAutoHides = before;
        _settings.TaskbarDidAutoHide = null;
        _settings.Save();
    }

    /// <summary>Before the app closes.</summary>
    public void LetGo()
    {
        _gone = true;
        _decor?.Close();
        _watcher.Dispose();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        if (_reserved) Native.Unreserve(_hwnd);
        PutTaskbarBack();
    }

    public void OpenSettings() => OpenSettings(null);

    public void OpenSettings(string? page)
    {
        if (_settingsWindow is not null) { if (page is not null) _settingsWindow.ShowPage(page); _settingsWindow.Activate(); return; }
        _settingsWindow = new SettingsWindow(_settings, SettingsChanged, UseProfile);
        _settingsWindow.Closed += (_, _) => { _settingsWindow = null; ShowOrHide(); };
        if (page is not null) _settingsWindow.ShowPage(page);
        _settingsWindow.Show();
        _settingsWindow.Activate();
        ShowOrHide();
    }

    // ---- What is in it ----

    private List<Pin> Pins => _settings.Pins ??= [];

    private Tile TileFor(string key, TileKind kind, string id = "", string name = "")
    {
        if (_tiles.TryGetValue(key, out var known)) return known;
        var tile = new Tile { Key = key, Kind = kind, Id = id, Name = name };
        if (_view.Tiles.Count == 0) tile.Presence.Settle(); // the first ones come up together with the bar
        _tiles[key] = tile;
        LoadPicture(tile);
        if (kind == TileKind.App) _ = FindExe(tile);
        return tile;
    }

    private async Task FindExe(Tile tile)
    {
        tile.Exe = Apps.Find(tile.Id)?.Exe;
        if (tile.Exe is not null || tile.Id.StartsWith(Apps.Folder, StringComparison.OrdinalIgnoreCase)) return;
        // A shortcut has to be read first; its open windows are found after that.
        tile.Exe = await Apps.Run(() => Apps.TargetOf(tile.Id));
        if (tile.Exe is not null && _view.Tiles.Any(t => t == tile || t.Members.Contains(tile))) Sync();
    }

    private static string KeyOf(string id) => "app:" + id.ToLowerInvariant();


    /// <summary>Makes the tiles match the settings and the open windows.</summary>
    private void Sync()
    {
        if (_dragging || _gone) return;
        var apps = Pins.Where(p => p.IsApp).Select(TileOf).ToList();
        var counts = _tiles.Values.ToDictionary(t => t, t => t.Windows.Count);
        foreach (var t in _tiles.Values.SelectMany(t => t.Members.Prepend(t))) t.Windows = [];

        var open = new List<Tile>();
        // Oldest first, so that new apps appear at the end.
        foreach (var window in _seen.Windows.Reverse())
        {
            var tile = apps.Concat(open).FirstOrDefault(t => t.Kind == TileKind.Group ? t.Members.Any(m => IsOf(window, m)) : IsOf(window, t));
            if (tile is null)
            {
                if (!_settings.ShowOpenApps || Identify(window) is not var (id, name)) continue;
                tile = TileFor(KeyOf(id), TileKind.App, id, name);
                tile.Pinned = false;
                tile.Exe ??= window.Exe;
                open.Add(tile);
            }
            tile.Windows.Insert(0, window); // the one in front first
            tile.Members.Find(m => IsOf(window, m))?.Windows.Insert(0, window);
        }
        // Open apps stay in the order in which they came.
        var places = _view.Tiles.ToList();
        open = open.OrderBy(t => places.IndexOf(t) is >= 0 and var i ? i : int.MaxValue).ToList();

        foreach (var tile in apps.Concat(open))
        {
            tile.Lit.Target = tile.Windows.Count > 0 ? 1 : 0;
            tile.Front.Target = tile.Windows.Any(w => w.Handle == _seen.Front) ? 1 : 0;
            if (tile.HopsLeft > 0 && tile.Windows.Count > counts.GetValueOrDefault(tile)) _view.Land(tile); // it has opened
        }

        var order = new List<Tile> { TileFor("launcher", TileKind.Launcher, name: "All apps") };
        if (_settings.Profiles.Count > 1)
        {
            var profile = TileFor("profile", TileKind.Profile);
            if (profile.Name != _settings.Profile) { profile.Name = _settings.Profile; LoadPicture(profile); }
            order.Add(profile);
        }
        order.AddRange(apps);
        if (open.Count > 0) { order.Add(TileFor("line:open", TileKind.Line)); order.AddRange(open); }
        order.Add(TileFor("line:files", TileKind.Line));
        order.AddRange(Pins.Where(p => !p.IsApp).Select(p => { var t = TileFor(KeyOf(p.Id), TileKind.File, p.Id, p.Name); t.Pinned = true; return t; }));
        order.Add(TileFor("bin", TileKind.Bin, name: "Recycle Bin"));
        if (_binFull != _seen.BinFull) { _binFull = _seen.BinFull; LoadPicture(_tiles["bin"]); }

        if (!order.SequenceEqual(_view.Tiles.Where(t => t is { Leaving: false, Kind: not TileKind.Gap })))
        {
            _view.Arrange(order);
            foreach (var old in _tiles.Where(t => !_view.Tiles.Contains(t.Value)).ToList()) _tiles.Remove(old.Key);
            TellWatcher();
            PlaceTheme(); // the bar has another length
        }
        Number();
        if (_preview is { IsLeaving: false } open_) { if (open_.Tile.Windows.Count == 0 || !_view.Tiles.Contains(open_.Tile)) ClosePreview(); else if (!open_.Tile.Windows.SequenceEqual(_previewed)) { _previewed = [.. open_.Tile.Windows]; open_.Refresh(_view.PointToScreen(_view.TipOf(open_.Tile))); } }
        _view.Wake();
#if DEBUG
        if (Environment.GetEnvironmentVariable("DOCK_TRACE") is { } trace)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => // once the window has its new size
            {
                var x = _view.Length / 2 - _view.RestWidth / 2;
                File.WriteAllLines(trace + ".tiles", order.Select(t => { var w = (t.Kind == TileKind.Line ? 0.34 : 1.16) * _view.Icon; x += w; return $"{(int)(x - w / 2 + _view.Icon * 0.13)}|{t.Kind}|{t.Pinned}|{t.Windows.Count}|{t.Name}"; }));
            });
        }
#endif
    }

    private bool _binFull;

    private static bool Same(string? a, string? b) => a is not null && a.Equals(b, StringComparison.OrdinalIgnoreCase);

    internal static bool IsOf(OpenWindow window, Tile tile)
    {
        var id = tile.Id.StartsWith(Apps.Folder, StringComparison.OrdinalIgnoreCase) ? tile.Id[Apps.Folder.Length..] : null;
        if (window.AppId is { } appId)
        {
            if (Same(appId, id)) return true;
            if (Apps.FindAppId(appId) is not null) return false; // it says it is another app, such as a web app in a browser
        }
        if (Same(window.Exe, tile.Exe) || Same(window.Exe, tile.Id)) return true;
        // Some apps start through an updater, so only the name is the same.
        return tile.Exe is not null && Same(Path.GetFileName(tile.Exe), "Update.exe") && Same(window.ExeName, tile.Name);
    }

    /// <summary>The installed app a window belongs to, or else its exe.</summary>
    internal static (string Id, string Name)? Identify(OpenWindow window)
    {
        if (window.AppId is { } appId && Apps.FindAppId(appId) is { } packaged) return (packaged.Id, packaged.Name);
        if (window.Exe is null) return null;
        var same = Apps.Known.Where(a => Same(a.Exe, window.Exe)).ToList();
        if ((same.FirstOrDefault(a => Same(a.Name, window.ExeName)) ?? same.FirstOrDefault()
            ?? Apps.Known.FirstOrDefault(a => Same(Path.GetFileName(a.Exe), "Update.exe") && Same(a.Name, window.ExeName))) is { } app) return (app.Id, app.Name);
        return (window.Exe, window.ExeName ?? Path.GetFileNameWithoutExtension(window.Exe));
    }

    // ---- Pictures ----

    /// <summary>Twice the size at rest: exactly halved it stays sharp, and it is large enough for the largest zoom.</summary>
    private int PicturePixels => (int)Math.Round(_view.WantedIcon * _scale) * 2;

    private void LoadPictures()
    {
        var pixels = PicturePixels;
        if (pixels == _picturePixels) return;
        if (_picturePixels == 0) { _picturePixels = pixels; Load(); return; }
        // A slider passes many sizes. Until it rests, the pictures there are only get scaled.
        _pictureTimer.Stop();
        _pictureTimer.Start();
    }

    private readonly DispatcherTimer _pictureTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private void Load() { foreach (var tile in _view.Tiles) LoadPicture(tile); }

    private async void LoadPicture(Tile tile)
    {
        if (tile.Kind == TileKind.Launcher) { _view.PaintLauncher(tile); return; }
        if (tile.Kind == TileKind.Profile) { _view.PaintProfile(tile, _settings.Profiles.FindIndex(p => Same(p.Name, tile.Name))); return; }
        if (tile.Kind == TileKind.Line) return;
        if (tile.Kind == TileKind.Group)
        {
            _view.PaintGroup(tile);
            if (_picturePixels == 0) return;
            foreach (var member in tile.Members.ToList()) member.Shown = await Apps.PictureAsync(member.Id, _picturePixels) ?? member.Shown;
            if (_gone) return;
            _view.PaintGroup(tile);
            _view.Wake();
            return;
        }
        if (tile.Shown is null) _view.Paint(tile, null);
        if (_picturePixels == 0) return;
        var picture = tile.Kind == TileKind.Bin ? await Apps.BinPictureAsync(_binFull, _picturePixels) : await Apps.PictureAsync(tile.Id, _picturePixels, tile.Kind == TileKind.App);
        if (picture is null || _gone) return;
        tile.Shown = picture;
        _view.Paint(tile, picture);
        _view.Wake();
    }

    // ---- Click and drag ----

    private Tile? _pressed;
    private Point _pressedAt;
    private bool _pressing, _dragging;

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _pressedAt = At(e);
        _pressed = _view.TileAt(_pressedAt.X);
        if (_pressed is null) return;
        _pressing = true;
        ClosePreview();
        _pressed.Press.Target = 1;
        _view.Wake();
        CaptureMouse();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        var at = At(e);
        if (_dragging) { DragTo(at); return; }
        if (_pressing && _pressed is { CanMove: true } && (at - _pressedAt).Length > 7)
        {
            _dragging = true;
            _pressed.Press.Target = 0;
            _view.DragStart(_pressed, at);
            return;
        }
        if (_pressing) return;
        _view.MouseAt(at);
        WantPreview(_view.Hover);
    }

    /// <summary>The others make room. Apps stay left of the line and files right of it.</summary>
    private void DragTo(Point at)
    {
        _view.DragTo(at);
        if (_view.DraggedOff || _pressed is null) { Over(null); return; }
        var others = _view.Tiles.Where(t => t != _pressed && !t.Leaving).ToList();
        // Held still over another app, it goes into it. Moved on, the others make room.
        var under = _pressed.Kind == TileKind.App ? others.Find(t => t is { IsApp: true, Pinned: true } && Math.Abs(at.X - t.Middle) < t.Width * (t == _view.Into ? 0.45 : 0.32)) : null;
        Over(under);
        if (_view.Into is not null) return;
        var (from, to) = PartFor(others, _pressed.IsApp, _pressed.Pinned);
        var index = from;
        while (index < to && at.X > others[index].Middle) index++;
        if (_view.Tiles.Where(t => !t.Leaving).ToList().IndexOf(_pressed) == index) return;
        others.Insert(index, _pressed);
        _view.Arrange(others);
    }

    private readonly DispatcherTimer _intoTimer = new() { Interval = TimeSpan.FromMilliseconds(330) };
    private Tile? _over;

    private void Over(Tile? tile)
    {
        if (tile == _over) return;
        _over = tile;
        _view.Into = null;
        _intoTimer.Stop();
        if (tile is not null) _intoTimer.Start();
    }

    private static (int From, int To) PartFor(List<Tile> tiles, bool app, bool pinned)
    {
        if (!app) return (tiles.FindIndex(t => t.Key == "line:files") + 1, tiles.Count - 1);
        var end = tiles.FindIndex(t => t.Kind == TileKind.Line);
        return (tiles.FindLastIndex(t => t.Kind is TileKind.Launcher or TileKind.Profile) + 1, pinned ? end : tiles.FindIndex(t => t.Key == "line:files")); // an open app can be moved among the kept ones, which keeps it
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pressing) return;
        var tile = _pressed!;
        tile.Press.Target = 0;
        if (_dragging) FinishDrag(_view.DraggedOff);
        else if (_view.TileAt(At(e).X) == tile && MouseHere) Click(tile);
        _pressing = false;
        ReleaseMouseCapture();
        _view.MouseAt(MouseHere ? At(e) : null);
        Consider(420);
        e.Handled = true;
    }

    private void FinishDrag(bool off)
    {
        var tile = _pressed!;
        _dragging = false;
        var into = off ? null : _view.Into;
        Over(null);
        if (into is not null)
        {
            _view.DragInto(into);
            var app = Pins.Find(p => Same(p.Id, tile.Id)) ?? new(tile.Id, tile.Name, true);
            if (Groups.Join(Pins, app, into.Id) is { } id) Turn(into, id);
            _settings.Save();
            Sync();
            return;
        }
        // An open app that is not kept has nothing to be removed from.
        var remove = off && tile.Pinned;
        _view.DragEnd(remove);
        if (remove) RemovePin(tile.Id);
        else SaveOrder(tile);
        _settings.Save();
        Sync();
    }

    private void SaveOrder(Tile moved)
    {
        var tiles = _view.Tiles.Where(t => !t.Leaving).ToList();
        if (moved is { Kind: TileKind.App, Pinned: false } && !Groups.Flat(Pins).Any(p => Same(p.Id, moved.Id)))
        {
            var line = tiles.FindIndex(t => t.Kind == TileKind.Line);
            if (tiles.IndexOf(moved) > line) return;
            Pins.Add(new(moved.Id, moved.Name, true));
            moved.Pinned = true;
        }
        _settings.Pins = Pins.OrderBy(p => tiles.FindIndex(t => t.Pinned && Same(t.Id, p.Id))).ToList();
    }

    private void Click(Tile tile)
    {
        switch (tile.Kind)
        {
            case TileKind.Launcher: OpenLauncher(); break;
            case TileKind.Bin: _view.Hop(tile, 1); Open(tile, "shell:RecycleBinFolder"); break;
            case TileKind.File: OpenFile(tile); break;
            case TileKind.Group: OpenGroup(tile); break;
            case TileKind.Profile: NextProfile(1); break;
            case TileKind.App when tile.Windows.Count == 0 || Keyboard.Modifiers == ModifierKeys.Shift: Start(tile); break;
            case TileKind.App:
                // In front already: the next window of the same app, or away with the only one.
                if (tile.Windows.All(w => w.Handle != _seen.Front) || Native.IsIconic(_seen.Front)) Native.BringForward(tile.Windows[0].Handle);
                else if (tile.Windows.Count > 1) Native.BringForward(tile.Windows[^1].Handle);
                else Native.Minimise(_seen.Front);
                break;
        }
    }

    private void Start(Tile tile) { _view.Hop(tile, 10); Open(tile, tile.Id); }

    private async void Open(Tile tile, string id, IReadOnlyList<string>? files = null)
    {
        if (await Apps.OpenAsync(id, files) is not { } problem) return;
        _view.Land(tile);
        Ask.Tell(problem, $"Could not open {tile.Name}");
    }

    // ---- Menu, all apps ----

    private void OpenMenu(Tile? tile)
    {
        if (_dragging || !_view.Risen) return;
        ClosePreview();
        var rows = new List<MenuRow?>();
        if (tile is { Kind: TileKind.App })
        {
            foreach (var w in tile.Windows.Take(10)) rows.Add(new(w.Title, "\uE737", () => Native.BringForward(w.Handle)));
            if (tile.Windows.Count > 0) rows.Add(null);
            rows.Add(new(tile.Windows.Count > 0 ? "Open another" : "Open", "\uE8A7", () => Start(tile)));
            if (tile.Pinned) rows.Add(new("Remove from Dock", "\uE77A", () => Unpin(tile.Id)));
            else rows.Add(new("Keep in Dock", "\uE718", () => Pin(new(tile.Id, tile.Name, true))));
            if (Path.IsPathRooted(tile.Exe ?? "") && File.Exists(tile.Exe)) rows.Add(new("Show in folder", "\uE838", () => Apps.ShowInFolder(tile.Exe!)));
            if (tile.Windows.Count > 0) rows.Add(new(tile.Windows.Count > 1 ? $"Close {tile.Windows.Count} windows" : "Close", "\uE711", () => { foreach (var w in tile.Windows.ToList()) Native.AskToClose(w.Handle); }));
        }
        else if (tile is { Kind: TileKind.File })
        {
            rows.Add(new("Open", "\uE8A7", () => Click(tile)));
            if (_settings.FoldersInDock && Directory.Exists(tile.Id)) rows.Add(new("Open in File Explorer", "\uE8B7", () => Open(tile, tile.Id)));
            rows.Add(new("Show in folder", "\uE838", () => Apps.ShowInFolder(tile.Id)));
            rows.Add(new("Remove from Dock", "\uE77A", () => Unpin(tile.Id)));
        }
        else if (tile is { Kind: TileKind.Group })
        {
            rows.Add(new("Open", "\uE8A7", () => OpenGroup(tile)));
            rows.Add(new("Separate the apps", "\uE8A9", () => { Groups.Split(Pins, tile.Id); _settings.Save(); Sync(); }));
            rows.Add(new("Remove from Dock", "\uE77A", () => Unpin(tile.Id)));
        }
        else if (tile is { Kind: TileKind.Profile })
        {
            rows.AddRange(ProfileRows());
            rows.Add(null);
            rows.Add(new("Change profiles…", "\uE70F", () => OpenSettings("Profiles")));
        }
        else if (tile is { Kind: TileKind.Bin })
        {
            rows.Add(new("Open", "\uE8A7", () => Click(tile)));
            if (_seen.BinFull) rows.Add(new("Empty Recycle Bin…", "\uE74D", () => _ = Apps.Run(() => { Native.EmptyBin(); return 0; })));
        }
        else
        {
            rows.Add(new("Add an app…", "\uE710", OpenLauncher));
            rows.Add(new("Add a folder…", "\uE8F4", AddFolder));
            rows.Add(null);
            if (_settings.Profiles.Count > 1) { rows.AddRange(ProfileRows()); rows.Add(null); }
            if (Updater.Found is { } update) rows.Add(new($"Update to {update.Version}…", "\uE896", () => OpenSettings("General")));
            rows.Add(new("Exit", "\uE7E8", () => Application.Current.Shutdown()));
        }
        if (tile is null or { Kind: TileKind.Launcher or TileKind.Bin }) rows.Insert(tile is null ? rows.Count - 1 : rows.Count, new("Dock settings…", "\uE713", OpenSettings));

        _view.Held = true;
        _view.Wake();
        var at = tile is null ? _view.TipAt(At((MouseEventArgs?)null).X) : _view.TipOf(tile);
        _menu = new MenuWindow(rows, _look);
        _menu.Closed += (_, _) =>
        {
            _menu = null;
            _view.Held = false;
            _view.MouseAt(MouseHere ? At((MouseEventArgs?)null) : null);
            Consider(420);
        };
        _menu.ShowBeside(_view.PointToScreen(at), _view.Side, _screen);
    }

    private bool _asking;

    private async void AddFolder()
    {
        if (_asking) return;
        _asking = true;
        try
        {
            if (await Ask.FolderAsync("Choose a folder for the Dock") is { } folder)
                Pin(new(folder, Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } name ? name : folder, false));
        }
        finally { _asking = false; }
    }

    public void OpenLauncher()
    {
        if (_launcher is not null) { _launcher.Leave(); return; }
        ClosePreview();
        _launcher = new LauncherWindow(_look, id => Groups.Flat(Pins).Any(p => Same(p.Id, id)), app => { if (Groups.Flat(Pins).Any(p => Same(p.Id, app.Id))) Unpin(app.Id); else Pin(new(app.Id, app.Name, true)); });
        _launcher.Closed += (_, _) => { _launcher = null; _view.Held = false; Consider(300); ShowOrHide(); };
        _view.MouseAt(null);
        _view.Held = true; // the icons stay small under the sheet
        ShowOrHide();
        _launcher.ShowBeside(InnerMiddle, _view.Side, _screen);
    }

    private void Pin(Pin pin, int at = -1)
    {
        if (Groups.Flat(Pins).Any(p => Same(p.Id, pin.Id))) return;
        if (at < 0) Pins.Add(pin); else Pins.Insert(Math.Min(at, Pins.Count), pin);
        _settings.Save();
        Sync();
    }

    private void Unpin(string id)
    {
        RemovePin(id);
        _settings.Save();
        Sync();
    }

    private void RemovePin(string id)
    {
        var gone = Pins.Find(p => Same(p.Id, id))?.Items ?? [new(id, "", true)];
        Groups.Remove(Pins, id);
        foreach (var pin in gone) if (!_settings.Keeps(pin.Id)) Apps.Forget(pin.Id);
    }

    // ---- Groups and folders ----

    private Tile TileOf(Pin pin)
    {
        var tile = TileFor(KeyOf(pin.Id), pin.Items is null ? TileKind.App : TileKind.Group, pin.Id, pin.Name);
        (tile.Pinned, tile.Name) = (true, pin.Name);
        if (pin.Items is { } items && !items.Select(p => p.Id).SequenceEqual(tile.Members.Select(m => m.Id)))
        {
            var before = tile.Members;
            tile.Members = items.Select(p => before.Find(m => m.Id == p.Id) ?? new Tile { Key = KeyOf(p.Id), Kind = TileKind.App, Id = p.Id, Name = p.Name, Pinned = true, Shown = _tiles.GetValueOrDefault(KeyOf(p.Id))?.Shown }).ToList();
            foreach (var fresh in tile.Members.Except(before)) _ = FindExe(fresh);
            LoadPicture(tile);
        }
        return tile;
    }

    /// <summary>A tile stands for another pin from now on, in the same place.</summary>
    private void Turn(Tile from, string id)
    {
        if (Pins.Find(p => Same(p.Id, id)) is not { } pin || Same(from.Id, id)) return;
        _view.Swap(from, TileOf(pin));
        _tiles.Remove(from.Key);
    }

    private void OpenSheet(Sheet sheet, Tile tile)
    {
        ClosePreview();
        _sheet = sheet;
        sheet.Closed += (_, _) => { if (_sheet == sheet) _sheet = null; _view.Held = false; _view.MouseAt(MouseHere ? At((MouseEventArgs?)null) : null); Consider(420); ShowOrHide(); };
        var tip = _view.PointToScreen(_view.TipOf(tile));
        _view.Held = true;
        ShowOrHide();
        sheet.ShowBeside(tip, _view.Side, _screen);
    }

    private void OpenGroup(Tile group)
    {
        if (_sheet is not null) { _sheet.Leave(); return; }
        OpenSheet(new GroupWindow(_look, group, app =>
        {
            if (app.Windows.Count > 0) Native.BringForward(app.Windows[0].Handle); else { _view.Hop(group, 10); Open(group, app.Id); }
        }, name =>
        {
            var at = Pins.FindIndex(p => Same(p.Id, group.Id));
            if (at < 0) return;
            Pins[at] = Pins[at] with { Name = name };
            _settings.Save();
            Sync();
        }, app =>
        {
            var at = Pins.FindIndex(p => Same(p.Id, group.Id));
            if (Pins.SelectMany(p => p.Items ?? []).FirstOrDefault(p => Same(p.Id, app.Id)) is not { } pin) return;
            Groups.Remove(Pins, app.Id);
            if (Pins.Count > at && !Same(Pins[at].Id, group.Id)) Turn(group, Pins[at].Id); // one was left
            Pins.Insert(Math.Min(at + 1, Pins.Count), pin);
            _settings.Save();
            Sync();
        }), group);
    }

    private async void OpenFile(Tile tile)
    {
        if (_sheet is not null) { _sheet.Leave(); return; }
        _view.Hop(tile, 1);
        if (!_settings.FoldersInDock || Keyboard.Modifiers == ModifierKeys.Shift || await Apps.Run(() => Directory.Exists(tile.Id) ? FolderWindow.Read(tile.Id)?.All ?? 0 : (int?)null) is not { } count) { Open(tile, tile.Id); return; }
        if (_sheet is null && _menu is null && !_dragging && !_gone) OpenSheet(new FolderWindow(_look, tile.Id, tile.Name, count), tile);
    }

    // ---- Pictures of the windows ----

    private readonly DispatcherTimer _previewTimer = new();
    private Tile? _wanted;
    private List<OpenWindow> _previewed = [];

    private bool MouseInPreview => _preview is not null && Native.GetCursorPos(out var mouse) && Native.WindowFromPoint(mouse) == _preview.Handle;

    /// <summary>The mouse is on a tile, or on none. A short wait lets it pass, and lets it cross over to the pictures.</summary>
    private void WantPreview(Tile? tile)
    {
        if (tile is not { IsApp: true, Windows.Count: > 0 } || !_settings.Previews || _menu is not null || _sheet is not null || _launcher is not null) tile = null;
        if (tile is null && _preview is null) { _previewTimer.Stop(); _wanted = null; return; }
        if (tile == _wanted && (_previewTimer.IsEnabled || tile == _preview?.Tile)) return;
        _wanted = tile;
        _previewTimer.Stop();
        if (tile is not null && tile == _preview?.Tile) return;
        _previewTimer.Interval = TimeSpan.FromMilliseconds(tile is null ? 320 : _preview is null ? 420 : 110);
        _previewTimer.Start();
    }

    private void ShowPreview()
    {
        if (MouseInPreview) return;
        if (_wanted is not { Windows.Count: > 0 } tile || !_view.Tiles.Contains(tile) || !MouseHere || _pressing || _gap is not null) { ClosePreview(); return; }
        if (_preview is null or { IsLeaving: true })
        {
            var sheet = _preview = new PreviewWindow(_look, window => { ClosePreview(); Native.BringForward(window.Handle); });
            sheet.Closed += (_, _) => { if (_preview == sheet) { _preview = null; _view.Quiet = false; } Consider(300); };
        }
        _view.Quiet = true;
        _previewed = [.. tile.Windows];
        _preview.ShowFor(tile, _view.PointToScreen(_view.TipOf(tile)), _view.Side, _screen);
        ShowOrHide();
    }

    private void ClosePreview()
    {
        _previewTimer.Stop();
        _wanted = null;
        _preview?.Leave();
    }

    // ---- Numbers ----

    private IReadOnlyList<Badges.Waiting> _waiting = [];
    private readonly Dictionary<string, DateTimeOffset> _looked = [];
    private int _ticks;
    private bool _counting;

    private async void CountNotifications()
    {
        if (_counting) return;
        _counting = true;
        var waiting = await Task.Run(Badges.ReadAsync);
        _counting = false;
        if (_gone || !_settings.Numbers) return;
        _waiting = waiting;
        Number();
        _view.Wake();
    }

    /// <summary>Notifications from before the app was last in front have been seen.</summary>
    private void Number()
    {
        foreach (var tile in _view.Tiles.Where(t => t.IsApp))
        {
            var count = 0;
            foreach (var app in tile.Kind == TileKind.Group ? tile.Members : [tile])
            {
                if (app.Windows.Any(w => w.Handle == _seen.Front)) _looked[app.Key] = DateTimeOffset.Now;
                if (!_settings.Numbers) continue;
                var since = _looked.GetValueOrDefault(app.Key);
                var waiting = _waiting.Count(n => n.Since > since && (Same(Apps.Folder + n.AppId, app.Id) || app.Windows.Any(w => Same(w.AppId, n.AppId))));
                count += Math.Max(waiting, app.Windows.Select(w => Badges.InTitle(w.Title)).DefaultIfEmpty().Max());
            }
            tile.Badge = count;
        }
    }

    // ---- Profiles ----

    private bool _switching;

    private IEnumerable<MenuRow> ProfileRows() => _settings.Profiles.Select(p => new MenuRow(p.Name, Same(p.Name, _settings.Profile) ? "\uE73E" : "", () => UseProfile(p.Name)));

    private void NextProfile(int step)
    {
        if (_settings.Profiles.Count < 2 || _switching) return;
        var now = _settings.Profiles.FindIndex(p => Same(p.Name, _settings.Profile));
        UseProfile(_settings.Profiles[(now + step + _settings.Profiles.Count) % _settings.Profiles.Count].Name);
    }

    /// <summary>The dock sinks, and comes up as the other one.</summary>
    private async void UseProfile(string name)
    {
        if (_switching || _dragging || Same(name, _settings.Profile)) return;
        _switching = true;
        ClosePreview();
        ShowOrHide();
        await Task.Delay(SystemParameters.ClientAreaAnimation ? 230 : 1);
        _switching = false;
        if (_gone) return;
        if (_settings.UseProfile(name)) _settings.Save();
        Sync();
        _view.Settle();
        _settingsWindow?.ShowProfiles();
        ShowOrHide();
    }

    // ---- Things dropped on it ----

    private Tile? _gap;

    private void RemoveGap()
    {
        if (_gap is not { } gap) return;
        _gap = null;
        gap.Leaving = true;
        gap.Presence.Target = 0;
        _view.Wake();
        ShowOrHide();
    }

    private static string[] FilesIn(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files ? files : [];

    /// <summary>What letting go here would do: put files in the bin, open them with an app, or add them.</summary>
    private (string Kind, Tile? On) DropMeans(DragEventArgs e, string[] files)
    {
        if (e.Data.GetDataPresent(AppFormat)) return ("add", null);
        if (files.Length == 0) return ("", null);
        var on = _view.TileAt(At(e).X);
        if (on is { Kind: TileKind.Bin }) return ("bin", on);
        var documents = files.All(f => !Apps.IsProgram(f));
        if (documents && on is { Kind: TileKind.App }) return on.Exe is not null && File.Exists(on.Exe) ? ("open", on) : ("", null);
        return ("add", null);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _hover.Stop();
        ClosePreview();
        _engaged = true;
        var files = FilesIn(e);
        var (kind, _) = DropMeans(e, files);
        e.Effects = kind switch { "bin" => e.AllowedEffects & DragDropEffects.Move, "open" or "add" => e.AllowedEffects & (DragDropEffects.Copy | DragDropEffects.Link), _ => DragDropEffects.None };
        if (kind == "add") ShowGap(At(e).X, files.Length == 0 || files.Any(Apps.IsProgram)); else RemoveGap();
        ShowOrHide();
    }

    private void ShowGap(double x, bool app)
    {
        var others = _view.Tiles.Where(t => t.Kind != TileKind.Gap && !t.Leaving).ToList();
        var (from, to) = PartFor(others, app, pinned: true);
        var index = from;
        while (index < to && x > others[index].Middle) index++;
        if (_gap is not null && _view.Tiles.Where(t => !t.Leaving).ToList().IndexOf(_gap) == index) return;
        _gap ??= new Tile { Key = "gap", Kind = TileKind.Gap };
        others.Insert(index, _gap);
        _view.Arrange(others);
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var files = FilesIn(e);
        var (kind, on) = DropMeans(e, files);
        var app = e.Data.GetDataPresent(AppFormat) ? e.Data.GetData(AppFormat) as string : null;
        // Counted before the gap closes: how many kept things of the same sort are in front of it.
        var place = _gap is null ? -1 : _view.Tiles.TakeWhile(t => t != _gap).Count(t => t.Pinned && !t.Leaving && t.IsApp == (app is not null || files.Any(Apps.IsProgram)) && t.Kind is TileKind.App or TileKind.Group or TileKind.File);
        RemoveGap();
        Consider(900);
        if (kind == "bin") { e.Effects = DragDropEffects.Move; await Apps.Run(() => { Native.Recycle(files); return 0; }); return; }
        if (kind == "open") { _view.Hop(on!, 1); Open(on!, on!.Exe!, files); return; }
        if (kind != "add") return;
        e.Effects = DragDropEffects.Copy;
        List<Pin> pins;
        if (app is not null)
        {
            // It can come out of a group, and then it leaves that.
            var kept = Pins.SelectMany(p => p.Items ?? []).FirstOrDefault(p => Same(p.Id, app));
            if (kept is not null) Groups.Remove(Pins, app);
            pins = kept is not null ? [kept] : Apps.Find(app) is { } known ? [new(known.Id, known.Name, true)] : [];
        }
        else
        {
            try { pins = await Apps.Run(() => files.Take(20).Select(Apps.PinFor).ToList()); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Ask.Tell(x.Message, "Could not add this to the Dock"); return; }
        }
        // The place counts only its own sort; the list holds both.
        foreach (var pin in Enumerable.Reverse(pins))
        {
            var same = Pins.Where(p => p.IsApp == pin.IsApp).ToList();
            Pin(pin, place < 0 || place >= same.Count ? -1 : Pins.IndexOf(same[place]));
        }
    }
}
