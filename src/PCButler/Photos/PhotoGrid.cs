// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PCButler.Core;

namespace PCButler.Photos;

/// <summary>A tile of the grid: the photo's path, and what to write on it (a likeness, a distance), if anything.</summary>
public sealed record PhotoTile(string Path, string Label);

/// <summary>
/// A grid of photo tiles that stays quick with tens of thousands of them: the tiles are put in
/// rows as wide as the grid, and only the rows in view are made (a virtualizing list of rows),
/// their small pictures read in the background and kept in a cache.
/// </summary>
public sealed class PhotoGrid : ListBox
{
    public const double Side = 148, Gap = 8;

    private IReadOnlyList<PhotoTile> tiles = [];
    private int columns = 1;
    private readonly HashSet<PhotoRowView> shown = [];

    /// <summary>The tiles picked by the user (paths).</summary>
    public HashSet<string> Picked { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>When true a click picks a tile; when false a click is reported by Clicked.</summary>
    public bool Picking { get; set; }

    public event Action<PhotoTile>? Clicked;
    public event Action<PhotoTile>? Opened;
    public event Action? PickedChanged;
    /// <summary>The right-click menu of a tile.</summary>
    public Func<PhotoTile, ContextMenu?>? MenuFor { get; set; }

    public PhotoGrid()
    {
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        Padding = new Thickness(0);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
        ScrollViewer.SetCanContentScroll(this, true);
        var row = new FrameworkElementFactory(typeof(PhotoRowView));
        ItemTemplate = new DataTemplate { VisualTree = row };
        // The rows are not chosen like list items: no highlight, no focus box.
        ItemContainerStyle = new Style(typeof(ListBoxItem))
        {
            Setters =
            {
                new Setter(TemplateProperty, new ControlTemplate(typeof(ListBoxItem)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) }),
                new Setter(FocusableProperty, false),
            },
        };
        SizeChanged += (_, e) =>
        {
            if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 1)
                Layout();
        };
    }

    public IReadOnlyList<PhotoTile> Tiles => tiles;

    /// <summary>Show these tiles from the top (picked ones that are gone are forgotten).</summary>
    public void Show(IReadOnlyList<PhotoTile> list, bool keepPicked = false)
    {
        tiles = list;
        if (!keepPicked)
            Picked.Clear();
        else
            Picked.IntersectWith(list.Select(tile => tile.Path));
        Layout();
        if (Items.Count > 0)
            ScrollIntoView(Items[0]);
        PickedChanged?.Invoke();
    }

    /// <summary>Show these tiles where the grid already is scrolled to (the list grew or shrank a little).</summary>
    public void Update(IReadOnlyList<PhotoTile> list)
    {
        tiles = list;
        Picked.IntersectWith(list.Select(tile => tile.Path));
        var offset = FindScroller()?.VerticalOffset ?? 0;
        Layout();
        Dispatcher.BeginInvoke(() => FindScroller()?.ScrollToVerticalOffset(offset), DispatcherPriority.Loaded);
        PickedChanged?.Invoke();
    }

    private void Layout()
    {
        var width = ActualWidth > 0 ? ActualWidth - 20 : 900; // room for the scroll bar
        columns = Math.Max(1, (int)((width + Gap) / (Side + Gap)));
        var rows = new List<PhotoTile[]>((tiles.Count + columns - 1) / columns);
        for (var i = 0; i < tiles.Count; i += columns)
            rows.Add([.. tiles.Skip(i).Take(columns)]);
        ItemsSource = rows;
    }

    private ScrollViewer? FindScroller()
    {
        if (VisualTreeHelper.GetChildrenCount(this) == 0)
            return null;
        return (VisualTreeHelper.GetChild(this, 0) as Border)?.Child as ScrollViewer;
    }

    public void PickAll()
    {
        foreach (var tile in tiles)
            Picked.Add(tile.Path);
        Repaint();
    }

    public void PickNone()
    {
        Picked.Clear();
        Repaint();
    }

    /// <summary>Show the picked marks again on the rows in view.</summary>
    public void Repaint()
    {
        foreach (var row in shown)
            row.Mark();
        PickedChanged?.Invoke();
    }

    internal void Seen(PhotoRowView row, bool visible)
    {
        if (visible)
            shown.Add(row);
        else
            shown.Remove(row);
    }

    internal void Click(PhotoTile tile, int count)
    {
        if (count >= 2)
        {
            Opened?.Invoke(tile);
            return;
        }
        if (Picking || Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (!Picked.Remove(tile.Path))
                Picked.Add(tile.Path);
            Repaint();
            return;
        }
        Clicked?.Invoke(tile);
    }

    // --- the small pictures ---

    private static readonly Dictionary<string, LinkedListNode<(string Path, BitmapSource Picture)>> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<(string Path, BitmapSource Picture)> Order = new();
    private static readonly SemaphoreSlim Readers = new(4);
    private const int CacheSize = 900;

    /// <summary>The small picture of a photo, from the cache, or read in the background and handed to done on the UI thread.</summary>
    public static BitmapSource? Thumbnail(string path, Action<BitmapSource> done)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(path, out var node))
            {
                Order.Remove(node);
                Order.AddFirst(node);
                return node.Value.Picture;
            }
        }
        var dispatcher = Dispatcher.CurrentDispatcher;
        _ = Task.Run(async () =>
        {
            await Readers.WaitAsync();
            BitmapSource? picture;
            try
            {
                picture = WindowsPhotos.Thumbnail(path, (int)(Side * 1.25));
            }
            finally
            {
                Readers.Release();
            }
            if (picture is null)
                return;
            lock (Cache)
            {
                if (!Cache.ContainsKey(path))
                {
                    Cache[path] = Order.AddFirst((path, picture));
                    while (Order.Count > CacheSize)
                    {
                        Cache.Remove(Order.Last!.Value.Path);
                        Order.RemoveLast();
                    }
                }
            }
            await dispatcher.InvokeAsync(() => done(picture));
        });
        return null;
    }

    public static void Forget(string path)
    {
        lock (Cache)
        {
            if (Cache.Remove(path, out var node))
                Order.Remove(node);
        }
    }
}

