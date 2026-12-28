using System.Windows;
using System.Windows.Media;

namespace FluidDock;

/// <summary>
/// What a theme puts around the dock: things that fall, things along the edge, and a character that walks on it.
/// It follows the dock, and lies behind it, so that icons and names always stay in front.
/// </summary>
public sealed class DecorView : FrameworkElement
{
    public const double Reach = 175; // how far from the bar things still are
    private readonly DockView _dock;
    private readonly DrawingVisual _picture = new();
    private readonly TranslateTransform _offset = new();
    private readonly Random _random = new(7);
    private readonly List<Bit> _bits = [];
    private readonly double[] _snow = new double[Water.Count];
    private readonly Walker _walker = new();
    private Theme? _theme;
    private double _time, _due, _shown;
    private bool _running;
    private TimeSpan _last;

    private enum Kind { Snow, Petal, Confetti, Spark, Rain, Bat, Glow, Rocket, Splash, Balloon }

    private struct Bit
    {
        public Kind Kind;
        public double X, Y, SpeedX, SpeedY, Size, Age, Life, Turn;
        public uint Colour;
    }

    private sealed class Walker
    {
        public double X = double.NaN, Y, Fall, Way = 1, Rest = 1, Step, Squash, SquashSpeed, Greeted, Look;
        public bool Greets;
    }

