// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
#if !PLAY_STORE
using PCButler.Core;
using PCButler.Core.Photos;

namespace PCButler.Android.Pages;

/// <summary>A tile in a photo grid: the photo and what to write on it (a likeness, a distance), if anything.</summary>
public sealed record PhotoTileItem(PhonePhoto Photo, string Label);

/// <summary>
/// A grid of photos that stays quick with tens of thousands of them (a CollectionView: only the
/// tiles in view exist, their small pictures read in the background). A tap and a long press are
/// passed on; tiles can show a picked mark.
/// </summary>
public sealed class PhotoGridView : CollectionView
{
    private readonly HashSet<PhotoCell> cells = [];

    public Action<PhotoTileItem>? Tap { get; set; }
    public Action<PhotoTileItem>? LongPress { get; set; }
    public Func<string, bool> IsPicked { get; set; } = _ => false;
    public double Side { get; }
    public int Columns { get; }

    public PhotoGridView()
    {
        var width = DeviceDisplay.MainDisplayInfo.Width / Math.Max(1, DeviceDisplay.MainDisplayInfo.Density);
        Columns = Math.Max(3, (int)(width / 110));
        Side = Math.Floor((width - 24 - (Columns - 1) * 3) / Columns);
        ItemsLayout = new GridItemsLayout(Columns, ItemsLayoutOrientation.Vertical) { HorizontalItemSpacing = 3, VerticalItemSpacing = 3 };
        ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem;
        SelectionMode = SelectionMode.None;
        VerticalScrollBarVisibility = ScrollBarVisibility.Never;
        Margin = new Thickness(12, 0);
        ItemTemplate = new DataTemplate(() => new PhotoCell(this));
    }

    /// <summary>The tiles shown, as a list (what ItemsSource holds).</summary>
    public IReadOnlyList<PhotoTileItem> Items => ItemsSource as IReadOnlyList<PhotoTileItem> ?? [];

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        // Every tile is the same size, and a few more rows kept ready either side of the screen
        // means a short scroll back shows tiles that are already drawn.
        if (Handler?.PlatformView is AndroidX.RecyclerView.Widget.RecyclerView list)
        {
            list.HasFixedSize = true;
            list.SetItemViewCacheSize(Columns * 4);
        }
    }

    internal void Seen(PhotoCell cell) => cells.Add(cell);

    /// <summary>Show the picked marks again on the tiles that exist.</summary>
    public void Repaint()
    {
        foreach (var cell in cells)
            cell.Mark();
    }
}

/// <summary>
/// One tile: the photo's small picture, its label, the picked mark. The picture is a ready
/// bitmap put straight on Android's own image view (no decoding on the main thread, and a tile
/// scrolled back to is drawn at once from memory). Taps and long presses are read from Android's own view.
/// </summary>
public sealed class PhotoCell : Grid
{
    private readonly PhotoGridView grid;
    private readonly Image image = new() { Aspect = Aspect.AspectFill };
    private readonly Border label;
    private readonly Label labelText = new() { FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
    private readonly Border tick;
    private readonly Border frame;
    private global::Android.Views.View? hooked;
    private global::Android.Graphics.Bitmap? bitmap;

    public PhotoCell(PhotoGridView grid)
    {
        this.grid = grid;
        HeightRequest = grid.Side;
        BackgroundColor = Theme.Surface;
        label = new Border
        {
            BackgroundColor = Color.FromArgb("#b0000000"), StrokeThickness = 0, StrokeShape = Theme.Round(6), Padding = new Thickness(6, 1),
            HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End, Margin = new Thickness(4), Content = labelText, IsVisible = false,
        };
        tick = new Border
        {
            WidthRequest = 24, HeightRequest = 24, BackgroundColor = Theme.Primary, StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.Ellipse(),
            HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(5), IsVisible = false,
            Content = Theme.Icon("i_check_k.png", 14),
        };
        frame = new Border { StrokeThickness = 3, Stroke = Theme.Primary, BackgroundColor = Colors.Transparent, IsVisible = false, InputTransparent = true };
        image.HandlerChanged += (_, _) => Draw();
        Children.Add(image);
        Children.Add(label);
        Children.Add(frame);
        Children.Add(tick);
        grid.Seen(this);
    }

    private PhotoTileItem? Item => BindingContext as PhotoTileItem;

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        if (Item is not { } item)
        {
            Draw(null);
            return;
        }
        if (labelText.Text != item.Label)
            labelText.Text = item.Label;
        label.IsVisible = item.Label.Length > 0;
        Mark();
        var ready = PhonePhotos.CachedThumbnail(item.Photo.Key);
        Draw(ready);
        if (ready is null)
            _ = Load(item);
    }

    private async Task Load(PhotoTileItem item)
    {
        var got = await PhonePhotos.Thumbnail(item.Photo.Uri, item.Photo.Key, () => Item == item);
        if (got is null || Item != item)
            return;
        Draw(got);
    }

    private void Draw(global::Android.Graphics.Bitmap? next)
    {
        bitmap = next;
        Draw();
    }

