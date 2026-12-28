using System.Collections.Concurrent;

namespace FluidDock;

public sealed record OpenWindow(nint Handle, string Title, string? Exe, string? AppId, string? ExeName);

/// <summary>What is on the screens now. Windows are in order, the one in front first.</summary>
public sealed record Seen(IReadOnlyList<OpenWindow> Windows, nint Front, bool Covered, bool FullScreen, bool BinFull);

/// <summary>Looks at the open windows a few times a second, away from the thread that draws.</summary>
public sealed class Watcher : IDisposable
{
    private readonly ConcurrentDictionary<nint, (uint Process, string? Exe, string? AppId, string? ExeName)> _known = [];
    private readonly CancellationTokenSource _stop = new();
    private volatile object _dock = default(Box), _screen = default(Box);
    private volatile Side _side;
    private nint _front;
    private bool _binFull;
    private int _round, _atEdge;

    /// <summary>Raised on the watcher's thread, only when something changed.</summary>
    public event Action<Seen>? Changed;
    /// <summary>The mouse rests at the same edge of another screen.</summary>
    public event Action<Spot>? AskedElsewhere;
    public event Action? Tick;

    /// <summary>Where the dock is, in real pixels, and its whole screen.</summary>
    public void DockIsAt(Box dock, Box screen, Side side) => (_dock, _screen, _side) = (dock, screen, side);

    public void Start() => _ = Task.Run(async () =>
    {
        Seen? last = null;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        try
        {
            do
            {
                var seen = Look();
                if (last is null || seen.Front != last.Front || seen.Covered != last.Covered || seen.FullScreen != last.FullScreen
                    || seen.BinFull != last.BinFull || !seen.Windows.SequenceEqual(last.Windows))
                    Changed?.Invoke(last = seen);
                LookAtMouse();
                Tick?.Invoke();
            }
            while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    });

    public void Dispose() => _stop.Cancel();

    private Seen Look()
    {
        var (dock, screen) = ((Box)_dock, (Box)_screen);
        var windows = new List<OpenWindow>();
        var covered = false;
        var all = Native.TopWindows();
        foreach (var handle in all)
        {
            if (!Native.BelongsInDock(handle)) continue;
            var title = Native.Title(handle);
            if (title.Length == 0) continue;
            Native.GetWindowThreadProcessId(handle, out var process);
            if (process == Environment.ProcessId) continue;
            if (!_known.TryGetValue(handle, out var app) || app.Process != process)
            {
                var (exe, packaged) = Native.ProcessOf(process);
                _known[handle] = app = (process, exe, Native.AppIdOf(handle) ?? packaged, exe is null ? null : Apps.NameOf(exe));
            }
            windows.Add(new(handle, title, app.Exe, app.AppId, app.ExeName));
            covered |= !Native.IsIconic(handle) && Native.Frame(handle).Touches(dock);
        }
        if (_known.Count > windows.Count + 50) foreach (var gone in _known.Keys.Except(all)) _known.TryRemove(gone, out _);

        var front = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(front, out var owner);
        if (owner != Environment.ProcessId) _front = front; // our own menu does not count
        var frame = Native.Frame(_front);
        // A maximised window stops a little outside the screen or above the taskbar; a full-screen one fits exactly.
        var full = windows.Any(w => w.Handle == _front) && screen.Width > 0 && !Native.IsZoomed(_front)
            && frame.Left <= screen.Left && frame.Top <= screen.Top && frame.Right >= screen.Right && frame.Bottom >= screen.Bottom;

        if (_round++ % 15 == 0) _binFull = Native.BinHasItems();
        return new(windows, _front, covered, full, _binFull);
    }

    private void LookAtMouse()
    {
        var screen = (Box)_screen;
        if (AskedElsewhere is null || !Native.GetCursorPos(out var mouse) || Native.MouseButtonDown
            || (mouse.X >= screen.Left && mouse.X < screen.Right && mouse.Y >= screen.Top && mouse.Y < screen.Bottom)) { _atEdge = 0; return; }
        var other = System.Windows.Forms.Screen.FromPoint(new(mouse.X, mouse.Y)).Bounds;
        var middle = _side is Side.Left or Side.Right
            ? Math.Abs(mouse.Y - (other.Top + other.Height / 2)) < other.Height * 0.3
            : Math.Abs(mouse.X - (other.Left + other.Width / 2)) < other.Width * 0.3;
        var there = _side switch { Side.Left => mouse.X <= other.Left + 1, Side.Top => mouse.Y <= other.Top + 1, Side.Right => mouse.X >= other.Right - 2, _ => mouse.Y >= other.Bottom - 2 };
        _atEdge = middle && there ? _atEdge + 1 : 0;
        if (_atEdge == 2) AskedElsewhere(mouse);
    }
}
