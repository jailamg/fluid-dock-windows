using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FluidDock;

public enum TileKind { Launcher, Profile, App, Group, File, Bin, Line, Gap }

/// <summary>One place in the dock, and how it moves.</summary>
public sealed class Tile
{
    public required TileKind Kind { get; init; }
    /// <summary>The same as long as the tile stands for the same thing, whether it is kept in the dock or only open.</summary>
    public required string Key { get; init; }
    public string Id { get; init; } = "";
    public string Name { get; set; } = "";
    public bool Pinned { get; set; }
    /// <summary>The exe behind an app, once it is known.</summary>
    public string? Exe { get; set; }
    public List<OpenWindow> Windows { get; set; } = [];
    /// <summary>The apps of a group.</summary>
    public List<Tile> Members { get; set; } = [];
    /// <summary>The number on its corner; 0 is none.</summary>
    public int Badge
    {
        get;
        set
        {
            if (field == value) return;
            BadgeShown.Target = value > 0 ? 1 : 0;
            if (value > field) BadgeShown.Speed = 7; // a new one jumps
            if (value > 0) LastBadge = Badges.Text(value);
            field = value;
        }
    }
    /// <summary>Still there while the number shrinks away.</summary>
    public string LastBadge { get; private set; } = "";

    public readonly DrawingVisual Picture = new();
    public readonly ScaleTransform Scale = new(1, 1);
    public readonly TranslateTransform Move = new();
    public BitmapSource? Shown;

    /// <summary>0 while it is not there, 1 when it takes its full place.</summary>
    public Sprung Presence = new(0) { Target = 1 };
    /// <summary>How far it still is from its place after the order changed.</summary>
    public Sprung Shift = new(0);
    /// <summary>Flat after a landing (above 0) or stretched (below 0).</summary>
    public Sprung Squash = new(0);
    public Sprung Press = new(0), Lit = new(0), Front = new(0), BadgeShown = new(0);
    /// <summary>Grows while an app is held over it, which would make a group.</summary>
    public Sprung Into = new(0);
    public bool Leaving;

    /// <summary>Seconds into the current hop, or less than 0 when it stands still.</summary>
    public double Hop = -1;
    public int HopsLeft;

    // Worked out for every picture.
    public double RestLeft, RestWidth, Middle, Width, Size, Bottom;

    public Tile()
    {
        Picture.Transform = new TransformGroup { Children = { Scale, Move } };
        RenderOptions.SetBitmapScalingMode(Picture, BitmapScalingMode.Linear); // the picture was made at twice the size at rest
    }

    public bool CanMove => Kind is TileKind.App or TileKind.Group or TileKind.File;
    /// <summary>Lies among the apps, not among the files.</summary>
    public bool IsApp => Kind is TileKind.App or TileKind.Group;
    public bool Moving => Hop >= 0 || !Presence.Resting(0.001) || !Shift.Resting(0.05) || !Squash.Resting(0.001) || !Press.Resting(0.001) || !Lit.Resting(0.002) || !Front.Resting(0.002) || !BadgeShown.Resting(0.002) || !Into.Resting(0.002);

    public void Settle()
    {
        Hop = -1;
        Presence.Settle(); Shift.Settle(); Squash.Settle(); Press.Settle(); Lit.Settle(); Front.Settle(); BadgeShown.Settle(); Into.Settle();
    }
}