    private void Draw()
    {
        if (image.Handler?.PlatformView is global::Android.Widget.ImageView view)
            view.SetImageBitmap(bitmap);
    }

    public void Mark()
    {
        var on = Item is { } item && grid.IsPicked(item.Photo.Key);
        if (tick.IsVisible != on)
            tick.IsVisible = frame.IsVisible = on;
        image.Opacity = on ? 0.8 : 1;
    }

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        if (Handler?.PlatformView is not global::Android.Views.View view || view == hooked)
            return;
        hooked = view;
        view.Clickable = view.LongClickable = true;
        view.Click += (_, _) =>
        {
            if (Item is { } item)
                grid.Tap?.Invoke(item);
        };
        view.LongClick += (_, e) =>
        {
            e.Handled = true;
            if (Item is { } item)
                grid.LongPress?.Invoke(item);
        };
    }
}

/// <summary>
/// A photo grid with a big handle on its right edge to drag through it fast: the handle follows
/// the scrolling, and dragging it jumps straight to that point in the list (no scrolling through
/// everything in between), with a bubble saying where you are: the month the photo was taken, or
/// its likeness in search results.
/// </summary>
public sealed class PhotoGridFrame : Grid
{
    private const double HandleHeight = 72, HandleWidth = 34, TouchWidth = 64;

    private readonly PhotoGridView grid;
    private readonly Grid touch;
    private readonly Border handle;
    private readonly Border bubble;
    private readonly Label bubbleText = new() { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Theme.Text };
    private bool dragging;
    private double start;
    private int jumped = -1;

    public PhotoGridFrame(PhotoGridView grid)
    {
        this.grid = grid;
        handle = new Border
        {
            WidthRequest = HandleWidth, HeightRequest = HandleHeight, BackgroundColor = Theme.Primary, StrokeThickness = 0, StrokeShape = Theme.Round(17),
            HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 0, 4, 0), Opacity = 0.9,
            Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.35f, Radius = 8, Offset = new Point(0, 2) },
            Content = new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.Center, Spacing = -4,
                Children = { new Image { Source = "i_chevron_down_k.png", WidthRequest = 20, HeightRequest = 20, Rotation = 180 }, new Image { Source = "i_chevron_down_k.png", WidthRequest = 20, HeightRequest = 20 } },
            },
        };
        // The handle is drawn 34 wide but takes touches 64 wide: easy to catch with a thumb.
        touch = new Grid { WidthRequest = TouchWidth, HeightRequest = HandleHeight + 16, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, BackgroundColor = Colors.Transparent };
        touch.Children.Add(handle);
        var pan = new PanGestureRecognizer();
        pan.PanUpdated += OnPan;
        touch.GestureRecognizers.Add(pan);
        bubble = new Border
        {
            BackgroundColor = Theme.Sheet, StrokeThickness = 0, StrokeShape = Theme.Round(14), Padding = new Thickness(14, 8),
            HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 0, TouchWidth + 6, 0),
            Content = bubbleText, IsVisible = false, InputTransparent = true,
        };
        Children.Add(grid);
        Children.Add(bubble);
        Children.Add(touch);
        grid.Scrolled += (_, e) => Follow(e.FirstVisibleItemIndex, e.LastVisibleItemIndex);
        grid.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ItemsView.ItemsSource))
                Place(0);
        };
        SizeChanged += (_, _) => Place(Fraction());
        touch.IsVisible = false;
    }

    private double Track => Math.Max(1, Height - HandleHeight - 16);

    /// <summary>Only worth showing when the list is several screens long.</summary>
    private bool Long => grid.Items.Count > grid.Columns * 10;

    private double Fraction() => Track > 1 ? touch.TranslationY / Track : 0;

    private void Place(double fraction)
    {
        touch.IsVisible = Long;
        touch.TranslationY = Math.Clamp(fraction, 0, 1) * Track;
        bubble.TranslationY = touch.TranslationY + (HandleHeight + 16) / 2 - 20;
    }

    /// <summary>The handle follows the list as it scrolls by finger.</summary>
    private void Follow(int first, int last)
    {
        if (dragging)
            return;
        var count = grid.Items.Count;
        var span = Math.Max(1, last - first + 1);
        Place(count <= span ? 0 : (double)first / Math.Max(1, count - span));
    }

    private void OnPan(object? sender, PanUpdatedEventArgs e)
    {
        switch (e.StatusType)
        {
            case GestureStatus.Started:
                dragging = true;
                start = touch.TranslationY;
                jumped = -1;
                handle.Opacity = 1;
                handle.ScaleY = 1.08;
                break;
            case GestureStatus.Running:
                if (!dragging)
                    return;
                var y = Math.Clamp(start + e.TotalY, 0, Track);
                touch.TranslationY = y;
                bubble.TranslationY = y + (HandleHeight + 16) / 2 - 20;
                Jump(y / Track);
                break;
            default:
                dragging = false;
                handle.Opacity = 0.9;
                handle.ScaleY = 1;
                bubble.IsVisible = false;
                break;
        }
    }

    /// <summary>Straight to that point in the list: Android lays out only the rows landed on.</summary>
    private void Jump(double fraction)
    {
        var items = grid.Items;
        if (items.Count == 0)
            return;
        var index = (int)Math.Round(fraction * (items.Count - 1));
        index -= index % grid.Columns;
        if (index == jumped)
            return;
        jumped = index;
        grid.ScrollTo(index, position: ScrollToPosition.Start, animate: false);
        var item = items[index];
        bubbleText.Text = item.Label.Length > 0 ? item.Label : When(item.Photo.Taken);
        bubble.IsVisible = bubbleText.Text.Length > 0;
    }

    private static string When(long taken)
    {
        if (taken <= 0)
            return "";
        var culture = Tr.IsArabic ? new System.Globalization.CultureInfo("ar-SA") { DateTimeFormat = { Calendar = new System.Globalization.GregorianCalendar() } }
                                  : System.Globalization.CultureInfo.CurrentCulture;
        return DateTimeOffset.FromUnixTimeMilliseconds(taken).LocalDateTime.ToString("MMMM yyyy", culture);
    }
}

