// The introduction film, drawn by the dock itself, picture by picture: DockCheck film <file.mp4> | film <folder> <seconds> <seconds> ... for stills
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FluidDock;

static class Film
{
    const int Rate = 60;
    // Tall is for telephones: words above, the dock in the middle, and nothing that matters where TikTok and Instagram put their buttons
    static bool Tall;
    static int Wide = 1920, High = 1080;
    static double Unit = 1.5;
    static double StageWide => Wide / Unit; // the stage is measured like the dock's own window
    static double StageHigh => Tall ? 1280 : High / Unit;
    const double Rests = 1420; // where the floor of the stage is in the tall film
    const double Bar = 2.4; // of the music; scenes change on it
    static readonly double A = 0, B = 2 * Bar, C = 5 * Bar, D = 7 * Bar, E = 10 * Bar, F = 13 * Bar, G = 15.5 * Bar, H = 19 * Bar, I = 23 * Bar, J = 28 * Bar, End = 31.5 * Bar;

    static double _t;
    static readonly List<(double At, Action Do)> _script = [];
    static readonly List<(double From, double To, Func<Point> Where)> _moves = [];
    static readonly List<(double At, string Kind, double Pitch)> _sounds = [];
    static void At(double t, Action act) => _script.Add((t, act));
    static void Sound(double t, string kind, double pitch = 1) => _sounds.Add((t, kind, pitch));

    // ---- Time ----

    static double Clamp(double v) => Math.Clamp(v, 0, 1);
    static double Part(double from, double length) => Clamp((_t - from) / length);
    static double Smooth(double p) => p * p * (3 - 2 * p);
    static double InOut(double p) => p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
    static double Out(double p) => 1 - Math.Pow(1 - p, 4);
    static double Springy(double p) => Motion.Bouncy.Ease(p);
    /// <summary>In at one time and out at another: how much is there.</summary>
    static double Here(double from, double to, double fade = 0.25) => Math.Min(Part(from, fade), 1 - Part(to - fade, fade));

    static Color Rgb(int v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    static Brush Flat(int v, double opacity = 1) { var b = new SolidColorBrush(Rgb(v)) { Opacity = opacity }; b.Freeze(); return b; }

    // ---- The backs, which spread out of the dock like ink ----

    static readonly (double At, int Dark, int Light, int Glow)[] Backs =
    [
        (A, 0x0B1026, 0x1B2A63, 0x3E6EFA), (B, 0x064E5E, 0x0E8795, 0x35D0D0), (C, 0x1A3FA8, 0x3672EE, 0x7FB4FF), (D, 0x43249A, 0x7649DB, 0xB48CFF),
        (E, 0x9E2A47, 0xDB5F4C, 0xFFB07A), (F, 0x0B4F3C, 0x188A66, 0x66DDAA), (G, 0x1A3FA8, 0x4C63E6, 0x9FA8FF),
        (H, 0x0E3A55, 0x1C6E93, 0x6FD0F2), (H + Bar, 0x8E3358, 0xC9637F, 0xFFC2CF), (H + 2 * Bar, 0x7C3412, 0xC2662B, 0xFFC27A), (H + 3 * Bar, 0x23262F, 0x4A5162, 0x98A6C6),
        (I, 0x0B1B44, 0x27498F, 0x86B6FF), (I + Bar, 0x7A0F16, 0xBE2A25, 0xFFB64A), (I + 2 * Bar, 0x07432F, 0x137553, 0xF4D27A), (I + 3 * Bar, 0x331150, 0x74308F, 0xFFA24A), (I + 4 * Bar, 0x20527E, 0x3E97C9, 0xFFD6E6),
        (J, 0x0B1026, 0x1B2A63, 0x3E6EFA),
    ];

    static void Back(DrawingContext c)
    {
        var now = Array.FindLastIndex(Backs, b => b.At <= _t);
        var spread = now == 0 ? 1 : Part(Backs[now].At, 0.95);
        if (spread < 1) Paint(Backs[now - 1]);
        if (spread < 1)
        {
            var (radius, p) = (2350 * InOut(0.12 + 0.88 * spread), spread);
            var edge = new StreamGeometry();
            using (var g = edge.Open())
                for (var i = 0; i <= 180; i++)
                {
                    var turn = i * Math.PI * 2 / 180;
                    var r = radius * (1 + 0.035 * Math.Sin(turn * 7 + _t * 9) + 0.02 * Math.Sin(turn * 12 - _t * 7));
                    var at = new Point(Wide / 2 + Math.Cos(turn) * r, (Tall ? Rests - 60 : High + 60) + Math.Sin(turn) * r);
                    if (i == 0) g.BeginFigure(at, true, true); else g.LineTo(at, true, true);
                }
            c.PushClip(edge);
            Paint(Backs[now]);
            c.Pop();
        }
        else Paint(Backs[now]);

        void Paint((double At, int Dark, int Light, int Glow) b)
        {
            var all = new Rect(0, 0, Wide, High);
            c.DrawRectangle(new LinearGradientBrush(Rgb(b.Dark), Rgb(b.Light), new Point(0.1, 0), new Point(0.9, 1)), null, all);
            var glow = Rgb(b.Glow);
            void Light(double x, double y, double size, double much)
            {
                var brush = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new(x, y), GradientOrigin = new(x, y), RadiusX = size, RadiusY = size };
                for (var i = 0; i <= 6; i++) { var f = i / 6.0; brush.GradientStops.Add(new(Color.FromArgb((byte)(255 * much * (1 - Smooth(f))), glow.R, glow.G, glow.B), f)); }
                c.DrawRectangle(brush, null, all);
            }
            Light(Wide * 0.78 + 120 * Math.Sin(_t * 0.31), High * 0.97 + 60 * Math.Cos(_t * 0.4), 900, 0.42);
            Light(Wide * 0.16 + 90 * Math.Cos(_t * 0.27), 80 + 60 * Math.Sin(_t * 0.35), 700, 0.16);
        }
    }

