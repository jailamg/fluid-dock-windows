using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FluidDock;

/// <summary>Changes to the list of things kept in the dock, where apps can lie together in a group.</summary>
public static class Groups
{
    private const string Mark = "group:";

    /// <summary>All apps and files, also those inside groups.</summary>
    public static IEnumerable<Pin> Flat(IEnumerable<Pin> pins) => pins.SelectMany(p => p.Items ?? (IEnumerable<Pin>)[p]);

    private static bool Same(Pin pin, string id) => pin.Id.Equals(id, StringComparison.OrdinalIgnoreCase);

    /// <summary>Takes something out, wherever it is. A group with one app left becomes that app again.</summary>
    public static void Remove(List<Pin> pins, string id)
    {
        for (var i = pins.Count - 1; i >= 0; i--)
        {
            if (Same(pins[i], id)) { pins.RemoveAt(i); continue; }
            if (pins[i].Items is not { } items || !items.Any(p => Same(p, id))) continue;
            var rest = items.Where(p => !Same(p, id)).ToList();
            if (rest.Count == 0) pins.RemoveAt(i); else pins[i] = rest.Count == 1 ? rest[0] : pins[i] with { Items = rest };
        }
    }

    /// <summary>Lays an app on another one, or on a group. Returns the id of the group.</summary>
    public static string? Join(List<Pin> pins, Pin app, string onto)
    {
        if (app.Items is not null || Same(app, onto) || !pins.Any(p => p.IsApp && Same(p, onto))) return null;
        Remove(pins, app.Id);
        var at = pins.FindIndex(p => Same(p, onto));
        var target = pins[at];
        pins[at] = target.Items is { } items ? target with { Items = [.. items, app] } : new Pin(Mark + Guid.NewGuid().ToString("N"), "Group", true) { Items = [target, app] };
        return pins[at].Id;
    }

    /// <summary>Its apps lie side by side again.</summary>
    public static void Split(List<Pin> pins, string id)
    {
        var at = pins.FindIndex(p => Same(p, id));
        if (at < 0 || pins[at].Items is not { } items) return;
        pins.RemoveAt(at);
        pins.InsertRange(at, items);
    }

    /// <summary>Without anything damaged: a group has at least two apps and no groups inside.</summary>
    public static List<Pin> Clean(IEnumerable<Pin?> pins)
    {
        static bool Fine(Pin? p) => p is { Id.Length: > 0, Name: not null };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clean = new List<Pin>();
        foreach (var pin in pins)
        {
            if (!Fine(pin) || !seen.Add(pin!.Id)) continue;
            if (pin.Items is null) { if (!pin.Id.StartsWith(Mark, StringComparison.Ordinal)) clean.Add(pin); continue; }
            var items = pin.Items.Where(p => Fine(p) && p.IsApp && p.Items is null && seen.Add(p.Id)).ToList();
            if (items.Count == 1) clean.Add(items[0]); else if (items.Count > 1) clean.Add(pin with { IsApp = true, Items = items });
        }
        return clean;
    }
}

/// <summary>The apps of a group, and its name, which can be changed here.</summary>
public sealed class GroupWindow : Sheet
{
    private const double TileWidth = 104;

    public GroupWindow(Look look, Tile group, Action<Tile> open, Action<string> rename, Action<Tile> takeOut) : base(look, 24)
    {
        Title = group.Name;
        var name = new TextBox { Text = group.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, MaxLength = 40, Padding = new(6, 4, 6, 4), Margin = new(16, 14, 16, 8), ToolTip = "Name of the group" };
        name.SetResourceReference(StyleProperty, "Field");
        name.SetResourceReference(BackgroundProperty, "Raised");
        name.SetResourceReference(TextBox.CaretBrushProperty, "Text");
        AutomationProperties.SetName(name, "Name of the group");
        void Rename() { if (name.Text.Trim() is { Length: > 0 } text && text != group.Name) rename(text); }
        name.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Rename(); Leave(); } };
        Closed += (_, _) => Rename();

        var many = group.Members.Count;
        var columns = many <= 4 ? 2 : many <= 9 ? 3 : 4;
        var grid = new WrapPanel { Width = columns * TileWidth, Margin = new(12, 0, 12, 12), HorizontalAlignment = HorizontalAlignment.Center };
        var count = 0;
        foreach (var app in group.Members.ToList())
        {
            var tile = IconTile(app.Name, new Image { Width = 48, Height = 48, Source = app.Shown }, TileWidth - 4);
            tile.Click += (_, _) => { Leave(); open(app); };
            LetDrag(tile, () => { var data = new DataObject(); data.SetData(DockWindow.AppFormat, app.Id); return data; }, DragDropEffects.Copy, Leave);
            var remove = new Button { Content = "\uE711", Width = 24, Height = 24, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 4, 7, 0), ToolTip = "Take out of the group", Opacity = 0 };
            remove.SetResourceReference(StyleProperty, "IconButton");
            remove.SetResourceReference(BackgroundProperty, "Soft");
            AutomationProperties.SetName(remove, $"Take out of the group: {app.Name}");
            remove.Click += (_, _) => { Leave(); takeOut(app); };
            var cell = new Grid { Width = TileWidth, Margin = new(0, 0, 0, 4), Children = { tile, remove } };
            void ShowButton() => Motion.To(remove, OpacityProperty, cell.IsMouseOver || remove.IsKeyboardFocused || tile.IsKeyboardFocused ? 1 : 0, 140);
            cell.MouseEnter += (_, _) => ShowButton();
            cell.MouseLeave += (_, _) => ShowButton();
            remove.IsKeyboardFocusedChanged += (_, _) => ShowButton();
            tile.IsKeyboardFocusedChanged += (_, _) => ShowButton();
            if (app.Windows.Count > 0)
            {
                var dot = new Border { Width = 5, Height = 5, CornerRadius = new(2.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 63, 0, 0), IsHitTestVisible = false };
                dot.SetResourceReference(Border.BackgroundProperty, "Text");
                cell.Children.Add(dot);
            }
            Motion.Enter(cell, 0, 24, 420, count++ * 25);
            grid.Children.Add(cell);
        }
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = grid, MaxHeight = 460 };
        Body.Child = new StackPanel { Children = { name, scroll } };
        Body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        (Width, Height) = (columns * TileWidth + 26 + 2 * Edge, Math.Ceiling(Body.DesiredSize.Height) + 2 * Edge);
    }
}