/// <summary>
/// Photo Finder on the phone: every photo in the gallery, newest first; tap one to search with
/// it. The photos are indexed once in the background (then only new and changed ones), all on
/// the phone, nothing sent anywhere.
/// </summary>
public sealed class PhotoFinderPage : AppPage
{
    private readonly Label status = Theme.Faint("", 13);
    private readonly ProgressBar progress = Theme.Bar(0, Theme.Primary, 6);
    private readonly VerticalStackLayout notes = new() { Spacing = 10 };
    private readonly PhotoGridView grid = new();
    private int shownCount = -1;
    private List<PhonePhoto>? shownPhotos;
    private string? notesState;
    private bool countsShown;

    public PhotoFinderPage() : base("Photo Finder", tool: true)
    {
        HeaderRight.Content = Theme.IconButton("i_refresh_cw_w.png", () => _ = Start(force: true));
        SetSub(status);
        progress.IsVisible = false;
        var top = new VerticalStackLayout
        {
            Padding = new Thickness(18, 0, 18, 10), Spacing = 10,
            Children = { HeaderOf(this), progress, notes, Theme.Faint(Tr.T("Tap a photo to find the ones like it: the same place, the same person. A long press opens it."), 12.5) },
        };
        var layout = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        layout.Add(top, 0, 0);
        layout.Add(new PhotoGridFrame(grid), 0, 1);
        UseLayout(this, layout);
        grid.Tap = item => _ = Navigation.PushAsync(new PhotoQueryPage(item.Photo));
        grid.LongPress = item => PhotoActions.View(item.Photo);
    }

    /// <summary>The page's own layout instead of one long scrolling column (a grid of photos scrolls by itself).</summary>
    internal static void UseLayout(AppPage page, View layout)
    {
        page.ReplaceContent(layout);
    }

    /// <summary>The title row AppPage puts at the top of its column, moved into this page's layout.</summary>
    internal static View HeaderOf(AppPage page) => page.TakeHeader();

    protected override void Shown()
    {
        PhotoLibrary.Changed += OnChanged;
        _ = Start(force: false);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        PhotoLibrary.Changed -= OnChanged;
    }

    private void OnChanged() => MainThread.BeginInvokeOnMainThread(Show);

