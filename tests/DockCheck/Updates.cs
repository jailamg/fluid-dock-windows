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
    public static void Update(string older, string newer, string folder)
    {
        var version = FileVersionInfo.GetVersionInfo(newer).ProductVersion!;
        var (wrong, asked) = (true, new List<string>());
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
                    if (path == "/latest/download/latest.json") one.Response.OutputStream.Write(System.Text.Encoding.UTF8.GetBytes($$"""{"version":"{{version}}","sha256":"{{sha}}","notes":"What is new"}"""));
                    else if (path == $"/download/v{version}/FluidDock.exe") { using var file = File.OpenRead(newer); one.Response.ContentLength64 = file.Length; file.CopyTo(one.Response.OutputStream); }
                    else one.Response.StatusCode = 404;
                    one.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
        });
        Environment.SetEnvironmentVariable("DOCK_FEED", "http://localhost:47831/");
        Install(older, version, folder, () =>
        {
            Tell("a damaged download is not used", Part("The download was damaged, so it was not used. Nothing was changed.", ControlType.Text, 300) is not null && !_app.HasExited);
            Tell("and leaves the app as it was", Hash(Path.Combine(folder, "app", "FluidDock.exe")) == Hash(older));
            wrong = false;
            Push("Update to " + version); // what it knows is still the wrong sum
            Tell("nor the second time", Part("The download was damaged, so it was not used. Nothing was changed.", ControlType.Text, 300) is not null && !_app.HasExited);
            foreach (var w in Own()) Native.AskToClose(w);
            _app.WaitForExit(8000);
        });
        Install(older, version, folder, () => Arrives(Path.Combine(folder, "app", "FluidDock.exe"), version, Hash(newer)));
        lock (asked) Console.WriteLine("     asked for: " + string.Join(", ", asked.Distinct()));
    }

    /// <summary>The same from GitHub itself; the older one is a Debug build, and the newer one the real release.</summary>
    public static void UpdateFromGitHub(string older, string version, string folder) =>
        Install(older, version, folder, () => Arrives(Path.Combine(folder, "app", "FluidDock.exe"), version, null));

    static void Install(string older, string version, string folder, Action then)
    {
        _folder = folder;
        var app = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "app")).FullName, "FluidDock.exe");
        var settings = Directory.CreateDirectory(Path.Combine(folder, "settings")).FullName;
        File.Copy(older, app, true);
        File.WriteAllText(Path.Combine(settings, "settings.json"), """{"IconSize":61,"Theme":"Off","Show":"OnHover"}""");
        Environment.SetEnvironmentVariable("DOCK_PAGE", "General");
        _app = Start(app, settings);
        try
        {
            if (!Push("Check for updates")) return;
            Tell("the new version is found", Part("Update to " + version, ControlType.Button, 300) is not null);
            Tell("nothing is downloaded before a click", !Directory.Exists(Path.Combine(Path.GetTempPath(), "FluidDock-update")));
            if (Push("Update to " + version)) then();
        }
        finally
        {
            foreach (var left in Process.GetProcessesByName("FluidDock"))
                try { if (left.MainModule?.FileName is { } file && file.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) left.Kill(); }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        }
    }

    static void Arrives(string app, string version, string? hash)
    {
        var old = _app;
        Tell("the old version closes", old.WaitForExit(240_000), old.HasExited ? $"exit {old.ExitCode}" : null);
        Process? now = null;
        for (var i = 0; i < 300 && now is null; i++)
        {
            Thread.Sleep(100);
            now = Process.GetProcessesByName("FluidDock").FirstOrDefault(p => { try { return p.Id != old.Id && string.Equals(p.MainModule?.FileName, app, StringComparison.OrdinalIgnoreCase); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; } });
        }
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

    static bool Push(string button)
    {
        for (var i = 0; i < 100; i++, Thread.Sleep(100))
            if (Part(button, ControlType.Button) is { } found && found.Current.IsEnabled) { ((InvokePattern)found.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); return true; }
        Tell($"there is a button {button}", false);
        return false;
    }

    static string Hash(string file) { using var read = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(read)).ToLowerInvariant(); }
}
