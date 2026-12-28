using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using FluidDock;

/// <summary>
/// Runs the real app with its own settings and uses the real mouse for a few seconds. It waits until nobody uses the PC,
/// stops as soon as somebody does, and never presses a button unless the window under the mouse is the dock's own.
/// </summary>
static partial class Live
{
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, uint data, nuint extra);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Spot p);
    [StructLayout(LayoutKind.Sequential)] struct Last { public int Size; public uint Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Last info);

    static Process _app = null!;
    static Spot _at;
    static string _folder = "";

    static double Idle() { var l = new Last { Size = 8 }; GetLastInputInfo(ref l); return (Environment.TickCount - (int)l.Time) / 1000.0; }

    sealed class Interrupted : Exception;

    static void Move(int x, int y, int ms = 200)
    {
        Native.GetCursorPos(out var from);
        if (_at.X != 0 && (Math.Abs(from.X - _at.X) > 3 || Math.Abs(from.Y - _at.Y) > 3)) throw new Interrupted();
        for (var t = 0; t <= ms; t += 8)
        {
            var f = ms == 0 ? 1 : (double)t / ms;
            SetCursorPos((int)(from.X + (x - from.X) * f), (int)(from.Y + (y - from.Y) * f));
            Thread.Sleep(8);
        }
        SetCursorPos(x, y);
        _at = new Spot { X = x, Y = y };
    }

    static bool Ours() { Native.GetCursorPos(out var p); Native.GetWindowThreadProcessId(WindowFromPoint(p), out var id); return id == _app.Id; }

    static bool Press(bool right = false)
    {
        if (!Ours()) { Console.WriteLine("FAIL the dock is not under the mouse; nothing pressed"); return false; }
        mouse_event(right ? 8u : 2u, 0, 0, 0, 0); Thread.Sleep(60); mouse_event(right ? 16u : 4u, 0, 0, 0, 0);
        return true;
    }

    static void Escape()
    {
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var id);
        if (id == _app.Id) { keybd_event(0x1B, 0, 0, 0); keybd_event(0x1B, 0, 2, 0); }
    }

    static void Shoot(string name, int top)
    {
        var screen = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        using var picture = new System.Drawing.Bitmap(1300, screen.Height - top);
        using (var g = System.Drawing.Graphics.FromImage(picture)) g.CopyFromScreen(screen.Left + (screen.Width - 1300) / 2, top, 0, 0, picture.Size);
        picture.Save(Path.Combine(_folder, name + ".png"));
    }

    static void Tell(string what, bool ok, object? got = null) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(got is null ? "" : $"  [{got}]")}"); }

    static List<(int X, string Name)> Tiles() => File.ReadAllLines(Path.Combine(_folder, "trace.txt.tiles")).Select(l => l.Split('|', 5)).Select(l => (X: int.Parse(l[0]), Name: l[4])).ToList();
    static int Find(string name) => Tiles().FirstOrDefault(t => t.Name == name, (X: -1, Name: "")).X;
    static bool Visible(int x, int y) { Native.GetWindowThreadProcessId(WindowFromPoint(new Spot { X = x, Y = y }), out var id); return id == _app.Id; }

    /// <summary>Clicks a window of the test: Windows does not let a program bring its own window forward just after the mouse was used.</summary>
    static void ToFront(string title, System.Drawing.Rectangle s)
    {
        if (Native.Title(Native.GetForegroundWindow()) == title || !Native.GetCursorPos(out var home)) return;
        var middle = new Spot { X = s.Left + s.Width / 2, Y = s.Top + s.Height / 2 };
        SetCursorPos(middle.X, middle.Y);
        if (Native.Title(WindowFromPoint(middle)) == title) { mouse_event(2, 0, 0, 0, 0); Thread.Sleep(60); mouse_event(4, 0, 0, 0, 0); }
        Thread.Sleep(60);
        SetCursorPos(home.X, home.Y);
    }

    /// <summary>The mouse away from the dock, until it lies still.</summary>
    static void Calm(int x, System.Drawing.Rectangle s) { Move(x, s.Top + s.Height / 2, 60); Thread.Sleep(1100); }

    static void Drag(int x, int y, int toX, int toY, string? shot = null)
    {
        Move(x, y, 150); Thread.Sleep(350);
        if (!Ours()) { Tell("the dock is under the mouse", false); return; }
        mouse_event(2, 0, 0, 0, 0);
        try { Thread.Sleep(60); Move(x + 15, y - 5, 60); Move(toX, toY, 350); Thread.Sleep(450); if (shot is not null) Shoot(shot, 1080 - 300); }
        finally { mouse_event(4, 0, 0, 0, 0); }
        Thread.Sleep(150);
        if (shot is not null) Shoot(shot + "-let-go", 1080 - 300);
        Thread.Sleep(500);
    }

    sealed class Window1(Thread thread, System.Windows.Forms.Form form) : IDisposable
    {
        public nint Handle1 = form.Invoke(() => form.Handle);
        public void Dispose() { form.Invoke(form.Close); thread.Join(3000); }
    }

    /// <summary>A window on its own thread; when it has something to give, pressing it starts a drag.</summary>
    static Window1 Form(System.Drawing.Rectangle at, string title, bool tool, string? gives = null)
    {
        System.Windows.Forms.Form form = null!;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            form = new() { BackColor = title.Contains("pink") ? System.Drawing.Color.DeepPink : System.Drawing.SystemColors.Control, Text = title, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Bounds = at, ShowInTaskbar = !tool, TopMost = tool, FormBorderStyle = tool || title.Contains("whole") ? System.Windows.Forms.FormBorderStyle.None : System.Windows.Forms.FormBorderStyle.Sizable };
            if (gives is not null) form.MouseDown += (_, _) => form.DoDragDrop(new System.Windows.Forms.DataObject(System.Windows.Forms.DataFormats.FileDrop, new[] { gives }), System.Windows.Forms.DragDropEffects.All);
            form.Shown += (_, _) => { form.Activate(); ready.Set(); };
            System.Windows.Forms.Application.Run(form);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait(3000);
        return new Window1(thread, form);
    }

    static void Drop(string file, int middle, int y, int toX, string? shot)
    {
        using var source = Form(new(middle - 60, y - 400, 120, 90), "DockCheck source", true, file);
        Move(middle, y - 355, 60); Thread.Sleep(250);
        Native.GetCursorPos(out var p); Native.GetWindowThreadProcessId(WindowFromPoint(p), out var id);
        if (id != Environment.ProcessId) { Tell("our own window is under the mouse", false); return; }
        mouse_event(2, 0, 0, 0, 0);
        try
        {
            Thread.Sleep(80); Move(middle + 10, y - 330, 80); Move(toX, y, 400); Thread.Sleep(600); Move(toX + 2, y, 30); Thread.Sleep(200);
            if (shot is not null) Shoot(shot, 1080 - 300);
            if (!Ours()) { keybd_event(0x1B, 0, 0, 0); keybd_event(0x1B, 0, 2, 0); Tell("the dock is under the dragged file", false); }
        }
        finally { mouse_event(4, 0, 0, 0, 0); }
        Thread.Sleep(400);
    }

    static Process Start(string exe, string settings)
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        start.Environment["DOCK_SETTINGS"] = settings;
        return Process.Start(start)!;
    }

    /// <summary>Hides the taskbar and keeps room for the dock, and checks that both are undone. Needs no mouse.</summary>
    public static void Taskbar(string exe, string folder)
    {
        if (Native.TaskbarAutoHides is var before && Process.GetProcessesByName("FluidDock").Length > 0) { Tell("no other dock is running", false); return; }
        bool Shown() => Native.TopWindows().Where(w => Native.Class(w) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd").All(Native.IsWindowVisible);
        int Work() { var w = new System.Drawing.Rectangle(); return System.Windows.Forms.Screen.GetWorkingArea(System.Drawing.Point.Empty) is var a ? (w = a).Bottom : 0; }
        void Write(Settings s) { Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "settings.json"), System.Text.Json.JsonSerializer.Serialize(s)); }
        void Close(Process p) { foreach (var w in Native.TopWindows()) { Native.GetWindowThreadProcessId(w, out var id); if (id == p.Id && Native.Title(w) == "Fluid Dock") Native.AskToClose(w); } if (!p.WaitForExit(5000)) { Tell("it closes when asked", false); p.Kill(); } }
        var work = Work();
        try
        {
            Write(new Settings { HideTaskbar = true });
            var app = Start(exe, folder); Thread.Sleep(3000);
            Tell("the taskbar is hidden", !Shown());
            Close(app); Thread.Sleep(700);
            Tell("closing puts it back as it was", Shown() && Native.TaskbarAutoHides == before);

            app = Start(exe, folder); Thread.Sleep(3000);
            app.Kill(); app.WaitForExit(); Thread.Sleep(300);
            var saved = Settings.Parse(File.ReadAllText(Path.Combine(folder, "settings.json")));
            saved.HideTaskbar = false; saved.Show = "Always"; Write(saved);
            app = Start(exe, folder); Thread.Sleep(3000);
            Tell("after a crash the next start puts it back", Shown() && Native.TaskbarAutoHides == before);
            Tell("Always keeps room for the dock", Work() < work - 60, $"{work} to {Work()}");
            Close(app); Thread.Sleep(900);
            Tell("and gives it back", Work() == work, Work());
        }
        finally { Native.ShowTaskbars(true); if (Native.TaskbarAutoHides != before) Native.TaskbarAutoHides = before; }
    }

    /// <summary>Sinks under a window and comes back. Needs no mouse.</summary>
    public static void Cover(string exe, string folder)
    {
        _folder = folder;
        Environment.SetEnvironmentVariable("DOCK_TRACE", Path.Combine(folder, "trace.txt"));
        _app = Start(exe, folder);
        try
        {
            Thread.Sleep(2500);
            var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
            int x = s.Left + s.Width / 2, y = s.Bottom - 40;
            Tell("shown on an empty desktop", Visible(x, y));
            using (Form(new(x - 250, s.Bottom - 260, 500, 250), "DockCheck window", false)) { Thread.Sleep(1500); Tell("sinks under a window", !Visible(x, y)); }
            Thread.Sleep(1300);
            Tell("comes back", Visible(x, y));
        }
        finally { _app.Kill(); }
    }

    /// <summary>Opens a Store app the way a click does, and starts and closes the released exe.</summary>
    public static void Open(string exe)
    {
        const string calculator = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
        List<nint> Calculators() => Native.TopWindows().Where(w => Native.BelongsInDock(w) && string.Equals(Native.AppIdOf(w), calculator, StringComparison.OrdinalIgnoreCase)).ToList();
        var before = Calculators();
        var problem = Apps.OpenAsync(Apps.Folder + calculator).Result;
        var opened = new List<nint>();
        for (var i = 0; i < 60 && opened.Count == 0; i++) { Thread.Sleep(100); opened = Calculators().Except(before).ToList(); }
        Tell("a Store app opens by its id", problem is null && opened.Count > 0, problem);
        opened.ForEach(Native.AskToClose);

        var app = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })!;
        Thread.Sleep(5000);
        var ours = Native.TopWindows().Where(w => { Native.GetWindowThreadProcessId(w, out var id); return id == app.Id && Native.Title(w) == "Fluid Dock"; }).ToList();
        Tell("the released exe shows the dock", !app.HasExited && ours.Any(Native.IsWindowVisible), $"{app.WorkingSet64 / 1048576} MB");
        app.Refresh(); var used = app.TotalProcessorTime; Thread.Sleep(5000); app.Refresh();
        var most = Festivals.On(DateOnly.FromDateTime(DateTime.Now)) is null ? 250 : 1000; // a theme of today moves
        Tell("it is quiet while nothing happens", (app.TotalProcessorTime - used).TotalMilliseconds < most, $"{(app.TotalProcessorTime - used).TotalMilliseconds / 50:0.0}% of one core");
        ours.ForEach(Native.AskToClose);
        if (!app.WaitForExit(5000)) { Tell("it closes", false); app.Kill(); } else Tell("it closes", true);
    }

    [DllImport("user32.dll")] static extern nint SendMessageTimeoutW(nint hwnd, uint message, nint w, nint l, uint flags, uint milliseconds, out nint result);

    static List<nint> Own() => Native.TopWindows().Where(w => { Native.GetWindowThreadProcessId(w, out var id); return id == _app.Id && Native.IsWindowVisible(w); }).ToList();

    /// <summary>The thread that draws the dock answers within two seconds.</summary>
    static bool Answers() => !_app.HasExited && Own().FirstOrDefault(w => Native.Title(w) == "Fluid Dock") is var dock and not 0 && SendMessageTimeoutW(dock, 0, 0, 0, 2, 2000, out _) != 0;

    static AutomationElement? Part(string name, ControlType type, int tries = 30)
    {
        for (; tries > 0; tries--, Thread.Sleep(100))
            foreach (var w in Own())
                try { if (AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.NameProperty, name), new PropertyCondition(AutomationElement.ControlTypeProperty, type))) is { } found) return found; }
                catch (Exception e) when (e is ElementNotAvailableException or COMException or TimeoutException) { }
        return null;
    }

    /// <summary>A right click on the line between the icons, then one row of the menu.</summary>
    static bool Choose(string row)
    {
        var line = File.ReadAllLines(Path.Combine(_folder, "trace.txt.tiles")).First(l => l.Split('|')[1] == "Line").Split('|')[0];
        var bottom = System.Windows.Forms.Screen.PrimaryScreen!.Bounds.Bottom;
        Move(int.Parse(line), bottom - 1, 200); Thread.Sleep(900); // it may have to be called first
        Move(int.Parse(line), bottom - 24, 100); Thread.Sleep(300);
        if (!Press(right: true)) return false;
        if (Part(row, ControlType.Button) is not { } button) { Tell($"the menu has {row}", false); return false; }
        Thread.Sleep(300);
        ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        return true;
    }

    /// <summary>Adds a folder through the menu, and changes the size in Settings, as a user does.</summary>
    public static void Menu(string exe, string folder, int wait)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
        for (var i = 0; Idle() < 20; i++) { if (i >= wait) { Console.WriteLine("the PC is in use; not run"); return; } Thread.Sleep(1000); }
        Environment.SetEnvironmentVariable("DOCK_TRACE", Path.Combine(folder, "trace.txt"));
        var chosen = Directory.CreateDirectory(Path.Combine(folder, "Chosen folder")).FullName;
        Native.GetCursorPos(out var home);
        var front = Native.GetForegroundWindow();
        Directory.CreateDirectory(Path.Combine(folder, "settings"));
        File.WriteAllText(Path.Combine(folder, "settings", "settings.json"), """{"IconSize":50,"Show":"OnHover"}""");
        _app = Start(exe, Path.Combine(folder, "settings"));
        try
        {
            Thread.Sleep(2500);
            var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
            Calm(s.Left + s.Width / 2, s);
            if (Choose("Dock settings…") && Part("Icon size", ControlType.Slider) is { } slider)
            {
                int Width() { var t = Tiles(); return t[^1].X - t[0].X; }
                Thread.Sleep(600);
                Tell("the dock can be seen while Settings is open", Visible(s.Left + s.Width / 2, s.Bottom - 32));
                var before = Width();
                ((RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern)).SetValue(76);
                Thread.Sleep(900);
                Tell("a larger size shows at once", Width() > before * 1.3, $"{before} to {Width()}");
                ((RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern)).SetValue(34);
                Thread.Sleep(900);
                Tell("and a smaller one", Width() < before * 0.8, Width());
                ((SelectionItemPattern)Part("Left", ControlType.RadioButton)!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                Thread.Sleep(1300);
                Tell("it moves to the left while Settings is open", Visible(s.Left + 24, s.Top + s.Height / 2) && !Visible(s.Left + s.Width / 2, s.Bottom - 24));
                ((SelectionItemPattern)Part("Bottom", ControlType.RadioButton)!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                Thread.Sleep(1300);
                Tell("and back to the bottom", Visible(s.Left + s.Width / 2, s.Bottom - 24));
                foreach (var w in Own().Where(w => Native.Title(w).Contains("settings"))) Native.AskToClose(w);
                Thread.Sleep(500);
            }
            Calm(s.Left + s.Width / 2, s);
            if (!Choose("Add a folder…")) return;
            nint ask = 0;
            for (var i = 0; i < 40 && ask == 0; i++) { Thread.Sleep(100); ask = Own().FirstOrDefault(w => Native.Class(w) == "#32770"); }
            Thread.Sleep(1500);
            Console.WriteLine("     windows: " + string.Join(", ", Own().Select(w => $"{Native.Class(w).Split('[')[0]} '{Native.Title(w)}'")));
            Tell("the question for a folder is there and stays", ask != 0 && Own().Contains(ask));
            Tell("it is in front", Native.GetForegroundWindow() == ask);
            Tell("the dock answers while it is open", Answers());
            if (Own().Contains(ask))
            {
                var root = AutomationElement.FromHandle(ask);
                var box = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)).Cast<AutomationElement>().FirstOrDefault(e => e.Current.AutomationId == "1152");
                (box?.GetCurrentPattern(ValuePattern.Pattern) as ValuePattern)?.SetValue(chosen);
                var ok = root.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.AutomationIdProperty, "1"));
                (ok?.GetCurrentPattern(InvokePattern.Pattern) as InvokePattern)?.Invoke();
                Thread.Sleep(1500);
            }
            Tell("the folder is in the dock", Find("Chosen folder") > 0);
            Tell("the dock answers afterwards", Answers());
            Calm(s.Left + s.Width / 2, s);
            Tell("the menu still opens", Choose("Dock settings…") && Part("Icon size", ControlType.Slider) is not null);
        }
        catch (Interrupted) { Console.WriteLine("the user moved the mouse; stopped"); }
        finally
        {
            if (!_app.HasExited) _app.Kill();
            if (_at.X != 0) SetCursorPos(home.X, home.Y);
            Native.BringForward(front);
        }
    }

    /// <summary>The other three edges: calling the dock, its menu, taking an icon off, the list of apps, and keeping room.</summary>
    public static void Sides(string exe, string folder, int wait)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
        for (var i = 0; Idle() < 20; i++) { if (i >= wait) { Console.WriteLine("the PC is in use; not run"); return; } Thread.Sleep(1000); }
        Environment.SetEnvironmentVariable("DOCK_TRACE", Path.Combine(folder, "trace.txt"));
        Native.GetCursorPos(out var home);
        var front = Native.GetForegroundWindow();
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        void Whole(string name) { using var b = new System.Drawing.Bitmap(s.Width, s.Height); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(s.Left, s.Top, 0, 0, b.Size); b.Save(Path.Combine(folder, name + ".png")); }
        try
        {
            foreach (var side in new[] { Side.Left, Side.Right, Side.Top })
            {
                Console.WriteLine($"  {side}");
                var settings = Directory.CreateDirectory(Path.Combine(folder, side.ToString())).FullName;
                File.WriteAllText(Path.Combine(settings, "settings.json"), $$"""{"Position":"{{side}}","Show":"Always"}""");
                var before = System.Windows.Forms.Screen.GetWorkingArea(System.Drawing.Point.Empty);
                _app = Start(exe, settings);
                Thread.Sleep(2500);
                var room = System.Windows.Forms.Screen.GetWorkingArea(System.Drawing.Point.Empty);
                Tell("keeps room at its own edge only", side switch { Side.Left => room.Left > 60 && room.Right == before.Right, Side.Right => room.Right < before.Right - 60 && room.Left == before.Left, _ => room.Top > 60 && room.Bottom == before.Bottom }, room);
                // x along the dock, deep from the edge
                (int X, int Y) At(int along, int deep) => side switch { Side.Left => (s.Left + deep, s.Top + along), Side.Right => (s.Right - 1 - deep, s.Top + along), _ => (s.Left + along, s.Top + deep) };
                void Go(int along, int deep, int ms) { var (x, y) = At(along, deep); Move(x, y, ms); }
                Go(Find("Notepad"), 300, 100); Go(Find("Notepad"), 0, 200); Thread.Sleep(700);
                Tell("under the mouse at the very edge", Ours());
                Go(Find("Notepad"), 30, 100); Thread.Sleep(500);
                Whole(side + "-hover");
                if (Press(right: true)) { Tell("the menu opens", Part("Remove from Dock", ControlType.Button) is not null); Thread.Sleep(500); Whole(side + "-menu"); Escape(); Thread.Sleep(500); }
                var off = Find("Calculator");
                Go(off, 30, 200); Thread.Sleep(300);
                if (Ours())
                {
                    mouse_event(2, 0, 0, 0, 0);
                    try { Thread.Sleep(60); Go(off + 12, 45, 60); Go(off, 230, 300); Thread.Sleep(400); Whole(side + "-drag"); } finally { mouse_event(4, 0, 0, 0, 0); }
                    Thread.Sleep(900);
                }
                Tell("dragging inwards removes", Find("Calculator") < 0);
                Go(Tiles()[0].X, 30, 200); Thread.Sleep(400);
                if (Press()) { Tell("the list of apps opens", Part("Search apps", ControlType.Edit) is not null); Thread.Sleep(900); Whole(side + "-apps"); Escape(); Thread.Sleep(400); }
                foreach (var w in Own().Where(w => Native.Title(w) == "Fluid Dock")) Native.AskToClose(w);
                if (!_app.WaitForExit(4000)) { Tell("it closes", false); _app.Kill(); }
                Thread.Sleep(500);
                Tell("gives the room back", System.Windows.Forms.Screen.GetWorkingArea(System.Drawing.Point.Empty) == before);
            }
        }
        catch (Interrupted) { Console.WriteLine("the user moved the mouse; stopped"); }
        finally
        {
            if (!_app.HasExited) _app.Kill();
            if (_at.X != 0) SetCursorPos(home.X, home.Y);
            Native.BringForward(front);
        }
    }

    /// <summary>A theme on the screen: behind the dock, open to clicks, gone with the dock, and what it costs. Needs no mouse.</summary>
    public static void Theme(string exe, string folder, int wait)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
        for (var i = 0; Idle() < 20; i++) { if (i >= wait) { Console.WriteLine("the PC is in use; not run"); return; } Thread.Sleep(1000); }
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        foreach (var theme in new[] { "Christmas", "NewYear", "Rain" }.Prepend("Off"))
        {
            var settings = Directory.CreateDirectory(Path.Combine(folder, theme)).FullName;
            File.WriteAllText(Path.Combine(settings, "settings.json"), $$"""{"Theme":"{{theme}}","Show":"Always"}""");
            _app = Start(exe, settings);
            try
            {
                Thread.Sleep(4500);
                _app.Refresh(); var used = _app.TotalProcessorTime; Thread.Sleep(4000); _app.Refresh();
                var cost = (_app.TotalProcessorTime - used).TotalMilliseconds / 40;
                Tell($"{theme}: runs lightly", !_app.HasExited && cost < 20, $"{cost:0.0}% of one core, {_app.WorkingSet64 / 1048576} MB");
                var all = Native.TopWindows();
                int dock = all.FindIndex(w => Mine(w, "Fluid Dock")), decor = all.FindIndex(w => Mine(w, "Fluid Dock theme"));
                if (theme == "Off") { Tell("no window without a theme", dock >= 0 && decor < 0); continue; }
                Tell("right behind the dock", dock >= 0 && decor == dock + 1, $"{dock}, {decor}");
                Shoot(theme, 330);
                Tell("clicks go through", Enumerable.Range(0, 40).All(i => !Visible(s.Left + s.Width / 2 - 400 + i * 20, s.Bottom - 150 - i % 5 * 12)));
                if (theme != "Christmas") continue;
                using (Form(s, "DockCheck whole screen", false)) { ToFront("DockCheck whole screen", s); Thread.Sleep(1500); Tell("gone over a full screen", !Native.IsWindowVisible(all[decor]) && !Native.IsWindowVisible(all[dock]), $"theme {Native.IsWindowVisible(all[decor])}, dock {Native.IsWindowVisible(all[dock])}, in front: {(Native.Title(Native.GetForegroundWindow()) == "DockCheck whole screen" ? "the test" : "another app")}"); }
                Thread.Sleep(1500);
                Tell("and back after it", Native.IsWindowVisible(all[decor]) && Native.IsWindowVisible(all[dock]));
            }
            finally
            {
                foreach (var w in Native.TopWindows().Where(w => Mine(w, "Fluid Dock"))) Native.AskToClose(w);
                if (!_app.WaitForExit(5000)) { Tell("it closes", false); _app.Kill(); }
            }
        }
        static bool Mine(nint w, string title) { Native.GetWindowThreadProcessId(w, out var id); return id == _app.Id && Native.Title(w) == title; }
    }

    /// <summary>Pictures of windows, an open folder, making a group, and changing the profile, with the real mouse.</summary>
    public static void Features(string exe, string folder, int wait, bool top = false)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
        for (var i = 0; Idle() < 20; i++) { if (i >= wait) { Console.WriteLine("the PC is in use; not run"); return; } Thread.Sleep(1000); }
        Environment.SetEnvironmentVariable("DOCK_TRACE", Path.Combine(folder, "trace.txt"));
        var inside = Directory.CreateDirectory(Path.Combine(folder, "Open me")).FullName;
        File.WriteAllText(Path.Combine(inside, "one.txt"), "1");
        Directory.CreateDirectory(Path.Combine(inside, "Deeper"));
        var pins = Apps.Defaults(Apps.ListAsync().Result);
        pins.Add(new(inside, "Open me", false));
        var set = Directory.CreateDirectory(Path.Combine(folder, "settings")).FullName;
        File.WriteAllText(Path.Combine(set, "settings.json"), System.Text.Json.JsonSerializer.Serialize(new Settings { Position = top ? "Top" : "Bottom", Show = "Always", Theme = "Off", Pins = pins, Profile = "Work", Profiles = [new() { Name = "Work", Pins = pins }, new() { Name = "Home", Pins = pins.Take(2).ToList() }] }));
        Native.GetCursorPos(out var home);
        var front = Native.GetForegroundWindow();
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        int y = top ? s.Top + 36 : s.Bottom - 36, middle = s.Left + s.Width / 2, away = top ? 1 : -1; // away from the dock
        void Shoot(string name, int height) { using var b = new System.Drawing.Bitmap(1300, height); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(middle - 650, top ? s.Top : s.Bottom - height, 0, 0, b.Size); b.Save(Path.Combine(_folder, name + ".png")); }
        nint Sheet(string title) => Own().FirstOrDefault(w => Native.Title(w) == title);
        _app = Start(exe, set);
        try
        {
            Thread.Sleep(2500);
            using (var one = Form(new(s.Left + 200, s.Top + 450, 500, 320), "(3) DockCheck pink", false))
            using (var two = Form(new(s.Left + 800, s.Top + 450, 500, 320), "DockCheck second", false))
            {
                Thread.Sleep(1200);
                var tile = Tiles().FirstOrDefault(t => t.Name.Contains("DockCheck"));
                Tell("the test's windows are in the dock", tile.Name is not null);
                Move(tile.X, y + 200 * away, 0); Move(tile.X, y, 200); Thread.Sleep(1500);
                var preview = Sheet("Window previews");
                Tell("pictures of the windows come up", preview != 0);
                Shoot("previews", 420);
                var box = Native.Frame(preview);
                using var shot = new System.Drawing.Bitmap(Math.Max(1, box.Right - box.Left), Math.Max(1, box.Bottom - box.Top));
                using (var g = System.Drawing.Graphics.FromImage(shot)) g.CopyFromScreen(box.Left, box.Top, 0, 0, shot.Size);
                var pink = new List<(int X, int Y)>();
                for (var py = 0; py < shot.Height; py += 4) for (var px = 0; px < shot.Width; px += 4) { var c = shot.GetPixel(px, py); if (c.R > 220 && c.G < 60 && c.B is > 110 and < 180) pink.Add((px, py)); }
                Tell("the picture shows the window itself", pink.Count > 300, $"{pink.Count} points");
                if (pink.Count > 0)
                {
                    var (tx, ty) = pink[pink.Count / 2];
                    Move(box.Left + tx, box.Top + ty, 350); Thread.Sleep(900);
                    Tell("they stay while the mouse is on them", Sheet("Window previews") != 0 && Ours());
                    if (Press()) { Thread.Sleep(800); Tell("a click brings that window forward", Native.GetForegroundWindow() == one.Handle1); }
                    Tell("and the pictures go", Sheet("Window previews") == 0);
                }
                Move(tile.X, y + 250 * away, 60); Move(tile.X, y, 200); Thread.Sleep(1100);
                var there = Sheet("Window previews") != 0;
                Move(middle, s.Top + 600, 200); Thread.Sleep(1100);
                Tell("they go when the mouse leaves", there && Sheet("Window previews") == 0);
            }
            Thread.Sleep(900);

            Move(Find("Open me"), y + 200 * away, 0); Move(Find("Open me"), y, 200); Thread.Sleep(500);
            if (Press())
            {
                Tell("a folder opens above the dock", Part("Open in File Explorer", ControlType.Button) is not null && Part("one.txt", ControlType.Button) is not null);
                Thread.Sleep(900); Shoot("folder", 620);
                if (Part("Deeper", ControlType.Button)?.Current.BoundingRectangle is { } at)
                {
                    Move((int)(at.X + at.Width / 2), (int)(at.Y + 40), 250); Thread.Sleep(200);
                    if (Press()) Tell("a folder in it opens in the same place", Part("Back", ControlType.Button) is not null);
                }
                Escape(); Thread.Sleep(700);
                Tell("Escape closes it", Sheet("Open me") == 0);
            }

            int from = Find("Calculator"), to = Find("Notepad");
            Move(from, y + 200 * away, 0); Move(from, y, 200); Thread.Sleep(300);
            if (Ours())
            {
                mouse_event(2, 0, 0, 0, 0);
                try { Thread.Sleep(60); Move(from + Math.Sign(to - from) * 14, y, 60); Move(to - Math.Sign(to - from) * 6, y, 350); Thread.Sleep(750); Shoot("into", 300); } finally { mouse_event(4, 0, 0, 0, 0); }
                Thread.Sleep(1000);
            }
            Tell("an app held over another makes a group", Find("Group") > 0 && Find("Calculator") < 0 && Find("Notepad") < 0);
            Move(middle, s.Top + 600, 60); Thread.Sleep(700);
            Move(Find("Group"), y + 200 * away, 0); Move(Find("Group"), y, 200); Thread.Sleep(500);
            if (Press())
            {
                Tell("a group opens", Part("Name of the group", ControlType.Edit) is not null && Part("Calculator", ControlType.Button) is not null);
                Thread.Sleep(800); Shoot("group", 520);
                if (Part("Take out of the group: Calculator", ControlType.Button)?.GetCurrentPattern(InvokePattern.Pattern) is InvokePattern take) { take.Invoke(); Thread.Sleep(1300); Tell("taking one out leaves the other", Find("Group") < 0 && Find("Calculator") > 0 && Find("Notepad") > 0); }
            }

            Move(middle, s.Top + 600, 60); Thread.Sleep(700);
            Move(Find("Work"), y + 200 * away, 0); Move(Find("Work"), y, 200); Thread.Sleep(400);
            if (Press()) { Thread.Sleep(1500); Tell("a click changes the profile", Find("Home") > 0 && Find("Notepad") < 0); Shoot("profile", 300); }
            Move(middle, s.Top + 600, 60); Thread.Sleep(600);
            Tell("it still answers", Answers());
        }
        catch (Interrupted) { Console.WriteLine("the user moved the mouse; stopped"); }
        finally
        {
            foreach (var w in Own().Where(w => Native.Title(w) == "Fluid Dock")) Native.AskToClose(w);
            if (!_app.WaitForExit(4000)) { Tell("it closes", false); _app.Kill(); }
            if (_at.X != 0) SetCursorPos(home.X, home.Y);
            Native.BringForward(front);
        }
    }

    public static void Run(string exe, string folder, int wait, bool always = false)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
        for (var i = 0; Idle() < 20; i++) { if (i >= wait) { Console.WriteLine("the PC is in use; not run"); return; } Thread.Sleep(1000); }
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        start.Environment["DOCK_SETTINGS"] = Path.Combine(folder, "settings");
        start.Environment["DOCK_TRACE"] = Path.Combine(folder, "trace.txt");
        // Another window over the place of the dock makes it sink; then only the part with "always" can drag and drop.
        if (always) { Directory.CreateDirectory(Path.Combine(folder, "settings")); File.WriteAllText(Path.Combine(folder, "settings", "settings.json"), """{"Show":"Always"}"""); }
        Native.GetCursorPos(out var home);
        var front = Native.GetForegroundWindow();
        _app = Process.Start(start)!;
        try
        {
            Thread.Sleep(2500);
            var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
            int middle = s.Left + s.Width / 2, bottom = s.Bottom - 1, y = bottom - 32;
            Console.WriteLine($"screen {s}, idle {Idle():0} s");
            Calm(middle, s);

            // Order
            var (from, to) = (Find("Notepad"), Find("Microsoft Edge"));
            Drag(from, y, to - 12, y);
            Calm(middle, s);
            Tell("dragging changes the order", Find("Notepad") < Find("Microsoft Edge"));
            Drag(Find("Calculator"), y, Find("Calculator"), y - 190, "drag-off");
            Calm(middle, s);
            Tell("dragging off removes", Find("Calculator") < 0);

            // Dropping, from a small window of our own
            var folder1 = Directory.CreateDirectory(Path.Combine(_folder, "Dropped folder")).FullName;
            Drop(folder1, middle, y, Find("Downloads") + 40, "drop-gap");
            Calm(middle, s);
            Tell("a dropped folder is added", Find("Dropped folder") > 0);
            var junk = Path.Combine(_folder, "DockCheck test - safe to delete.txt");
            File.WriteAllText(junk, "made by DockCheck");
            Drop(junk, middle, y, Find("Recycle Bin"), null);
            Thread.Sleep(900);
            Tell("a file dropped on the bin leaves its folder", !File.Exists(junk));
            Calm(middle, s);

            if (always) return;
            // A window of our own over the dock, and as an app in the dock
            using (var form = Form(new(middle - 250, s.Bottom - 260, 500, 250), "DockCheck window", false))
            {
                Thread.Sleep(1300);
                Move(middle, s.Bottom - 40, 0); Thread.Sleep(100);
                Tell("it sinks when a window covers it", !Ours());
                Move(middle, bottom, 200); Thread.Sleep(900);
                Tell("the edge calls it over that window", Ours());
                var tile = Tiles().FirstOrDefault(t => t.Name.Contains("DockCheck"));
                Tell("an open app appears", tile.Name is not null);
                if (tile.Name is not null)
                {
                    Move(tile.X, bottom, 250); Thread.Sleep(500);
                    var handle = form.Handle1;
                    if (Press()) { Thread.Sleep(900); var once = Native.IsIconic(handle); Press(); Thread.Sleep(900); Tell("clicks put it away and bring it back", once != Native.IsIconic(handle), $"{once} then {Native.IsIconic(handle)}"); }
                }
            }
            Calm(middle, s);
            Tell("it comes back when the window is gone", Visible(middle, s.Bottom - 40));

            // Another screen and back
            if (System.Windows.Forms.Screen.AllScreens.FirstOrDefault(o => !o.Primary) is { } other)
            {
                int ox = other.Bounds.Left + other.Bounds.Width / 2, ob = other.Bounds.Bottom - 1;
                Move(ox, ob - 200, 0); Move(ox, ob, 150); Thread.Sleep(1300);
                Tell("it follows to another screen", Ours());
                Move(middle, bottom - 200, 0); Move(middle, bottom, 150); Thread.Sleep(1300);
                Tell("and comes back", Ours());
            }
        }
        catch (Interrupted) { Console.WriteLine("the user moved the mouse; stopped"); return; }
        finally
        {
            if (!_app.HasExited) _app.Kill();
            if (_at.X != 0) SetCursorPos(home.X, home.Y);
            Native.BringForward(front);
        }
        Console.WriteLine($"ok   finished; app {(_app.HasExited && _app.ExitCode != -1 ? "had exit code " + _app.ExitCode : "was running until the end")}");
    }
}