    private async Task Start(bool force)
    {
        notes.Children.Clear();
        notesState = null;
        countsShown = false;
        if (!PhonePhotos.AllAllowed && !PhonePhotos.SomeAllowed && !await PhonePhotos.Ask())
        {
            status.Text = Tr.T("Photo Finder needs to see your photos.");
            notes.Children.Add(Theme.CardOf(new VerticalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    Theme.Body(Tr.T("Photo Finder looks through the photos on this phone to find the ones like the photo you pick. Everything stays on the phone.")),
                    Theme.Accent(Tr.T("Allow photos"), () => _ = Start(force: true)),
                    Theme.Link(Tr.T("Open the app's settings"), PhonePhotos.OpenSettings),
                },
            }));
            return;
        }
        if (force || PhotoLibrary.Photos.Count == 0 || !PhotoLibrary.Indexing)
            await PhotoLibrary.CheckAndIndex();
        Show();
    }

    /// <summary>
    /// The page brought up to date. Called often while indexing (about once a second), so it
    /// only touches what changed: the cards above the grid are rebuilt only when they differ
    /// (rebuilding them every time made the whole grid lay itself out again, a dropped frame
    /// each time), and the grid's list only when the photos themselves changed.
    /// </summary>
    private void Show()
    {
        var photos = PhotoLibrary.Photos;
        var indexing = PhotoLibrary.Indexing;
        var state = (PhonePhotos.SomeAllowed ? "some" : "all") + (photos.Count == 0 && !indexing ? "-empty" : "");
        if (state != notesState)
        {
            notesState = state;
            notes.Children.Clear();
            if (PhonePhotos.SomeAllowed)
                notes.Children.Add(Theme.CardOf(new VerticalStackLayout
                {
                    Spacing = 10,
                    Children =
                    {
                        Theme.Body(Tr.T("You let PC Butler see only some photos, so only those are searched. Allow all photos to search them all.")),
                        Theme.Tonal(Tr.T("Allow all photos"), PhonePhotos.OpenSettings),
                    },
                }, 14));
            if (photos.Count == 0 && !indexing)
                notes.Children.Add(Theme.Empty("i_image_m.png", Tr.T("No photos found on this phone")));
        }
        if (progress.IsVisible != indexing)
            progress.IsVisible = indexing;
        if (indexing)
        {
            progress.Progress = PhotoLibrary.Total > 0 ? (double)PhotoLibrary.Done / PhotoLibrary.Total : 0;
            status.Text = PhotoLibrary.Total > 0
                ? Tr.T("Indexing photos: {0} of {1}. Searches already work on the ones done.", PhotoLibrary.Done.ToString("N0"), PhotoLibrary.Total.ToString("N0"))
                : Tr.T("Looking for photos…");
            countsShown = false;
        }
        else if (!countsShown)
        {
            countsShown = true;
            _ = ShowCounts();
        }
        if (!ReferenceEquals(photos, shownPhotos))
        {
            shownPhotos = photos;
            if (photos.Count != shownCount)
            {
                shownCount = photos.Count;
                grid.ItemsSource = photos.Select(photo => new PhotoTileItem(photo, "")).ToList();
            }
        }
    }

    /// <summary>How many photos are indexed, with faces, with a place: counted off the main thread, once indexing is done.</summary>
    private async Task ShowCounts()
    {
        var (indexed, faces, places) = await Task.Run(() =>
        {
            int indexed = 0, faces = 0, places = 0;
            foreach (var entry in PhotoLibrary.Index.All())
            {
                if (!entry.Failed)
                    indexed++;
                if (entry.Faces.Length > 0)
                    faces++;
                if (entry.HasPlace)
                    places++;
            }
            return (indexed, faces, places);
        });
        if (!PhotoLibrary.Indexing)
            status.Text = Tr.T("{0} photos indexed  ·  {1} with faces  ·  {2} with a place", indexed.ToString("N0"), faces.ToString("N0"), places.ToString("N0"));
    }
}

/// <summary>
/// One photo, searched with: the photo with its faces in coloured boxes, a round button per
/// face to find that person, and Similar places / Same location. Its prints come from the
/// index, or the photo is analysed now (one shared from another app, or not indexed yet).
/// </summary>
public sealed class PhotoQueryPage : AppPage
{
    private static readonly string[] FaceTones = ["#47d7a0", "#5aabf1", "#f2af48", "#e581bc", "#b697f1", "#5cc6d6", "#d99a6c", "#9ccf6a"];

    private readonly PhonePhoto? photo;
    private readonly string? sharedFile;
    private readonly VerticalStackLayout content = new() { Spacing = 12 };
    private PhotoFeatures? features;
    private (double Lat, double Lon)? place;
    private byte[]? picture;
    private int width, height;
    private bool loaded;

    public PhotoQueryPage(PhonePhoto photo) : base("Photo Finder", tool: true)
    {
        this.photo = photo;
        Body.Children.Add(content);
    }

    /// <summary>A picture shared from another app (copied into the app's cache first).</summary>
    public PhotoQueryPage(string sharedFile) : base("Photo Finder", tool: true)
    {
        this.sharedFile = sharedFile;
        Body.Children.Add(content);
    }

    private global::Android.Net.Uri Uri => photo?.Uri ?? global::Android.Net.Uri.FromFile(new Java.IO.File(sharedFile!))!;

    protected override void Shown()
    {
        if (!loaded)
        {
            loaded = true;
            _ = Load();
        }
        else
        {
            Draw();
        }
    }

    private async Task Load()
    {
        content.Children.Clear();
        content.Children.Add(new ActivityIndicator { IsRunning = true, Color = Theme.Primary, Margin = new Thickness(0, 40) });
        content.Children.Add(Theme.Faint(Tr.T("Reading the photo…")).Centered());
        var uri = Uri;
        var large = await Task.Run(() => PhonePhotos.Large(uri));
        if (large is not { } got)
        {
            content.Children.Clear();
            content.Children.Add(Theme.Empty("i_image_m.png", Tr.T("This photo could not be read.")));
            return;
        }
        (picture, width, height) = got;
        if (photo is not null && PhotoLibrary.Index.Get(photo.Key) is { Failed: false } entry && entry.Modified == photo.Modified && entry.SceneVector() is { } scene)
        {
            features = new PhotoFeatures(scene, entry.Faces);
            if (entry.HasPlace)
                place = (entry.Lat, entry.Lon);
        }
        else
        {
            var analysed = await Task.Run<(PhotoFeatures? Features, double Lat, double Lon)>(() =>
            {
                var source = PhonePhotos.ReadUri(uri, isMediaStore: photo is not null);
                return source is null ? (null, double.NaN, double.NaN) : (PhotoLibrary.AnalyseNow(source), source.Lat, source.Lon);
            });
            features = analysed.Features;
            if (PhotoSearch.IsPlace(analysed.Lat, analysed.Lon))
                place = (analysed.Lat, analysed.Lon);
        }
        if (features is null)
        {
            content.Children.Clear();
            content.Children.Add(Theme.Empty("i_image_m.png", Tr.T("This photo could not be analysed.")));
            return;
        }
        Draw();
    }

