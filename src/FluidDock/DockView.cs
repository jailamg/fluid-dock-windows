using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace FluidDock;

/// <summary>
/// Draws the dock and moves it. Icons grow under the mouse, the bar is a drop that rises from the edge of the screen
/// and spreads, and its upper edge is water. Nothing here is laid out by WPF: every picture only moves what was drawn.
/// </summary>
public sealed class DockView : FrameworkElement
{
    /// <summary>Room between the bar and the edge of the screen; an attached bar has none.</summary>
    private const double Floating = 8;
    private const double HopSeconds = 0.62;

    private readonly VisualCollection _visuals;
    private readonly DrawingVisual _bar = new(), _drops = new(), _label = new(), _badges = new();
    private readonly ScaleTransform _labelScale = new(1, 1);
    private readonly TranslateTransform _labelMove = new();
    private readonly Water _water = new();
    private readonly List<Droplet> _falling = [];

    private Sprung _near = new(0), _mouse = new(0), _rise = new(0), _spread = new(0), _labelShown = new(0), _labelX = new(0);
    private bool _moving;
#if DEBUG
    private readonly List<string> _trace = [];
#endif
    private TimeSpan _last;
    private Tile? _labelled;
    private string _labelText = "";
    private double _labelWidth;
    private double _barLeft, _barRight, _barTop, _barBottom;

    private struct Droplet { public double X, Y, SpeedX, SpeedY, Size; public Color Colour; }

    public DockView()
    {
        _visuals = new VisualCollection(this) { _bar, _badges, _drops, _label };
        _label.Transform = new TransformGroup { Children = { _labelScale, _labelMove } };
    }

