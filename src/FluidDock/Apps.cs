using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace FluidDock;

/// <summary>An app from the Start menu. The app id is what Windows itself calls it; the exe is known for desktop apps.</summary>
public sealed record InstalledApp(string AppId, string Name, string? Exe)
{
    public string Id => Apps.Folder + AppId;
}

/// <summary>Installed apps, their pictures, and opening them. Slow work happens on threads of its own.</summary>
public static class Apps
{
    public const string Folder = @"shell:AppsFolder\";
    public const string ExplorerId = "Microsoft.Windows.Explorer";

    private static readonly BlockingCollection<Action> Work = [];
    private static Task<IReadOnlyList<InstalledApp>>? _loading;

    /// <summary>What is known now; empty until the first list is ready.</summary>
    public static IReadOnlyList<InstalledApp> Known { get; private set; } = [];

    static Apps()
    {
        for (var i = 0; i < 4; i++)
        {
            var thread = new Thread(() => { foreach (var job in Work.GetConsumingEnumerable()) job(); }) { IsBackground = true, Name = "Shell" };
            thread.SetApartmentState(ApartmentState.STA); // Windows' shell needs it
            thread.Start();
        }
    }

    public static Task<T> Run<T>(Func<T> job)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Work.Add(() => { try { done.SetResult(job()); } catch (Exception e) { done.SetException(e); } });
        return done.Task;
    }

    // ---- The list ----

    public static Task<IReadOnlyList<InstalledApp>> ListAsync(bool again = false)
    {
        if (_loading is null || (again && _loading.IsCompleted)) _loading = Run(ReadList);
        return _loading;
    }

    private static IReadOnlyList<InstalledApp> ReadList()
    {
        var list = new List<InstalledApp>();
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            foreach (dynamic item in shell.NameSpace(Folder.TrimEnd('\\')).Items())
            {
                string id = item.Path, name = item.Name;
                if (id.Contains("://") || name.Length == 0) continue; // links to web pages
                var exe = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
                if (id == ExplorerId) exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                list.Add(new(id, name, string.IsNullOrEmpty(exe) ? null : exe));
            }
        }
        catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or ArgumentNullException) { }
        // Manuals and web links also have a place in the Start menu.
        list.RemoveAll(a => a.Exe is { } exe && Path.GetExtension(exe).ToLowerInvariant() is ".chm" or ".html" or ".htm" or ".pdf" or ".txt" or ".url" or ".rtf" or ".hlp");
        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return Known = list;
    }

    public static InstalledApp? Find(string id) =>
        id.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) ? FindAppId(id[Folder.Length..]) : null;

    public static InstalledApp? FindAppId(string appId) => Known.FirstOrDefault(a => a.AppId.Equals(appId, StringComparison.OrdinalIgnoreCase));

    /// <summary>What a new dock starts with: apps that come with Windows, and the user's own browser.</summary>
    public static List<Pin> Defaults(IReadOnlyList<InstalledApp> apps)
    {
        string[] ids =
        [
            ExplorerId, BrowserId(apps), "Microsoft.WindowsStore_8wekyb3d8bbwe!App", "Microsoft.Windows.Photos_8wekyb3d8bbwe!App",
            "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App",
            "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel",
        ];
        var pins = ids.Select(id => apps.FirstOrDefault(a => a.AppId.Equals(id, StringComparison.OrdinalIgnoreCase))).OfType<InstalledApp>()
            .Select(a => new Pin(a.Id, a.Name, true)).ToList();
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(downloads)) pins.Add(new(downloads, "Downloads", false));
        return pins;
    }

    private static string BrowserId(IReadOnlyList<InstalledApp> apps)
    {
        using var choice = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
        var name = (choice?.GetValue("ProgId") as string ?? "") switch
        {
            var p when p.StartsWith("Chrome") => "Google Chrome",
            var p when p.StartsWith("Firefox") => "Firefox",
            var p when p.StartsWith("Brave") => "Brave",
            var p when p.StartsWith("Opera") => "Opera Browser",
            _ => "Microsoft Edge",
        };
        return apps.FirstOrDefault(a => a.Name == name)?.AppId ?? "MSEdge";
    }

    // ---- Adding files ----

    public static bool IsProgram(string path) => Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk" or ".appref-ms" or ".url" or ".bat" or ".cmd";

    private static string Links => Path.Combine(Settings.Folder, "Shortcuts");

    /// <summary>A shortcut is copied, so that the dock keeps working when the one on the desktop is thrown away.</summary>
    public static Pin PinFor(string path)
    {
        if (!IsProgram(path)) return new(path, Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } name ? name : path, false);
        var label = Path.GetFileNameWithoutExtension(path);
        if (Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            return Known.FirstOrDefault(a => path.Equals(a.Exe, StringComparison.OrdinalIgnoreCase)) is { } known ? new(known.Id, known.Name, true) : new(path, NameOf(path) ?? label, true);
        if (Known.FirstOrDefault(a => a.Name.Equals(label, StringComparison.OrdinalIgnoreCase) && a.Exe is not null && a.Exe.Equals(TargetOf(path), StringComparison.OrdinalIgnoreCase)) is { } app)
            return new(app.Id, app.Name, true);
        Directory.CreateDirectory(Links);
        var copy = Path.Combine(Links, Path.GetFileName(path));
        for (var i = 2; File.Exists(copy); i++) copy = Path.Combine(Links, $"{label} {i}{Path.GetExtension(path)}");
        File.Copy(path, copy);
        return new(copy, label, true);
    }

    /// <summary>Throws away our own copy of a shortcut, never anything of the user's.</summary>
    public static void Forget(string id)
    {
        try { if (string.Equals(Path.GetDirectoryName(id), Links, StringComparison.OrdinalIgnoreCase)) File.Delete(id); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    /// <summary>The exe behind a shortcut. Call through <see cref="Run"/>.</summary>
    public static string? TargetOf(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? path : null;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            string target = shell.CreateShortcut(path).TargetPath;
            return target.Length > 0 ? target : null;
        }
        catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or ArgumentNullException) { return null; }
    }

    /// <summary>What an exe calls itself.</summary>
    public static string? NameOf(string exe)
    {
        try { return FileVersionInfo.GetVersionInfo(exe).FileDescription is { } name && name.Trim().Length > 0 ? name.Trim() : null; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    // ---- Opening ----

    /// <summary>Null when it worked, or what went wrong.</summary>
    public static Task<string?> OpenAsync(string id, IReadOnlyList<string>? files = null) => Run<string?>(() =>
    {
        try
        {
            var start = new ProcessStartInfo(id) { UseShellExecute = true };
            foreach (var file in files ?? []) start.ArgumentList.Add(file);
            if (Path.IsPathRooted(id) && File.Exists(id)) start.WorkingDirectory = Path.GetDirectoryName(id)!;
            Process.Start(start)?.Dispose();
            return null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return e is System.ComponentModel.Win32Exception { NativeErrorCode: 1223 } ? null : e.Message; // 1223: the user said no to Windows' question
        }
    });

    public static void ShowInFolder(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose();

    // ---- Pictures ----

    private static readonly ConcurrentDictionary<(string, int), Task<BitmapSource?>> Pictures = [];

    public static Task<BitmapSource?> PictureAsync(string id, int size, bool iconOnly = true) =>
        Pictures.GetOrAdd((id, size), key => Run(() =>
            Native.ShellPicture(key.Item1, 256, iconOnly) is var (pixels, width, height) ? Fit(FromPixels(pixels, width, height), size) : null));

    /// <summary>A file in an open folder. Not kept: files change, and there can be many.</summary>
    public static Task<BitmapSource?> FilePictureAsync(string path, int size, bool iconOnly) =>
        Run(() => Native.ShellPicture(path, size * 2, iconOnly) is var (pixels, width, height) ? Fit(FromPixels(pixels, width, height), size) : null);

    public static Task<BitmapSource?> BinPictureAsync(bool full, int size) =>
        Pictures.GetOrAdd((full ? "bin:full" : "bin:empty", size), key => Run(() =>
        {
            var icon = Native.BinIcon(full, 256);
            if (icon == 0) return null;
            try { return Fit(new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, null), PixelFormats.Pbgra32, null, 0), size); }
            finally { Native.DestroyIcon(icon); }
        }));

    private static BitmapSource FromPixels(byte[] pixels, int width, int height)
    {
        var clear = true;
        for (var i = 3; i < pixels.Length && clear; i += 4) clear = pixels[i] == 0;
        if (clear) for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255; // an old picture without transparency
        return BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
    }

    /// <summary>Cuts off empty edges, so that all icons look equally large, and scales once with care: moving icons then only need quick scaling.</summary>
    private static BitmapSource Fit(BitmapSource picture, int size)
    {
        int width = picture.PixelWidth, height = picture.PixelHeight;
        var pixels = new byte[width * height * 4];
        picture.CopyPixels(pixels, width * 4, 0);
        int left = width, top = height, right = -1, bottom = -1;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (pixels[(y * width + x) * 4 + 3] > 24)
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        if (right < 0) (left, top, right, bottom) = (0, 0, width - 1, height - 1);
        double w = right - left + 1, h = bottom - top + 1, scale = size / Math.Max(w, h);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
            context.DrawImage(new CroppedBitmap(picture, new Int32Rect(left, top, (int)w, (int)h)), new Rect((size - w * scale) / 2, (size - h * scale) / 2, w * scale, h * scale));
        var result = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        // Plain pixels: a drawn bitmap would hold on to the graphics card.
        var bytes = new byte[size * size * 4];
        result.CopyPixels(bytes, size * 4, 0);
        var plain = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, bytes, size * 4);
        plain.Freeze();
        return plain;
    }
}
