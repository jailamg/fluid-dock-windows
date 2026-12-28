using System.Text.Json;

namespace FluidDock;

/// <summary>The edge of the screen the dock lies on.</summary>
public enum Side { Bottom, Top, Left, Right }

public enum ShowWhen { Always, Uncovered, OnHover }

/// <summary>Something the user keeps in the dock. The id is an app ("shell:AppsFolder\…") or the path of a file or folder.</summary>
public sealed record Pin(string Id, string Name, bool IsApp);

/// <summary>User settings in %APPDATA%\FluidDock.</summary>
public sealed class Settings
{
    public const double SmallestIcon = 32, LargestIcon = 80, LargestZoom = 2;

    /// <summary>Null until the first start has chosen some.</summary>
    public List<Pin>? Pins { get; set; }
    public double IconSize { get; set; } = 50;
    /// <summary>How large an icon gets under the mouse; 1 is off.</summary>
    public double Zoom { get; set; } = 1.7;
    public string Position { get; set; } = nameof(FluidDock.Side.Bottom);
    public string Show { get; set; } = nameof(ShowWhen.Uncovered);
    /// <summary>Apps that are open but not kept in the dock are shown too.</summary>
    public bool ShowOpenApps { get; set; } = true;
    public bool FollowMouse { get; set; } = true;
    public bool HideTaskbar { get; set; }
    /// <summary>How the taskbar was before it was hidden, so it can always be put back.</summary>
    public bool? TaskbarDidAutoHide { get; set; }
    public string BarColour { get; set; } = "#000000";
    public string BarShape { get; set; } = "Dock";
    public string BarFinish { get; set; } = "Glass";

    /// <summary>"Auto" goes by the calendar, "Off" has none, and anything else is the name of a theme.</summary>
    public string Theme { get; set; } = Festivals.Auto;
    public bool ThemeFigure { get; set; } = true;

    public Side Side() => Enum.TryParse<Side>(Position, true, out var side) && Enum.IsDefined(side) ? side : FluidDock.Side.Bottom;
    public ShowWhen When() => Enum.TryParse<ShowWhen>(Show, true, out var when) && Enum.IsDefined(when) ? when : ShowWhen.Uncovered;

    public static string Folder
    {
        get
        {
#if DEBUG
            if (Environment.GetEnvironmentVariable("DOCK_SETTINGS") is { Length: > 0 } test) return test;
#endif
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FluidDock");
        }
    }

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try { return Parse(File.ReadAllText(FilePath)); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>Parts that are missing or damaged go back to how they start, so they cannot stop the app from opening.</summary>
    public static Settings Parse(string json)
    {
        var (s, start) = (JsonSerializer.Deserialize<Settings>(json) ?? new(), new Settings());
        s.Pins = s.Pins?.Where(p => p is { Id.Length: > 0, Name: not null }).DistinctBy(p => p.Id.ToLowerInvariant()).ToList();
        s.IconSize = Math.Clamp(s.IconSize, SmallestIcon, LargestIcon);
        s.Zoom = Math.Clamp(s.Zoom, 1, LargestZoom);
        s.Position ??= start.Position;
        s.Show ??= start.Show;
        s.BarColour ??= start.BarColour;
        s.BarShape ??= start.BarShape;
        s.BarFinish ??= start.BarFinish;
        s.Theme ??= start.Theme;
        return s;
    }

    /// <summary>False when the disk or Windows did not allow it; the dock keeps working.</summary>
    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, FilePath, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