    // ---- Words ----

    static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI"), Text = new("Segoe UI Variable Text, Segoe UI");
    static FormattedText Words(string text, double size, FontWeight weight, Brush brush, FontFamily? font = null) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font ?? Display, FontStyles.Normal, weight, FontStretches.Normal), size, brush, 1);

    /// <summary>Word after word springs up, and all leave together.</summary>
    static void Say(DrawingContext c, double from, double to, string text, double size, double x, double y, bool middle, double opacity = 1, FontWeight? weight = null)
    {
        if (_t < from || _t > to) return;
        var gone = Part(to - 0.28, 0.28);
        var count = 0;
        foreach (var line in text.Split('\n'))
        {
            var words = line.Split(' ').Select(w => Words(w, size, weight ?? FontWeights.SemiBold, Brushes.White)).ToList();
            var space = size * 0.25;
            var left = middle ? x - (words.Sum(w => w.Width) + space * (words.Count - 1)) / 2 : x;
            foreach (var w in words)
            {
                var p = Part(from + count++ * 0.075, 0.75);
                if (p > 0)
                {
                    c.PushOpacity(opacity * Clamp(p * 4) * (1 - gone));
                    c.DrawText(w, new Point(left, y + (1 - Springy(p)) * size * 0.75 - Smooth(gone) * 26));
                    c.Pop();
                }
                left += w.Width + space;
            }
            y += size * 1.16;
        }
    }

    static void Head(DrawingContext c, double from, double to, string text) { if (Tall) Say(c, from, to, text, 92, Wide / 2, 330, true); else Say(c, from, to, text, 84, 130, 250, false); }
    static void Middle(DrawingContext c, double from, double to, string text, double y = 250) => Say(c, from, to, text, Tall ? 88 : 92, Wide / 2, Tall && y == 250 ? 380 : y, true);

    // ---- Things on the stage ----

    /// <summary>Grows out of a point with a spring, and sinks back.</summary>
    static bool Grow(DrawingContext c, double from, double to, Point origin, double small = 0.6)
    {
        if (_t < from || _t > to) return false;
        double p = Springy(Part(from, 0.55)), away = Smooth(Part(to - 0.2, 0.2)), size = (small + (1 - small) * p) * (1 - 0.18 * away);
        c.PushOpacity(Clamp(Part(from, 0.14)) * (1 - away));
        c.PushTransform(new ScaleTransform(size, size, origin.X, origin.Y));
        return true;
    }
    static void Pop2(DrawingContext c) { c.Pop(); c.Pop(); }

    static void Shade(DrawingContext c, Rect r, double round, double much = 1)
    {
        for (var i = 9; i > 0; i--) c.DrawRoundedRectangle(null, new Pen(Flat(0, 0.018 * much), i * 4), new Rect(r.X, r.Y + 5, r.Width, r.Height), round, round);
    }

    static void Window(DrawingContext c, Rect r, string title, string kind)
    {
        Shade(c, r, 9);
        c.PushClip(new RectangleGeometry(r, 9, 9));
        c.DrawRectangle(Flat(0xFFFFFF), null, r);
        c.DrawRectangle(Flat(0xEEF1F6), null, new Rect(r.X, r.Y, r.Width, 28));
        c.DrawText(Words(title, 11, FontWeights.Normal, Flat(0x30343C), Text), new Point(r.X + 12, r.Y + 6.5));
        var line = new Pen(Flat(0x4A4F59), 1);
        double x = r.Right - 18, y = r.Y + 14;
        c.DrawLine(line, new(x - 4, y - 4), new(x + 4, y + 4)); c.DrawLine(line, new(x + 4, y - 4), new(x - 4, y + 4));
        c.DrawRectangle(null, line, new Rect(x - 32, y - 4, 8, 8)); c.DrawLine(line, new(x - 60, y), new(x - 52, y));
        Inside(c, new Rect(r.X, r.Y + 28, r.Width, r.Height - 28), kind);
        c.Pop();
    }

    static void Inside(DrawingContext c, Rect r, string kind)
    {
        c.PushTransform(new MatrixTransform(r.Width / 400, 0, 0, r.Width / 400, r.X, r.Y));
        c.DrawRectangle(Flat(0xFFFFFF), null, new Rect(0, 0, 400, 400));
        if (kind == "list")
        {
            c.DrawText(Words("Weekend", 24, FontWeights.SemiBold, Flat(0x1D2028)), new(26, 18));
            var rows = new[] { "Water the plants", "Call grandma", "Fix the bicycle", "Bake something new", "Watch the sunset" };
            for (var i = 0; i < rows.Length; i++) c.DrawText(Words(rows[i], 15, FontWeights.Normal, Flat(0x3A3F4A), Text), new(26, 62 + i * 27));
        }
        else if (kind == "letter")
        {
            c.DrawText(Words("Dear Sam,", 21, FontWeights.SemiBold, Flat(0x1D2028)), new(26, 20));
            var rows = new[] { "The garden is in full bloom, and the kettle", "is always on. Come and stay with us for a", "few days. We will walk down to the river,", "and you can sleep as long as you like." };
            for (var i = 0; i < rows.Length; i++) c.DrawText(Words(rows[i], 15, FontWeights.Normal, Flat(0x3A3F4A), Text), new(26, 60 + i * 25));
        }
        else Landscape(c, new Rect(0, 0, 400, 400), kind == "dusk");
        c.Pop();
    }

    static void Landscape(DrawingContext c, Rect r, bool dusk)
    {
        c.PushClip(new RectangleGeometry(r));
        c.DrawRectangle(new LinearGradientBrush(Rgb(dusk ? 0x3B2A6B : 0x7CC8F2), Rgb(dusk ? 0xFF9A6B : 0xE9F7FF), 90), null, new Rect(r.X, r.Y, r.Width, r.Height * 0.62));
        c.DrawEllipse(Flat(dusk ? 0xFFE0A8 : 0xFFF6C9), null, new(r.X + r.Width * 0.68, r.Y + r.Height * (dusk ? 0.36 : 0.18)), r.Width * 0.07, r.Width * 0.07);
        void Hill(double height, double wave, double shift, int colour)
        {
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(new(r.X, r.Bottom), true, true);
                for (var i = 0; i <= 40; i++) s.LineTo(new(r.X + r.Width * i / 40, r.Y + r.Height * (height + wave * Math.Sin(i * 0.16 + shift) + wave * 0.4 * Math.Sin(i * 0.41 + shift))), true, true);
                s.LineTo(new(r.Right, r.Bottom), true, true);
            }
            c.DrawGeometry(Flat(colour), null, g);
        }
        Hill(0.40, 0.05, 0.4, dusk ? 0x7A4A7E : 0x8FB9A8); Hill(0.49, 0.05, 2.6, dusk ? 0x57336A : 0x5B9A7A); Hill(0.58, 0.04, 4.4, dusk ? 0x331E4C : 0x2F7355);
        c.Pop();
    }

    static BitmapSource Photo(bool dusk)
    {
        var v = new DrawingVisual();
        using (var c = v.RenderOpen()) Landscape(c, new Rect(0, 0, 640, 480), dusk);
        var to = new RenderTargetBitmap(640, 480, 96, 96, PixelFormats.Pbgra32); to.Render(v); to.Freeze();
        return to;
    }

    static readonly Geometry Arrow = Geometry.Parse("M0,0 L0,17.2 L4.1,13.4 L6.9,19.8 L9.6,18.6 L6.9,12.4 L12.4,12.4 Z");
    static void Pointer(DrawingContext c, Point at, double shown, double press)
    {
        if (shown <= 0) return;
        c.PushOpacity(shown);
        c.PushTransform(new MatrixTransform(1.25 - 0.18 * press, 0, 0, 1.25 - 0.18 * press, at.X, at.Y));
        for (var i = 4; i > 0; i--) c.DrawGeometry(null, new Pen(Flat(0, 0.05), i * 1.6) { LineJoin = PenLineJoin.Round }, Arrow);
        c.DrawGeometry(Flat(0xFFFFFF), new Pen(Flat(0x111111), 1.1) { LineJoin = PenLineJoin.Round }, Arrow);
        c.Pop(); c.Pop();
    }

    // ---- The real sheets of the app, taken once ----

    static (BitmapSource Picture, double Wide, double High) Take(Window w)
    {
        (w.WindowStartupLocation, w.ShowActivated, w.Left, w.Top) = (WindowStartupLocation.Manual, false, -9000, -9000);
        if (w is FolderWindow) w.Height += 24; // without a bar to scroll with
        w.Show();
        var until = DateTime.Now.AddMilliseconds(2500);
        while (DateTime.Now < until) w.Dispatcher.Invoke(() => Thread.Sleep(5), DispatcherPriority.ApplicationIdle);
        var root = (FrameworkElement)w.Content;
        root.BeginAnimation(UIElement.OpacityProperty, null); root.Opacity = 1; root.RenderTransform = Transform.Identity; root.UpdateLayout();
        var picture = new RenderTargetBitmap((int)(w.ActualWidth * 3), (int)(w.ActualHeight * 3), 288, 288, PixelFormats.Pbgra32);
        picture.Render(root); picture.Freeze();
        var size = (picture, w.ActualWidth, w.ActualHeight);
        w.Close();
        return size;
    }

    static readonly Look Black = new(Colors.Black, BarShape.Dock, BarFinish.Glass);
    static Look Coloured(string colour, BarShape shape, BarFinish finish) => new(Look.Parse(colour)!.Value, shape, finish);

    public static int Make(string to, bool tall, double[] stills)
    {
        if (tall) (Tall, Wide, High, Unit) = (true, 1080, 1920, 1.35);
        if (!SystemParameters.ClientAreaAnimation) { Console.WriteLine("Windows' animation effects are off"); return 1; }
        App.OnlyStyles = true; var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.InitializeComponent();
        var apps = Apps.ListAsync().Result;

        // The tiles
        var dock = new DockView { WantedIcon = 50, Zoom = 1.75, WidestBar = Tall ? 780 : 1200, Side = Side.Bottom };
        dock.SetLook(Black);
        var stage = new Size(StageWide, StageHigh);
        Tile New(TileKind kind, string name, string id)
        {
            var tile = new Tile { Kind = kind, Key = kind + id, Id = id, Name = name, Pinned = true };
            tile.Presence.Settle();
            RenderOptions.SetBitmapScalingMode(tile.Picture, BitmapScalingMode.HighQuality);
            if (kind == TileKind.Launcher) dock.PaintLauncher(tile);
            else if (kind == TileKind.Bin) dock.Paint(tile, tile.Shown = Apps.BinPictureAsync(false, 256).Result);
            else if (kind != TileKind.Line) dock.Paint(tile, tile.Shown = Apps.PictureAsync(id, 256, kind == TileKind.App).Result);
            return tile;
        }
        Tile? Of(string appId, string name) => apps.FirstOrDefault(a => a.AppId.StartsWith(appId, StringComparison.OrdinalIgnoreCase)) is { } a ? New(TileKind.App, name, a.Id) : null;
        var pins = Apps.Defaults(apps).Where(p => p.IsApp).ToList();
        Tile Pinned(string part) => pins.FirstOrDefault(p => p.Name.Contains(part, StringComparison.OrdinalIgnoreCase)) is { } p ? New(TileKind.App, p.Name, p.Id) : throw new InvalidOperationException(part + " is not on this PC");
        Tile files = Pinned("Explorer"), web = Pinned("Edge"), store = Pinned("Store"), note = Pinned("Notepad"), calc = Pinned("Calculator"), term = Pinned("Terminal"), sets = Pinned("Settings");
        var photos = Of("Microsoft.Windows.Photos", "Photos"); var paint = Of("Microsoft.Paint", "Paint"); var clock = Of("Microsoft.WindowsAlarms", "Clock"); var lensApp = Of("Microsoft.WindowsCamera", "Camera");
        var down = New(TileKind.File, "Downloads", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        var order = new List<Tile?> { New(TileKind.Launcher, "All apps", ""), files, web, store, photos, note, calc, clock, paint, lensApp, term, sets, New(TileKind.Line, "", "2"), down, New(TileKind.Bin, "Recycle Bin", "") }.OfType<Tile>().Where(t => !Tall || (t != photos && t != lensApp && t != term && t != sets)).ToList();
        dock.Measure(stage); dock.Arrange(new Rect(stage));
        dock.Arrange(order);
        files.Lit.Target = 1;
        dock.Settle();
        var decor = new DecorView(dock);
        decor.Measure(stage); decor.Arrange(new Rect(stage));

        // A folder that looks like somebody's, and a group
        var demo = Path.Combine(Path.GetTempPath(), "FluidDock-film", "Downloads");
        if (Directory.Exists(demo)) Directory.Delete(demo, true);
        Directory.CreateDirectory(demo);
        void Save(string name, bool dusk) { using var f = File.Create(Path.Combine(demo, name)); new JpegBitmapEncoder { Frames = { BitmapFrame.Create(Photo(dusk)) } }.Save(f); }
        Save("Sunset.jpg", true); Save("Hills.jpg", false);
        Directory.CreateDirectory(Path.Combine(demo, "Holiday")); Directory.CreateDirectory(Path.Combine(demo, "Music"));
        foreach (var name in new[] { "Recipe.txt", "Tickets.pdf", "Notes.txt", "Fonts.zip" }) File.WriteAllText(Path.Combine(demo, name), "");
        var folder = Take(new FolderWindow(Black, demo, "Downloads", 8));
        var tools = new Tile { Kind = TileKind.Group, Key = "group", Name = "Tools", Pinned = true, Members = [clock ?? sets, calc] };
        var group = Take(new GroupWindow(Black, tools, _ => { }, _ => { }, _ => { }));
        Directory.Delete(Path.GetDirectoryName(demo)!, true);
        var icon = BitmapFrame.Create(new Uri(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../docs/icon.png"))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

        // ---- What happens ----

        double Floor = StageHigh - 38; // where the pointer touches the icons
        double Rest(Tile tile)
        {
            double Slot(Tile t) => (t.Kind == TileKind.Line ? 0.34 : 1.16) * dock.Icon;
            var there = dock.Tiles.Where(t => !t.Leaving).ToList();
            return (dock.Length - there.Sum(Slot)) / 2 + there.TakeWhile(t => t != tile).Sum(Slot) + Slot(tile) / 2;
        }
        Point On(Tile tile, double beside = 0) => new(Rest(tile) + beside, Floor);
        void Go(double from, double to, Func<Point> where) => _moves.Add((from, to, where));
        double press = 0;
        void Click(double t, Tile? tile, Action? then = null)
        {
            At(t, () => { press = 1; if (tile is not null) tile.Press.Target = 1; });
            At(t + 0.12, () => { press = 0; if (tile is not null) tile.Press.Target = 0; then?.Invoke(); });
            Sound(t, "tap");
        }
        void Move(Tile tile, int to) { var now = dock.Tiles.Where(t => t != tile && !t.Leaving).ToList(); now.Insert(to, tile); dock.Arrange(now); }
        int Index(Tile tile) => dock.Tiles.Where(t => !t.Leaving).ToList().IndexOf(tile);

        // A: a drop comes up and becomes the dock
        dock.Rise(false); dock.Settle();
        At(0.55, () => dock.Rise(true)); Sound(0.55, "rise");
        // B: along the icons
        Go(B + 0.2, B + 1.2, () => Tall ? On(paint ?? calc, 60) : On(sets, 40)); Go(B + 1.3, B + 3.9, () => On(files)); Go(B + 4.0, B + 6.2, () => On(note));
        // C: a click opens
        Click(C + 0.35, note, () => { dock.Hop(note, 2); }); Sound(C + 1.0, "drop", 1); Sound(C + 1.62, "drop", 1.12);
        At(C + 1.15, () => { note.Lit.Target = 1; note.Front.Target = 1; }); Sound(C + 1.15, "pop");
        Go(C + 1.5, C + 2.4, () => new(StageWide * 0.5, StageHigh - 202));
        // D: by hand
        Go(D + 0.0, D + 0.7, () => On(calc));
        At(D + 0.85, () => { press = 1; dock.DragStart(calc, On(calc)); }); Sound(D + 0.85, "tap");
        Go(D + 0.95, D + 2.2, () => On(web, 26) + new Vector(0, -12));
        At(D + 1.25, () => Move(calc, Index(note))); At(D + 1.5, () => Move(calc, Index(Tall ? store : photos ?? store))); At(D + 1.75, () => Move(calc, Index(store)));
        At(D + 2.45, () => { press = 0; dock.DragEnd(false); }); Sound(D + 2.45, "drop", 0.9);
        Go(D + 2.8, D + 3.5, () => On(store));
        At(D + 3.75, () => { press = 1; dock.DragStart(store, On(store)); }); Sound(D + 3.75, "tap");
        Go(D + 3.85, D + 4.9, () => On(store) + new Vector(70, -215));
        At(D + 5.35, () => { press = 0; dock.DragEnd(true); }); Sound(D + 5.35, "burst");
        At(D + 5.36, () => dock.Arrange(dock.Tiles.Where(t => t != store).ToList()));
        // E: windows
        Go(E + 0.1, E + 1.0, () => On(note)); At(E + 1.35, () => dock.Quiet = true); Sound(E + 1.35, "pop");
        double cards = 0; // where the pictures are
        At(E + 1.3, () => cards = Rest(note));
        Go(E + 2.6, E + 3.3, () => new(cards - 118, StageHigh - 225)); Go(E + 3.9, E + 4.6, () => new(cards + 118, StageHigh - 225));
        Click(E + 5.3, null); Sound(E + 5.45, "pop", 1.2);
        At(E + 5.45, () => dock.Quiet = false);
        // F: a folder
        Go(F + 0.0, F + 0.8, () => On(down)); Click(F + 0.95, down, () => dock.Quiet = true); Sound(F + 1.1, "pop");
        double at = 0; At(F + 0.9, () => at = Rest(down));
        Go(F + 2.0, F + 2.8, () => new(at - 230, StageHigh - 250)); Go(F + 3.3, F + 4.1, () => new(at - 120, StageHigh - 330));
        At(F + 5.4, () => dock.Quiet = false);
        // G: a group
        var other = clock ?? sets;
        Go(G + 0.0, G + 0.8, () => On(calc));
        At(G + 1.0, () => { press = 1; dock.DragStart(calc, On(calc)); }); Sound(G + 1.0, "tap");
        Go(G + 1.1, G + 2.1, () => On(other, 8) + new Vector(0, -14));
        At(G + 2.2, () => dock.Into = other); Sound(G + 2.2, "tap", 1.3);
        At(G + 3.1, () =>
        {
            press = 0;
            dock.DragInto(other);
            RenderOptions.SetBitmapScalingMode(tools.Picture, BitmapScalingMode.HighQuality);
            dock.PaintGroup(tools);
            dock.Swap(other, tools);
        });
        Sound(G + 3.1, "drop", 0.8);
        Go(G + 3.12, G + 3.5, () => On(tools)); Click(G + 4.3, tools, () => dock.Quiet = true); Sound(G + 4.45, "pop");
        At(G + 7.8, () => dock.Quiet = false);
        // H: edges and colours
        void Edge(double t, Side side, Look look, double widest)
        {
            if (Tall) widest = 640;
            At(t - 0.32, () => dock.Rise(false));
            At(t + 0.05, () =>
            {
                dock.Settle();
                (dock.Side, dock.WidestBar) = (side, widest);
                dock.SetLook(look);
                dock.PaintGroup(tools);
                dock.InvalidateArrange(); dock.Arrange(new Rect(stage));
                dock.Settle();
                dock.Rise(true);
            });
            Sound(t + 0.05, "rise", side == Side.Bottom ? 1 : 1.15);
        }
        Edge(H, Side.Left, Coloured("#0B5A7A", BarShape.Round, BarFinish.Gradient), 640); Edge(H + Bar, Side.Top, Coloured("#F3C6D3", Tall ? BarShape.Dock : BarShape.Edge, BarFinish.Solid), 1200);
        Edge(H + 2 * Bar, Side.Right, Coloured("#B4431F", BarShape.Dock, BarFinish.Gradient), 640); Edge(H + 3 * Bar, Side.Bottom, Coloured("#F4F4F7", BarShape.Dock, BarFinish.Glass), 1200);
        // I: festivals
        At(I - 0.02, () => { dock.SetLook(Black); dock.PaintGroup(tools); });
        var days = new[] { (Theme.Christmas, "Christmas"), (Theme.ChineseNewYear, "Chinese New Year"), (Theme.HariRaya, "Hari Raya"), (Theme.Deepavali, "Deepavali"), (Theme.Birthday, "And your birthday") };
        for (var i = 0; i < days.Length; i++)
        {
            var (theme, t) = (days[i].Item1, I + i * Bar);
            At(t, () => { (decor.Theme, decor.Names) = (theme, "Mia"); for (var n = 0; n < 240; n++) decor.Advance(1 / 30.0); });
            Sound(t, "chime", 1 + i * 0.12);
        }
        At(J - 0.15, () => { decor.Theme = null; dock.Rise(false); });
        Sound(J + 0.35, "chime", 1);

        // ---- Drawing ----

        var (root, back, lens, things, over) = (new ContainerVisual(), new DrawingVisual(), new ContainerVisual(), new DrawingVisual(), new DrawingVisual());
        var (behind, hand) = (new DrawingVisual(), new DrawingVisual());
        lens.Children.Add(behind); lens.Children.Add(decor); lens.Children.Add(dock); lens.Children.Add(things); lens.Children.Add(hand);
        root.Children.Add(back); root.Children.Add(lens); root.Children.Add(over);

        // How close the camera is, and where it looks along the dock.
        (double At, double Close, Func<double> Where)[] camera =
        [
            (0, 1.16, () => 640), (B + 0.1, 1.16, () => 640), (B + 1.4, 1.5, () => 720), (B + 4.0, 1.5, () => 560), (C - 0.3, 1.5, () => 600), (C + 1.0, 1, () => 640),
            (D, 1, () => 640), (D + 1.0, 1.32, () => 600), (E - 0.4, 1.32, () => 600), (E + 0.9, 1.12, () => 660), (F, 1.12, () => 660), (F + 0.9, 1.06, () => 660),
            (G, 1.06, () => 660), (G + 1.1, 1.3, () => 670), (G + 3.6, 1.3, () => 670), (G + 4.6, 1.1, () => 650), (H - 0.7, 1.1, () => 650), (H, 1, () => 640), (I - 0.3, 1, () => 640), (I + 0.5, 1.5, () => 640), (End, 1.5, () => 640),
        ];
        if (Tall) camera =
        [
            (0, 1.12, () => 400), (B + 0.1, 1.12, () => 400), (B + 1.4, 1.4, () => 460), (B + 4.0, 1.4, () => 350), (C - 0.3, 1.4, () => 380), (C + 1.0, 1.08, () => 400),
            (D, 1.08, () => 400), (D + 1.0, 1.2, () => 400), (E - 0.4, 1.2, () => 400), (E + 0.9, 1.15, () => 400), (G, 1.15, () => 400), (G + 1.1, 1.3, () => 400), (G + 3.6, 1.3, () => 400), (G + 4.6, 1.25, () => 400),
            (H - 0.7, 1.25, () => 400), (H, 1, () => 400), (I - 0.3, 1, () => 400), (I + 0.5, 1.28, () => 400), (End, 1.28, () => 400),
        ];
        // The tall film: the floor of the stage, which brings the dock in from outside the picture and takes it out again
        (double At, double Y)[] floors =
        [
            (0, 1920), (0.5, 1920), (1.5, Rests), (H - 0.4, Rests), (H + 0.03, 2100), (H + 0.031, 1524), (H + Bar + 0.03, 1524), (H + Bar + 0.031, 1728), (H + Bar + 0.8, 1908),
            (H + 2 * Bar - 0.4, 1908), (H + 2 * Bar + 0.03, 1560), (H + 2 * Bar + 0.031, 1524), (H + 3 * Bar + 0.03, 1524), (H + 3 * Bar + 0.031, 1920), (H + 3 * Bar + 0.9, Rests), (J - 0.2, Rests), (J + 0.35, 2100), (End + 1, 2100),
        ];
        double Ground()
        {
            if (!Tall) return High;
            var i = Array.FindLastIndex(floors, k => k.At <= _t);
            return floors[i].Y + (floors[i + 1].Y - floors[i].Y) * InOut(Clamp((_t - floors[i].At) / (floors[i + 1].At - floors[i].At)));
        }
        (double Close, double Where) Camera()
        {
            var i = Array.FindLastIndex(camera, k => k.At <= _t);
            if (i == camera.Length - 1) return (camera[i].Close, camera[i].Where());
            var p = InOut(Clamp((_t - camera[i].At) / (camera[i + 1].At - camera[i].At)));
            return (camera[i].Close + (camera[i + 1].Close - camera[i].Close) * p, camera[i].Where() + (camera[i + 1].Where() - camera[i].Where()) * p);
        }

        var mouse = Tall ? new Point(860, StageHigh - 200) : new Point(1330, 520);
        (double From, double To, Point Start, Point End)? going = null;
        void Frame()
        {
            using (var c = back.RenderOpen()) Back(c);
            var (close, where) = Camera();
            var s = Unit * close;
            lens.Transform = new MatrixTransform(s, 0, 0, s, Wide / 2.0 - where * s, Ground() - StageHigh * s);

            using (var c = behind.RenderOpen())
            {
                // The window that a click opens, until the pictures of windows take over
                var from = new Point(Rest(note), StageHigh - 70);
                if (Grow(c, C + 1.15, D + 0.3, from, 0.15)) { Window(c, Tall ? new Rect(180, StageHigh - 512, 440, 300) : new Rect(690, 170, 440, 300), "Weekend - Notepad", "list"); Pop2(c); }
                if (Grow(c, E + 5.45, F + 0.1, new Point(cards + 118, StageHigh - 225), 0.4)) { Window(c, Tall ? new Rect(180, StageHigh - 512, 440, 300) : new Rect(690, 150, 440, 300), "Letter - Notepad", "letter"); Pop2(c); }
            }
            using (var c = things.RenderOpen())
            {
                var tip = StageHigh - 158; // above an icon that has grown
                if (Grow(c, E + 1.35, E + 5.6, new Point(cards, tip), 0.7))
                {
                    var sheet = new Rect(cards - 242, tip - 176, 484, 176);
                    Shade(c, sheet, 18, 0.8);
                    c.DrawRoundedRectangle(Flat(0x000000, 0.965), new Pen(Flat(0x3A3A3E), 1), sheet, 18, 18);
                    for (var i = 0; i < 2; i++)
                    {
                        var card = new Rect(sheet.X + 12 + i * 234, sheet.Y + 10, 226, 156);
                        var over2 = Smooth(i == 0 ? Math.Min(Part(E + 3.05, 0.2), 1 - Part(E + 4.1, 0.2)) : Part(E + 4.35, 0.2));
                        c.DrawRoundedRectangle(Flat(0x2A2A2E, over2), null, card, 12, 12);
                        c.DrawText(Words(i == 0 ? "Weekend - Notepad" : "Letter - Notepad", 12, FontWeights.Normal, Flat(0xF5F5F7), Text), new Point(card.X + 11, card.Y + 8));
                        var picture = new Rect(card.X + 9, card.Y + 30, 208, 117);
                        c.PushClip(new RectangleGeometry(picture, 7, 7)); Inside(c, picture, i == 0 ? "list" : "letter"); c.Pop();
                    }
                    Pop2(c);
                }
                void Sheet((BitmapSource Picture, double Wide, double High) of, double from, double to, double x, double lift)
                {
                    if (!Grow(c, from, to, new Point(x, StageHigh - lift), 0.7)) return;
                    c.DrawImage(of.Picture, new Rect(Math.Min(x - of.Wide / 2, Tall ? 400 - of.Wide / 2 : 1190 - of.Wide), StageHigh - lift - of.High + 22, of.Wide, of.High));
                    Pop2(c);
                }
                Sheet(folder, F + 1.1, G - 0.05, at, 158);
                Sheet(group, G + 4.5, H - 0.4, G < _t ? Rest(tools) : 0, 158);
            }
            using (var c = over.RenderOpen())
            {
                Say(c, 1.35, B - 0.05, "Fluid Dock", 170, Wide / 2, Tall ? 470 : 270, true); Say(c, 2.15, B - 0.05, "A dock for Windows that moves like water.", 46, Wide / 2, Tall ? 700 : 492, true, 0.86, FontWeights.Normal);
                Middle(c, B + 0.6, C - 0.1, "Icons rise to meet you.");
                Head(c, C + 0.5, D, "One click,\nand it’s open.");
                Middle(c, D + 0.5, D + 3.3, "Drag to arrange."); Middle(c, D + 3.7, E, "Pull away to remove.");
                Head(c, E + 0.6, F, "See every window\nat a glance.");
                Head(c, F + 0.4, G, "Folders open\nright here.");
                Head(c, G + 0.5, G + 4.2, "Drop one app\non another."); Head(c, G + 4.3, H - 0.1, "That’s a group.");
                Middle(c, H + 0.3, H + 2 * Bar, Tall ? "Put it on\nany edge." : "Put it on any edge.", Tall ? 560 : 460); Middle(c, H + 2 * Bar + 0.2, I - 0.05, Tall ? "In any\ncolour." : "In any colour.", Tall ? 560 : 460);
                Middle(c, I + 0.3, J - 0.1, Tall ? "It dresses up\nfor the day." : "It dresses up for the day.", Tall ? 330 : 190);
                for (var i = 0; i < days.Length; i++) Say(c, I + i * Bar + 0.35, I + (i + 1) * Bar + 0.02, days[i].Item2, Tall ? 54 : 46, Wide / 2, Tall ? 560 : 318, true, 0.9, FontWeights.Normal);
                double low = Tall ? 360 : 0;
                if (_t > J + 0.3)
                {
                    var p = Springy(Part(J + 0.35, 0.8));
                    c.PushOpacity(Part(J + 0.35, 0.2)); c.PushTransform(new ScaleTransform(p, p, Wide / 2, 270 + low));
                    c.DrawImage(icon, new Rect(Wide / 2 - 110, 160 + low, 220, 220));
                    c.Pop(); c.Pop();
                }
                Say(c, J + 0.7, End + 1, "Fluid Dock", 130, Wide / 2, 420 + low, true); Say(c, J + 1.2, End + 1, "Free and open source, for Windows 10 and 11", 42, Wide / 2, 592 + low, true, 0.86, FontWeights.Normal);
                if (Part(J + 1.9, 0.35) is > 0 and var link)
                {
                    var words = Words("github.com/jailamg/fluid-dock-windows", 40, FontWeights.SemiBold, Flat(0x0B1026), Text);
                    var pill = new Rect(Wide / 2 - words.Width / 2 - 44, 720 + low + (1 - Out(link)) * 30, words.Width + 88, 92);
                    c.PushOpacity(link); c.DrawRoundedRectangle(Brushes.White, null, pill, 46, 46); c.DrawText(words, new Point(pill.X + 44, pill.Y + 46 - words.Height / 2)); c.Pop();
                }
                if (_t > End - 0.7) c.DrawRectangle(Flat(0, Smooth(Part(End - 0.7, 0.65))), null, new Rect(0, 0, Wide, High));
            }
            using (var c = hand.RenderOpen()) Pointer(c, mouse, Math.Max(Here(B + 0.2, H - 0.5), Here(H + 0.5, I - 0.4)), press);
        }

        // The pointer, the script and the springs, one picture further
        var upright = false;
        void Step()
        {
            foreach (var one in _script.Where(e => e.At <= _t + 1e-6).OrderBy(e => e.At).ToList()) { _script.Remove(one); one.Do(); }
            foreach (var m in _moves.Where(m => m.From <= _t + 1e-6).OrderBy(m => m.From).ToList()) { _moves.Remove(m); going = (m.From, m.To, mouse, m.Where()); }
            if (going is { } g)
            {
                var p = InOut(Clamp((_t - g.From) / (g.To - g.From)));
                mouse = g.Start + (g.End - g.Start) * p + new Vector(0, -Math.Sin(p * Math.PI) * Math.Min(30, Math.Abs(g.End.X - g.Start.X) * (g.End.Y > Floor - 30 && g.Start.Y > Floor - 30 ? 0 : 0.12)));
                if (p >= 1) going = null;
            }
            upright = _t >= H && _t < I - 0.35;
            if (upright)
            {
                // Along each edge once
                var p = (_t - H) % Bar;
                var along = dock.Length / 2 + dock.RestWidth * (0.36 - 0.72 * InOut(Clamp((p - 0.45) / 1.5)));
                var place = new Point(along, dock.Depth - 36);
                mouse = dock.ToView(place);
                if (p is > 0.5 and < 1.98) dock.MouseAt(place); else dock.MouseAt(null);
            }
            else if (_t < I) { if (dock.DraggedOff || press > 0) dock.DragTo(mouse); dock.MouseAt(mouse.Y > StageHigh - 95 && _t > B ? mouse : null); }
            else dock.MouseAt(null);
            dock.Advance(1.0 / Rate); dock.Draw();
            decor.Advance(1.0 / Rate); decor.Draw();
        }

        var film = new RenderTargetBitmap(Wide, High, 96, 96, PixelFormats.Pbgra32);
        void Render() { Frame(); film.Clear(); film.Render(root); }
        var frames = (int)(End * Rate);
        if (stills.Length > 0)
        {
            Directory.CreateDirectory(to);
            for (var n = 0; n < frames; n++)
            {
                _t = (double)n / Rate;
                Step();
                if (!stills.Any(s => (int)(s * Rate) == n)) continue;
                Render();
                using var file = File.Create(Path.Combine(to, $"{_t:00.00}.png".Replace(',', '.')));
                new PngBitmapEncoder { Frames = { BitmapFrame.Create(new TransformedBitmap(film, new ScaleTransform(0.5, 0.5))) } }.Save(file);
            }
            Console.WriteLine($"{End:0.0} seconds in all"); return 0;
        }
        var clock2 = System.Diagnostics.Stopwatch.StartNew();
        using var movie = new Movie(to, Wide, High, Rate, Tune.Play(End, Bar, _sounds));
        var bytes = new byte[Wide * High * 4];
        for (var n = 0; n < frames; n++)
        {
            _t = (double)n / Rate;
            Step(); Render();
            film.CopyPixels(bytes, Wide * 4, 0);
            movie.Add(bytes);
        }
        movie.Finish();
        Console.WriteLine($"{to}: {frames} pictures, {End:0.0} seconds, made in {clock2.Elapsed.TotalSeconds:0} seconds, {new FileInfo(to).Length / 1048576.0:0.0} MB");
        return 0;
    }
}
