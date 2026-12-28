// Checks without a window or the mouse. DockCheck pictures <folder> | logic | apps | files
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FluidDock;

static class Program
{
    static int _failed;
    static void Check(string what, bool ok, object? got = null)
    {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(got is null ? "" : $"  [{got}]")}");
        if (!ok) _failed++;
    }

    [STAThread]
    static int Main(string[] args)
    {
        switch (args.FirstOrDefault())
        {
            case "pictures": Pictures(args[1]); break;
            case "logic": Logic(); break;
            case "apps": ListApps(); break;
            case "files": Files(); break;
            case "themes": Themes(args[1]); break;
            case "figures": Cast(args[1]); break;
            case "windows": Windows(args[1]); break;
            case "taskbar": Live.Taskbar(args[1], args[2]); break;
            case "open": Live.Open(args[1]); break;
            case "update": Live.Update(args[1], args[2], args[3], args.Length > 4); break;
            case "folders": Folders(args.Length > 1 ? args[1] : null); break;
            case "film" or "film-tall": return Film.Make(args[1], args[0] == "film-tall", [.. args.Skip(2).Select(a => double.Parse(a, System.Globalization.CultureInfo.InvariantCulture))]);
            case "watch": return Task.Run(() => MovieCheck.Run(args[1], args[2], [.. args.Skip(3).Select(a => double.Parse(a, System.Globalization.CultureInfo.InvariantCulture))])).Result;
            case "signed": Check("the app takes this signature", Updater.IsSigned(File.ReadAllBytes(args[1]), File.ReadAllText(args[1] + ".sig"), Updater.Maker)); break;
            case "github": Live.UpdateFromGitHub(args[1], args[2], args[3]); break;
            case "menu": Live.Menu(args[1], args[2], int.Parse(args[3])); break;
            case "sides": Live.Sides(args[1], args[2], int.Parse(args[3])); break;
            case "cover": Live.Cover(args[1], args[2]); break;
            case "theme": Live.Theme(args[1], args[2], int.Parse(args[3])); break;
            case "features": Live.Features(args[1], args[2], int.Parse(args[3]), args.Length > 4); break;
            case "live": Live.Run(args[1], args[2], int.Parse(args[3]), args.Length > 4); break;
            default: Console.WriteLine("pictures <folder> | logic | apps | files | folders [<folder>] | figures <folder> | themes <folder> | windows <folder> | taskbar <exe> <folder> | open <released exe> | signed <latest.json> | update <older exe> <newer exe> <folder> [race] | github <older exe> <version> <folder> | sides <exe> <folder> <seconds to wait> | menu <exe> <folder> <seconds to wait> | live <exe> <folder> <seconds to wait> [always]"); return 2;
        }
        return _failed == 0 ? 0 : 1;
    }

    static DockView View(Look look, IReadOnlyList<InstalledApp> apps, double zoom = 1.7, double icon = 50)
    {
        var view = new DockView { WantedIcon = icon, Zoom = zoom, WidestBar = 1400 };
        view.SetLook(look);
        view.Measure(new Size(1200, 260));
        view.Arrange(new Rect(0, 0, 1200, 260));
        var order = new List<Tile> { New(view, TileKind.Launcher, "All apps", null) };
        var pins = Apps.Defaults(apps);
        foreach (var p in pins.Where(p => p.IsApp)) order.Add(New(view, TileKind.App, p.Name, p.Id, true));
        order.Add(New(view, TileKind.Line, "", "1"));
        foreach (var a in apps.Where(a => a.Name is "Claude" or "Excel" or "CPU-Z").Take(3)) order.Add(New(view, TileKind.App, a.Name, a.Id));
        order.Add(New(view, TileKind.Line, "", "2"));
        foreach (var p in pins.Where(p => !p.IsApp)) order.Add(New(view, TileKind.File, p.Name, p.Id, true));
        order.Add(New(view, TileKind.Bin, "Recycle Bin", null));
        order[1].Lit.Target = 1; order[2].Lit.Target = 1; order[2].Front.Target = 1;
        view.Arrange(order);
        view.Rise(true);
        view.Settle();
        return view;
    }

    static Tile New(DockView view, TileKind kind, string name, string? id, bool pinned = false)
    {
        var tile = new Tile { Kind = kind, Key = kind + (id ?? ""), Id = id ?? "", Name = name, Pinned = pinned };
        tile.Presence.Settle();
        if (kind == TileKind.Launcher) view.PaintLauncher(tile);
        else if (kind == TileKind.Bin) view.Paint(tile, Apps.BinPictureAsync(true, 100).Result);
        else if (kind is TileKind.App or TileKind.File) view.Paint(tile, Apps.PictureAsync(id!, 100, kind == TileKind.App).Result);
        return tile;
    }

    static void Shoot(DockView view, string file, Color back)
    {
        view.Draw();
        var visual = new DrawingVisual();
        using (var c = visual.RenderOpen())
        {
            c.DrawRectangle(new LinearGradientBrush(back, Color.FromRgb(0xE0, 0x7A, 0x8C), 20), null, new Rect(0, 0, 1200, 260));
            c.DrawRectangle(new VisualBrush(view) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 1200, 260) }, null, new Rect(0, 0, 1200, 260));
        }
        var picture = new RenderTargetBitmap(1200, 260, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var to = File.Create(file);
        png.Save(to);
    }

    static void Run(DockView view, double seconds) { for (; seconds > 0; seconds -= 1 / 60.0) { view.Advance(1 / 60.0); view.Draw(); } }

    static void Pictures(string folder)
    {
        Directory.CreateDirectory(folder);
        var apps = Apps.ListAsync().Result;
        var black = new Look(Colors.Black, BarShape.Dock, BarFinish.Glass);
        var blue = Color.FromRgb(0x4A, 0x7C, 0xE8);
        var n = 0;
        void Shot(DockView v, string what) => Shoot(v, Path.Combine(folder, $"{n++:00}-{what}.png"), blue);

        var view = View(black, apps);
        Shot(view, "rest");
        var x = view.Tiles[4].Middle;
        view.MouseAt(new Point(x, 230)); Run(view, 0.07); Shot(view, "hover-70ms");
        Run(view, 1); Shot(view, "hover");
        view.MouseAt(new Point(view.Tiles[0].Middle, 230)); Run(view, 1); Shot(view, "hover-left-end");
        view.MouseAt(null); Run(view, 1.5);
        view.Hop(view.Tiles[5], 1); Run(view, 0.3); Shot(view, "hop"); Run(view, 0.38); Shot(view, "landing");
        Run(view, 1.5);
        var dragged = view.Tiles[3];
        view.DragStart(dragged, new Point(dragged.Middle, 220)); view.DragTo(new Point(420, 90)); Run(view, 0.6); Shot(view, "drag-off");
        view.DragEnd(true); Run(view, 0.18); Shot(view, "burst"); Run(view, 0.4); Shot(view, "drops-land");
        Run(view, 2);
        view.Rise(false); Run(view, 0.12); Shot(view, "sinking"); Run(view, 1.5);
        view.Rise(true); foreach (var ms in new[] { 60, 60, 80, 150 }) { Run(view, ms / 1000.0); Shot(view, "rising"); }
        // Numbers, a group and a profile, and an app held over another one
        var more = View(black, apps);
        var members = more.Tiles.Where(t => t.Kind == TileKind.App).Take(5).ToList();
        foreach (var t in members) t.Shown = Apps.PictureAsync(t.Id, 100).Result;
        var set = new Tile { Kind = TileKind.Group, Key = "g", Name = "Tools", Pinned = true, Members = members }; more.PaintGroup(set);
        var work = new Tile { Kind = TileKind.Profile, Key = "p", Name = "Work" }; more.PaintProfile(work, 1);
        var all = more.Tiles.ToList(); all.Insert(1, work); all.Insert(4, set);
        more.Arrange(all); (all[2].Badge, all[3].Badge, all[4].Badge) = (3, 12, 120); more.Settle(); Shot(more, "numbers-group");
        more.MouseAt(new Point(set.Middle, 230)); Run(more, 1); Shot(more, "numbers-hover");
        more.MouseAt(null); Run(more, 1.5);
        more.DragStart(all[6], new Point(all[6].Middle, 220)); more.DragTo(new Point(all[5].Middle + 8, 215)); more.Into = all[5]; Run(more, 0.6); Shot(more, "into");
        more.DragInto(all[5]); Run(more, 0.12); Shot(more, "swallowed");
        Shot(View(new(Look.Parse("#0B5A7A")!.Value, BarShape.Round, BarFinish.Gradient), apps), "round-ocean");
        var edge = View(new(Look.Parse("#F4F4F7")!.Value, BarShape.Edge, BarFinish.Solid), apps);
        edge.MouseAt(new Point(edge.Tiles[6].Middle, 230)); Run(edge, 1); Shot(edge, "edge-white");
    }

    /// <summary>Pictures of the settings and of a menu in a light colour, without showing them.</summary>
    static void Windows(string folder)
    {
        Directory.CreateDirectory(folder);
        App.OnlyStyles = true; var app = new App(); app.InitializeComponent();
        void Shot(Window w, string name)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual; w.ShowActivated = false; w.ShowInTaskbar = false; w.Left = -9000; w.Top = -9000; w.Show();
            var until = DateTime.Now.AddMilliseconds(900);
            while (DateTime.Now < until) w.Dispatcher.Invoke(() => Thread.Sleep(5), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var root = (FrameworkElement)w.Content; root.Opacity = 1;
            var picture = new RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var back = new DrawingVisual(); using (var c = back.RenderOpen()) c.DrawRectangle(w.Background == Brushes.Transparent ? Brushes.SteelBlue : w.Background, null, new Rect(0, 0, w.ActualWidth, w.ActualHeight));
            picture.Render(back); picture.Render(root);
            using var to = File.Create(Path.Combine(folder, name + ".png")); var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }; png.Save(to);
        }
        var settings = new SettingsWindow(new Settings { Birthdays = [new("Mia", 14, 3)], Profile = "Work", Profiles = [new() { Name = "Work" }, new() { Name = "Home" }] }, () => { });
        Shot(settings, "settings-dock");
        ((System.Windows.Controls.RadioButton)((System.Windows.Controls.Panel)settings.FindName("Pages")).Children[1]).IsChecked = true;
        Shot(settings, "settings-look");
        ((System.Windows.Controls.RadioButton)((System.Windows.Controls.Panel)settings.FindName("Pages")).Children[2]).IsChecked = true;
        Shot(settings, "settings-themes");
        ((System.Windows.Controls.RadioButton)((System.Windows.Controls.Panel)settings.FindName("Pages")).Children[3]).IsChecked = true;
        Shot(settings, "settings-profiles");
        ((System.Windows.Controls.RadioButton)((System.Windows.Controls.Panel)settings.FindName("Pages")).Children[4]).IsChecked = true;
        Shot(settings, "settings-general");
        var black = new Look(Colors.Black, BarShape.Dock, BarFinish.Glass);
        Tile Of(InstalledApp a, bool open) => new() { Kind = TileKind.App, Key = a.Id, Id = a.Id, Name = a.Name, Shown = Apps.PictureAsync(a.Id, 100).Result, Windows = open ? [new(0, a.Name, null, null, null)] : [] };
        var some = Apps.ListAsync().Result.Where(a => a.Name is "Excel" or "Word" or "Notepad" or "Calculator" or "Paint").ToList();
        Shot(new GroupWindow(black, new Tile { Kind = TileKind.Group, Key = "g", Name = "Office", Members = some.Select((a, i) => Of(a, i == 0)).ToList() }, _ => { }, _ => { }, _ => { }), "group");
        Shot(new FolderWindow(black, Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Windows", 60), "folder");
        Shot(new MenuWindow([new("Untitled - Notepad", "\uE737", () => { }), null, new("Open another", "\uE8A7", () => { }), new("Remove from Dock", "\uE77A", () => { })], new Look(Look.Parse("#F3C6D3")!.Value, BarShape.Dock, BarFinish.Glass)), "menu-rose");
        app.Shutdown();
    }

    /// <summary>The sheet of a folder shows up to 20 files in full, and has a bar to scroll with only for more.</summary>
    static void Folders(string? pictures)
    {
        App.OnlyStyles = true; var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.InitializeComponent();
        var all = Directory.CreateTempSubdirectory("FluidDock-folders");
        static IEnumerable<DependencyObject> Inside(DependencyObject o) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(o)).Select(i => VisualTreeHelper.GetChild(o, i)).SelectMany(c => Inside(c).Prepend(c));
        foreach (var count in new[] { 0, 3, 8, 10, 11, 20, 21, 70 })
        {
            var folder = all.CreateSubdirectory(count.ToString());
            for (var i = 0; i < count; i++) File.WriteAllText(Path.Combine(folder.FullName, i % 3 == 0 ? $"A long name that needs two lines {i}.txt" : $"{i}.txt"), "");
            var w = new FolderWindow(new Look(Colors.Black, BarShape.Dock, BarFinish.Glass), folder.FullName, "Test", count) { WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, Left = -9000, Top = -9000 };
            w.Show();
            var until = DateTime.Now.AddMilliseconds(900);
            while (DateTime.Now < until) w.Dispatcher.Invoke(() => Thread.Sleep(5), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var scroll = Inside(w).OfType<System.Windows.Controls.ScrollViewer>().First();
            var tiles = Inside(scroll).OfType<System.Windows.Controls.Button>().Count();
            Check($"{count} files: {tiles} tiles, {scroll.ExtentHeight:0.#} high in {scroll.ViewportHeight:0.#}", tiles == Math.Min(count, FolderWindow.Most) + (count > FolderWindow.Most ? 1 : 0) && scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible == count > 20);
            if (pictures is not null)
            {
                Directory.CreateDirectory(pictures);
                var root = (FrameworkElement)w.Content;
                root.BeginAnimation(UIElement.OpacityProperty, null); root.Opacity = 1; root.RenderTransform = Transform.Identity; root.UpdateLayout();
                var picture = new RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, PixelFormats.Pbgra32); picture.Render(root);
                using var file = File.Create(Path.Combine(pictures, $"{count:00}.png"));
                new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }.Save(file);
            }
            w.Close();
        }
        all.Delete(true);
        app.Shutdown();
    }

    /// <summary>Every theme at the bottom, and each other edge, after a while of running.</summary>
    static void Themes(string folder)
    {
        Directory.CreateDirectory(folder);
        var apps = Apps.ListAsync().Result;
        void One(Theme theme, Side side, Color back, string name, bool mouse = false)
        {
            var view = View(new(Colors.Black, BarShape.Dock, BarFinish.Glass), apps);
            var upright = side is Side.Left or Side.Right;
            var size = upright ? new Size(330, 900) : new Size(1000, 330);
            view.Side = side; view.Measure(size); view.Arrange(new Rect(size)); view.Settle();
            var decor = new DecorView(view) { Theme = theme, Names = "Aisyah" };
            decor.Measure(size); decor.Arrange(new Rect(size));
            if (mouse) view.MouseAt(new Point(view.Tiles[5].Middle, view.Depth - 30));
            for (var i = 0; i < 9 * 30; i++) { view.Advance(1 / 30.0); decor.Advance(1 / 30.0); }
            view.Draw(); decor.Draw();
            var visual = new DrawingVisual();
            using (var c = visual.RenderOpen()) c.DrawRectangle(new SolidColorBrush(back), null, new Rect(size));
            var picture = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual); picture.Render(decor); picture.Render(view);
            using var to = File.Create(Path.Combine(folder, name + ".png")); var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }; png.Save(to);
        }
        foreach (var theme in Enum.GetValues<Theme>())
        {
            One(theme, Side.Bottom, Color.FromRgb(0x2E, 0x4A, 0x74), $"{(int)theme}-bottom");
            One(theme, Side.Bottom, Color.FromRgb(0xF3, 0xF3, 0xF5), $"{(int)theme}-white", mouse: true);
            One(theme, Side.Left, Color.FromRgb(0x2E, 0x4A, 0x74), $"{(int)theme}-left");
            One(theme, Side.Right, Color.FromRgb(0x2E, 0x4A, 0x74), $"{(int)theme}-right");
            One(theme, Side.Top, Color.FromRgb(0x2E, 0x4A, 0x74), $"{(int)theme}-top");
        }
    }

    /// <summary>All characters: standing, greeting, and as small as they are in the dock.</summary>
    static void Cast(string folder)
    {
        Directory.CreateDirectory(folder);
        var visual = new DrawingVisual();
        using (var c = visual.RenderOpen())
        {
            c.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x3C, 0x5A, 0x86)), null, new Rect(0, 0, 1600, 520));
            var i = 0;
            foreach (var figure in Enum.GetValues<Figure>())
            {
                void At(double x, double y, double size, Pose pose) { c.PushTransform(new TranslateTransform(x, y)); c.PushTransform(new ScaleTransform(size, size)); Figures.Draw(c, figure, pose); c.Pop(); c.Pop(); }
                var x = 88 + i++ * 177;
                At(x, 225, 1.6, new(1, 0, 0, false, 0));
                At(x, 430, 1.4, new(1.05, 1.2, 0.8, true, 0));
                At(x, 505, 0.46, new(1, 0, 0, false, 0));
            }
        }
        var picture = new RenderTargetBitmap(1600, 520, 96, 96, PixelFormats.Pbgra32); picture.Render(visual);
        using var to = File.Create(Path.Combine(folder, "figures.png")); var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }; png.Save(to);
    }

    static void Logic()
    {
        // Updates: only a newer version with a proper sum counts, and the old file comes back when a new one cannot be put in place.
        string Feed(string version, string sha) => $$"""{"version":"{{version}}","sha256":"{{sha}}","notes":" New "}""";
        var (sum, now) = (new string('a', 64), new Version(0, 5, 0));
        bool Refused(string json) { try { Updater.Read(json, now); return false; } catch (System.Text.Json.JsonException) { return true; } }
        Check("a newer version counts", Updater.Read(Feed("0.10.0", sum), now) is { Notes: "New" });
        Check("the same or an older one does not", Updater.Read(Feed("0.5.0", sum), now) is null && Updater.Read(Feed("0.4.9", sum), now) is null);
        Check("a damaged feed is refused", new[] { Feed("0.6.0", "abc"), Feed("../0.6", sum), Feed("0.6", sum), "[]", "3", "null", "{}", "<html>" }.All(Refused));
        using (var maker = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256))
        {
            var q = maker.ExportParameters(false).Q;
            var (key, latest) = (Convert.ToBase64String([.. q.X!, .. q.Y!]), System.Text.Encoding.UTF8.GetBytes(Feed("0.6.0", sum)));
            var signature = Convert.ToBase64String(maker.SignData(latest, System.Security.Cryptography.HashAlgorithmName.SHA256));
            Check("a right signature counts", Updater.IsSigned(latest, signature + "\n", key));
            Check("another text, key or signature does not", !Updater.IsSigned([.. latest, 32], signature, key) && !Updater.IsSigned(latest, signature, Updater.Maker) && !new[] { "", "x", "AAAA", key }.Any(s => Updater.IsSigned(latest, s, key)));
        }
        var place = Directory.CreateTempSubdirectory("DockCheck").FullName;
        var (target, with) = (Path.Combine(place, "app.exe"), Path.Combine(place, "new.exe"));
        File.WriteAllText(target, "old"); File.WriteAllText(with, "new");
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)) Check("a file in use is left alone", !Updater.Replace(target, with, 2) && File.ReadAllText(target) == "old" && !File.Exists(target + ".old"));
        using (new FileStream(with, FileMode.Open, FileAccess.Read, FileShare.None)) Check("the old one comes back", !Updater.Replace(target, with, 2) && File.ReadAllText(target) == "old" && !File.Exists(target + ".old"));
        Check("the new one takes its place", Updater.Replace(target, with, 2) && File.ReadAllText(target) == "new" && File.ReadAllText(target + ".old") == "old");
        Directory.Delete(place, true);

        var view = View(new(Colors.Black, BarShape.Dock, BarFinish.Glass), []);
        view = new DockView { WantedIcon = 50, Zoom = 1.8, WidestBar = 1400 };
        view.SetLook(new(Colors.Black, BarShape.Dock, BarFinish.Glass));
        view.Measure(new Size(1200, 260)); view.Arrange(new Rect(0, 0, 1200, 260));
        Tile T(int i) { var t = new Tile { Kind = TileKind.App, Key = "k" + i, Name = "App " + i, Pinned = true }; t.Presence.Settle(); return t; }
        var tiles = Enumerable.Range(0, 12).Select(T).ToList();
        view.Arrange(tiles); view.Rise(true); view.Settle();

        // Every place in the dock: the icon that was under the mouse at rest is the one that grows and stays under it.
        var places = tiles.ToDictionary(t => t, t => t.Middle);
        var wrong = 0; double largest = 0, slip = 0;
        foreach (var t in tiles)
        {
            view.MouseAt(new Point(places[t], 220)); Run(view, 0.8);
            if (view.Hover != t) wrong++;
            slip = Math.Max(slip, Math.Abs(t.Middle - places[t]));
            largest = Math.Max(largest, t.Size);
        }
        Check("the icon under the mouse stays under it", wrong == 0 && slip < 1, $"wrong {wrong}, slipped {slip:0.00}");
        Check("it reaches nearly the chosen zoom", largest is > 83 and < 91, largest);

        var overlaps = 0; var random = new Random(4); double x = 300;
        for (var i = 0; i < 1500; i++)
        {
            x = Math.Clamp(x + random.Next(-60, 61), 240, 960);
            view.MouseAt(new Point(x, 220)); view.Advance(1 / 60.0); view.Draw();
            for (var k = 1; k < tiles.Count; k++) if (tiles[k].Middle - tiles[k - 1].Middle < (tiles[k].Size + tiles[k - 1].Size) / 2) overlaps++;
        }
        Check("icons never overlap while the mouse shakes", overlaps == 0, overlaps);
        view.MouseAt(null);
        var frames = 0;
        while (!view.AtRest && frames++ < 600) { view.Advance(1 / 60.0); view.Draw(); }
        Check("it comes to rest, so it uses no processor", frames < 300, $"{frames / 60.0:0.0} s");
        Check("back in place", tiles.All(t => Math.Abs(t.Middle - places[t]) < 0.5));

        var swapped = tiles.ToList(); (swapped[2], swapped[7]) = (swapped[7], swapped[2]);
        view.Arrange(swapped); view.Draw();
        Check("a new order starts from the old places", tiles.All(t => Math.Abs(t.Middle - places[t]) < 0.5));
        Run(view, 2);
        Check("and ends in the new ones", Math.Abs(tiles[2].Middle - places[tiles[7]]) < 0.5);

        view.Arrange(swapped.Skip(1).ToList()); Run(view, 2);
        Check("a removed tile goes away", view.Tiles.Count == 11 && view.AtRest, view.Tiles.Count);
        view.Hop(swapped[4], 3); Run(view, 0.62 * 3 + 2);
        Check("hops end", swapped[4].Hop < 0 && view.AtRest);
        var was = view.RestWidth; view.WantedIcon = 70; Run(view, 1);
        Check("a new size takes effect without a new order", view.RestWidth > was * 1.35, $"{was:0} to {view.RestWidth:0}");
        view.WantedIcon = 50;
        view.Rise(false); Run(view, 2);
        Check("hidden at rest", view.Hidden && view.AtRest);
        view.Rise(true);
        view.Arrange(Enumerable.Range(0, 60).Select(T).ToList()); view.Settle();
        Check("many icons shrink to fit the screen", view.RestWidth <= 1400, $"{view.RestWidth:0} wide, icons {view.Icon:0}");

        view.MouseAt(new Point(600, 220));
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 300; i++) { view.MouseAt(new Point(500 + i % 200, 220)); view.Advance(1 / 60.0); view.Draw(); }
        Check("a frame with 60 icons is quick to work out", watch.ElapsedMilliseconds / 300.0 < 4, $"{watch.ElapsedMilliseconds / 300.0:0.00} ms");

        foreach (var side in Enum.GetValues<Side>())
        {
            var turned = new DockView { Side = side, WantedIcon = 50, Zoom = 1.8, WidestBar = 900 };
            turned.SetLook(new(Colors.Black, BarShape.Edge, BarFinish.Glass));
            var size = side is Side.Left or Side.Right ? new Size(420, 1000) : new Size(1000, 260);
            turned.Measure(size); turned.Arrange(new Rect(size));
            var some = Enumerable.Range(0, 7).Select(T).ToList();
            turned.Arrange(some); turned.Rise(true); turned.Settle();
            var p = new Point(123, 45); var back = turned.ToDock(turned.ToView(p));
            turned.MouseAt(new Point(some[5].Middle, turned.Depth - 30)); Run(turned, 1);
            var inside = some.All(t => t.Move.X - t.Size / 2 >= 0 && t.Move.Y - t.Size / 2 >= 0 && t.Move.X + t.Size / 2 <= size.Width && t.Move.Y + t.Size / 2 <= size.Height);
            var near = side switch { Side.Left => some[0].Move.X, Side.Top => some[0].Move.Y, Side.Right => size.Width - some[0].Move.X, _ => size.Height - some[0].Move.Y };
            Check($"{side}: icons lie at the edge and grow", (back - p).Length < 0.001 && inside && near < 60 && turned.Hover == some[5] && some[5].Size > 83, $"{near:0} from the edge");
        }

        Theme? On(int y, int m, int d) => Festivals.On(new(y, m, d));
        Check("festivals fall on their days", On(2026, 12, 25) == Theme.Christmas && On(2026, 12, 28) == Theme.Christmas && On(2026, 12, 31) == Theme.NewYear && On(2027, 1, 1) == Theme.NewYear
            && On(2027, 2, 6) == Theme.ChineseNewYear && On(2027, 3, 10) == Theme.HariRaya && On(2027, 8, 31) == Theme.Merdeka && On(2027, 9, 16) == Theme.Merdeka
            && On(2026, 11, 8) == Theme.Deepavali && On(2026, 10, 31) == Theme.Halloween && On(2027, 7, 1) is null);
        Check("festivals that meet take turns", new[] { On(2027, 10, 28), On(2027, 10, 29) }.Order().SequenceEqual([Theme.Deepavali, Theme.Halloween]));
        Check("every day of twenty years works", Enumerable.Range(0, 7300).All(i => { _ = Festivals.On(new DateOnly(2026, 1, 1).AddDays(i)); return true; }));
        Check("the next one is known", Festivals.Next(new(2026, 12, 28)) is (Theme.NewYear, var from) && from == new DateOnly(2026, 12, 31));

        // Groups
        List<Pin> Four() => [new("a", "A", true), new("b", "B", true), new("c", "C", true), new("f", "F", false)];
        var pins = Four();
        var group = Groups.Join(pins, pins[2], "a")!;
        Check("two apps become a group in the place of the first", pins.Count == 3 && pins[0].Id == group && pins[0].Items!.Select(p => p.Id).SequenceEqual(["a", "c"]) && pins[1].Id == "b");
        Groups.Join(pins, pins[1], group);
        Check("a third joins it", pins.Count == 2 && pins[0].Items!.Count == 3 && Groups.Flat(pins).Count() == 4);
        Check("files and groups do not go into apps", Groups.Join(pins, new("x", "X", true), "f") is null && Groups.Join(pins, pins[0], "b") is null);
        Groups.Remove(pins, "a"); Groups.Remove(pins, "c");
        Check("the last one stands alone again", pins[0] is { Id: "b", Items: null } && pins.Count == 2);
        pins = Four(); group = Groups.Join(pins, pins[0], "b")!; Groups.Split(pins, group);
        Check("separating brings all back", pins.Select(p => p.Id).SequenceEqual(["b", "a", "c", "f"]));
        var damaged = Settings.Parse("""{"Pins":[{"Id":"group:1","Name":"G","IsApp":true,"Items":[{"Id":"a","Name":"A","IsApp":true},null]},{"Id":"group:2","Name":"H","IsApp":true},{"Id":"a","Name":"A","IsApp":true}],"Profiles":[null,{"Name":"Only"}],"Birthdays":[{"Name":"X","Day":31,"Month":2},{"Name":"Y","Day":29,"Month":2}]}""");
        Check("damaged groups, profiles and birthdays are repaired", damaged.Pins!.Count == 1 && damaged.Pins[0].Id == "a" && damaged.Profiles.Count == 0 && damaged.Birthdays.Count == 1);

        // Profiles
        var two = new Settings { Pins = Four() };
        var work = two.AddProfile("Work");
        two.UseProfile(work); two.Pins!.RemoveAt(0); two.UseProfile("main");
        var again = Settings.Parse(System.Text.Json.JsonSerializer.Serialize(two));
        Check("each profile has its own apps, also after a restart", again is { Profile: "Main", Pins.Count: 4 } && again.UseProfile("Work") && again.Pins!.Count == 3);
        Check("an app of another profile is still kept", again.Keeps("a") && !again.Pins!.Any(p => p.Id == "a"));
        Check("names stay different", again.RenameProfile("Main", "work") == "work 2" && again.AddProfile("Work") == "Work 3");
        again.RemoveProfile("Work"); var kept = again.Profiles.Count; again.RemoveProfile("work 2"); again.RemoveProfile("Work 3");
        Check("the one in use cannot go; with one left there are none", kept == 3 && again.Profiles.Count == 0 && again.Pins!.Count == 3);

        // Birthdays and numbers
        List<Birthday> born = [new("Mia", 14, 3), new("Leo", 29, 2)];
        Check("a birthday goes before the calendar", Festivals.Chosen("Auto", new(2027, 3, 14), born) == Theme.Birthday && Festivals.Chosen("Off", new(2027, 3, 14), born) is null && Festivals.Chosen("Auto", new(2027, 7, 1), born) is null);
        Check("29 February comes every year", Festivals.BirthdaysOn(born, new(2027, 2, 28)).Count == 1 && Festivals.BirthdaysOn(born, new(2028, 2, 28)).Count == 0 && Festivals.BirthdaysOn(born, new(2028, 2, 29)).Count == 1);
        Check("days are read", Festivals.ParseDay("14/3") == (14, 3) && Festivals.ParseDay("14-03-2019") == (14, 3) && Festivals.ParseDay("3/14") is null && Festivals.ParseDay("x") is null);
        Check("numbers in titles", Badges.InTitle("(3) WhatsApp") == 3 && Badges.InTitle("(99+) Chat") == 99 && Badges.InTitle("Copy (2).txt") == 0 && Badges.InTitle("(draft) x") == 0 && Badges.InTitle("(2)") == 0);

        // Folders
        var folder = Directory.CreateTempSubdirectory("dockcheck");
        for (var i = 0; i < 70; i++) File.WriteAllText(Path.Combine(folder.FullName, $"{i}.txt"), "");
        File.SetLastWriteTimeUtc(Path.Combine(folder.FullName, "7.txt"), DateTime.UtcNow.AddHours(1));
        File.SetAttributes(Path.Combine(folder.FullName, "8.txt"), FileAttributes.Hidden);
        var listed = FolderWindow.Read(folder.FullName);
        Check("a folder shows the newest first, without hidden files", listed is { All: 69, Entries.Count: FolderWindow.Most } && listed.Value.Entries[0].Name == "7.txt" && FolderWindow.Read(folder.FullName + "none") is null);
        folder.Delete(true);

        Check("broken settings still open", Settings.Parse("{\"IconSize\":9999,\"Zoom\":-3,\"Pins\":[null,{\"Id\":\"\",\"Name\":\"x\"},{\"Id\":\"a\",\"Name\":\"A\"},{\"Id\":\"A\",\"Name\":\"B\"}],\"BarShape\":null,\"Show\":\"nonsense\"}")
            is { IconSize: 80, Zoom: 1, Pins.Count: 1, BarShape: "Dock" } s && s.When() == ShowWhen.Uncovered);
    }

    static void ListApps()
    {
        var watch = Stopwatch.StartNew();
        var apps = Apps.ListAsync().Result;
        Check("apps listed", apps.Count > 20, $"{apps.Count} in {watch.ElapsedMilliseconds} ms");
        foreach (var p in Apps.Defaults(apps)) Console.WriteLine($"     starts with: {p.Name}  {p.Id}");
        watch.Restart();
        var without = apps.Where(a => Apps.PictureAsync(a.Id, 96).Result is null).Select(a => a.Name).ToList();
        Check("every app has a picture", without.Count == 0, $"{without.Count} without: {string.Join(", ", without)}; {watch.ElapsedMilliseconds} ms");
        Check("bin pictures", Apps.BinPictureAsync(true, 96).Result is not null && Apps.BinPictureAsync(false, 96).Result is not null);
        Seen? seen = null;
        using var ready = new ManualResetEventSlim();
        using var watcher = new Watcher();
        watcher.Changed += s => { seen ??= s; ready.Set(); };
        watcher.Start();
        ready.Wait(5000);
        Check("open windows seen", seen is { Windows.Count: > 0 }, seen?.Windows.Count);
        foreach (var w in seen!.Windows) Console.WriteLine($"     {DockWindow.Identify(w)?.Name ?? "?"}  <- {Path.GetFileName(w.Exe)} / {w.AppId ?? "-"}");
    }

    /// <summary>Adding shortcuts and programs, with files of our own.</summary>
    static void Files()
    {
        var root = Directory.CreateTempSubdirectory("DockCheck").FullName;
        Environment.SetEnvironmentVariable("DOCK_SETTINGS", Path.Combine(root, "settings"));
        _ = Apps.ListAsync().Result;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var link = Path.Combine(root, "My tool.lnk");
        dynamic made = shell.CreateShortcut(link);
        made.TargetPath = Path.Combine(Environment.SystemDirectory, "whoami.exe"); made.Save();
        var pin = Apps.Run(() => Apps.PinFor(link)).Result;
        Check("a shortcut is copied", pin.Id != link && File.Exists(pin.Id) && pin is { Name: "My tool", IsApp: true }, pin.Id);
        Check("its program is found", Apps.Run(() => Apps.TargetOf(pin.Id)).Result?.EndsWith("whoami.exe", StringComparison.OrdinalIgnoreCase) == true);
        Check("a second one gets its own name", Apps.Run(() => Apps.PinFor(link)).Result.Id.EndsWith("My tool 2.lnk"));
        Apps.Forget(pin.Id); Apps.Forget(link);
        Check("only our copy is thrown away", !File.Exists(pin.Id) && File.Exists(link));
        var folder = Apps.PinFor(root);
        Check("a folder stays a folder", folder is { IsApp: false } && folder.Id == root);
        var script = Path.Combine(root, "write it.cmd");
        File.WriteAllText(script, "@echo %~1>\"%~dp0out.txt\"");
        Check("opening works", Apps.OpenAsync(script, [Path.Combine(root, "a b.txt")]).Result is null);
        for (var i = 0; i < 50 && !File.Exists(Path.Combine(root, "out.txt")); i++) Thread.Sleep(100);
        Thread.Sleep(300);
        Check("a file name with a space arrives whole", File.Exists(Path.Combine(root, "out.txt")) && File.ReadAllText(Path.Combine(root, "out.txt")).Trim().EndsWith("a b.txt"));
        Check("a missing app gives a message", Apps.OpenAsync(Path.Combine(root, "gone.exe")).Result is { Length: > 0 });
        Directory.Delete(root, true);
    }
}
