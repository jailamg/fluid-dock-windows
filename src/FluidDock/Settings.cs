using System.Text.Json;
using System.Text.Json.Serialization;

namespace FluidDock;

/// <summary>The edge of the screen the dock lies on.</summary>
public enum Side { Bottom, Top, Left, Right }

public enum ShowWhen { Always, Uncovered, OnHover }

/// <summary>Something the user keeps in the dock. The id is an app ("shell:AppsFolder\…") or the path of a file or folder.</summary>
public sealed record Pin(string Id, string Name, bool IsApp)
{
    /// <summary>The apps of a group; null for everything else.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<Pin>? Items { get; init; }
}

/// <summary>A dock for one purpose, such as work. The pins of the one in use are in <see cref="Settings.Pins"/>.</summary>
public sealed class Profile
{
    public string Name { get; set; } = "";
    public List<Pin> Pins { get; set; } = [];
}

public sealed record Birthday(string Name, int Day, int Month);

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
    public List<Birthday> Birthdays { get; set; } = [];
    /// <summary>Pictures of the open windows above an icon.</summary>
    public bool Previews { get; set; } = true;
    /// <summary>Folders open above the dock instead of in File Explorer.</summary>
    public bool FoldersInDock { get; set; } = true;
    public bool Numbers { get; set; } = true;
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>The newest version the user was told of, so that it happens once.</summary>
    public string? ToldOfVersion { get; set; }
    /// <summary>Empty as long as there is only one dock.</summary>
    public List<Profile> Profiles { get; set; } = [];
    public string Profile { get; set; } = "";

    private int Current => Profiles.FindIndex(p => Same(p.Name, Profile));
    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>A name that is not taken yet.</summary>
    private string Free(string name)
    {
        var free = name;
        for (var i = 2; Profiles.Any(p => Same(p.Name, free)); i++) free = $"{name} {i}";
        return free;
    }

    /// <summary>A new one starts with what is in the dock now.</summary>
    public string AddProfile(string name)
    {
        if (Profiles.Count == 0) { Profiles.Add(new() { Name = "Main", Pins = [.. Pins ?? []] }); Profile = "Main"; }
        name = Free(name.Trim() is { Length: > 0 } given ? given : "Profile");
        Profiles.Add(new() { Name = name, Pins = [.. Pins ?? []] });
        return name;
    }

    public bool UseProfile(string name)
    {
        if (Profiles.Find(p => Same(p.Name, name)) is not { } next || Same(next.Name, Profile)) return false;
        if (Current is >= 0 and var i) Profiles[i].Pins = [.. Pins ?? []];
        (Profile, Pins) = (next.Name, [.. next.Pins]);
        return true;
    }

    public string RenameProfile(string from, string to)
    {
        if (Profiles.Find(p => Same(p.Name, from)) is not { } it || to.Trim() is not { Length: > 0 } name || it.Name == name) return from;
        var current = Same(from, Profile);
        it.Name = "";
        it.Name = Free(name);
        if (current) Profile = it.Name;
        return it.Name;
    }

    /// <summary>Not the one in use. With one left there are no profiles any more.</summary>
    public void RemoveProfile(string name)
    {
        if (Same(name, Profile)) return;
        Profiles.RemoveAll(p => Same(p.Name, name));
        if (Profiles.Count == 1) { Profiles.Clear(); Profile = ""; }
    }

    /// <summary>Kept in this dock or in that of another profile.</summary>
    public bool Keeps(string id) => Groups.Flat(Pins ?? []).Concat(Profiles.Where((_, i) => i != Current).SelectMany(p => Groups.Flat(p.Pins))).Any(p => Same(p.Id, id));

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
        s.Pins = s.Pins is null ? null : Groups.Clean(s.Pins);
        s.Profiles = (s.Profiles ?? []).Where(p => p is { Name.Length: > 0 }).DistinctBy(p => p.Name.ToLowerInvariant()).ToList();
        foreach (var p in s.Profiles) p.Pins = Groups.Clean(p.Pins ?? []);
        s.Profile ??= "";
        if (s.Profiles.Count == 1) s.Profiles.Clear();
        if (s.Profiles.Count == 0) s.Profile = ""; else if (s.Current < 0) s.Profile = s.Profiles[0].Name;
        s.Birthdays = (s.Birthdays ?? []).Where(b => b is { Name: not null } && Festivals.IsDay(b.Day, b.Month)).ToList();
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