    private void Draw()
    {
        if (features is not { } found || picture is null)
            return;
        content.Children.Clear();
        var bytes = picture;
        var image = new Image { Source = ImageSource.FromStream(() => new MemoryStream(bytes)), Aspect = Aspect.Fill };
        var boxes = new AbsoluteLayout { InputTransparent = true };
        for (var i = 0; i < found.Faces.Length; i++)
        {
            var face = found.Faces[i];
            var box = new Border { Stroke = Color.FromArgb(FaceTones[i % FaceTones.Length]), StrokeThickness = 2.5, BackgroundColor = Colors.Transparent, StrokeShape = Theme.Round(4) };
            AbsoluteLayout.SetLayoutBounds(box, new Rect(face.L, face.T, Math.Max(0.01, face.R - face.L), Math.Max(0.01, face.B - face.T)));
            AbsoluteLayout.SetLayoutFlags(box, Microsoft.Maui.Layouts.AbsoluteLayoutFlags.All);
            boxes.Children.Add(box);
        }
        var frame = new Grid { Children = { image, boxes } };
        var available = DeviceDisplay.MainDisplayInfo.Width / Math.Max(1, DeviceDisplay.MainDisplayInfo.Density) - 36;
        var shownHeight = Math.Min(available * height / Math.Max(1, width), 480);
        frame.HeightRequest = shownHeight;
        frame.WidthRequest = shownHeight * width / Math.Max(1, height);
        frame.HorizontalOptions = LayoutOptions.Center;
        var holder = new Border { StrokeThickness = 0, StrokeShape = Theme.Round(16), Content = frame, HorizontalOptions = LayoutOptions.Center };
        if (photo is not null)
            holder.Tapped(() => PhotoActions.View(photo));
        content.Children.Add(holder);

        content.Children.Add(Theme.Accent(Tr.T("Similar places"), () => _ = Navigation.PushAsync(Results(PhotoMode.Scene, null)), "i_image_k.png"));
        var spot = Theme.Plain(Tr.T("Same location"), () =>
        {
            if (place is not null)
                _ = Navigation.PushAsync(Results(PhotoMode.Place, null));
        });
        spot.IsEnabled = place is not null;
        content.Children.Add(spot);
        if (place is null)
            content.Children.Add(Theme.Faint(Tr.T("This photo doesn't say where it was taken."), 12));

        content.Children.Add(Theme.Section(Tr.T("People in this photo")));
        if (found.Faces.Length == 0)
        {
            content.Children.Add(Theme.Faint(Tr.T("No clear faces found. Faces that are small, blurred or turned away are left out.")));
        }
        else
        {
            var row = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Direction = Microsoft.Maui.Layouts.FlexDirection.Row };
            for (var i = 0; i < found.Faces.Length; i++)
            {
                var number = i;
                var circle = new Border
                {
                    WidthRequest = 64, HeightRequest = 64, StrokeThickness = 3, Stroke = Color.FromArgb(FaceTones[i % FaceTones.Length]),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.Ellipse(), Margin = new Thickness(0, 0, 10, 10), BackgroundColor = Theme.Surface,
                };
                var crop = new Image { Aspect = Aspect.AspectFill };
                circle.Content = crop;
                _ = CropFace(found.Faces[i], crop);
                circle.Tapped(() => _ = Navigation.PushAsync(Results(PhotoMode.Person, found.Faces[number].Print)));
                row.Children.Add(circle);
            }
            content.Children.Add(row);
            content.Children.Add(Theme.Faint(Tr.T("Tap a face to find that person's photos."), 12.5));
        }
        if (PhotoLibrary.Indexing)
            content.Children.Add(Theme.Hint(Tr.T("Indexing isn't finished: more photos will be found when it is.")));
    }

    /// <summary>The face cut out of the photo, 1.4 times its box, for its round button.</summary>
    private async Task CropFace(PhotoFace face, Image target)
    {
        var bytes = picture!;
        var (w, h) = (width, height);
        var jpeg = await Task.Run(() =>
        {
            try
            {
                using var bitmap = global::Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length);
                if (bitmap is null)
                    return null;
                var cx = (face.L + face.R) / 2 * bitmap.Width;
                var cy = (face.T + face.B) / 2 * bitmap.Height;
                var side = Math.Max((face.R - face.L) * bitmap.Width, (face.B - face.T) * bitmap.Height) * 1.4;
                var left = (int)Math.Clamp(cx - side / 2, 0, bitmap.Width - 1);
                var top = (int)Math.Clamp(cy - side / 2, 0, bitmap.Height - 1);
                var cw = (int)Math.Clamp(side, 1, bitmap.Width - left);
                var ch = (int)Math.Clamp(side, 1, bitmap.Height - top);
                using var cut = global::Android.Graphics.Bitmap.CreateBitmap(bitmap, left, top, cw, ch);
                using var stream = new MemoryStream();
                cut!.Compress(global::Android.Graphics.Bitmap.CompressFormat.Jpeg!, 85, stream);
                return stream.ToArray();
            }
            catch (Exception error) when (error is Java.Lang.Exception or IOException)
            {
                return null;
            }
        });
        if (jpeg is not null)
            target.Source = ImageSource.FromStream(() => new MemoryStream(jpeg));
    }

    private PhotoResultsPage Results(PhotoMode mode, float[]? face) =>
        new(mode, features!, place, face, photo?.Key, picture!);
}

