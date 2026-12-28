// The whole way of an update, from a small server on this PC: DockCheck update <older exe> <newer exe> <folder>
// Both are published in the Debug configuration, which can be pointed at the server. Uses no mouse.
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Windows.Automation;
using FluidDock;

static partial class Live
{
    /// <summary>With race, the download ends at another moment each time, to meet what the app does by itself after its start.</summary>
    public static void Update(string older, string newer, string folder, bool race = false)
    {
        var version = FileVersionInfo.GetVersionInfo(newer).ProductVersion!;
        var (wrong, sign, asked, late) = (!race, race ? "maker" : "no", new List<string>(), 0);
        using var maker = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var q = maker.ExportParameters(false).Q;
        Environment.SetEnvironmentVariable("DOCK_KEY", Convert.ToBase64String([.. q.X!, .. q.Y!]));
        using var server = new HttpListener { Prefixes = { "http://localhost:47831/" } };
        server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
                try
                {
                    var one = await server.GetContextAsync();
                    var path = one.Request.Url!.AbsolutePath;
                    lock (asked) asked.Add(path);
                    var sha = wrong ? new string('0', 64) : Hash(newer);
                    var latest = System.Text.Encoding.UTF8.GetBytes($$"""{"version":"{{version}}","sha256":"{{sha}}","notes":"What is new"}""");
                    if (path == "/latest/download/latest.json") one.Response.OutputStream.Write(latest);
                    else if (path == "/latest/download/latest.json.sig" && sign != "no") one.Response.OutputStream.Write(System.Text.Encoding.ASCII.GetBytes(Convert.ToBase64String((sign == "stranger" ? stranger : maker).SignData(latest, HashAlgorithmName.SHA256))));
                    else if (path == $"/download/v{version}/FluidDock.exe") { Thread.Sleep(late); using var file = File.OpenRead(newer); one.Response.ContentLength64 = file.Length; file.CopyTo(one.Response.OutputStream); }
                    else one.Response.StatusCode = 404;
                    one.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
        });
        Environment.SetEnvironmentVariable("DOCK_FEED", "http://localhost:47831/");
        if (race)
        {
            Environment.SetEnvironmentVariable("DOCK_TRACE", Path.Combine(Directory.CreateDirectory(folder).FullName, "trace"));
            for (; late < 3000; late += 250)
                Install(older, version, Path.Combine(folder, late.ToString()), () =>
                {
                    var message = false;
                    for (var i = 0; i < 60 && !message && !_app.WaitForExit(400); i++) message = Part("The download did not finish. Nothing was changed.", ControlType.Text, 1) is not null;
                    Tell($"a download that ends {late} ms later arrives", _app.HasExited);
                    if (_app.HasExited) Running(Path.Combine(_folder, "app", "FluidDock.exe"), _app.Id); // it can be closed only once it is there
                });
            return;
        }
        Install(older, version, folder, () =>
        {
            Tell("a damaged download is not used", Part("The download was damaged, so it was not used. Nothing was changed.", ControlType.Text, 300) is not null && !_app.HasExited);
            Tell("and leaves the app as it was", Hash(Path.Combine(folder, "app", "FluidDock.exe")) == Hash(older));
            wrong = false;
            Push("Update to " + version); // what it knows is still the wrong sum
            Tell("nor the second time", Part("The download was damaged, so it was not used. Nothing was changed.", ControlType.Text, 300) is not null && !_app.HasExited);
            foreach (var w in Own()) Native.AskToClose(w);
            _app.WaitForExit(8000);
        }, () =>
        {
            foreach (var by in new[] { "no", "stranger" })
            {
                sign = by;
                Push("Check for updates");
                Tell(by == "no" ? "a version without a signature is refused" : "and one signed with another key", Part("A new version was found, but it is not signed by the maker of Fluid Dock, so it is not offered.", ControlType.Text, 100) is not null && Part("Update to " + version, ControlType.Button, 1) is null);
            }
            sign = "maker";
        });
        Install(older, version, folder, () => Arrives(Path.Combine(folder, "app", "FluidDock.exe"), version, Hash(newer)));
        lock (asked) Console.WriteLine("     asked for: " + string.Join(", ", asked.Distinct()));
    }

    /// <summary>The same from GitHub itself; the older one is a Debug build, and the newer one the real release.</summary>
    public static void UpdateFromGitHub(string older, string version, string folder) =>
        Install(older, version, folder, () => Arrives(Path.Combine(folder, "app", "FluidDock.exe"), version, null));

    static void Install(string older, string version, string folder, Action then, Action? first = null)
    {
        _folder = folder;
        var app = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "app")).FullName, "FluidDock.exe");
        var settings = Directory.CreateDirectory(Path.Combine(folder, "settings")).FullName;
        if (Path.Combine(Path.GetTempPath(), "FluidDock-update") is var left0 && Directory.Exists(left0)) Directory.Delete(left0, true); // of a round before, stopped before it tidied up
        File.Copy(older, app, true);
        File.WriteAllText(Path.Combine(settings, "settings.json"), """{"IconSize":61,"Theme":"Off","Show":"OnHover"}""");
        Environment.SetEnvironmentVariable("DOCK_PAGE", "General");
        _app = Start(app, settings);
        try
        {
            first?.Invoke();
            if (!Push("Check for updates")) return;
            Tell("the new version is found", Part("Update to " + version, ControlType.Button, 300) is not null);
            Tell("nothing is downloaded before a click", !Directory.Exists(Path.Combine(Path.GetTempPath(), "FluidDock-update")));
            if (Push("Update to " + version)) then();
        }
        finally
        {
            foreach (var left in Process.GetProcessesByName("FluidDock"))
                try { if (left.MainModule?.FileName is { } file && file.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) { left.Kill(); left.WaitForExit(5000); } }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        }
    }

    static void Arrives(string app, string version, string? hash)
    {
        var old = _app;
        var (since, failed) = (Stopwatch.StartNew(), false);
        while (!failed && !old.WaitForExit(500) && since.ElapsedMilliseconds < (hash is null ? 240_000 : 60_000)) failed = Part("The download did not finish. Nothing was changed.", ControlType.Text, 1) is not null;
        if (failed || !old.HasExited)
        {
            string Said() { foreach (var w in Own().Where(w => Native.Title(w).Contains("settings"))) return string.Join(" / ", AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)).Cast<AutomationElement>().Select(e => e.Current.Name).SkipWhile(n => n != "Updates").Take(3)); return "no Settings window"; }
            Tell("the old version closes", false, $"{Said()}; answers {Answers()}; {old.Threads.Count} threads");
            return;
        }
        Tell("the old version closes", true, $"exit {old.ExitCode}");
        var now = Running(app, old.Id);
        Tell("the new one starts from the same place", now is not null, now is null ? null : FileVersionInfo.GetVersionInfo(app).ProductVersion);
        if (now is null) return;
        if (hash is not null) Tell("it is the file that was published", Hash(app) == hash);
        else Tell("it has the right version", FileVersionInfo.GetVersionInfo(app).ProductVersion == version);
        _app = now;
        nint dock = 0;
        for (var i = 0; i < 100 && dock == 0; i++) { Thread.Sleep(100); dock = Own().FirstOrDefault(w => Native.Title(w) == "Fluid Dock"); }
        Tell("the dock is there and answers", dock != 0 && Answers());
        if (hash is not null)
        {
            Tell("Settings says the new version", Part("Fluid Dock " + version, ControlType.Text) is not null);
            Tell("the user's settings stayed", File.ReadAllText(Path.Combine(_folder, "settings", "settings.json")).Contains("61"));
        }
        var tidy = false;
        for (var i = 0; i < 300 && !tidy; i++) { Thread.Sleep(100); tidy = !File.Exists(app + ".old") && !Directory.Exists(Path.Combine(Path.GetTempPath(), "FluidDock-update")); }
        Tell("nothing is left behind", tidy && Directory.GetFiles(Path.GetDirectoryName(app)!).Length == 1);
        foreach (var w in Own()) Native.AskToClose(w);
        Tell("it closes", now.WaitForExit(8000));
    }

    static Process? Running(string app, int not)
    {
        for (var i = 0; i < 300; i++, Thread.Sleep(100))
            if (Process.GetProcessesByName("FluidDock").FirstOrDefault(p => { try { return p.Id != not && string.Equals(p.MainModule?.FileName, app, StringComparison.OrdinalIgnoreCase); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; } }) is { } found) return found;
        return null;
    }

    static bool Push(string button)
    {
        for (var i = 0; i < 100; i++, Thread.Sleep(100))
            if (Part(button, ControlType.Button) is { } found && found.Current.IsEnabled) { ((InvokePattern)found.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); return true; }
        Tell($"there is a button {button}", false);
        return false;
    }

    static string Hash(string file) { using var read = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(read)).ToLowerInvariant(); }
}
