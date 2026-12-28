using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FluidDock;

/// <summary>The window of a theme. It lies right behind the dock, and the mouse goes through it to whatever is below.</summary>
public sealed class DecorWindow : Window
{
    /// <summary>Room beside the bar, also when it gets longer under the mouse, and above it.</summary>
    private const double Beside = 130, Above = DecorView.Reach + 10;

    private readonly DecorView _view;
    private nint _hwnd;
    private Box _at;

    public DecorWindow(DockView dock)
    {
        _view = new DecorView(dock);
        (Title, WindowStyle, ResizeMode, AllowsTransparency, Background) = ("Fluid Dock theme", WindowStyle.None, ResizeMode.NoResize, true, Brushes.Transparent);
        (ShowInTaskbar, ShowActivated, Topmost, IsHitTestVisible, Focusable, Content) = (false, false, true, false, false, _view);
        (Width, Height) = (10, 10);
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Native.MakeTool(_hwnd, neverActive: true);
            Native.LetMouseThrough(_hwnd);
        };
    }

    public void Use(Theme? theme, bool figure, string names)
    {
        (_view.Theme, _view.ShowFigure, _view.Names) = (theme, figure, names);
        _view.Wake();
    }

    public void Wake() => _view.Wake();

    /// <summary>Around the bar, in pixels of the screen. The dock's own window says where its corner is.</summary>
    public void Follow(nint dock, Box window, DockView view, double scale)
    {
        if (_hwnd == 0) return;
        double half = view.RestWidth / 2 + Beside, deep = view.RestHeight + Above;
        double middle = view.Length / 2;
        var area = new Rect(view.ToView(new(middle - half, view.Depth - deep)), view.ToView(new(middle + half, view.Depth)));
        int left = window.Left + (int)Math.Floor(area.Left * scale), top = window.Top + (int)Math.Floor(area.Top * scale);
        _at = new Box { Left = left, Top = top, Right = left + (int)Math.Ceiling(area.Width * scale), Bottom = top + (int)Math.Ceiling(area.Height * scale) };
        _view.Shift((window.Left - left) / scale, (window.Top - top) / scale);
        Native.PlaceBehind(_hwnd, dock, _at);
        _view.Wake();
    }

    public void StayBehind(nint dock) { if (_hwnd != 0) Native.PlaceBehind(_hwnd, dock, null); }
}