/// <summary>
/// What a search found, most alike first, with a slider for how alike (or how near) a photo
/// must be and the likeness on each tile. Tap picks a photo, a long press opens it; picked photos
/// can go to the bin, be moved or copied to an album, or shared. For a person, "This is them"
/// and "Not them" teach the search with the picked photos. Back clears the picks first.
/// </summary>
public sealed class PhotoResultsPage : AppPage
{
    private readonly PhotoMode mode;
    private readonly PhotoFeatures query;
    private readonly (double Lat, double Lon)? place;
    private readonly string? queryKey;
    private readonly List<float[]> refs = [];
    private readonly List<float[]> negatives = [];
    private readonly HashSet<string> picked = new(StringComparer.Ordinal);
    private readonly PhotoGridView grid = new();
    private readonly Label count = Theme.Faint("", 13);
    private readonly Slider slider = new() { MinimumTrackColor = Theme.Primary, MaximumTrackColor = Theme.Track, ThumbColor = Theme.Primary };
    private readonly Label sliderText = new() { FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Theme.Primary, VerticalOptions = LayoutOptions.Center, WidthRequest = 64 };
    private readonly Switch hide = new() { IsToggled = true, OnColor = Theme.PrimarySoft, ThumbColor = Theme.Primary, VerticalOptions = LayoutOptions.Center };
    private readonly Label hideText = Theme.Faint("", 13);
    private readonly Grid hideRow;
    private readonly Label emptyText = Theme.Faint("", 14);
    private readonly Border bar;
    private readonly Label pickedText = new() { FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Theme.Text, VerticalOptions = LayoutOptions.Center };
    private readonly HorizontalStackLayout teach = new() { Spacing = 8 };
    private List<PhotoHit> hits = [];
    private bool searched;