    protected override int VisualChildrenCount => _visuals.Count;
    protected override Visual GetVisualChild(int index) => _visuals[index];
    /// <summary>Windows only sends the mouse where something is drawn; all of that belongs to the dock.</summary>
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);
    protected override Size MeasureOverride(Size available) => available;
    protected override Size ArrangeOverride(Size size) { Dispatcher.BeginInvoke(Wake); return size; }

    // ---- Which edge ----

    // Everything is worked out as if the dock lies at the bottom: x runs along the edge, y grows towards it.
    // Only drawing and the mouse turn that into the real place.

    private Side _side;
    public Side Side
    {
        get => _side;
        set
        {
            _side = value;
            _drops.Transform = _bar.Transform = null;
            InvalidateArrange();
        }
    }

    private bool Upright => _side is Side.Left or Side.Right;
    /// <summary>The window along the edge, and from the edge into the screen.</summary>
    public double Length => Upright ? ActualHeight : ActualWidth;
    public double Depth => Upright ? ActualWidth : ActualHeight;

    /// <summary>From a place in this view to a place in the dock, or back: the same step does both, except on the left.</summary>
    public Point ToDock(Point p) => _side switch
    {
        Side.Top => new(p.X, Depth - p.Y), Side.Left => new(p.Y, Depth - p.X), Side.Right => new(p.Y, p.X), _ => p,
    };

    public Point ToView(Point p) => _side switch
    {
        Side.Top => new(p.X, Depth - p.Y), Side.Left => new(Depth - p.Y, p.X), Side.Right => new(p.Y, p.X), _ => p,
    };

    private Matrix Turn => _side switch
    {
        Side.Top => new(1, 0, 0, -1, 0, Depth), Side.Left => new(0, 1, -1, 0, Depth, 0), Side.Right => new(0, 1, 1, 0, 0, 0), _ => Matrix.Identity,
    };

    // ---- For what lies around it (DecorView) ----

    public double BarLeft => _barLeft;
    public double BarRight => _barRight;
    /// <summary>The side of the bar towards the middle of the screen, without its waves, and the other one.</summary>
    public double InnerEdge => _barTop;
    public double OuterEdge => _barBottom;
    public double Rising => _rise.Value;
    public bool Moves => _moving;
    /// <summary>Where the mouse is along the dock, while it is there.</summary>
    public double? MouseAlong => _near.Target > 0 ? _mouse.Value : null;

    /// <summary>The upper edge at one place, with its waves and round corners.</summary>
    public double Surface(double x)
    {
        var r = Math.Min(Math.Max(1, _barRight - _barLeft) / 2, (_barBottom - _barTop) * (_shape == BarShape.Round ? 0.5 : 0.31));
        double from = _barLeft + r, to = _barRight - r;
        if (x <= from || x >= to)
        {
            var out_ = Math.Min(r, x <= from ? from - x : x - to);
            return _barTop + r - Math.Sqrt(Math.Max(0, r * r - out_ * out_));
        }
        var at = (x - from) / Math.Max(0.001, to - from) * (Water.Count - 1);
        var i = Math.Clamp((int)at, 0, Water.Count - 2);
        return _barTop - (_water[i] + (_water[i + 1] - _water[i]) * (at - i));
    }

    /// <summary>What somebody walking along the dock stands on: the edge, or an icon that has grown above it.</summary>
    public double Ground(double x)
    {
        var ground = Surface(x);
        foreach (var t in Tiles)
            if (t.Kind is not (TileKind.Line or TileKind.Gap) && t != _dragged && Math.Abs(x - t.Middle) < t.Size * 0.46) ground = Math.Min(ground, t.Bottom - t.Size + 2);
        return ground;
    }

    public bool HoppingNear(double x) => Tiles.Any(t => t.Hop is >= 0 and < 0.06 && Math.Abs(t.Middle - x) < Icon * 2.6);

    /// <summary>Something landed on the edge.</summary>
    public void Ripple(double x, double speed)
    {
        if (!Risen) return;
        _water.Push(PlaceOf(x), 0.022, -speed);
        Wake();
    }

    // ---- What it shows ----

    public List<Tile> Tiles { get; } = [];
    /// <summary>Icon size at rest. Smaller than asked when the screen is too narrow for all tiles.</summary>
    public double Icon { get; private set; } = 50;
    public double WantedIcon { get; set { field = value; FitIcons(); } } = 50;
    public double Zoom { get; set { field = value; FitIcons(); } } = 1.7;
    public double WidestBar { get; set { field = value; FitIcons(); } } = 1800;

    private BarShape _shape;
    private Brush _fill = Brushes.Black;
    private Pen _edge = new(Brushes.Gray, 1);
    private Color _text = Colors.White, _body = Colors.Black;
    private Brush _dot = Brushes.White, _line = Brushes.Gray, _labelFill = Brushes.Black;
    private Pen[] _shade = [];

    public void SetLook(Look look)
    {
        _shape = look.Shape;
        _fill = look.Fill();
        _body = look.Colour;
        _text = look.Palette().TryGetValue("Text", out var text) ? text : Color.FromRgb(0xF5, 0xF5, 0xF7);
        _dot = Frozen(_text);
        _line = Frozen(Color.FromArgb(70, _text.R, _text.G, _text.B));
        _labelFill = Frozen(Color.FromArgb(235, _body.R, _body.G, _body.B));
        _edge = new Pen(Frozen(Color.FromArgb(48, _text.R, _text.G, _text.B)), 1);
        _edge.Freeze();
        // A soft shadow from a few wide lines: a real blur would be worked out again for every picture.
        _shade = new[] { (15.0, 7), (11.0, 9), (7.0, 12), (3.0, 16) }.Select(s =>
        {
            var pen = new Pen(Frozen(Color.FromArgb((byte)s.Item2, 0, 0, 0)), s.Item1) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            return pen;
        }).ToArray();
        WriteLabel(" "); // loads the letters now, not in the middle of the first movement
        Wake();
    }

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private double SlotWidth(Tile t) => (t.Kind == TileKind.Line ? 0.34 : 1.16) * Icon;
    private double SidePad => Icon * 0.13;
    private double Pad => Icon * 0.19;
    private double Gap => _shape == BarShape.Edge ? 0 : Floating;
    public double BarHeight => Icon + 2 * Pad;
    /// <summary>From the edge of the screen to the top of the bar at rest.</summary>
    public double RestHeight => BarHeight + Gap;
    /// <summary>Room for the largest icon, its hop and its label, which is beside the icon on the left and right.</summary>
    public double NeededDepth => (Upright ? 190 : 0) + Math.Ceiling(RestHeight + WantedIcon * (Settings.LargestZoom - 1) + WantedIcon * 0.75 + 130);
    public double RestWidth => Tiles.Where(t => !t.Leaving).Sum(SlotWidth) + 2 * SidePad;

    private void FitIcons()
    {
        var parts = Tiles.Where(t => !t.Leaving).Sum(t => t.Kind == TileKind.Line ? 0.34 : 1.16) + 0.26;
        // The bar grows by up to half the reach of the mouse on one side.
        Icon = Math.Min(WantedIcon, Math.Max(16, WidestBar / (parts + (Zoom - 1) * 3.4)));
    }

    /// <summary>Puts tiles in a new order. Tiles that go shrink where they are; tiles that stay glide to their place.</summary>
    public void Arrange(List<Tile> wanted)
    {
        var before = Tiles.ToDictionary(t => t, RestMiddle);
        var order = new List<Tile>(wanted);
        foreach (var tile in wanted.Where(t => t.Leaving)) (tile.Leaving, tile.Presence.Target) = (false, 1); // it was wanted again
        for (var i = 0; i < Tiles.Count; i++)
        {
            var tile = Tiles[i];
            if (wanted.Contains(tile)) continue;
            if (tile.Kind != TileKind.Gap) { tile.Leaving = true; tile.Presence.Target = 0; }
            // Stays behind the neighbour it had.
            var at = i == 0 ? 0 : order.IndexOf(Tiles[i - 1]) + 1;
            order.Insert(at, tile);
        }
        foreach (var tile in order.Except(Tiles)) _visuals.Insert(_visuals.IndexOf(_badges), tile.Picture);
        Tiles.Clear();
        Tiles.AddRange(order);
        FitIcons();
        foreach (var (tile, middle) in before) if (tile != _dragged) tile.Shift.Value += middle - RestMiddle(tile);
        Wake();
    }

    /// <summary>A tile becomes another one where it is, as when two apps become a group.</summary>
    public void Swap(Tile old, Tile next)
    {
        var at = Tiles.IndexOf(old);
        if (at < 0 || Tiles.Contains(next)) return;
        (next.Presence, next.Shift) = (old.Presence, old.Shift);
        next.Squash.Speed = 5;
        Tiles[at] = next;
        _visuals.Insert(_visuals.IndexOf(old.Picture), next.Picture);
        _visuals.Remove(old.Picture);
        Wake();
    }

    private double RestMiddle(Tile tile)
    {
        var left = (Length - Tiles.Sum(t => SlotWidth(t) * t.Presence.Value)) / 2;
        foreach (var t in Tiles)
        {
            var width = SlotWidth(t) * t.Presence.Value;
            if (t == tile) return left + width / 2 + t.Shift.Value;
            left += width;
        }
        return Length / 2;
    }

    private void TakeOut(Tile tile)
    {
        Tiles.Remove(tile);
        _visuals.Remove(tile.Picture);
        FitIcons();
    }

    // ---- Coming and going ----

    public bool Risen { get; private set; }

    /// <summary>Rises from the edge as a drop and then spreads, or gathers and sinks.</summary>
    public void Rise(bool up)
    {
        if (Risen == up) return;
        Risen = up;
        _rise.Target = _spread.Target = up ? 1 : 0;
        if (up) _spread.Speed = 0; else { _near.Target = 0; Hover = null; _spread.Speed -= 1.5; }
        if (up) _water.Push(0.5, 0.25, 90);
        Wake();
    }

    public bool Hidden => !Risen && _rise.Value < 0.01;

    // ---- Mouse ----

    public Tile? Hover { get; private set; }
    /// <summary>The menu of a tile is open: the icons stay as they are.</summary>
    public bool Held { get; set; }
    /// <summary>Something else tells the name of the tile.</summary>
    public bool Quiet { get; set { field = value; Wake(); } }

    /// <summary>The mouse is somewhere in the window, or gone (null).</summary>
    public void MouseAt(Point? at)
    {
        if (Held) return;
        if (at is not { } p || !Risen || _dragged is not null || p.Y < _barTop - Icon * Zoom)
        {
            _near.Target = 0;
            Hover = null;
            Wake();
            return;
        }
        if (_near.Value < 0.03) (_mouse.Value, _mouse.Speed) = (p.X, 0);
        var speed = Math.Clamp(p.X - _mouse.Target, -60, 60);
        _mouse.Target = p.X;
        _near.Target = 1;
        if (_near.Value > 0.5 && Math.Abs(speed) > 1) _water.Push(PlaceOf(p.X), 0.05, Math.Abs(speed) * 0.7); // the mouse drags the surface along
        Hover = TileAt(p.X);
        Wake();
    }

    public Tile? TileAt(double x) => Tiles.FirstOrDefault(t => t.Kind is not (TileKind.Line or TileKind.Gap) && !t.Leaving && Math.Abs(x - t.Middle) <= t.Width / 2);

    private double PlaceOf(double x) => Math.Clamp((x - _barLeft) / Math.Max(1, _barRight - _barLeft), 0, 1);

    // ---- Moving a tile by hand ----

    private Tile? _dragged;
    private Point _dragAt;
    private Sprung _dragX = new(0), _dragY = new(0);
    public bool DraggedOff { get; private set; }

    /// <summary>The tile that the one in the hand would go into.</summary>
    public Tile? Into
    {
        get;
        set
        {
            if (field == value) return;
            if (field is not null) field.Into.Target = 0;
            if (value is not null) { value.Into.Target = 1; Splash(value, 60); }
            field = value;
            Wake();
        }
    }

    /// <summary>Lets go over another tile, which swallows it.</summary>
    public void DragInto(Tile target)
    {
        if (_dragged is not { } tile) return;
        (_dragged, DraggedOff, Into) = (null, false, null);
        TakeOut(tile);
        target.Squash.Speed = 6;
        Splash(target, 160);
        Wake();
    }

    public void DragStart(Tile tile, Point at)
    {
        _dragged = tile;
        (_dragX.Value, _dragY.Value) = (tile.Middle, tile.Bottom);
        (_dragX.Speed, _dragY.Speed) = (0, 0);
        _near.Target = 0;
        Hover = null;
        _visuals.Remove(tile.Picture);
        _visuals.Insert(_visuals.IndexOf(_badges), tile.Picture); // above the others
        DragTo(at);
    }

    public void DragTo(Point at)
    {
        if (_dragged is null) return;
        _dragAt = at;
        (_dragX.Target, _dragY.Target) = (at.X, Math.Max(at.Y + Icon / 2, Icon * 1.12 + (Upright ? 110 : 52))); // stays whole, with room for its label
        DraggedOff = at.Y < Depth - RestHeight - Icon * 0.7;
        _dragged.Presence.Target = DraggedOff ? 0 : 1;
        Wake();
    }

    /// <summary>Lets go: the tile falls into its place, or bursts when it was taken off.</summary>
    public void DragEnd(bool remove)
    {
        if (_dragged is not { } tile) return;
        _dragged = null;
        Into = null;
        if (remove)
        {
            Burst(new Point(_dragX.Value, _dragY.Value - Icon / 2));
            TakeOut(tile);
        }
        else
        {
            tile.Presence.Target = 1;
            tile.Shift.Value = 0;
            tile.Shift.Value = _dragX.Value - RestMiddle(tile);
            tile.Hop = -1;
            Splash(tile, 130);
            tile.Squash.Speed = 4;
        }
        DraggedOff = false;
        Wake();
    }

    private void Burst(Point at)
    {
        var random = new Random();
        for (var i = 0; i < 14; i++)
        {
            var angle = i * Math.PI * 2 / 14 + random.NextDouble() * 0.4;
            var speed = 120 + random.NextDouble() * 170;
            _falling.Add(new Droplet { X = at.X, Y = at.Y, SpeedX = Math.Cos(angle) * speed, SpeedY = Math.Sin(angle) * speed - 120, Size = 2.5 + random.NextDouble() * 4, Colour = i % 3 == 0 ? _text : Look.Mix(_body, _text, 0.45) });
        }
    }

    // ---- Life ----

    /// <summary>Hops until <see cref="Land"/>, for an app that is starting.</summary>
    public void Hop(Tile tile, int times)
    {
        tile.HopsLeft = times;
        if (tile.Hop < 0) tile.Hop = 0;
        Wake();
    }

    /// <summary>The hop it is in is the last one.</summary>
    public void Land(Tile tile) => tile.HopsLeft = Math.Min(tile.HopsLeft, 1);

    private void Splash(Tile tile, double speed) => _water.Push(PlaceOf(tile.Middle), 0.035, -speed);

    private static bool Animated => SystemParameters.ClientAreaAnimation;

    public void Wake()
    {
        if (_moving) return;
        if (!Animated) // Windows "Animation effects" is off
        {
            Settle();
            return;
        }
        _moving = true;
        _last = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    /// <summary>Puts everything where it is going at once.</summary>
    public void Settle()
    {
        foreach (var tile in Tiles.ToList()) { tile.Settle(); if (tile.Leaving) TakeOut(tile); }
        _falling.Clear();
        _near.Settle(); _mouse.Settle(); _rise.Settle(); _spread.Settle(); _dragX.Settle(); _dragY.Settle();
        Draw();
        _water.Settle();
        _labelShown.Settle(); _labelX.Settle();
        Draw();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last) return; // raised twice for the same frame
#if DEBUG
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        var passed = _last == TimeSpan.Zero ? 1 / 60.0 : Math.Min((now - _last).TotalSeconds, 0.05);
        _last = now;
        Advance(passed);
        Draw();
#if DEBUG
        if (Environment.GetEnvironmentVariable("DOCK_TRACE") is { } trace) _trace.Add($"{now.TotalMilliseconds:0.0} {System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds:0.00}");
        if (AtRest && _trace.Count > 0) { System.IO.File.AppendAllLines(Environment.GetEnvironmentVariable("DOCK_TRACE")!, [.. _trace, "rest"]); _trace.Clear(); }
#endif
        if (!AtRest) return;
        CompositionTarget.Rendering -= OnFrame;
        _moving = false;
    }

    public bool AtRest => _falling.Count == 0 && _near.Resting(0.001) && _mouse.Resting(0.05) && _rise.Resting(0.001) && _spread.Resting(0.001)
        && _labelShown.Resting(0.005) && _labelX.Resting(0.05) && _water.Resting && !Tiles.Any(t => t.Moving || t.Leaving)
        && (_dragged is null || (_dragX.Resting(0.1) && _dragY.Resting(0.1)));

    /// <summary>Moves on by some time, in small steps so that a slow frame cannot upset the springs.</summary>
    public void Advance(double seconds)
    {
        const double step = 1 / 480.0;
        for (; seconds > 0; seconds -= step)
        {
            var dt = Math.Min(step, seconds);
            _near.Step(dt, 190, _near.Target > 0 ? 0.25 : 0.1);
            _mouse.Step(dt, 1500, 0);
            _rise.Step(dt, Risen ? 210 : 260, Risen ? 0.5 : 0);
            _spread.Step(dt, Risen ? 120 : 330, Risen ? 0.45 : 0); // it spreads after it has come up
            _labelShown.Step(dt, 420, 0.35);
            _labelX.Step(dt, 900, 0.1);
            _dragX.Step(dt, 900, 0.2);
            _dragY.Step(dt, 900, 0.2);
            _water.Step(dt);
            for (var i = Tiles.Count - 1; i >= 0; i--)
            {
                var t = Tiles[i];
                t.Presence.Step(dt, 240, t.Presence.Target > 0 ? 0.45 : 0);
                t.Shift.Step(dt, 260, 0.3);
                t.Squash.Step(dt, 420, 0.65);
                t.Press.Step(dt, 900, 0.3);
                t.Lit.Step(dt, 200, 0.4);
                t.Front.Step(dt, 260, 0.4);
                t.BadgeShown.Step(dt, 300, 0.5);
                t.Into.Step(dt, 420, 0.4);
                if (t.Hop >= 0 && (t.Hop += dt) >= HopSeconds)
                {
                    t.Hop -= HopSeconds;
                    Splash(t, 210);
                    t.Squash.Speed = 5;
                    if (--t.HopsLeft <= 0) t.Hop = -1;
                }
                if (t.Leaving && t.Presence.Value < 0.02) TakeOut(t);
            }
            for (var i = _falling.Count - 1; i >= 0; i--)
            {
                var d = _falling[i];
                d.SpeedY += 1300 * dt;
                d.X += d.SpeedX * dt;
                d.Y += d.SpeedY * dt;
                var inBar = d.X > _barLeft && d.X < _barRight && d.Y > _barTop;
                if (inBar) _water.Push(PlaceOf(d.X), 0.02, -d.Size * 9);
                if (inBar || d.Y > Depth + 10) _falling.RemoveAt(i); else _falling[i] = d;
            }
        }
    }

    // ---- Drawing ----

    /// <summary>
    /// Where a place at rest is now. The bar is stretched around the mouse like rubber, and the point under the mouse
    /// itself stays where it is, so icons never slip away from under it.
    /// </summary>
    private double Stretch(double x)
    {
        var (reach, more, t) = (Icon * 3.4, (Zoom - 1) * Math.Max(0, _near.Value), x - _mouse.Value);
        return x + more * (Math.Abs(t) >= reach ? Math.Sign(t) * reach / 2 : t / 2 + reach / (2 * Math.PI) * Math.Sin(Math.PI * t / reach));
    }

    private void Place()
    {
        var total = Tiles.Sum(t => SlotWidth(t) * Math.Max(0, t.Presence.Value));
        double middle = Length / 2, left = middle - total / 2, right = left + total;
        double rise = _rise.Value, spread = Math.Max(0, _spread.Value);
        var sunk = (1 - rise) * (RestHeight + 6);
        _barBottom = Depth - Gap + sunk;
        // An attached bar must not come off the edge when it swings.
        if (_shape == BarShape.Edge && _barBottom < Depth) _barBottom = Depth;
        _barTop = Depth - Gap + sunk - BarHeight;
        double Gather(double x) => middle + (x - middle) * (0.12 + 0.88 * spread);
        (_barLeft, _barRight) = (Gather(Stretch(left) - SidePad), Gather(Stretch(right) + SidePad));

        foreach (var t in Tiles)
        {
            var presence = Math.Max(0, t.Presence.Value);
            (t.RestLeft, t.RestWidth) = (left, SlotWidth(t) * presence);
            left += t.RestWidth;
            double a = Stretch(t.RestLeft + t.Shift.Value), b = Stretch(t.RestLeft + t.RestWidth + t.Shift.Value);
            var grown = t.RestWidth > 0.5 ? (b - a) / t.RestWidth : 1;
            t.Middle = Gather((a + b) / 2);
            t.Width = b - a;
            t.Size = Icon * grown * presence * Math.Min(1.06, 0.12 + 0.88 * spread) * (1 - 0.13 * t.Press.Value) * (1 + 0.16 * t.Into.Value);
            var hop = t.Hop < 0 ? 0 : 4 * (t.Hop / HopSeconds) * (1 - t.Hop / HopSeconds);
            t.Bottom = _barTop + BarHeight - Pad - hop * Icon * 0.62;
            if (t == _dragged) (t.Middle, t.Bottom, t.Size) = (_dragX.Value, _dragY.Value, Icon * (Into is null ? 1.12 : 0.62));
        }
    }

    public void Draw()
    {
        if (Length < 1) return;
        Place();
        foreach (var t in Tiles)
        {
            var squash = Math.Clamp(t.Squash.Value, -0.3, 0.3);
            double along = t.Size * (1 + squash), deep = t.Size * (1 - squash);
            (t.Scale.ScaleX, t.Scale.ScaleY) = Upright ? (deep, along) : (along, deep);
            var at = ToView(new(t.Middle, t.Bottom - deep / 2)); // pictures stay upright; only their place turns
            // On whole pixels at rest, where the eye has time to see the difference.
            var still = !t.Moving && _near.Value < 0.001 && _rise.Resting(0.001) && _spread.Resting(0.001) && t != _dragged;
            (t.Move.X, t.Move.Y) = still ? (Snap(at.X - t.Size / 2) + t.Size / 2, Snap(at.Y - t.Size / 2) + t.Size / 2) : (at.X, at.Y);
        }
        _water.Reach(PlaceOf(_mouse.Value), Math.Max(0.05, Icon * 1.9 / Math.Max(1, _barRight - _barLeft)), Icon * 0.15 * Math.Max(0, _near.Value) * (Zoom > 1.01 ? 1 : 0.6));
        if (_bar.Transform is null || _bar.Transform.Value != Turn)
        {
            var turn = new MatrixTransform(Turn);
            turn.Freeze();
            _bar.Transform = _drops.Transform = turn;
        }
        DrawBar();
        DrawDrops();
        DrawBadges();
        DrawLabel();
    }

    private double PixelsPer => VisualTreeHelper.GetDpi(this).DpiScaleX;
    private double Snap(double v) => Math.Round(v * PixelsPer) / PixelsPer;

    private static readonly Brush Unseen = Frozen(Color.FromArgb(1, 0, 0, 0));

    private void DrawBar()
    {
        using var context = _bar.RenderOpen();
        if (!Risen)
        {
            // While it is away, a line nobody can see waits for the mouse. It also keeps the Windows taskbar from coming up here.
            var width = Math.Max(200, RestWidth);
            context.DrawRectangle(Unseen, null, new Rect((Length - width) / 2, Depth - 2, width, 2));
        }
        else
        {
            // Down to the edge of the screen, and up to the tops of the icons, so the mouse does not fall between them.
            context.DrawRectangle(Unseen, null, new Rect(_barLeft, _barTop, Math.Max(1, _barRight - _barLeft), Math.Max(1, Depth - _barTop)));
            var up = Icon * (Zoom - 1) * Math.Max(0, _near.Value);
            if (up > 1) context.DrawRectangle(Unseen, null, new Rect(Math.Max(_barLeft, _mouse.Value - Icon * 1.6), _barTop - up + Pad, Math.Min(_barRight, _mouse.Value + Icon * 1.6) - Math.Max(_barLeft, _mouse.Value - Icon * 1.6) is > 0 and var w ? w : 1, up));
        }
        if (_rise.Value < 0.005) return;

        var outline = Outline();
        foreach (var pen in _shade) context.DrawGeometry(null, pen, outline);
        context.DrawGeometry(_fill, _edge, outline);

        foreach (var t in Tiles)
        {
            if (t.Kind == TileKind.Line)
            {
                var x = Snap(t.Middle) + 0.5 / PixelsPer;
                context.PushOpacity(Math.Clamp(t.Presence.Value * _spread.Value, 0, 1));
                context.DrawRectangle(_line, null, new Rect(x - 0.5, _barTop + BarHeight * 0.22, 1, BarHeight * 0.56));
                context.Pop();
            }
            else if (t.Into.Value > 0.02)
            {
                var size = Icon * (1.02 + 0.16 * t.Into.Value);
                context.PushOpacity(Math.Clamp(t.Into.Value, 0, 1) * 0.75);
                context.DrawRoundedRectangle(_line, _edge, new Rect(t.Middle - size / 2, t.Bottom - t.Size / 2 - size / 2, size, size), size * 0.26, size * 0.26);
                context.Pop();
            }
            else if (t.Lit.Value > 0.02 && t != _dragged)
            {
                var size = Icon * 0.075 * Math.Min(1.2, t.Lit.Value);
                var wide = size * (1 + 2.4 * Math.Max(0, t.Front.Value));
                context.PushOpacity(Math.Clamp(t.Lit.Value * (0.62 + 0.38 * t.Front.Value) * t.Presence.Value, 0, 1));
                context.DrawRoundedRectangle(_dot, null, new Rect(t.Middle - wide / 2, _barTop + BarHeight - Pad * 0.5 - size / 2, wide, size), size / 2, size / 2);
                context.Pop();
            }
        }
    }

    private StreamGeometry Outline()
    {
        const double round = 0.5523;
        double left = _barLeft + 0.5, right = _barRight - 0.5, top = _barTop + 0.5, bottom = _barBottom - 0.5, height = bottom - top;
        var r = Math.Min(Math.Max(1, right - left) / 2, height * (_shape == BarShape.Round ? 0.5 : 0.31));
        var attached = _shape == BarShape.Edge;
        var flare = attached ? Math.Min(14, height * 0.25) : 0;
        var c = 1 - round;
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            // The upper edge, through all points of the water with soft bends
            double from = left + r, step = Math.Max(0.001, (right - r - from) / (Water.Count - 1));
            Point P(int i) => new(from + step * i, top - Math.Clamp(_water[i], -BarHeight * 0.3, BarHeight * 0.6));
            g.BeginFigure(P(0), true, true);
            var curve = new Point[(Water.Count - 1) * 3];
            for (var i = 0; i < Water.Count - 1; i++)
            {
                Point a = P(i), b = P(i + 1), before = P(Math.Max(0, i - 1)), after = P(Math.Min(Water.Count - 1, i + 2));
                curve[i * 3] = new(a.X + step / 3, a.Y + (b.Y - before.Y) / 6);
                curve[i * 3 + 1] = new(b.X - step / 3, b.Y - (after.Y - a.Y) / 6);
                curve[i * 3 + 2] = b;
            }
            g.PolyBezierTo(curve, true, true);
            g.BezierTo(new(right - r * c, top), new(right, top + r * c), new(right, top + r), true, true);
            if (attached)
            {
                bottom += 1.5; // the lower line stays outside the screen
                g.LineTo(new(right, bottom - flare), true, true);
                g.BezierTo(new(right, bottom - flare * c), new(right + flare * c, bottom), new(right + flare, bottom), true, true);
                g.LineTo(new(left - flare, bottom), true, true);
                g.BezierTo(new(left - flare * c, bottom), new(left, bottom - flare * c), new(left, bottom - flare), true, true);
            }
            else
            {
                g.LineTo(new(right, bottom - r), true, true);
                g.BezierTo(new(right, bottom - r * c), new(right - r * c, bottom), new(right - r, bottom), true, true);
                g.LineTo(new(left + r, bottom), true, true);
                g.BezierTo(new(left + r * c, bottom), new(left, bottom - r * c), new(left, bottom - r), true, true);
            }
            g.LineTo(new(left, top + r), true, true);
            g.BezierTo(new(left, top + r * c), new(left + r * c, top), P(0), true, true);
        }
        shape.Freeze();
        return shape;
    }

    private void DrawDrops()
    {
        using var context = _drops.RenderOpen();
        foreach (var d in _falling) context.DrawEllipse(Frozen(d.Colour), null, new Point(d.X, d.Y), d.Size, d.Size);
    }

    private static readonly Dictionary<string, (Geometry Shape, double Width)> Numbers = [];

    private static (Geometry Shape, double Width) Number(string text)
    {
        if (Numbers.TryGetValue(text, out var known)) return known;
        var words = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 12, Brushes.White, 1);
        var shape = words.BuildGeometry(new Point(-words.Width / 2, -words.Height / 2));
        shape.Freeze();
        return Numbers[text] = (shape, words.Width);
    }

    private static readonly Brush Red = Frozen(Color.FromRgb(0xF0, 0x3E, 0x3A));

    /// <summary>Red numbers on the upper right corner of the icons, on every edge of the screen.</summary>
    private void DrawBadges()
    {
        using var context = _badges.RenderOpen();
        foreach (var t in Tiles)
        {
            var shown = t.BadgeShown.Value * t.Presence.Value * Math.Clamp(_spread.Value, 0, 1);
            if (shown < 0.02 || t.LastBadge.Length == 0) continue;
            var (shape, width) = Number(t.LastBadge);
            var size = t.Size / 50 * shown;
            var at = ToView(new(t.Middle, t.Bottom - t.Size / 2));
            var half = Math.Max(9, width / 2 + 5);
            context.PushTransform(new MatrixTransform(size, 0, 0, size, at.X + t.Size * 0.4, at.Y - t.Size * 0.38));
            context.DrawRoundedRectangle(_labelFill, null, new Rect(-half - 1.5, -10.5, 2 * half + 3, 21), 10.5, 10.5);
            context.DrawRoundedRectangle(Red, null, new Rect(-half, -9, 2 * half, 18), 9, 9);
            context.DrawGeometry(Brushes.White, null, shape);
            context.Pop();
        }
    }

    private void DrawLabel()
    {
        var tile = _dragged is not null && DraggedOff ? _dragged : _dragged is not null ? Into : !Held && !Quiet ? Hover : null;
        if (tile is { Kind: TileKind.Gap or TileKind.Line }) tile = null;
        _labelShown.Target = tile is null ? 0 : 1;
        if (tile is not null)
        {
            var text = tile == _dragged ? "Remove" : tile == Into ? tile.Kind == TileKind.Group ? $"Add to {tile.Name}" : "Make a group" : tile.Name;
            if (text != _labelText) WriteLabel(text);
            _labelX.Target = tile.Middle;
            if (_labelShown.Value < 0.05) _labelX.Settle();
            _labelled = tile;
        }
        _label.Opacity = Math.Clamp(_labelShown.Value, 0, 1);
        _labelScale.ScaleX = _labelScale.ScaleY = 0.7 + 0.3 * Math.Max(0, _labelShown.Value);
        if (_labelled is null) return;
        // Beyond the inner edge of the icon, on whichever side that is
        double halfWidth = _labelWidth / 2 + 6, halfHeight = 20, away = Upright ? _labelWidth / 2 + 10 : 29;
        var place = ToView(new(_labelX.Value, _labelled.Bottom - _labelled.Size - away));
        _labelMove.X = Snap(Math.Clamp(place.X, halfWidth, Math.Max(halfWidth, ActualWidth - halfWidth)));
        _labelMove.Y = Snap(Math.Clamp(place.Y, halfHeight, Math.Max(halfHeight, ActualHeight - halfHeight)));
    }

    private void WriteLabel(string text)
    {
        _labelText = text;
        var words = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 12.5, _dot, PixelsPer)
        { MaxTextWidth = 260, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        _labelWidth = words.WidthIncludingTrailingWhitespace + 26;
        using var context = _label.RenderOpen();
        context.DrawRoundedRectangle(_labelFill, _edge, new Rect(-_labelWidth / 2, -14, _labelWidth, 28), 14, 14);
        context.DrawText(words, new Point(-_labelWidth / 2 + 13, -words.Height / 2));
    }

    public void Paint(Tile tile, ImageSource? picture)
    {
        using var context = tile.Picture.RenderOpen();
        if (picture is not null) context.DrawImage(picture, new Rect(-0.5, -0.5, 1, 1));
        else if (tile.Kind != TileKind.Line && tile.Kind != TileKind.Gap) context.DrawRoundedRectangle(_line, null, new Rect(-0.5, -0.5, 1, 1), 0.24, 0.24);
    }

    /// <summary>Nine dots on a raised square: all apps.</summary>
    public void PaintLauncher(Tile tile)
    {
        using var context = tile.Picture.RenderOpen();
        var back = new LinearGradientBrush(Color.FromRgb(0x5B, 0x8D, 0xFF), Color.FromRgb(0x8E, 0x5B, 0xF0), 60);
        back.Freeze();
        context.DrawRoundedRectangle(back, null, new Rect(-0.5, -0.5, 1, 1), 0.24, 0.24);
        for (var i = 0; i < 9; i++) context.DrawRoundedRectangle(Brushes.White, null, new Rect(-0.29 + i % 3 * 0.215, -0.29 + i / 3 * 0.215, 0.15, 0.15), 0.045, 0.045);
    }

    /// <summary>Small pictures of its apps on a raised square.</summary>
    public void PaintGroup(Tile tile)
    {
        using var context = tile.Picture.RenderOpen();
        context.DrawRoundedRectangle(Frozen(Color.FromArgb(58, _text.R, _text.G, _text.B)), new Pen(Frozen(Color.FromArgb(50, _text.R, _text.G, _text.B)), 0.016), new Rect(-0.49, -0.49, 0.98, 0.98), 0.23, 0.23);
        var side = tile.Members.Count > 4 ? 3 : 2;
        double cell = 0.76 / side, size = cell * 0.86;
        var top = -cell * ((Math.Min(side * side, tile.Members.Count) + side - 1) / side) / 2;
        for (var i = 0; i < Math.Min(side * side, tile.Members.Count); i++)
        {
            var place = new Rect(-0.38 + i % side * cell + (cell - size) / 2, top + i / side * cell + (cell - size) / 2, size, size);
            if (tile.Members[i].Shown is { } picture) context.DrawImage(picture, place); else context.DrawRoundedRectangle(_line, null, place, 0.05, 0.05);
        }
    }

    /// <summary>The first letter of the profile in use, in a colour of its own.</summary>
    public void PaintProfile(Tile tile, int number)
    {
        (byte, byte, byte)[] colours = [(0xFF, 0x9F, 0x45), (0x2F, 0xBF, 0x9B), (0xE8, 0x5D, 0x9A), (0x4C, 0x9B, 0xF5), (0xA8, 0x7B, 0xF7)];
        var (r, g, b) = colours[Math.Max(0, number) % colours.Length];
        var colour = Color.FromRgb(r, g, b);
        using var context = tile.Picture.RenderOpen();
        var back = new LinearGradientBrush(Look.Mix(colour, Colors.White, 0.18), Look.Mix(colour, Colors.Black, 0.18), 60);
        back.Freeze();
        context.DrawEllipse(back, null, new Point(), 0.46, 0.46);
        var (shape, _) = Number(StringInfo.GetNextTextElement(tile.Name + " ").ToUpper(CultureInfo.CurrentCulture));
        context.PushTransform(new ScaleTransform(0.044, 0.044));
        context.DrawGeometry(Brushes.White, null, shape);
        context.Pop();
    }

    /// <summary>Where a menu points at, in this view: the inner edge of a tile, or of the bar at some place along it.</summary>
    public Point TipOf(Tile tile) => ToView(new(tile.Middle, _barTop + BarHeight - Pad - tile.Size - 8));
    public Point TipAt(double along) => ToView(new(along, _barTop - 8));
}
