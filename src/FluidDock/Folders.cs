using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FluidDock;

public sealed record Entry(string Path, string Name, bool Folder, DateTime When, bool Away);

/// <summary>What is in a folder of the dock, the newest first. Files open from here, or are dragged to other apps.</summary>
public sealed class FolderWindow : Sheet
{
    private const double TileWidth = 104;
    public const int Most = 60;
    private readonly WrapPanel _grid = new() { Margin = new(12, 0, 6, 12) };
    private readonly TextBlock _title = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _note = new() { HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(20, 50, 20, 40), Visibility = Visibility.Collapsed };
    private readonly Button _back = new() { Content = "\uE72B", Width = 30, Height = 30, FontSize = 12, Visibility = Visibility.Collapsed, Margin = new(0, 0, 8, 0), ToolTip = "Back" };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new(6, 0, 6, 10) };
    private readonly Stack<string> _before = [];
    private string _path;
    private int _round;

    public FolderWindow(Look look, string path, string name, int count) : base(look, 24)
    {
        (_path, Title) = (path, name);
        _note.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        _back.SetResourceReference(StyleProperty, "IconButton");
        AutomationProperties.SetName(_back, "Back");
        _back.Click += (_, _) => { if (_before.TryPop(out var last)) { _path = last; _ = Fill(); } };
        var explorer = new Button { Content = "Open in File Explorer", VerticalAlignment = VerticalAlignment.Center, Margin = new(10, 0, 0, 0) };
        explorer.SetResourceReference(StyleProperty, "Chip");
        explorer.Click += (_, _) => { Leave(); Open(_path); };
        var top = new DockPanel { Margin = new(20, 14, 16, 10) };
        DockPanel.SetDock(explorer, Dock.Right);
        DockPanel.SetDock(_back, Dock.Left);
        foreach (var part in new UIElement[] { explorer, _back, _title }) top.Children.Add(part);
        _scroll.Content = new Grid { Children = { _grid, _note } };
        Grid.SetRow(_scroll, 1);
        Body.Child = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { top, _scroll } };
        // As high as two to four full rows need, which only real tiles can tell
        Width = TileWidth * 5 + 40 + 2 * Edge;
        for (var i = 0; i < Math.Clamp((count + 4) / 5, 2, 4) * 5; i++) _grid.Children.Add(IconTile("", new Image { Width = 52, Height = 52 }, TileWidth - 4));
        Body.Measure(new(Width - 2 * Edge, double.PositiveInfinity));
        Height = Math.Ceiling(Body.DesiredSize.Height) + 2 * Edge;
        _grid.Children.Clear();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Back && _before.Count > 0) { e.Handled = true; _back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); } };
        Loaded += (_, _) => _ = Fill();
    }

    /// <summary>The newest things in a folder, and how many there are in all. Null when it cannot be read.</summary>
    public static (List<Entry> Entries, int All)? Read(string path)
    {
        try
        {
            var all = new DirectoryInfo(path).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System })
                .Select(f => new Entry(f.FullName, f.Name, f.Attributes.HasFlag(FileAttributes.Directory), f.CreationTimeUtc > f.LastWriteTimeUtc ? f.CreationTimeUtc : f.LastWriteTimeUtc,
                    ((int)f.Attributes & (0x1000 | 0x400000)) != 0)).ToList(); // offline, or only in the cloud
            return (all.OrderByDescending(e => e.When).Take(Most).ToList(), all.Count);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    private async Task Fill()
    {
        var (path, round) = (_path, ++_round);
        _title.Text = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } name ? name : path;
        _back.Visibility = _before.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var read = await Apps.Run(() => Read(path));
        if (round != _round) return; // somebody went on already
        _grid.Children.Clear();
        _scroll.ScrollToTop();
        (_note.Text, _note.Visibility) = read switch
        {
            null => ("This folder cannot be read. It may have been moved, or be on a drive that is not connected.", Visibility.Visible),
            { Entries.Count: 0 } => ("This folder is empty", Visibility.Visible),
            _ => ("", Visibility.Collapsed),
        };
        if (read is not var (entries, all)) return;
        var images = new List<(Entry Entry, Image Image)>();
        foreach (var entry in entries)
        {
            var image = new Image { Width = 52, Height = 52 };
            var tile = IconTile(entry.Name, image, TileWidth - 4);
            tile.Click += (_, _) =>
            {
                if (entry.Folder) { _before.Push(_path); _path = entry.Path; _ = Fill(); }
                else { Leave(); Open(entry.Path); }
            };
            LetDrag(tile, () => new DataObject(DataFormats.FileDrop, new[] { entry.Path }), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link, () => { if (IsLoaded) _ = Fill(); });
            _grid.Children.Add(tile);
            images.Add((entry, image));
            // One after the other they jump out of the dock.
            if (images.Count <= 20) Motion.Enter(tile, 0, 26, 420, images.Count * 14);
        }
        if (all > entries.Count)
        {
            var more = new Button { Content = $"{all - entries.Count} more in File Explorer", Margin = new(6, 10, 0, 6) };
            more.SetResourceReference(StyleProperty, "Chip");
            more.Click += (_, _) => { Leave(); Open(path); };
            _grid.Children.Add(more);
        }
        var pixels = (int)Math.Round(52 * VisualTreeHelper.GetDpi(this).DpiScaleX);
        foreach (var (entry, image) in images)
        {
            if (round != _round || !IsLoaded) return;
            image.Source = await Apps.FilePictureAsync(entry.Path, pixels, iconOnly: entry.Away); // a picture must not fetch a file from the cloud
        }
    }

    private static async void Open(string path)
    {
        if (await Apps.OpenAsync(path) is { } problem) Ask.Tell(problem, $"Could not open {Path.GetFileName(path)}");
    }
}