    public PhotoResultsPage(PhotoMode mode, PhotoFeatures query, (double Lat, double Lon)? place, float[]? face, string? queryKey, byte[] picture)
        : base(mode switch { PhotoMode.Place => "Taken nearby", PhotoMode.Person => "This person", _ => "Similar places" }, tool: true)
    {
        this.mode = mode;
        this.query = query;
        this.place = place;
        this.queryKey = queryKey;
        if (face is not null)
            refs.Add(face);
        SetSub(count);
        HeaderRight.Content = new Border
        {
            WidthRequest = 52, HeightRequest = 52, StrokeThickness = 0, StrokeShape = Theme.Round(12),
            Content = new Image { Source = ImageSource.FromStream(() => new MemoryStream(picture)), Aspect = Aspect.AspectFill },
        };

        // The slider: places in metres (on a log scale, 20 m to 5 km), likeness otherwise.
        double low, high, value;
        (low, high, value) = mode switch
        {
            PhotoMode.Place => (Math.Log10(PhotoSearch.PlaceMin), Math.Log10(PhotoSearch.PlaceMax), Math.Log10(PhotoSearch.PlaceDefault)),
            PhotoMode.Person => (PhotoSearch.FaceMin, PhotoSearch.FaceMax, PhotoSearch.FaceDefault),
            _ => (PhotoSearch.SceneMin, PhotoSearch.SceneMax, PhotoSearch.SceneDefault),
        };
        slider.Maximum = high;
        slider.Minimum = low;
        slider.Value = value;
        slider.ValueChanged += (_, _) => Show(top: true);
        var sliderRow = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 6 };
        sliderRow.Add(Theme.Faint(Tr.T(mode == PhotoMode.Place ? "Within" : "At least"), 13).Centered(), 0);
        sliderRow.Add(slider, 1);
        sliderRow.Add(sliderText, 2);
        hide.Toggled += (_, _) => Show(top: false);
        hideRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, IsVisible = false };
        hideRow.Add(hideText.Centered(), 0);
        hideRow.Add(hide, 1);
        teach.Children.Add(Theme.Tonal(Tr.T("This is them ✓"), () => Teach(true)));
        teach.Children.Add(Theme.Plain(Tr.T("Not them ✗"), () => Teach(false)));
        teach.IsVisible = false;
        emptyText.HorizontalTextAlignment = TextAlignment.Center;
        emptyText.IsVisible = false;
        var top = new VerticalStackLayout
        {
            Padding = new Thickness(18, 0, 18, 8), Spacing = 6,
            Children = { PhotoFinderPage.HeaderOf(this), sliderRow, hideRow, teach, emptyText },
        };
        var layout = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        layout.Add(top, 0, 0);
        layout.Add(new PhotoGridFrame(grid), 0, 1);
        PhotoFinderPage.UseLayout(this, layout);

        grid.IsPicked = key => picked.Contains(key);
        grid.Tap = item =>
        {
            if (!picked.Remove(item.Photo.Key))
                picked.Add(item.Photo.Key);
            grid.Repaint();
            ShowPicked();
        };
        grid.LongPress = item => PhotoActions.View(item.Photo);

        // The bar over the bottom while photos are picked.
        var actions = new HorizontalStackLayout
        {
            Spacing = 6,
            Children =
            {
                Theme.IconButton("i_share_2_w.png", () => PhotoActions.Share(Picked()), Theme.SurfaceRaised, 40),
                Theme.IconButton("i_copy_w.png", () => _ = CopyOrMove(move: false), Theme.SurfaceRaised, 40),
                Theme.IconButton("i_move_right_w.png", () => _ = CopyOrMove(move: true), Theme.SurfaceRaised, 40),
                Theme.IconButton("i_trash_2_r.png", () => _ = Delete(), Theme.DangerBack, 40),
            },
        };
        var all = Theme.Link(Tr.T("All"), () =>
        {
            foreach (var tile in Tiles())
                picked.Add(tile.Photo.Key);
            grid.Repaint();
            ShowPicked();
        });
        var line = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) }, ColumnSpacing = 4 };
        line.Add(pickedText, 0);
        line.Add(all, 1);
        line.Add(actions, 2);
        bar = new Border { BackgroundColor = Theme.Sheet, StrokeThickness = 0, StrokeShape = Theme.Round(22), Padding = new Thickness(16, 8, 8, 8), Content = line, IsVisible = false };
        Float(bar);
    }

    protected override void Shown()
    {
        if (searched)
            return;
        searched = true;
        _ = Search(top: true);
    }

    private async Task Search(bool top)
    {
        count.Text = Tr.T("Searching…");
        var photos = PhotoLibrary.Index.All();
        var people = refs.ToList();
        var nots = negatives.ToList();
        hits = await Task.Run(() => mode switch
        {
            PhotoMode.Place when place is { } spot => PhotoSearch.Place(photos, spot.Lat, spot.Lon),
            PhotoMode.Person when people.Count > 0 => PhotoSearch.Person(photos, people, nots),
            _ => PhotoSearch.Scene(photos, query.Scene),
        });
        Show(top);
    }

    private List<PhotoTileItem> tiles = [];

    private IEnumerable<PhotoTileItem> Tiles() => tiles;

    /// <summary>The hits past the slider (and not moved or copied before, when hidden), with their likeness or distance.</summary>
    private void Show(bool top)
    {
        var index = PhotoLibrary.Index;
        var limit = mode == PhotoMode.Place ? Math.Pow(10, slider.Value) : slider.Value;
        sliderText.Text = mode == PhotoMode.Place ? Metres(limit) : $"{limit * 100:0}%";
        var handled = index.HandledCount;
        hideRow.IsVisible = handled > 0;
        hideText.Text = Tr.T("Hide moved and copied ({0})", handled);
        var hideHandled = hide.IsToggled && handled > 0;
        var byKey = PhotoLibrary.Photos.ToDictionary(photo => photo.Key, StringComparer.Ordinal);
        tiles = [.. hits.Where(hit => mode == PhotoMode.Place ? hit.Score <= limit : hit.Score >= limit)
                        .Where(hit => !hideHandled || !index.IsHandled(hit.Entry.Key) || hit.Entry.Key == queryKey)
                        .Select(hit => byKey.TryGetValue(hit.Entry.Key, out var photo)
                                           ? new PhotoTileItem(photo, mode == PhotoMode.Place ? Metres(hit.Score) : $"{hit.Score * 100:0}%")
                                           : null)
                        .OfType<PhotoTileItem>()];
        picked.IntersectWith(tiles.Select(tile => tile.Photo.Key));
        count.Text = Tr.T("{0} photos", tiles.Count.ToString("N0"));
        grid.ItemsSource = tiles;
        if (top && tiles.Count > 0)
            grid.ScrollTo(0, position: ScrollToPosition.Start, animate: false);
        emptyText.Text = tiles.Count > 0 ? ""
            : Tr.T(mode == PhotoMode.Place ? "No photos taken this close. Move the slider to look further away."
                                           : "No photos this alike. Move the slider to the left to see less alike ones.");
        emptyText.IsVisible = tiles.Count == 0;
        ShowPicked();
    }

    private static string Metres(double metres) => metres >= 1000 ? Tr.T("{0} km", (metres / 1000).ToString("0.#")) : Tr.T("{0} m", Math.Round(metres));

    private List<PhonePhoto> Picked() => [.. tiles.Where(tile => picked.Contains(tile.Photo.Key)).Select(tile => tile.Photo)];

    private void ShowPicked()
    {
        bar.IsVisible = picked.Count > 0;
        pickedText.Text = Tr.T("{0} picked", picked.Count);
        teach.IsVisible = mode == PhotoMode.Person && picked.Count > 0;
    }

    protected override bool OnBackButtonPressed()
    {
        if (Sheets.CloseTop())
            return true;
        if (picked.Count > 0)
        {
            picked.Clear();
            grid.Repaint();
            ShowPicked();
            return true;
        }
        return base.OnBackButtonPressed();
    }

    /// <summary>"This is them" adds the closest face of each picked photo as another example; "Not them" as a counter-example.</summary>
    private void Teach(bool them)
    {
        var index = PhotoLibrary.Index;
        foreach (var key in picked)
        {
            if (index.Get(key) is not { } entry || PhotoSearch.ClosestFace(entry, refs) is not { } face)
                continue;
            if (them && refs.Count < PhotoSearch.MaxRefs)
                refs.Add(face);
            else if (!them && negatives.Count < PhotoSearch.MaxNegatives)
                negatives.Add(face);
        }
        picked.Clear();
        grid.Repaint();
        _ = Search(top: false);
    }

    private async Task Delete()
    {
        var photos = Picked();
        if (photos.Count == 0)
            return;
        if (!PhotoActions.CanChange)
        {
            await Say(Tr.T("Deleting and moving photos needs Android 11 or later."));
            return;
        }
        string bin = Tr.T("Move to the bin (30 days to bring back)"), forever = Tr.T("Delete for good");
        var choice = await Choose(Tr.T("Delete {0} photo(s)?", photos.Count), [new("i_trash_2_w.png", bin), new("i_trash_2_r.png", forever, Danger: true)]);
        if (choice is null)
            return;
        if (!await PhotoActions.Delete(photos, permanent: choice == forever))
            return;
        var gone = photos.Select(photo => photo.Key).ToHashSet(StringComparer.Ordinal);
        PhotoLibrary.Index.Remove(gone);
        foreach (var key in gone)
            PhonePhotos.Forget(key);
        hits = [.. hits.Where(hit => !gone.Contains(hit.Entry.Key))];
        picked.Clear();
        ActivityLog.Record("photos", choice == forever ? "Deleted for good" : "Moved to the bin", Tr.T("{0} photo(s)", photos.Count));
        _ = Task.Run(PhotoLibrary.Refresh);
        Show(top: false);
    }

    /// <summary>Copy or move the picked photos to an album the user picks from the gallery's own (with how many photos each holds), or a new one.</summary>
    private async Task CopyOrMove(bool move)
    {
        var photos = Picked();
        if (photos.Count == 0)
            return;
        if (move && !PhotoActions.CanChange)
        {
            await Say(Tr.T("Deleting and moving photos needs Android 11 or later."));
            return;
        }
        var albums = PhotoActions.Albums(PhotoLibrary.Photos);
        var newAlbum = Tr.T("New album…");
        var choices = new List<SheetChoice> { new("i_folder_plus_w.png", newAlbum) };
        var byLabel = new Dictionary<string, string>();
        foreach (var (folder, photosIn) in albums.Take(40))
        {
            var label = $"{folder.TrimEnd('/')}  ·  {photosIn}";
            byLabel[label] = folder;
            choices.Add(new SheetChoice("i_folder_w.png", label));
        }
        var choice = await Choose(Tr.T(move ? "Move {0} photo(s) to" : "Copy {0} photo(s) to", photos.Count), choices);
        if (choice is null)
            return;
        string? album;
        if (choice == newAlbum)
        {
            var name = await DisplayPromptAsync(Title, Tr.T("Name of the new album (in Pictures)"), Tr.T("OK"), Tr.T("Cancel"));
            album = name is null ? null : PhotoActions.NewAlbum(name);
        }
        else
        {
            album = byLabel.GetValueOrDefault(choice);
        }
        if (album is null)
            return;
        var index = PhotoLibrary.Index;
        List<string> errors;
        int done;
        if (move)
        {
            (done, errors) = await PhotoActions.Move(photos, album);
            index.MarkHandled(photos.Select(photo => photo.Key));
        }
        else
        {
            List<long> copies;
            (copies, errors) = await PhotoActions.Copy(photos, album);
            done = copies.Count;
            // The photo and its copy both count as handled, so the copy doesn't show up as a look-alike next time.
            index.MarkHandled(photos.Select(photo => photo.Key).Concat(copies.Select(id => id.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }
        picked.Clear();
        ActivityLog.Record("photos", move ? "Moved" : "Copied", Tr.T("{0} photo(s)", done) + "  ·  " + album.TrimEnd('/'));
        _ = Task.Run(PhotoLibrary.Refresh);
        Show(top: false);
        if (errors.Count > 0)
            await Say(Tr.T(move ? "Moved {0} photo(s)." : "Copied {0} photo(s).", done) + "\n\n" + string.Join("\n", errors.Take(8)));
    }
}
#endif
