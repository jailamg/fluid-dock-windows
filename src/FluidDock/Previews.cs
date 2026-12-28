using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace FluidDock;

/// <summary>Live pictures of the windows of an app, above its icon. Never takes the focus, so the app in front stays there.</summary>
public sealed class PreviewWindow : Sheet
{
    private const double PictureWidth = 208, PictureHeight = 126;
    private readonly List<(nint Thumb, FrameworkElement Place, Size Source)> _live = [];
    private readonly StackPanel _row = new();
    private readonly Action<OpenWindow> _choose;
    private Side _side;
    private Box _screen;
    private long _until;
    private bool _following;

    protected override bool TakesFocus => false;
    public Tile Tile { get; private set; } = null!;
    public nint Handle { get; private set; }

    public PreviewWindow(Look look, Action<OpenWindow> choose) : base(look, 18)
    {
        (_choose, Title) = (choose, "Window previews");
        Body.Child = _row;
        Closed += (_, _) => { Forget(); CompositionTarget.Rendering -= Follow; };
    }

    public void ShowFor(Tile tile, Point tip, Side side, Box screen)
    {
        var first = Tile is null;
        (Tile, _side, _screen) = (tile, side, screen);
        Handle = new WindowInteropHelper(this).EnsureHandle();
        Fill();
        if (first) ShowAt(tip, side, screen); else { MoveTo(tip, side, screen); Bounce(); }
        FollowFor(700);
    }

    /// <summary>Again, after a window has opened or closed.</summary>
    public void Refresh(Point tip) { Fill(); MoveTo(tip, _side, _screen); FollowFor(120); }

    private void Forget()
    {
        foreach (var (thumb, _, _) in _live) Native.ForgetThumbnail(thumb);
        _live.Clear();
    }

    private void Fill()
    {
        Forget();
        _row.Children.Clear();
        var upright = _side is Side.Left or Side.Right;
        _row.Orientation = upright ? Orientation.Vertical : Orientation.Horizontal;
        _row.Margin = new(7);
        var scale = Native.ScaleAt((_screen.Left + _screen.Right) / 2, (_screen.Top + _screen.Bottom) / 2);
        var room = ((upright ? _screen.Height : _screen.Width) / scale - 60) / (upright ? PictureHeight + 44 : PictureWidth + 16);
        var fits = Math.Max(1, (int)room);
        foreach (var window in Tile.Windows.Take(fits)) _row.Children.Add(Card(window));
        Body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        (Width, Height) = (Math.Ceiling(Body.DesiredSize.Width) + 2 * Edge, Math.Ceiling(Body.DesiredSize.Height) + 2 * Edge);
    }

    private FrameworkElement Card(OpenWindow window)
    {
        var title = new TextBlock { Text = window.Title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new(3, 0, 30, 0) };
        var close = new Button { Content = "\uE711", Width = 24, Height = 24, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Close", Focusable = false, Margin = new(0, 4, 5, 0) };
        close.SetResourceReference(StyleProperty, "IconButton");
        close.SetResourceReference(BackgroundProperty, "Soft");
        AutomationProperties.SetName(close, $"Close {window.Title}");
        close.Click += (_, _) => Native.AskToClose(window.Handle);

        // The icon shows when there is no picture, as for a window that is put away.
        var place = new Border { Width = PictureWidth, Height = PictureHeight, CornerRadius = new(8), Margin = new(0, 6, 0, 0) };
        place.SetResourceReference(Border.BackgroundProperty, "Raised");
        var member = Tile.Members.FirstOrDefault(m => m.Windows.Contains(window)) ?? Tile;
        if (member.Shown is { } icon) place.Child = new Image { Source = icon, Width = 44, Height = 44 };
        if (!Native.IsIconic(window.Handle) && Native.Thumbnail(Handle, window.Handle) is var (thumb, width, height))
        {
            if (width < 60 || height < 40) Native.ForgetThumbnail(thumb);
            else { _live.Add((thumb, place, new(width, height))); place.Child = null; }
        }

        var card = new Button { Content = new StackPanel { Width = PictureWidth, Children = { new Grid { Height = 22, Children = { title } }, place } }, Padding = new(8, 5, 8, 8), Focusable = false };
        card.SetResourceReference(StyleProperty, "FlatButton");
        card.SetResourceReference(ForegroundProperty, "Text");
        AutomationProperties.SetName(card, window.Title);
        card.Click += (_, _) => _choose(window);
        card.PreviewMouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) Native.AskToClose(window.Handle); };
        return new Grid { Children = { card, close } };
    }

    /// <summary>Windows draws the pictures, over ours: they are told where to be for as long as the sheet still moves.</summary>
    private void FollowFor(int milliseconds)
    {
        _until = Environment.TickCount64 + milliseconds;
        if (_following) return;
        _following = true;
        CompositionTarget.Rendering += Follow;
    }

    private void Follow(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var shown = Math.Clamp(((Grid)Content).Opacity, 0, 1);
        foreach (var (thumb, place, source) in _live)
        {
            if (!place.IsDescendantOf(this)) continue;
            var area = place.TransformToAncestor(this).TransformBounds(new Rect(2, 2, PictureWidth - 4, PictureHeight - 4));
            var fit = Math.Min(area.Width / source.Width, area.Height / source.Height);
            double width = source.Width * fit * scale, height = source.Height * fit * scale;
            double left = (area.Left + area.Width / 2) * scale - width / 2, top = (area.Top + area.Height / 2) * scale - height / 2;
            Native.PlaceThumbnail(thumb, new Box { Left = (int)Math.Round(left), Top = (int)Math.Round(top), Right = (int)Math.Round(left + width), Bottom = (int)Math.Round(top + height) }, (byte)(shown * 255));
        }
        if (Environment.TickCount64 < _until || IsLeaving) return;
        CompositionTarget.Rendering -= Follow;
        _following = false;
    }

    protected override void OnLeaving() => FollowFor(400);
}