/// <summary>One row of the grid: its tiles, each with the picture, a label and the picked mark.</summary>
public sealed class PhotoRowView : StackPanel
{
    private PhotoGrid? grid;
    private readonly List<(PhotoTile Tile, Border Frame, Border Tick)> made = [];
    private bool skipUp; // the second click of a double-click opened the photo: its release does nothing more

    public PhotoRowView()
    {
        Orientation = Orientation.Horizontal;
        Margin = new Thickness(0, 0, 0, PhotoGrid.Gap);
        DataContextChanged += (_, _) => Build();
        Loaded += (_, _) =>
        {
            grid ??= FindGrid();
            grid?.Seen(this, true);
            Mark();
        };
        Unloaded += (_, _) => grid?.Seen(this, false);
    }

    private PhotoGrid? FindGrid()
    {
        DependencyObject? at = this;
        while (at is not null and not PhotoGrid)
            at = VisualTreeHelper.GetParent(at);
        return at as PhotoGrid;
    }

    private void Build()
    {
        Children.Clear();
        made.Clear();
        if (DataContext is not PhotoTile[] tiles)
            return;
        foreach (var tile in tiles)
        {
            var image = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var path = tile.Path;
            image.Source = PhotoGrid.Thumbnail(path, picture =>
            {
                if (made.Any(item => item.Tile.Path == path))
                    image.Source = picture;
            });
            var cell = new Grid { ClipToBounds = true, Background = Ui.Paint("Secondary") };
            cell.Children.Add(image);
            if (tile.Label.Length > 0)
            {
                var label = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 1, 6, 2),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6),
                    Child = Ui.Text(tile.Label, 11, weight: FontWeights.Bold),
                };
                cell.Children.Add(label);
            }
            var tick = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Ui.Paint("Primary"), Margin = new Thickness(6),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
                Child = new TextBlock
                {
                    Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13, Foreground = Ui.Paint("PrimaryText"),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            cell.Children.Add(tick);
            var frame = new Border
            {
                Width = PhotoGrid.Side, Height = PhotoGrid.Side, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent, Margin = new Thickness(0, 0, PhotoGrid.Gap, 0), Child = cell, Cursor = Cursors.Hand,
                ToolTip = System.IO.Path.GetFileName(path),
            };
            cell.Clip = new RectangleGeometry(new Rect(0, 0, PhotoGrid.Side - 4, PhotoGrid.Side - 4), 8, 8);
            frame.MouseLeftButtonUp += (_, e) =>
            {
                if (skipUp)
                    skipUp = false;
                else if (e.ChangedButton == MouseButton.Left)
                    (grid ??= FindGrid())?.Click(tile, 1);
            };
            frame.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    e.Handled = true;
                    skipUp = true;
                    (grid ??= FindGrid())?.Click(tile, 2);
                }
            };
            frame.MouseRightButtonUp += (_, e) =>
            {
                if ((grid ??= FindGrid())?.MenuFor?.Invoke(tile) is { } menu)
                {
                    menu.PlacementTarget = frame;
                    menu.IsOpen = true;
                    e.Handled = true;
                }
            };
            made.Add((tile, frame, tick));
            Children.Add(frame);
        }
        Mark();
    }

    /// <summary>Show which tiles are picked.</summary>
    public void Mark()
    {
        var picked = (grid ??= FindGrid())?.Picked;
        foreach (var (tile, frame, tick) in made)
        {
            var on = picked?.Contains(tile.Path) == true;
            frame.BorderBrush = on ? Ui.Paint("Primary") : Brushes.Transparent;
            tick.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
