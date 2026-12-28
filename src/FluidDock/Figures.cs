using System.Windows;
using System.Windows.Media;

namespace FluidDock;

public enum Figure { Penguin, Snowman, PartyCat, Lion, RayaCat, Peacock, Tiger, Ghost, Frog, Bear }

/// <summary>What a figure is doing. Look is where it looks: -1 left, 1 right.</summary>
public readonly record struct Pose(double Time, double Step, double Look, bool Greets, double Squash);

/// <summary>
/// The little characters, drawn from simple shapes: about 100 units high, standing on (0, 0). All of them are our own.
/// </summary>
public static class Figures
{
    private static readonly Dictionary<string, Geometry> Paths = [];
    private static readonly Dictionary<uint, Brush> Brushes_ = [];

    public static Brush Paint(uint argb)
    {
        if (Brushes_.TryGetValue(argb, out var known)) return known;
        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        return Brushes_[argb] = brush;
    }

    private static Brush C(uint rgb) => Paint(0xFF000000 | rgb);

    private static Pen Line(uint rgb, double width)
    {
        var pen = new Pen(C(rgb), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    private static Geometry G(string path)
    {
        if (Paths.TryGetValue(path, out var known)) return known;
        var shape = Geometry.Parse(path);
        shape.Freeze();
        return Paths[path] = shape;
    }

    // Short names, because a figure is a long list of shapes.
    private static void E(DrawingContext c, uint rgb, double x, double y, double rx, double ry) => c.DrawEllipse(C(rgb), null, new Point(x, y), rx, ry);
    private static void P(DrawingContext c, uint rgb, string path) => c.DrawGeometry(C(rgb), null, G(path));
    private static void L(DrawingContext c, uint rgb, double width, string path) => c.DrawGeometry(null, Line(rgb, width), G(path));
    private static void R(DrawingContext c, uint rgb, double x, double y, double w, double h, double r) => c.DrawRoundedRectangle(C(rgb), null, new Rect(x, y, w, h), r, r);

    private static void Turned(DrawingContext c, double angle, double x, double y, Action draw)
    {
        c.PushTransform(new RotateTransform(angle, x, y));
        draw();
        c.Pop();
    }

    public static void Draw(DrawingContext c, Figure figure, Pose p)
    {
        c.PushTransform(new ScaleTransform(1 + p.Squash, 1 - p.Squash));
        if (p.Step != 0) c.PushTransform(new RotateTransform(Math.Sin(p.Step) * 4)); // waddles
        switch (figure)
        {
            case Figure.Penguin: Penguin(c, p); break;
            case Figure.Snowman: Snowman(c, p); break;
            case Figure.PartyCat: Cat(c, p, 0xF2A65A, 0xFFE3C2, 0xD9823B); PartyHat(c); break;
            case Figure.RayaCat: Cat(c, p, 0xB9BEC9, 0xF4F5F8, 0x8F96A6, dressed: true); Songkok(c); break;
            case Figure.Tiger: Flag(c, p); Cat(c, p, 0xF7931E, 0xFFF3DF, 0x33241C, stripes: true); break;
            case Figure.Lion: Lion(c, p); break;
            case Figure.Peacock: Peacock(c, p); break;
            case Figure.Ghost: Ghost(c, p); break;
            case Figure.Frog: Frog(c, p); break;
            case Figure.Bear: Bear(c, p); break;
        }
        if (p.Step != 0) c.Pop();
        c.Pop();
    }

    /// <summary>Two eyes that blink and look around.</summary>
    private static void Eyes(DrawingContext c, Pose p, double x, double y, double r, uint rgb = 0x20222B)
    {
        foreach (var side in new[] { -1, 1 })
        {
            var at = side * x + p.Look * r * 0.45;
            if (p.Time % 3.9 < 0.13) { c.DrawLine(Line(rgb, r * 0.5), new Point(at - r * 0.8, y), new Point(at + r * 0.8, y)); continue; }
            E(c, rgb, at, y, r, r * 1.15);
            E(c, 0xFFFFFF, at + r * 0.32, y - r * 0.42, r * 0.36, r * 0.36);
        }
    }

    private static double Lift(Pose p, int side) => p.Step == 0 ? 0 : Math.Max(0, Math.Sin(p.Step) * side) * 6;
    private static double Wave(Pose p) => p.Greets ? -115 + Math.Sin(p.Time * 14) * 18 : 0;

    private static void Penguin(DrawingContext c, Pose p)
    {
        foreach (var s in new[] { -1, 1 }) E(c, 0xF59A23, s * 13, -4 - Lift(p, s), 12, 5);
        Turned(c, 16, -26, -52, () => E(c, 0x232B45, -30, -38, 7, 19));
        Turned(c, -16 + Wave(p), 26, -52, () => E(c, 0x232B45, 30, -38, 7, 19));
        E(c, 0x2C3657, 0, -42, 30, 40);
        E(c, 0xF7F9FF, 0, -32, 21, 28);
        E(c, 0xF7F9FF, -9, -60, 11.5, 12.5);
        E(c, 0xF7F9FF, 9, -60, 11.5, 12.5);
        Eyes(c, p, 9.5, -61, 4);
        E(c, 0xFFB9BC, -16.5, -52, 4.5, 3);
        E(c, 0xFFB9BC, 16.5, -52, 4.5, 3);
        P(c, 0xF59A23, "M-7,-54 Q0,-60 7,-54 Q0,-45 -7,-54 Z");
        P(c, 0xC92A35, "M12,-44 L23,-45 L25,-24 L14,-23 Z");
        R(c, 0xE23B46, -25, -48, 50, 9, 4.5);
        Hat(c, p);
    }

    private static void Hat(DrawingContext c, Pose p)
    {
        var tip = Math.Sin(p.Time * 2.2) * 2;
        P(c, 0xE23B46, "M-23,-75 C-20,-98 -4,-109 10,-106 C24,-104 32,-94 33,-84 C26,-90 20,-91 17,-89 L23,-75 Z");
        E(c, 0xFFFFFF, 33 + tip, -82, 6.5, 6.5);
        R(c, 0xFFFFFF, -26, -81, 52, 10, 5);
    }

    private static void Snowman(DrawingContext c, Pose p)
    {
        L(c, 0x7A5236, 3, "M-20,-40 L-38,-54 M-32,-49 L-38,-46");
        Turned(c, p.Greets ? Math.Sin(p.Time * 12) * 16 : 0, 20, -40, () => L(c, 0x7A5236, 3, "M20,-40 L38,-54 M32,-49 L39,-47"));
        E(c, 0xD6E4F7, 0, -22, 27, 23);
        E(c, 0xF6FAFF, -1.5, -24, 25, 21);
        E(c, 0xD6E4F7, 0, -58, 19.5, 18.5);
        E(c, 0xF6FAFF, -1, -59.5, 18, 17);
        for (var i = 0; i < 3; i++) E(c, 0x39415A, 0, -33 + i * 9, 2.1, 2.1);
        Eyes(c, p, 7, -63, 2.9);
        P(c, 0xF08A24, "M-1,-59 L16,-55 L-1,-53 Z");
        L(c, 0x39415A, 1.8, "M-7,-50 Q0,-45 6,-49");
        P(c, 0x1F7D4C, "M-13,-43 L-4,-43 L-6,-26 L-14,-27 Z");
        R(c, 0x2A9D62, -17, -46, 34, 8, 4);
        R(c, 0x2B3045, -13, -98, 26, 26, 3);
        R(c, 0xE23B46, -13, -82, 26, 6, 0);
        R(c, 0x2B3045, -21, -77, 42, 5, 2.5);
    }

    private static void Cat(DrawingContext c, Pose p, uint fur, uint light, uint dark, bool stripes = false, bool dressed = false)
    {
        Turned(c, Math.Sin(p.Time * 2.4) * 10, 16, -14, () =>
        {
            L(c, fur, 9, "M16,-12 C36,-10 38,-28 32,-42");
            if (stripes) L(c, dark, 9, "M36.5,-24 L36.6,-27 M34.5,-35 L33.5,-38");
        });
        foreach (var s in new[] { -1, 1 }) E(c, stripes ? light : fur, s * 12, -4 - Lift(p, s), 9, 5.5);
        E(c, dressed ? 0x138A6A : fur, 0, -23, 21, 21);
        if (dressed)
        {
            P(c, 0xD7A636, "M-20.5,-20 Q0,-13 20.5,-20 L19,-9 Q0,-1 -19,-9 Z"); // sampin
            L(c, 0xF5D67B, 1.4, "M-19.5,-15 Q0,-8 19.5,-15 M-10,-17 L-6,-5 M2,-15 L6,-4 M12,-16 L15,-7");
            E(c, 0xF5D67B, 0, -32, 1.6, 1.6);
            E(c, 0xF5D67B, 0, -26, 1.6, 1.6);
        }
        else E(c, light, 0, -20, 13, 15);
        Turned(c, 14, -18, -34, () => E(c, dressed ? 0x138A6A : fur, -20, -24, 6, 12));
        Turned(c, -14 + Wave(p) * 0.95, 17, -33, () => { E(c, dressed ? 0x138A6A : fur, 20, -24, 6, 12); if (dressed) E(c, fur, 20.5, -14, 5.5, 5); });
        if (dressed) E(c, fur, -22, -14, 5.5, 5);

        // Head
        P(c, fur, "M-28,-66 Q-32,-88 -25,-94 Q-14,-90 -7,-80 Z M28,-66 Q32,-88 25,-94 Q14,-90 7,-80 Z");
        P(c, 0xF7A9A8, "M-24,-74 Q-26,-85 -23,-88 Q-17,-85 -13,-79 Z M24,-74 Q26,-85 23,-88 Q17,-85 13,-79 Z");
        E(c, fur, 0, -60, 30, 24);
        if (stripes) L(c, dark, 3.4, "M0,-83 L0,-75 M-9,-82 L-7,-75.5 M9,-82 L7,-75.5 M-29,-62 L-22,-61 M-28,-54 L-22,-55 M29,-62 L22,-61 M28,-54 L22,-55");
        else L(c, dark, 2.6, "M0,-83 L0,-77 M-7,-82 L-5.5,-77 M7,-82 L5.5,-77");
        E(c, light, -6, -51, 9.5, 7.5);
        E(c, light, 6, -51, 9.5, 7.5);
        Eyes(c, p, 13.5, -62, 4.6);
        E(c, 0xFFA8A0, -21, -53, 4.5, 2.8);
        E(c, 0xFFA8A0, 21, -53, 4.5, 2.8);
        P(c, 0xE36F78, "M-3.5,-57 Q0,-58.5 3.5,-57 Q2,-53 0,-53 Q-2,-53 -3.5,-57 Z");
        L(c, 0x4A3530, 1.5, p.Greets ? "M-5,-50 Q0,-42 5,-50 Z" : "M0,-53 Q-1,-48 -6,-49 M0,-53 Q1,-48 6,-49");
        L(c, 0xFFFFFF, 1, "M-20,-50 L-33,-52 M-20,-47 L-32,-45 M20,-50 L33,-52 M20,-47 L32,-45");
    }

    private static void PartyHat(DrawingContext c)
    {
        P(c, 0x7C5CFA, "M-13,-79 L1,-112 L14,-79 Q0,-74 -13,-79 Z");
        P(c, 0xFFD54A, "M-9,-89 L-5.6,-97 L9.4,-91 L13,-82 Z");
        E(c, 0xFF6B8B, 1, -112, 5, 5);
    }

    private static void Songkok(DrawingContext c)
    {
        P(c, 0x16181F, "M-20,-76 L-17,-97 Q0,-102 17,-97 L20,-76 Q0,-83 -20,-76 Z");
        P(c, 0x343845, "M-17,-97 Q0,-102 17,-97 Q0,-92 -17,-97 Z");
    }

    private static void Flag(DrawingContext c, Pose p)
    {
        // The Jalur Gemilang, very small: fewer stripes than the real one, which would turn to grey at this size.
        Turned(c, 6 + Math.Sin(p.Time * 3) * 4, 24, -20, () =>
        {
            L(c, 0xC8A46A, 2.6, "M25,-14 L25,-92");
            for (var i = 0; i < 6; i++) R(c, i % 2 == 0 ? 0xD8232Au : 0xFFFFFFu, 26, -91 + i * 4.6, 42, 4.7, 0);
            R(c, 0x1B3C8C, 26, -91, 21, 14, 0);
            E(c, 0xFFD400, 34, -84, 5, 5);
            E(c, 0x1B3C8C, 36, -84, 4.3, 4.3);
            E(c, 0xFFD400, 41, -84, 2.6, 2.6);
        });
    }

    private static void Lion(DrawingContext c, Pose p)
    {
        foreach (var s in new[] { -1, 1 })
        {
            R(c, 0xF6B21B, s * 13 - 8, -20 - Lift(p, s), 16, 17, 6);
            E(c, 0xFFF4DC, s * 13, -14 - Lift(p, s), 10, 4);
            E(c, 0x2B2B33, s * 13, -3.5 - Lift(p, s), 10, 4.5);
        }
        P(c, 0xD9252F, "M-26,-44 Q-34,-20 -24,-14 L24,-14 Q34,-20 26,-44 Z");
        L(c, 0xFFD54A, 3, "M-26,-18 Q-20,-12 -13,-18 Q-7,-12 0,-18 Q7,-12 13,-18 Q20,-12 26,-18");
        // Fur around the head
        for (var i = 0; i < 16; i++) { var a = i * Math.PI / 8; E(c, 0xFFF4DC, Math.Cos(a) * 34, -62 + Math.Sin(a) * 28, 8.5, 8.5); }
        E(c, 0xE23A33, 0, -62, 34, 28);
        var open = p.Greets ? 8 + Math.Sin(p.Time * 13) * 5 : 3 + Math.Sin(p.Time * 2.4) * 2;
        E(c, 0x5E0F14, 0, -46, 20, 4 + open);
        E(c, 0xFF8E9A, 0, -43 + open * 0.4, 10, 2 + open * 0.45);
        P(c, 0xFFD54A, "M-24,-50 Q0,-60 24,-50 Q12,-44 0,-47 Q-12,-44 -24,-50 Z");
        E(c, 0x35B36B, 0, -58, 7, 5);
        foreach (var s in new[] { -1, 1 })
        {
            E(c, 0xFFD54A, s * 16, -70, 12, 11);
            E(c, 0xFFFFFF, s * 16, -69, 9, 8.5);
            E(c, 0xFFF4DC, s * 17, -81, 11, 3.5);
            Turned(c, s * (10 + Math.Sin(p.Time * 6) * 5), s * 30, -80, () => { E(c, 0xF6B21B, s * 34, -84, 7, 5); E(c, 0xE23A33, s * 34, -84, 4, 2.6); });
        }
        Eyes(c, p with { Time = p.Time + 1 }, 16, -69, 4.6);
        E(c, 0xFFD54A, 0, -84, 6.5, 6.5);
        E(c, 0xBFE9FF, 0, -84, 4, 4);
        E(c, 0x35B36B, 0, -96, 5, 6);
    }

    private static void Peacock(DrawingContext c, Pose p)
    {
        var fan = 0.86 + 0.14 * Math.Sin(p.Time * 1.3) + (p.Greets ? 0.12 : 0);
        for (var ring = 0; ring < 2; ring++)
            for (var i = 0; i < 9 - ring; i++)
            {
                var angle = (i - (8 - ring) / 2.0) * 19 * fan;
                double far = ring == 0 ? -88 : -70;
                Turned(c, angle, 0, -20, () =>
                {
                    L(c, 0x0E7F6B, 6, "M0,-22 L0,-60");
                    E(c, ring == 0 ? 0x17A17Fu : 0x22BD8Eu, 0, far, 9, 13);
                    E(c, 0xF2C230, 0, far - 2, 6, 7.5);
                    E(c, 0x1E5FD0, 0, far - 2, 4, 5);
                });
            }
        L(c, 0xE59A2E, 3, "M-6,-10 L-6,-1 L-12,-1 M6,-10 L6,-1 L12,-1");
        E(c, 0x1D5FD6, 0, -24, 17, 18);
        P(c, 0x2A77EE, "M-9,-28 Q-8,-52 -8,-60 L8,-60 Q8,-52 9,-28 Z");
        E(c, 0x2A77EE, 0, -62, 13, 12);
        foreach (var a in new[] { -16, 0, 16 }) Turned(c, a, 0, -70, () => { L(c, 0x1D5FD6, 1.6, "M0,-72 L0,-84"); E(c, 0x35D0C0, 0, -86, 2.8, 2.8); });
        E(c, 0xEAF4FF, -6, -63, 5, 5.5);
        E(c, 0xEAF4FF, 6, -63, 5, 5.5);
        Eyes(c, p, 6, -63, 2.9);
        P(c, 0xF2A33A, "M-4,-58 Q0,-61 4,-58 L0,-50 Z");
        Turned(c, 10, -14, -26, () => E(c, 0x174CB0, -15, -22, 5, 11));
        Turned(c, -10 + Wave(p) * 0.6, 14, -28, () => E(c, 0x174CB0, 15, -22, 5, 11));
    }

    private static void Ghost(DrawingContext c, Pose p)
    {
        c.PushTransform(new TranslateTransform(0, -9 + Math.Sin(p.Time * 2.6) * 4)); // floats
        var sway = Math.Sin(p.Time * 5) * 2;
        P(c, 0xD9D6F2, "M-27,-46 C-27,-98 27,-98 27,-46 L29,-6 Q22,1 15,-6 Q8,1 0,-6 Q-8,1 -15,-6 Q-22,1 -29,-6 Z");
        P(c, 0xFAF9FF, "M-27,-46 C-27,-98 22,-98 23,-46 L25,-8 Q18,-1 12,-8 Q5,-1 -2,-8 Q-9,-1 -16,-8 Q-23,-1 -29,-8 Z");
        E(c, 0xFAF9FF, -28, -38 + sway, 8, 6);
        Turned(c, p.Greets ? Math.Sin(p.Time * 14) * 20 - 25 : 0, 22, -38, () => E(c, 0xFAF9FF, 28, -38 - sway, 8, 6));
        Eyes(c, p, 9, -58, 5.2, 0x2A2440);
        E(c, 0xFFB5C8, -17, -48, 5, 3);
        E(c, 0xFFB5C8, 17, -48, 5, 3);
        E(c, 0x2A2440, p.Look * 2, -45, p.Greets ? 5 : 3.4, p.Greets ? 6 : 3.4);
        P(c, 0x5B3FA8, "M-18,-81 Q-2,-86 16,-80 L6,-108 Q2,-112 -1,-107 Z");
        E(c, 0x5B3FA8, -1, -80.5, 26, 5);
        P(c, 0xF08A24, "M-14,-86 Q0,-89 13,-85 L14.5,-81 Q0,-85 -16,-82 Z");
        c.Pop();
    }

    private static void Bear(DrawingContext c, Pose p)
    {
        foreach (var s in new[] { -1, 1 }) { E(c, 0xA9714B, s * 13, -5 - Lift(p, s), 10.5, 6.5); E(c, 0xE8C39E, s * 13, -4 - Lift(p, s), 6, 3.6); }
        E(c, 0xA9714B, 0, -25, 24, 23);
        E(c, 0xE8C39E, 0, -21, 15, 16);
        foreach (var s in new[] { -1, 1 }) { E(c, 0xA9714B, s * 21, -82, 9.5, 9.5); E(c, 0xE8A6A0, s * 21, -81, 5.5, 5.5); }
        E(c, 0xB67D55, 0, -63, 28, 24);
        E(c, 0xF1D4B4, 0, -54, 13, 10);
        Eyes(c, p, 12, -66, 4.2);
        E(c, 0xF5A3A0, -20, -56, 4.5, 3);
        E(c, 0xF5A3A0, 20, -56, 4.5, 3);
        E(c, 0x3B2A22, 0, -59, 4.4, 3.2);
        L(c, 0x3B2A22, 1.6, p.Greets ? "M-5,-52 Q0,-44 5,-52 Z" : "M0,-56 L0,-53 M-5,-52 Q0,-48 5,-52");
        P(c, 0x4FB4F2, "M-11,-84 L1,-108 L12,-83 Q0,-79 -11,-84 Z");
        E(c, 0xFFD54A, 1, -108, 4.4, 4.4);
        // The cake in its paws
        var up = p.Greets ? -5 + Math.Sin(p.Time * 9) * 3 : 0;
        c.PushTransform(new TranslateTransform(0, up));
        R(c, 0xF7F2EA, -23, -19, 46, 4, 2);
        R(c, 0xF4A6BE, -18, -36, 36, 17, 4);
        P(c, 0xFFF6F0, "M-18,-32 Q-18,-37 -13,-37 L13,-37 Q18,-37 18,-32 Q15,-26 12,-31 Q8,-24 4,-31 Q0,-25 -4,-31 Q-8,-24 -12,-31 Q-15,-26 -18,-32 Z");
        foreach (var x in new[] { -9, 0, 9 })
        {
            R(c, x == 0 ? 0xFFD54Au : 0x64D2FFu, x - 1.4, -45, 2.8, 9, 1);
            var flicker = 1 + 0.15 * Math.Sin(p.Time * 13 + x);
            E(c, 0xFF9A1F, x, -48.5, 2.3, 3.8 * flicker);
            E(c, 0xFFF0A8, x, -47.8, 1.1, 2 * flicker);
        }
        E(c, 0xA9714B, -22, -23, 6.5, 7.5);
        E(c, 0xA9714B, 22, -23, 6.5, 7.5);
        c.Pop();
    }

    private static void Frog(DrawingContext c, Pose p)
    {
        Turned(c, Math.Sin(p.Time * 1.8) * 4, 24, -26, () =>
        {
            L(c, 0x3E8E41, 3, "M24,-14 Q26,-60 6,-94");
            P(c, 0x4FB357, "M-42,-86 Q-30,-118 6,-116 Q42,-116 50,-84 Q38,-92 28,-85 Q17,-93 6,-85 Q-6,-93 -17,-85 Q-28,-93 -42,-86 Z");
            L(c, 0x7ED07F, 1.8, "M6,-114 L6,-90 M6,-112 Q-14,-106 -26,-92 M6,-112 Q26,-106 38,-91");
        });
        foreach (var s in new[] { -1, 1 }) { E(c, 0x57A93F, s * 21, -10, 11, 10); E(c, 0x8BD15E, s * 17, -4 - Lift(p, s), 12, 4.5); }
        E(c, 0x6BBF4B, 0, -24, 24, 22);
        E(c, 0xE4F7C6, 0, -18, 15, 15);
        E(c, 0x6BBF4B, 0, -46, 28, 19);
        foreach (var s in new[] { -1, 1 }) { E(c, 0x6BBF4B, s * 14, -62, 10.5, 10.5); E(c, 0xFFFFFF, s * 14, -62.5, 7.5, 7.5); }
        Eyes(c, p, 14, -62, 4.4);
        L(c, 0x2F6B2A, 2.2, p.Greets ? "M-14,-44 Q0,-28 14,-44 Z" : "M-14,-43 Q0,-34 14,-43");
        E(c, 0xFF9FA0, -20, -44, 5, 3);
        E(c, 0xFF9FA0, 20, -44, 5, 3);
        E(c, 0x57A93F, 22, -24, 5.5, 7);
        E(c, 0x57A93F, -20, -22, 5.5, 8);
    }
}