    public DecorView(DockView dock)
    {
        _dock = dock;
        _picture.Transform = _offset;
        AddVisualChild(_picture);
        IsHitTestVisible = false;
        _slow.Tick += OnFrame;
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _picture;
    protected override Size MeasureOverride(Size available) => available;
    protected override Size ArrangeOverride(Size size) => size;

    /// <summary>From the corner of this view to the corner of the dock's view.</summary>
    public void Shift(double x, double y) => (_offset.X, _offset.Y) = (x, y);

    public bool ShowFigure { get; set; } = true;
    /// <summary>Whose birthday it is.</summary>
    public string Names { get; set; } = "";

    public Theme? Theme
    {
        get => _theme;
        set
        {
            if (_theme == value) return;
            _theme = value;
            _bits.Clear();
            Array.Clear(_snow);
            _walker.X = double.NaN;
            (_time, _due) = (0, 0);
        }
    }

    // ---- Running ----

    /// <summary>Starts when there is something to show. It stops by itself when the dock is away.</summary>
    public void Wake()
    {
        if (_running || (_theme is null && _shown < 0.01)) return;
        if (!SystemParameters.ClientAreaAnimation) // Windows "Animation effects" is off: one still picture
        {
            _bits.Clear();
            _shown = _dock.Risen && _theme is not null ? 1 : 0;
            Advance(0);
            Draw();
            return;
        }
        _running = true;
        _clock.Restart();
        _slow.Start();
    }

    // WPF draws every frame of the screen while somebody listens to it, even when nothing changes. Falling snow looks the same at
    // half of that; only while the dock itself moves, the decorations have to keep up with it.
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private readonly System.Windows.Threading.DispatcherTimer _slow = new(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private bool _fast;

    private void Pace(bool fast)
    {
        if (fast == _fast) return;
        _fast = fast;
        if (fast) { _slow.Stop(); CompositionTarget.Rendering += OnFrame; }
        else { CompositionTarget.Rendering -= OnFrame; if (_running) _slow.Start(); }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (!_running) return;
        if (e is RenderingEventArgs frame)
        {
            if (frame.RenderingTime == _last) return;
            _last = frame.RenderingTime;
        }
        var passed = _clock.Elapsed.TotalSeconds;
        _clock.Restart();
        Advance(Math.Min(passed, 0.06));
        Draw();
        if (_shown > 0.005 || (_dock.Risen && _theme is not null)) { Pace(_dock.Moves); return; }
        _running = false;
        Pace(false);
        _slow.Stop();
        _bits.Clear();
        _walker.X = double.NaN;
        using (_picture.RenderOpen()) { }
    }

    private double Along(double share) => _dock.BarLeft + (_dock.BarRight - _dock.BarLeft) * share;
    private double Unit => Math.Clamp(_dock.Icon, 30, 62) / 50; // decorations grow with the icons, within reason
    private double Between(double from, double to) => from + _random.NextDouble() * (to - from);
    private uint One(params uint[] of) => of[_random.Next(of.Length)];

    /// <summary>The part of the screen beside the bar where things fall, in the view.</summary>
    private Rect Sky
    {
        get
        {
            double left = _dock.BarLeft - 40, right = _dock.BarRight + 40, edge = _dock.InnerEdge;
            return new Rect(_dock.ToView(new(left, edge - Reach)), _dock.ToView(new(right, edge)));
        }
    }

    // ---- Life ----

    public void Advance(double seconds)
    {
        _time += seconds;
        var target = _dock.Risen && _theme is not null ? 1 : 0;
        _shown = seconds == 0 ? _shown : Math.Clamp(_shown + Math.Sign(target - _shown) * seconds * (target == 1 ? 1.6 : 6), 0, 1);
        if (_theme is not { } theme) return;
        if (target == 1) Add(theme, seconds);
        Fly(seconds);
        if (theme == FluidDock.Theme.Christmas) Settle(seconds);
        Walk(seconds);
    }

    private void Add(Theme theme, double seconds)
    {
        var sky = Sky;
        var wide = sky.Width / 800; // as much for every length of dock
        for (_due += seconds; _due > 0; _due -= 0.05)
        {
            bool Chance(double perSecond) => _random.NextDouble() < perSecond * wide * 0.05;
            double x = Between(sky.Left, sky.Right), top = sky.Top;
            switch (theme)
            {
                case FluidDock.Theme.Christmas:
                    if (Chance(13)) _bits.Add(new() { Kind = Kind.Snow, X = x, Y = top, SpeedX = Between(-6, 6), SpeedY = Between(20, 44), Size = Between(1.1, 3.1), Life = 14, Turn = Between(0, 6), Colour = 0xFFFFFF });
                    break;
                case FluidDock.Theme.NewYear:
                    if (Chance(1.1)) _bits.Add(new() { Kind = Kind.Rocket, X = Between(sky.Left + 50, sky.Right - 50), Y = _dock.Side == Side.Top ? sky.Top + 20 : sky.Bottom - 4, SpeedY = -Between(230, 300), SpeedX = Between(-18, 18), Size = 2, Life = Between(0.4, 0.52), Colour = One(0xFFD54A, 0xFF6B8B, 0x64D2FF, 0xB58CFF, 0x7DF0A0) });
                    if (Chance(5)) Paper(x, top, One(0xFFD54A, 0xFF6B8B, 0x64D2FF, 0xB58CFF, 0x7DF0A0));
                    break;
                case FluidDock.Theme.ChineseNewYear:
                    if (Chance(4)) Petal(x, top, One(0xFF9DB0, 0xFFC1CC, 0xFF7C96));
                    if (Chance(2)) Paper(x, top, One(0xFFD54A, 0xF2B31E));
                    break;
                case FluidDock.Theme.Deepavali:
                    if (Chance(6)) Petal(x, top, One(0xFF9F1C, 0xFFC02E, 0xFF7B1C));
                    if (Chance(3)) Glow(x, sky, 0xFFE08A);
                    break;
                case FluidDock.Theme.HariRaya:
                    if (Chance(6)) Glow(x, sky, One(0xFFE08A, 0xB8FFD9, 0xFFFFFF));
                    break;
                case FluidDock.Theme.Merdeka:
                    if (Chance(9)) Paper(x, top, One(0xE2323A, 0xFFFFFF, 0x2F5FD0, 0xFFD21F));
                    break;
                case FluidDock.Theme.Birthday:
                    if (Chance(0.75)) _bits.Add(new() { Kind = Kind.Balloon, X = Between(sky.Left + 40, sky.Right - 40), Y = _dock.Side == Side.Bottom ? sky.Bottom - 8 : sky.Bottom, SpeedY = -Between(16, 27), Size = Between(8.5, 12.5), Life = 20, Turn = Between(0, 6), Colour = Balloon() });
                    if (Chance(3)) Paper(x, top, Balloon());
                    break;
                case FluidDock.Theme.Halloween:
                    if (Chance(0.9))
                    {
                        var right = _random.Next(2) == 0;
                        _bits.Add(new() { Kind = Kind.Bat, X = right ? sky.Left : sky.Right, Y = Between(sky.Top + sky.Height * 0.15, sky.Top + sky.Height * 0.65), SpeedX = (right ? 1 : -1) * Between(55, 95), Size = Between(8, 13), Life = 20, Turn = Between(0, 6), Colour = 0x8068CC });
                    }
                    if (Chance(2)) Glow(x, sky, 0xC79BFF);
                    break;
                case FluidDock.Theme.Rain:
                    if (Chance(48)) _bits.Add(new() { Kind = Kind.Rain, X = x, Y = top, SpeedX = -28, SpeedY = Between(330, 420), Size = Between(9, 16), Life = 3, Colour = 0xA9D8FF });
                    break;
            }
        }
    }

    private uint Balloon() => One(0xFF6B8B, 0xFFD54A, 0x64D2FF, 0xB58CFF, 0x7DF0A0, 0xFF9F45);

    /// <summary>Where the mouse is, also beside the dock: this window never gets told.</summary>
    private Point? Mouse()
    {
        if (PresentationSource.FromVisual(this) is null || !Native.GetCursorPos(out var at)) return null;
        var here = PointFromScreen(new Point(at.X, at.Y));
        return new(here.X - _offset.X, here.Y - _offset.Y);
    }

    private void Paper(double x, double y, uint colour) => _bits.Add(new() { Kind = Kind.Confetti, X = x, Y = y, SpeedX = Between(-14, 14), SpeedY = Between(38, 70), Size = Between(2.6, 4.4), Life = 9, Turn = Between(0, 6), Colour = colour });
    private void Petal(double x, double y, uint colour) => _bits.Add(new() { Kind = Kind.Petal, X = x, Y = y, SpeedX = Between(-12, 12), SpeedY = Between(22, 42), Size = Between(3, 4.8), Life = 13, Turn = Between(0, 6), Colour = colour });
    private void Glow(double x, Rect sky, uint colour) => _bits.Add(new() { Kind = Kind.Glow, X = x, Y = Between(sky.Top + 20, sky.Bottom), SpeedY = -Between(3, 9), Size = Between(1.6, 3.4), Life = Between(1.6, 3.4), Turn = Between(0, 0.7), Colour = colour });

    private void Fly(double seconds)
    {
        var sky = Sky;
        var mouse = _theme == FluidDock.Theme.Birthday ? Mouse() : null;
        for (var i = _bits.Count - 1; i >= 0; i--)
        {
            var b = _bits[i];
            b.Age += seconds;
            if (b.Kind == Kind.Balloon && b.Age > 0.6 && mouse is { } m && Math.Abs(m.X - b.X) < b.Size && Math.Abs(m.Y - b.Y) < b.Size * 1.2)
            {
                _bits.RemoveAt(i);
                for (var k = 0; k < 14; k++)
                {
                    var angle = Math.PI * 2 * k / 14;
                    _bits.Add(new() { Kind = Kind.Spark, X = b.X, Y = b.Y, SpeedX = Math.Cos(angle) * 80, SpeedY = Math.Sin(angle) * 80, Size = 2.2, Life = 0.6, Colour = k % 3 == 0 ? Balloon() : b.Colour });
                }
                continue;
            }
            if (b.Kind == Kind.Spark) { b.SpeedY += 150 * seconds; b.SpeedX *= 1 - 1.6 * seconds; b.SpeedY *= 1 - 1.6 * seconds; }
            var sway = b.Kind switch { Kind.Snow => Math.Sin(_time * 1.1 + b.Turn) * 9, Kind.Petal => Math.Sin(_time * 1.7 + b.Turn) * 22, Kind.Confetti => Math.Sin(_time * 2.4 + b.Turn) * 16, Kind.Balloon => Math.Sin(_time * 1.2 + b.Turn) * 7, _ => 0 };
            b.X += (b.SpeedX + sway) * seconds;
            b.Y += (b.SpeedY + (b.Kind == Kind.Bat ? Math.Sin(_time * 3 + b.Turn) * 26 : 0)) * seconds;
            _bits[i] = b;

            if (b.Kind == Kind.Rocket && b.Age > b.Life)
            {
                _bits.RemoveAt(i);
                var count = _random.Next(16, 24);
                for (var k = 0; k < count; k++)
                {
                    var angle = Math.PI * 2 * k / count;
                    var speed = Between(62, 92) * (k % 2 == 0 ? 1 : 0.62);
                    _bits.Add(new() { Kind = Kind.Spark, X = b.X, Y = b.Y, SpeedX = Math.Cos(angle) * speed, SpeedY = Math.Sin(angle) * speed, Size = 1.7, Life = Between(0.8, 1.25), Colour = k % 4 == 0 ? 0xFFFFFFu : b.Colour });
                }
                continue;
            }
            var landed = false;
            if (_dock.Side == Side.Bottom && b.SpeedY > 0 && b.X > _dock.BarLeft && b.X < _dock.BarRight && b.Y > _dock.Surface(b.X) - 1)
            {
                landed = true;
                if (b.Kind == Kind.Snow)
                {
                    var at = (int)Math.Round((b.X - _dock.BarLeft) / (_dock.BarRight - _dock.BarLeft) * (Water.Count - 1));
                    for (var k = -2; k <= 2; k++) if (at + k is >= 0 and < Water.Count) _snow[at + k] += b.Size * (0.55 - Math.Abs(k) * 0.16);
                }
                else if (b.Kind == Kind.Rain) _bits.Add(new() { Kind = Kind.Splash, X = b.X, Y = _dock.Surface(b.X), Size = b.Size * 0.5, Life = 0.35, Colour = b.Colour });
            }
            if (landed || b.Age > b.Life || b.Y > sky.Bottom + 12 || b.Y < sky.Top - 30 || b.X < sky.Left - 30 || b.X > sky.Right + 30) _bits.RemoveAt(i);
        }
    }

    /// <summary>Snow on the edge evens out, melts under the mouse, and never gets higher than looks good.</summary>
    private void Settle(double seconds)
    {
        var most = 8.5 * Unit;
        for (var i = 0; i < Water.Count; i++)
        {
            var left = _snow[Math.Max(0, i - 1)];
            var right = _snow[Math.Min(Water.Count - 1, i + 1)];
            _snow[i] += ((left + right) / 2 - _snow[i]) * Math.Min(1, seconds * 0.9);
            if (_dock.MouseAlong is { } mouse && Math.Abs(Along((double)i / (Water.Count - 1)) - mouse) < _dock.Icon * 1.1) _snow[i] -= _snow[i] * Math.Min(1, seconds * 3.5);
            _snow[i] = Math.Min(most * (0.86 + 0.14 * Math.Sin(i * 1.7)), _snow[i]);
        }
    }

    // ---- The character ----

    private static Figure FigureOf(Theme theme) => theme switch
    {
        FluidDock.Theme.Christmas => Figure.Penguin, FluidDock.Theme.NewYear => Figure.PartyCat, FluidDock.Theme.ChineseNewYear => Figure.Lion,
        FluidDock.Theme.HariRaya => Figure.RayaCat, FluidDock.Theme.Deepavali => Figure.Peacock, FluidDock.Theme.Merdeka => Figure.Tiger,
        FluidDock.Theme.Halloween => Figure.Ghost, FluidDock.Theme.Birthday => Figure.Bear, _ => Figure.Frog,
    };

    /// <summary>It walks, rests, falls when the ground goes, is lifted by an icon that grows, and jumps along with an app that starts.</summary>
    private void Walk(double seconds)
    {
        if (_dock.Side != Side.Bottom || _dock.BarRight - _dock.BarLeft < 120) return;
        var w = _walker;
        double from = _dock.BarLeft + 34 * Unit, to = _dock.BarRight - 34 * Unit;
        if (double.IsNaN(w.X)) { w.X = Along(0.68); w.Y = _dock.Ground(w.X) - 60; }
        w.X = Math.Clamp(w.X, from, to);

        var mouse = _dock.MouseAlong;
        w.Greets = mouse is { } m && Math.Abs(m - w.X) < _dock.Icon * 1.9;
        var ground = _dock.Ground(w.X);
        var stands = w.Y >= ground - 0.5;
        w.Rest -= seconds;
        if (w.Greets)
        {
            w.Look = Math.Clamp((mouse!.Value - w.X) / 30, -1, 1);
            w.Step = 0;
            if (stands && w.Fall >= 0 && _time - w.Greeted > 1.5) { w.Fall = -170; w.Greeted = _time; }
        }
        else if (w.Rest > 0) { w.Step = 0; w.Look = Math.Sin(_time * 0.9) * 0.7; }
        else
        {
            if (w.Rest < -7) { w.Rest = Between(1.5, 4); if (_random.Next(2) == 0) w.Way = -w.Way; }
            if ((w.X <= from + 1 && w.Way < 0) || (w.X >= to - 1 && w.Way > 0)) w.Way = -w.Way;
            w.X += w.Way * 19 * Unit * seconds;
            w.Step = _time * 9;
            w.Look = w.Way * 0.8;
        }
        if (stands && w.Fall >= 0 && _dock.HoppingNear(w.X)) w.Fall = -210;

        w.Fall += 900 * seconds;
        w.Y += w.Fall * seconds;
        ground = _dock.Ground(w.X);
        if (w.Y >= ground)
        {
            if (w.Fall > 90) { w.SquashSpeed = Math.Min(3, w.Fall / 80); _dock.Ripple(w.X, Math.Min(70, w.Fall * 0.35)); }
            w.Y = Math.Max(ground, w.Y - 620 * seconds); // an icon that grows lifts it, quickly but not at once
            w.Fall = 0;
        }
        w.SquashSpeed += (-w.Squash * 420 - w.SquashSpeed * 17) * seconds;
        w.Squash = Math.Clamp(w.Squash + w.SquashSpeed * seconds, -0.22, 0.22);
    }

    // ---- Drawing ----

    private static uint Faded(uint rgb, double share) => (uint)(Math.Clamp((int)(share * 20), 0, 20) * 255 / 20) << 24 | rgb; // in 20 steps, so few brushes are needed

    public void Draw()
    {
        using var c = _picture.RenderOpen();
        if (_shown < 0.005 || _theme is not { } theme || _dock.Rising < 0.03) return;
        c.PushOpacity(Math.Min(1, _shown) * Math.Clamp(_dock.Rising, 0, 1));
        DrawBits(c, behind: true);
        if (theme == FluidDock.Theme.Christmas) DrawSnow(c);
        DrawAlong(c, theme);
        if (ShowFigure) DrawFigures(c, theme);
        DrawBits(c, behind: false);
        c.Pop();
    }

    private void DrawBits(DrawingContext c, bool behind)
    {
        var sky = Sky;
        foreach (var b in _bits)
        {
            if (b.Kind is Kind.Bat or Kind.Glow != behind && b.Kind is Kind.Bat or Kind.Glow) continue;
            if (b.Kind is not (Kind.Bat or Kind.Glow) && behind) continue;
            // Nothing appears or stops suddenly at the border of the window.
            var fade = Math.Min(Math.Min(b.X - sky.Left + 6, sky.Right - b.X + 6) / 36, Math.Min((b.Y - sky.Top) / 34, (sky.Bottom + 12 - b.Y) / (_dock.Side == Side.Bottom ? 6 : 40)));
            if (_dock.Side is Side.Left or Side.Right) fade = Math.Min(fade, _dock.Side == Side.Left ? (sky.Right - b.X) / 70 : (b.X - sky.Left) / 70);
            fade = Math.Clamp(fade, 0, 1);
            if (fade < 0.04) continue;
            var at = new Point(b.X, b.Y);
            switch (b.Kind)
            {
                case Kind.Snow:
                    c.DrawEllipse(Figures.Paint(Faded(0x8FA9CC, fade * 0.35)), null, new Point(b.X + 0.5, b.Y + 0.6), b.Size, b.Size); // seen on a white window too
                    c.DrawEllipse(Figures.Paint(Faded(b.Colour, fade * 0.95)), null, at, b.Size, b.Size);
                    break;
                case Kind.Rain:
                    c.DrawLine(PenFor(Faded(b.Colour, fade * 0.8), 1.5), at, new Point(b.X + b.Size * 0.07, b.Y - b.Size));
                    break;
                case Kind.Splash: // a ring that opens, and two drops that jump up
                    var open = b.Age / b.Life;
                    var paint = Faded(b.Colour, 1 - open);
                    c.DrawEllipse(null, PenFor(paint, 1), new Point(b.X, b.Y - 0.5), b.Size * (0.3 + open), 1.6 * open);
                    foreach (var way in new[] { -1, 1 }) c.DrawEllipse(Figures.Paint(paint), null, new Point(b.X + way * b.Size * open * 1.1, b.Y - 14 * open * (1 - open) * 2), 1.1, 1.1);
                    break;
                case Kind.Rocket:
                    c.DrawLine(PenFor(Faded(b.Colour, 0.8), 2), at, new Point(b.X - b.SpeedX * 0.04, b.Y + 13));
                    break;
                case Kind.Spark:
                    var left = 1 - b.Age / b.Life;
                    c.DrawLine(PenFor(Faded(b.Colour, fade * left), b.Size), at, new Point(b.X - b.SpeedX * 0.07, b.Y - b.SpeedY * 0.07));
                    break;
                case Kind.Glow:
                    var light = Math.Sin(Math.PI * Math.Min(1, b.Age / b.Life)) * fade;
                    Star(c, at, b.Size * (0.8 + light), Faded(b.Colour, light));
                    break;
                case Kind.Petal:
                    c.PushTransform(new MatrixTransform(Tumble(b)));
                    c.DrawEllipse(Figures.Paint(Faded(b.Colour, fade)), null, new Point(), b.Size, b.Size * 0.62);
                    c.Pop();
                    break;
                case Kind.Confetti:
                    c.PushTransform(new MatrixTransform(Tumble(b)));
                    c.DrawRectangle(Figures.Paint(Faded(b.Colour, fade)), null, new Rect(-b.Size / 2, -b.Size * 0.8, b.Size, b.Size * 1.6));
                    c.Pop();
                    break;
                case Kind.Balloon:
                    c.DrawGeometry(null, PenFor(Faded(0xC9CDD6, fade * 0.8), 1), Thread(b, Math.Sin(_time * 1.6 + b.Turn) * 3));
                    c.DrawEllipse(Figures.Paint(Faded(b.Colour, fade * 0.95)), null, at, b.Size, b.Size * 1.2);
                    c.DrawEllipse(Figures.Paint(Faded(0xFFFFFF, fade * 0.5)), null, new Point(b.X - b.Size * 0.35, b.Y - b.Size * 0.5), b.Size * 0.2, b.Size * 0.32);
                    break;
                case Kind.Bat:
                    DrawBat(c, b, fade);
                    break;
            }
        }
    }

    private static Geometry Thread(Bit b, double swing)
    {
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(new Point(b.X, b.Y + b.Size * 1.2), false, false);
            g.QuadraticBezierTo(new Point(b.X + swing, b.Y + b.Size * 1.9), new Point(b.X - swing * 0.6, b.Y + b.Size * 2.7), true, true);
        }
        line.Freeze();
        return line;
    }

    /// <summary>Turns, and shows its narrow side now and then.</summary>
    private Matrix Tumble(Bit b)
    {
        var m = Matrix.Identity;
        m.Scale(0.35 + 0.65 * Math.Abs(Math.Sin(_time * 2.6 + b.Turn)), 1);
        m.Rotate((_time * 70 + b.Turn * 57) % 360);
        m.Translate(b.X, b.Y);
        return m;
    }

    private static readonly Dictionary<(uint, double), Pen> Pens = [];

    private static Pen PenFor(uint argb, double width)
    {
        if (Pens.TryGetValue((argb, width), out var known)) return known;
        var pen = new Pen(Figures.Paint(argb), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return Pens[(argb, width)] = pen;
    }

    private static readonly Geometry StarShape = Frozen("M0,-1 Q0.12,-0.12 1,0 Q0.12,0.12 0,1 Q-0.12,0.12 -1,0 Q-0.12,-0.12 0,-1 Z");
    private static readonly Geometry WingShape = Frozen("M0,-0.1 Q-0.35,-0.7 -1.25,-0.45 Q-0.95,-0.2 -0.98,0.12 Q-0.7,-0.05 -0.55,0.25 Q-0.3,0.05 0,0.4 Z");
    private static Geometry Frozen(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }

    private static void Shape(DrawingContext c, Geometry shape, uint argb, double x, double y, double wide, double high)
    {
        c.PushTransform(new MatrixTransform(wide, 0, 0, high, x, y));
        c.DrawGeometry(Figures.Paint(argb), null, shape);
        c.Pop();
    }

    private static void Star(DrawingContext c, Point at, double size, uint argb) => Shape(c, StarShape, argb, at.X, at.Y, size * 1.7, size * 1.7);

    private void DrawBat(DrawingContext c, Bit b, double fade)
    {
        var colour = Faded(b.Colour, fade);
        var flap = 0.45 + 0.55 * Math.Abs(Math.Sin(_time * 9 + b.Turn));
        Shape(c, WingShape, colour, b.X, b.Y, b.Size, b.Size * flap);
        Shape(c, WingShape, colour, b.X, b.Y, -b.Size, b.Size * flap);
        c.DrawEllipse(Figures.Paint(colour), null, new Point(b.X, b.Y), b.Size * 0.24, b.Size * 0.36);
        foreach (var s in new[] { -1, 1 }) c.DrawEllipse(Figures.Paint(Faded(0xFFD54A, fade)), null, new Point(b.X + s * b.Size * 0.1, b.Y - b.Size * 0.12), 0.9, 0.9);
    }

    private void DrawSnow(DrawingContext c)
    {
        if (_dock.Side != Side.Bottom) return;
        var cap = new StreamGeometry();
        double from = _dock.BarLeft + _dock.Icon * 0.18, to = _dock.BarRight - _dock.Icon * 0.18;
        double Height(int i) { var ends = Math.Min(1, Math.Min(i, Water.Count - 1 - i) / 4.0); return _snow[i] * Math.Sin(ends * Math.PI / 2); }
        double X(int i) => from + (to - from) * i / (Water.Count - 1);
        using (var g = cap.Open())
        {
            g.BeginFigure(new Point(from, _dock.Surface(from) + 2), true, true);
            var curve = new List<Point>();
            for (var i = 0; i < Water.Count - 1; i++) // bends through the middle of each pair, so that it looks soft
            {
                var (a, b) = (new Point(X(i), _dock.Surface(X(i)) - Height(i)), new Point(X(i + 1), _dock.Surface(X(i + 1)) - Height(i + 1)));
                curve.Add(a);
                curve.Add(new((a.X + b.X) / 2, (a.Y + b.Y) / 2));
            }
            g.PolyQuadraticBezierTo(curve, true, true);
            g.LineTo(new Point(to, _dock.Surface(to) + 2), true, true);
            for (var i = Water.Count - 1; i >= 0; i -= 4) g.LineTo(new Point(X(i), _dock.Surface(X(i)) + 2), true, true);
        }
        cap.Freeze();
        c.DrawGeometry(Figures.Paint(0xFFF7FBFF), PenFor(0x50A9C0E0, 1), cap);
    }

    /// <summary>Lights, lanterns and lamps along the inner edge.</summary>
    private void DrawAlong(DrawingContext c, Theme theme)
    {
        if (theme == FluidDock.Theme.Rain) return;
        var u = Unit;
        double left = _dock.BarLeft + _dock.Icon * 0.45, right = _dock.BarRight - _dock.Icon * 0.45, length = right - left;
        if (length < 60) return;
        var bottom = _dock.Side == Side.Bottom;

        if (theme is FluidDock.Theme.Deepavali or FluidDock.Theme.Halloween || (theme == FluidDock.Theme.HariRaya && bottom))
        {
            // These stand on the edge
            var gap = _dock.Icon * (theme == FluidDock.Theme.Halloween ? 3.4 : 1.9);
            var many = Math.Max(2, (int)(length / gap));
            for (var i = 0; i <= many; i++)
            {
                var x = left + length * i / many;
                var at = bottom ? new Point(x, _dock.Surface(x)) : _dock.ToView(new(x, _dock.InnerEdge - 11 * u));
                if (!bottom) at.Y += 7 * u;
                if (theme == FluidDock.Theme.Halloween) Pumpkin(c, at, u, i); else Lamp(c, at, u, i, theme == FluidDock.Theme.HariRaya);
            }
            if (theme != FluidDock.Theme.HariRaya) return;
        }

        if (theme == FluidDock.Theme.Christmas)
        {
            var many = Math.Max(4, (int)(length / (_dock.Icon * 0.62)));
            uint[] colours = [0xFF5A5F, 0xFFD166, 0x5AD67D, 0x5AB8FF];
            var before = new Point();
            for (var i = 0; i <= many; i++)
            {
                var x = left + length * i / many;
                var deep = (bottom ? _dock.Surface(x) - 13 * u : _dock.InnerEdge - 7 * u) + Math.Sin(i * Math.PI / 2) * 3 * u;
                var at = _dock.ToView(new(x, deep));
                if (i > 0) c.DrawLine(PenFor(0xB0406A4F, 1.2), before, at);
                before = at;
            }
            for (var i = 0; i <= many; i++)
            {
                var x = left + length * i / many;
                var deep = (bottom ? _dock.Surface(x) - 13 * u : _dock.InnerEdge - 7 * u) + Math.Sin(i * Math.PI / 2) * 3 * u;
                var at = _dock.ToView(new(x, deep)) + new Vector(0, 3 * u);
                var colour = colours[i % 4];
                var light = 0.45 + 0.55 * Math.Pow(0.5 + 0.5 * Math.Sin(_time * 2.1 + i * 1.7), 2);
                c.DrawEllipse(Figures.Paint(Faded(colour, light * 0.28)), null, at, 7.5 * u, 7.5 * u);
                c.DrawEllipse(Figures.Paint(Faded(colour, 0.55 + light * 0.45)), null, at, 2.7 * u, 3.6 * u);
                c.DrawEllipse(Figures.Paint(Faded(0xFFFFFF, light * 0.85)), null, at + new Vector(-0.7 * u, -1 * u), 0.9 * u, 1.2 * u);
            }
            return;
        }

        // The rest hangs from a string: over the bar when the dock is at the bottom, and from its edge everywhere else.
        var each = theme == FluidDock.Theme.Merdeka || theme == FluidDock.Theme.NewYear ? 0.72 : 1.75;
        var hung = Math.Max(3, (int)(length / (_dock.Icon * each)));
        var words = "";
        if (theme == FluidDock.Theme.Birthday)
        {
            // As much of it as fits with letters that can be read
            var name = Names.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
            words = new[] { $"HAPPY BIRTHDAY {name}".Trim(), name, "HAPPY BIRTHDAY" }.FirstOrDefault(w => w.Length > 0 && w.Length * 15 * u <= length) ?? "";
            hung = words.Length;
            if (hung == 0) return;
        }
        double Deep(double share)
        {
            if (!bottom) return _dock.InnerEdge - 1;
            var sag = 4 * share * (1 - share);
            return _dock.InnerEdge - _dock.Icon * (1.75 - 0.42 * sag);
        }
        double Share(int i) => words.Length > 0 ? 0.5 + (i + 0.5 - hung / 2.0) * Math.Min(1.0 / hung, 24 * u / length) : (i + 0.5) / hung; // letters stay together
        Point Hook(double share) => _dock.ToView(new(left + length * share, Deep(share)));
        if (bottom)
        {
            foreach (var end in new[] { 0.0, 1.0 }) c.DrawLine(PenFor(0xE08A6A48, 2.4 * u), Hook(end) - new Vector(0, 4 * u), new Point(left + length * end, _dock.Surface(left + length * end) + 1));
            for (var i = 0; i < 24; i++) c.DrawLine(PenFor(0xC0B08A5A, 1.2), Hook(i / 24.0), Hook((i + 1) / 24.0));
        }
        for (var i = 0; i < hung; i++)
        {
            var at = Hook(Share(i));
            var swing = Math.Sin(_time * 1.6 + i * 0.9) * 7 + (_dock.MouseAlong is { } m && Math.Abs(left + length * Share(i) - m) < _dock.Icon ? Math.Sin(_time * 7) * 7 : 0);
            c.PushTransform(new TranslateTransform(at.X, at.Y));
            c.PushTransform(new RotateTransform(swing));
            c.PushTransform(new ScaleTransform(u, u));
            switch (theme)
            {
                case FluidDock.Theme.ChineseNewYear: Lantern(c, i); break;
                case FluidDock.Theme.HariRaya: Ketupat(c, i); break;
                case FluidDock.Theme.Birthday: if (words[i] != ' ') Letter(c, words[i], i); break;
                default: Bunting(c, theme == FluidDock.Theme.Merdeka ? new uint[] { 0xE2323A, 0xFFFFFF, 0x2F5FD0, 0xFFD21F }[i % 4] : new uint[] { 0xFFD54A, 0xFF6B8B, 0x64D2FF, 0xB58CFF, 0x7DF0A0 }[i % 5]); break;
            }
            c.Pop(); c.Pop(); c.Pop();
        }
    }

    private static readonly Geometry Flag = Frozen("M-7,0 L7,0 L0,13 Z"), Flame = Frozen("M0,-9 C4,-4 4.6,0 0,2 C-4.6,0 -4,-4 0,-9 Z"),
        Bowl = Frozen("M-10,-7 Q0,-3.5 10,-7 Q8,1 0,1 Q-8,1 -10,-7 Z"), Diamond = Frozen("M0,5 L10,15 L0,25 L-10,15 Z");

    private static readonly Dictionary<char, Geometry> Letters = [];
    private static readonly Geometry Pennant = Frozen("M-10,0 L10,0 L10,19 L0,24 L-10,19 Z");

    private static void Letter(DrawingContext c, char letter, int i)
    {
        if (!Letters.TryGetValue(letter, out var shape))
        {
            var text = new FormattedText(letter.ToString(), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 14, Brushes.White, 1);
            shape = text.BuildGeometry(new Point(-text.Width / 2, 10.5 - text.Height / 2));
            shape.Freeze();
            Letters[letter] = shape;
        }
        uint[] colours = [0xFFE8577A, 0xFFE39A1C, 0xFF2F9FD8, 0xFF8C62E0, 0xFF2FAE6B];
        c.DrawGeometry(Figures.Paint(colours[i % 5]), PenFor(0x30000000, 0.6), Pennant);
        c.DrawGeometry(Brushes.White, null, shape);
    }

    private static void Bunting(DrawingContext c, uint colour) => c.DrawGeometry(Figures.Paint(0xFF000000 | colour), PenFor(0x30000000, 0.6), Flag);

    private void Lantern(DrawingContext c, int i)
    {
        var light = 0.75 + 0.25 * Math.Sin(_time * 2 + i * 2);
        c.DrawLine(PenFor(0xFFD9A62E, 1), new(), new(0, 5));
        c.DrawEllipse(Figures.Paint(Faded(0xFF5A3C, 0.22 * light)), null, new(0, 14), 17, 15);
        c.DrawEllipse(Figures.Paint(0xFFDD2A2A), null, new(0, 14), 11, 9);
        c.DrawEllipse(Figures.Paint(Faded(0xFF7A4A, light)), null, new(0, 14), 6.5, 8.6);
        c.DrawEllipse(Figures.Paint(Faded(0xFFC46A, light * 0.9)), null, new(0, 14), 2.6, 8);
        c.DrawRectangle(Figures.Paint(0xFFE6B437), null, new Rect(-5, 4, 10, 2.4));
        c.DrawRectangle(Figures.Paint(0xFFE6B437), null, new Rect(-5, 21.8, 10, 2.4));
        for (var k = -1; k <= 1; k++) c.DrawLine(PenFor(0xFFE6B437, 1), new(k * 2, 24), new(k * 2.6, 31));
    }

    private static void Ketupat(DrawingContext c, int i)
    {
        c.DrawLine(PenFor(0xFFB9A24A, 1), new(), new(0, 6));
        foreach (var k in new[] { -1, 1 }) c.DrawLine(PenFor(0xFF9CCB4E, 1.6), new(0, 24), new(k * 4, 34));
        c.DrawGeometry(Figures.Paint(i % 2 == 0 ? 0xFF3FA34D : 0xFFE0B83A), null, Diamond);
        // Woven leaves
        c.PushTransform(new MatrixTransform(0.7071, 0.7071, -0.7071, 0.7071, 0, 5));
        for (var y = 0; y < 4; y++) for (var x = 0; x < 4; x++) if ((x + y) % 2 == 0) c.DrawRectangle(Figures.Paint(i % 2 == 0 ? 0xFF8FD460 : 0xFFF7E08A), null, new Rect(x * 3.5 + 0.1, y * 3.5 + 0.1, 3.3, 3.3));
        c.Pop();
    }

    private void Fire(DrawingContext c, double x, double y, double size, int i)
    {
        var flicker = 1 + 0.12 * Math.Sin(_time * 11 + i * 2.3) + 0.07 * Math.Sin(_time * 17 + i);
        c.DrawEllipse(Figures.Paint(Faded(0xFFB347, 0.16 * flicker)), null, new Point(x, y - 4 * size), 13 * size, 13 * size);
        c.DrawEllipse(Figures.Paint(Faded(0xFFC766, 0.25 * flicker)), null, new Point(x, y - 4 * size), 7.5 * size, 8 * size);
        Shape(c, Flame, 0xFFFF9A1F, x, y, size, size * flicker);
        Shape(c, Flame, 0xFFFFF0A8, x, y, size * 0.5, size * 0.6 * flicker);
    }

    private void Lamp(DrawingContext c, Point at, double u, int i, bool pelita)
    {
        if (pelita) // an oil lamp on a bamboo stick
        {
            c.DrawLine(PenFor(0xFFC9A25A, 3.4 * u), at, at - new Vector(0, 11 * u));
            c.DrawLine(PenFor(0xFF8F6B33, 1), at - new Vector(1.7 * u, 6 * u), at - new Vector(-1.7 * u, 6 * u));
            Fire(c, at.X, at.Y - 13 * u, 0.85 * u, i);
            return;
        }
        Fire(c, at.X, at.Y - 7 * u, 0.95 * u, i);
        Shape(c, Bowl, 0xFFB5532A, at.X, at.Y, u, u);
        for (var k = -1; k <= 1; k++) c.DrawEllipse(Figures.Paint(0xFFFFD36B), null, new Point(at.X + k * 4 * u, at.Y - 2.6 * u), 1.1 * u, 1.1 * u);
    }

    private void Pumpkin(DrawingContext c, Point at, double u, int i)
    {
        c.PushTransform(new MatrixTransform(u, 0, 0, u, at.X, at.Y));
        var light = 0.7 + 0.3 * Math.Sin(_time * 7 + i * 3);
        c.DrawLine(PenFor(0xFF4C7A34, 2.6), new(0, -15), new(2, -19));
        c.DrawEllipse(Figures.Paint(0xFFE06A16), null, new(-6, -8), 6.5, 8);
        c.DrawEllipse(Figures.Paint(0xFFE06A16), null, new(6, -8), 6.5, 8);
        c.DrawEllipse(Figures.Paint(0xFFF58322), null, new(0, -8), 6.5, 8.5);
        var glow = Figures.Paint(Faded(0xFFE36A, light));
        c.DrawGeometry(glow, null, Eyes);
        c.DrawGeometry(glow, null, Grin);
        c.Pop();
    }

    private static readonly Geometry Eyes = Frozen("M-7,-9 L-4.4,-13 L-2,-9 Z M7,-9 L4.4,-13 L2,-9 Z"), Grin = Frozen("M-7,-6 L-4,-5 L-2,-6.4 L0,-5 L2,-6.4 L4,-5 L7,-6 Q4,-1.4 0,-1.4 Q-4,-1.4 -7,-6 Z");

    private void DrawFigures(DrawingContext c, Theme theme)
    {
        var size = 0.0088 * 100 * Unit * 0.5 * (theme == FluidDock.Theme.Deepavali ? 0.85 : 1);
        var figure = FigureOf(theme);
        void At(Figure f, double x, double y, double angle, Pose pose, double scale = 1)
        {
            var m = Matrix.Identity;
            m.Scale(size * scale, size * scale);
            m.Rotate(angle);
            m.Translate(x, y);
            c.PushTransform(new MatrixTransform(m));
            Figures.Draw(c, f, pose);
            c.Pop();
        }

        switch (_dock.Side)
        {
            case Side.Bottom when !double.IsNaN(_walker.X):
                if (theme == FluidDock.Theme.Christmas)
                {
                    var x = _dock.BarLeft + 30 * Unit;
                    At(Figure.Snowman, x, _dock.Ground(x) + 1, 0, new(_time + 1.3, 0, Math.Sin(_time * 0.7) * 0.8, _dock.MouseAlong is { } m && Math.Abs(m - x) < _dock.Icon * 1.9, 0), 0.95);
                }
                At(figure, _walker.X, _walker.Y + 1, 0, new(_time, _walker.Step, _walker.Look, _walker.Greets, _walker.Squash));
                break;
            case Side.Left or Side.Right: // sits on the upper end
                var top = _dock.ToView(new(_dock.BarLeft, (_dock.InnerEdge + _dock.OuterEdge) / 2));
                At(figure, top.X, top.Y + 1, 0, new(_time, 0, Math.Sin(_time * 0.8) * 0.8, _dock.MouseAlong is { } along && along < _dock.BarLeft + _dock.Icon * 2.2, 0));
                break;
            case Side.Top: // on a swing below the bar
                var from = _dock.ToView(new(Along(0.72), _dock.InnerEdge));
                var angle = Math.Sin(_time * 1.5) * (_dock.MouseAlong is null ? 9 : 17);
                c.PushTransform(new RotateTransform(angle, from.X, from.Y));
                var seat = from.Y + 74 * Unit;
                foreach (var s in new[] { -1, 1 }) c.DrawLine(PenFor(0xE0B08A5A, 1.4), new(from.X + s * 17 * Unit, from.Y), new(from.X + s * 17 * Unit, seat));
                c.DrawRoundedRectangle(Figures.Paint(0xFF9A6B3F), null, new Rect(from.X - 21 * Unit, seat, 42 * Unit, 4 * Unit), 2, 2);
                At(figure, from.X, seat + 1, 0, new(_time, 0, Math.Sin(_time * 1.5), _dock.MouseAlong is not null, 0));
                c.Pop();
                break;
        }
    }
}
