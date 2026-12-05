// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using PCButler.Core;
using PCButler.Core.Photos;
using PCButler.Photos;

namespace PCButler;

/// <summary>
/// Photo Finder: give it a photo and it finds the ones like it on this PC. Photos in the chosen
/// folders are indexed once (then only new and changed ones), all on this PC, nothing sent
/// anywhere. Three searches: the same kind of scene or place (MobileNetV3), the same spot by GPS,
/// and the same person (RetinaFace + MobileFaceNet), with "This is them" and "Not them" to
/// teach it. A slider sets how alike a photo must be; picked photos can be opened, copied,
/// moved or sent to the Recycle Bin, and moved or copied ones can be hidden from later searches.
/// </summary>
public sealed class PhotoFinderPage : Page
{
    private static readonly string[] FaceTones = ["#42d8a5", "#5aabf1", "#edb755", "#e581bc", "#b697f1", "#5cc6d6", "#d99a6c", "#9ccf6a"];

    private readonly TextBlock status = Ui.Muted("", 13);
    private readonly ProgressBar progress = new() { Width = 240, Height = 6, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button indexButton;
    private readonly Border queryCard;
    private readonly StackPanel queryBody = new();
    private readonly CardPanel results;
    private readonly PhotoGrid grid = new();
    private readonly Slider slider = new() { Width = 200, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
    private readonly TextBlock sliderText = Ui.Muted("", 12.5);
    private readonly StackPanel sliderRow;
    private readonly CheckBox hideHandled;
    private readonly DockPanel actionBar = new() { Margin = new Thickness(16, 10, 16, 12), LastChildFill = false };
    private readonly TextBlock pickedText = Ui.Muted("", 13);
    private readonly Button yesButton, noButton;
    private readonly TextBlock empty = Ui.Muted("", 14, wrap: true);

    private PhotoIndex? index;
    private OnnxPhotoModels? models;
    private PhotoAnalyzer? analyzer;
    private Task? opening;
    private List<PhotoItem> listed = [];
    private CancellationTokenSource? indexing;
    private bool listedOnce;

    // The photo searched with, and the search.
    private string? queryPath;
    private BitmapSource? queryPicture;
    private PhotoFeatures? queryFeatures;
    private (double Lat, double Lon)? queryPlace;
    private PhotoMode mode;
    private readonly List<float[]> refs = [];
    private readonly List<float[]> negatives = [];
    private List<PhotoHit> hits = [];
    private float sceneLimit = PhotoSearch.SceneDefault, faceLimit = PhotoSearch.FaceDefault, placeLimit = PhotoSearch.PlaceDefault;
    private bool settingSlider;

    public PhotoFinderPage(ToolWindow main) : base(main, "Photo Finder", "Pick a photo. Find the ones like it: the same place, the same person.")
    {
        AddAction("Choose a photo…", ChooseFile, accent: true);
        AddAction("Folders…", EditFolders);

        // The state of the index: what it is doing, and a button to stop or look again.
        indexButton = Ui.Button(Ui.T("Look again"), () =>
        {
            if (indexing is { } running)
                running.Cancel();
            else
                _ = IndexNow();
        });
        var statusRow = new DockPanel { LastChildFill = true };
        statusRow.Children.Add(indexButton.Dock(Dock.Right));
        statusRow.Children.Add(progress.Margin(12, 0, 12, 0).Dock(Dock.Right));
        statusRow.Children.Add(Ui.Row(10, Ui.Glyph("", 15, "Primary"), status));
        var statusCard = new Border { Padding = new Thickness(18, 10, 14, 10), Child = statusRow, Margin = new Thickness(0, 0, 0, 14) };
        Widgets.StyleCard(statusCard);
        Children.Add(statusCard.Dock(Dock.Top));

        // Left: the photo searched with, its faces, and the kinds of search.
        queryCard = new Border { Width = 300, Padding = new Thickness(16), Margin = new Thickness(0, 0, 14, 0), Visibility = Visibility.Collapsed,
                                 Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = queryBody } };
        Widgets.StyleCard(queryCard);

        // Right: the photos (all of them, or what a search found).
        results = new CardPanel("Your photos", "");
        slider.ValueChanged += (_, _) => SliderMoved();
        sliderRow = Ui.Row(0, Ui.Muted(Ui.T("Alike"), 12.5), slider, sliderText);
        sliderRow.Visibility = Visibility.Collapsed;
        results.Controls.Children.Add(sliderRow);
        hideHandled = Ui.Switch(Ui.T("Hide moved and copied"), true, _ => ShowHits(keepPlace: true));
        hideHandled.Margin = new Thickness(18, 0, 0, 0);
        hideHandled.Visibility = Visibility.Collapsed;
        results.Controls.Children.Add(hideHandled);

        yesButton = Ui.Button(Ui.T("This is them ✓"), () => Teach(true), accent: true);
        noButton = Ui.Button(Ui.T("Not them ✗"), () => Teach(false));
        actionBar.Children.Add(Ui.Row(6, Ui.Button(Ui.T("Select all"), () => grid.PickAll()), Ui.Button(Ui.T("Clear"), () => grid.PickNone()),
                                      pickedText.Margin(8, 0, 0, 0)));
        actionBar.Children.Add(Ui.Row(6, yesButton, noButton.Margin(0, 0, 14, 0),
                                      Ui.Button(Ui.T("Open"), () => OpenPicked()), Ui.Button(Ui.T("Show in folder"), ShowPickedInFolder),
                                      Ui.Button(Ui.T("Copy to…"), () => _ = CopyOrMove(move: false)),
                                      Ui.Button(Ui.T("Move to…"), () => _ = CopyOrMove(move: true)),
                                      Ui.Button(Ui.T("Delete"), () => _ = DeletePicked())).Dock(Dock.Right));
        actionBar.Visibility = Visibility.Collapsed;
        var body = new DockPanel();
        body.Children.Add(new Border { BorderBrush = Ui.Paint("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Child = actionBar }.Dock(Dock.Bottom));
        empty.Margin = new Thickness(30);
        empty.TextAlignment = TextAlignment.Center;
        empty.Visibility = Visibility.Collapsed;
        body.Children.Add(empty.Dock(Dock.Top));
        grid.Margin = new Thickness(16, 12, 4, 0);
        body.Children.Add(grid);
        results.SetBody(body);

        grid.Clicked += tile => _ = Find(tile.Path);
        grid.Opened += tile => OpenFile(tile.Path);
        grid.PickedChanged += ShowPicked;
        grid.MenuFor = tile =>
        {
            var menu = new ContextMenu();
            menu.Items.Add(Ui.Item(Ui.T("Open"), () => OpenFile(tile.Path)));
            menu.Items.Add(Ui.Item(Ui.T("Show in folder"), () => ShowInFolder(tile.Path)));
            menu.Items.Add(Ui.Item(Ui.T("Find photos like this"), () => _ = Find(tile.Path)));
            return menu;
        };

        var columns = new DockPanel();
        columns.Children.Add(queryCard.Dock(Dock.Left));
        columns.Children.Add(results);
        Children.Add(columns);

        // A photo dropped anywhere on the page is searched with.
        AllowDrop = true;
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] dropped && dropped.FirstOrDefault(WindowsPhotos.IsPhoto) is { } photo)
                _ = Find(photo);
        };
        status.Text = Ui.T("Getting ready…");
    }

    public override void Shown()
    {
        opening ??= Open();
    }

    /// <summary>Load the index and the models, list the photos, then index what is new.</summary>
    private async Task Open()
    {
        try
        {
            index = await Task.Run(() => new PhotoIndex(WindowsPhotos.DataFolder, WindowsPhotos.Keys));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Text = Ui.T("Photo Finder could not open its index: {0}", error.Message);
            return;
        }
        await IndexNow();
    }

    private async Task<bool> EnsureModels()
    {
        if (analyzer is not null)
            return true;
        try
        {
            models = await Task.Run(() => new OnnxPhotoModels());
            analyzer = new PhotoAnalyzer(models);
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Log.Error($"Photo Finder: the models could not be loaded: {error}");
            status.Text = Ui.T("Photo Finder's models could not be loaded. Installing PC Butler again puts them back.");
            return false;
        }
    }

    // --- the index ---

    /// <summary>Find the photos in the folders, remove what is gone, and analyse what is new or changed (newest first).</summary>
    private async Task IndexNow()
    {
        if (index is null || indexing is not null)
            return;
        indexing = new CancellationTokenSource();
        var cancel = indexing.Token;
        indexButton.Content = Ui.T("Stop");
        status.Text = Ui.T("Looking for photos…");
        var priority = ProcessPriorityClass.Normal;
        try
        {
            var folders = WindowsPhotos.Folders();
            listed = await Task.Run(() => WindowsPhotos.List(folders, cancel), cancel);
            listedOnce = true;
            if (queryPath is null)
                ShowGallery();
            if (!await EnsureModels())
                return;
            var indexer = new PhotoIndexer(index, analyzer!, WindowsPhotos.Read, WindowsPhotos.Keys);
            await Task.Run(() => indexer.RemoveGone(listed), cancel);
            var pending = indexer.Pending(listed).OrderByDescending(item => item.Taken).ToList();
            if (pending.Count > 0)
            {
                progress.Visibility = Visibility.Visible;
                progress.Maximum = pending.Count;
                // A long job in the background: the PC's other programs come first.
                using (var self = Process.GetCurrentProcess())
                {
                    priority = self.PriorityClass;
                    self.PriorityClass = ProcessPriorityClass.BelowNormal;
                }
                var last = 0L;
                var workers = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
                await indexer.Run(pending, workers, cancel, (done, total) =>
                {
                    var now = Environment.TickCount64;
                    if (done < total && now - Interlocked.Read(ref last) < 400)
                        return;
                    Interlocked.Exchange(ref last, now);
                    Dispatcher.BeginInvoke(() =>
                    {
                        progress.Value = done;
                        status.Text = Ui.T("Indexing photos: {0} of {1}. Searches already work on the ones done.", done.ToString("N0"), total.ToString("N0"));
                    });
                });
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Warning($"Photo Finder: indexing stopped: {error.Message}");
        }
        finally
        {
            if (priority != ProcessPriorityClass.BelowNormal)
            {
                try
                {
                    using var self = Process.GetCurrentProcess();
                    self.PriorityClass = priority;
                }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }
            }
            var stopped = cancel.IsCancellationRequested;
            indexing.Dispose();
            indexing = null;
            progress.Visibility = Visibility.Collapsed;
            indexButton.Content = Ui.T("Look again");
            ShowState(stopped);
            // A search made while indexing ran sees the photos done since.
            if (queryFeatures is not null)
                await Search(keepPlace: true);
        }
    }

    private void ShowState(bool stopped = false)
    {
        if (index is null)
            return;
        var all = index.All();
        var photos = all.Count(entry => !entry.Failed);
        var faces = all.Count(entry => entry.Faces.Length > 0);
        var places = all.Count(entry => entry.HasPlace);
        var text = Ui.T("{0} photos indexed  ·  {1} with faces  ·  {2} with a place", photos.ToString("N0"), faces.ToString("N0"), places.ToString("N0"));
        if (stopped)
            text = Ui.T("Indexing paused. Look again carries on where it stopped.") + "   " + text;
        status.Text = text;
    }

    private void EditFolders()
    {
        var folders = WindowsPhotos.Folders();
        var dialog = new Window
        {
            Title = Ui.T("Photo Finder's folders"), Width = 560, Height = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Window.GetWindow(this), ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
        };
        Ui.StyleWindow(dialog);
        var list = new ListBox { Margin = new Thickness(0, 10, 0, 10) };
        void Fill()
        {
            list.Items.Clear();
            foreach (var folder in folders)
                list.Items.Add(folder);
        }
        Fill();
        var add = Ui.Button(Ui.T("Add folder…"), () =>
        {
            if (Ui.PickFolder(Ui.T("A folder with photos")) is { } folder && !folders.Contains(folder, WindowsPhotos.Keys))
            {
                folders.Add(folder);
                Fill();
            }
        });
        var remove = Ui.Button(Ui.T("Remove"), () =>
        {
            if (list.SelectedItem is string folder)
            {
                folders.Remove(folder);
                Fill();
            }
        });
        var done = Ui.Button(Ui.T("Save"), () =>
        {
            dialog.DialogResult = true;
        }, accent: true);
        var buttons = new DockPanel { LastChildFill = false };
        buttons.Children.Add(Ui.Row(6, add, remove));
        buttons.Children.Add(done.Dock(Dock.Right));
        var layout = new DockPanel { Margin = new Thickness(20) };
        layout.Children.Add(Ui.Muted(Ui.T("Photo Finder indexes the photos in these folders and in the folders inside them."), 13, wrap: true).Dock(Dock.Top));
        layout.Children.Add(buttons.Dock(Dock.Bottom));
        layout.Children.Add(list);
        dialog.Content = layout;
        if (dialog.ShowDialog() != true)
            return;
        WindowsPhotos.SaveFolders(folders);
        indexing?.Cancel();
        _ = RestartIndex();
    }

    private async Task RestartIndex()
    {
        while (indexing is not null)
            await Task.Delay(100);
        await IndexNow();
    }

    // --- all photos ---

    /// <summary>Every photo found, newest first: a click searches with it.</summary>
    private void ShowGallery()
    {
        queryPath = null;
        queryFeatures = null;
        queryCard.Visibility = Visibility.Collapsed;
        sliderRow.Visibility = hideHandled.Visibility = actionBar.Visibility = Visibility.Collapsed;
        results.Title = Ui.T("Your photos");
        grid.Picking = false;
        var tiles = listed.OrderByDescending(item => item.Taken).Select(item => new PhotoTile(item.Key, "")).ToList();
        grid.Show(tiles);
        results.SetCount(tiles.Count.ToString("N0"));
        empty.Text = listedOnce && tiles.Count == 0
                         ? Ui.T("No photos in the folders yet. Add folders with Folders…, or drop a photo here.")
                         : "";
        empty.Visibility = empty.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (tiles.Count > 0)
        {
            empty.Text = Ui.T("Click a photo to find the ones like it, or choose or drop any photo.");
            empty.Visibility = Visibility.Visible;
            empty.Margin = new Thickness(16, 12, 16, 0);
            empty.TextAlignment = TextAlignment.Left;
        }
    }

    // --- searching ---

    private void ChooseFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Ui.T("A photo to search with"),
            Filter = Ui.T("Photos") + "|*.jpg;*.jpeg;*.jpe;*.jfif;*.png;*.bmp;*.webp;*.heic;*.heif;*.tif;*.tiff",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            _ = Find(dialog.FileName);
    }

    /// <summary>Search with a photo: from the index when it is there, else analysed now. Opens with similar scenes.</summary>
    public async Task Find(string path)
    {
        opening ??= Open();
        while (index is null && !opening.IsCompleted)
            await Task.Delay(100);
        if (index is null)
            return;
        status.Text = Ui.T("Reading the photo…");
        var picture = await Task.Run(() => WindowsPhotos.Full(path, 1600));
        if (picture is null)
        {
            Ui.Warn("Photo Finder", Ui.T("Windows could not read this photo."));
            ShowState();
            return;
        }
        PhotoFeatures? features = null;
        (double, double)? place = null;
        var item = await Task.Run(() => ItemOf(path));
        if (item is not null && index.Get(path) is { Failed: false } entry && entry.Modified == item.Modified && entry.SceneVector() is { } scene)
        {
            features = new PhotoFeatures(scene, entry.Faces);
            if (entry.HasPlace)
                place = (entry.Lat, entry.Lon);
        }
        else if (item is not null && await EnsureModels())
        {
            status.Text = Ui.T("Analysing the photo…");
            var analysed = await Task.Run<(PhotoFeatures Features, double Lat, double Lon)?>(() =>
            {
                var source = WindowsPhotos.Read(item);
                return source is null ? null : (analyzer!.Analyze(source.Pixels), source.Lat, source.Lon);
            });
            if (analysed is { } done)
            {
                features = done.Features;
                if (PhotoSearch.IsPlace(done.Lat, done.Lon))
                    place = (done.Lat, done.Lon);
            }
        }
        if (indexing is null)
            ShowState();
        if (features is null)
        {
            Ui.Warn("Photo Finder", Ui.T("This photo could not be analysed."));
            return;
        }
        queryPath = path;
        queryPicture = picture;
        queryFeatures = features;
        queryPlace = place;
        refs.Clear();
        negatives.Clear();
        mode = PhotoMode.Scene;
        ShowQuery();
        await Search();
    }

    private static PhotoItem? ItemOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
                return null;
            var changed = info.LastWriteTimeUtc;
            return new PhotoItem(info.FullName, changed.Ticks ^ info.Length, new DateTimeOffset(changed).ToUnixTimeMilliseconds());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The photo searched with, its faces in coloured boxes and as round buttons, and the kinds of search.</summary>
    private void ShowQuery()
    {
        if (queryPicture is not { } picture || queryFeatures is not { } features)
            return;
        queryBody.Children.Clear();
        var (w, h) = (picture.PixelWidth, picture.PixelHeight);
        var canvas = new Canvas { Width = w, Height = h };
        var faces = features.Faces;
        for (var i = 0; i < faces.Length; i++)
        {
            var face = faces[i];
            var box = new Rectangle
            {
                Width = Math.Max(1, (face.R - face.L) * w), Height = Math.Max(1, (face.B - face.T) * h), Stroke = Ui.Hex(FaceTones[i % FaceTones.Length]),
                StrokeThickness = Math.Max(2, w / 300.0), RadiusX = 4, RadiusY = 4,
            };
            Canvas.SetLeft(box, face.L * w);
            Canvas.SetTop(box, face.T * h);
            canvas.Children.Add(box);
        }
        var stack = new Grid { Width = w, Height = h };
        stack.Children.Add(new Image { Source = picture, Width = w, Height = h });
        stack.Children.Add(canvas);
        var view = new Viewbox { Child = stack, MaxHeight = 320, Stretch = Stretch.Uniform, Cursor = Cursors.Hand, ToolTip = Ui.T("Open") };
        view.MouseLeftButtonUp += (_, _) =>
        {
            if (queryPath is { } path)
                OpenFile(path);
        };
        queryBody.Children.Add(new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = view });
        var name = Ui.Muted(System.IO.Path.GetFileName(queryPath ?? ""), 12);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.ToolTip = queryPath;
        queryBody.Children.Add(name.Margin(0, 8, 0, 12));

        var scene = Ui.Button(Ui.T("Similar places"), () => _ = SwitchTo(PhotoMode.Scene), accent: mode == PhotoMode.Scene);
        scene.HorizontalAlignment = HorizontalAlignment.Stretch;
        queryBody.Children.Add(scene);
        var spot = Ui.Button(Ui.T("Same location"), () => _ = SwitchTo(PhotoMode.Place), accent: mode == PhotoMode.Place);
        spot.HorizontalAlignment = HorizontalAlignment.Stretch;
        spot.Margin = new Thickness(0, 6, 0, 0);
        spot.IsEnabled = queryPlace is not null;
        spot.ToolTip = queryPlace is null ? Ui.T("This photo doesn't say where it was taken.") : null;
        queryBody.Children.Add(spot);

        queryBody.Children.Add(Ui.Text(Ui.T("People in this photo"), 13.5, weight: FontWeights.Bold).Margin(0, 18, 0, 8));
        if (faces.Length == 0)
        {
            queryBody.Children.Add(Ui.Muted(Ui.T("No clear faces found. Faces that are small, blurred or turned away are left out."), 12, wrap: true));
        }
        else
        {
            var row = new WrapPanel();
            for (var i = 0; i < faces.Length; i++)
            {
                var number = i;
                row.Children.Add(FaceButton(picture, faces[i], FaceTones[i % FaceTones.Length], () => _ = SearchPerson(number)));
            }
            queryBody.Children.Add(row);
            queryBody.Children.Add(Ui.Muted(Ui.T("Click a face to find that person's photos."), 12, wrap: true).Margin(0, 6, 0, 0));
        }
        if (mode == PhotoMode.Person && (refs.Count > 1 || negatives.Count > 0))
            queryBody.Children.Add(Ui.Muted(Ui.T("Taught so far: {0} more of them, {1} not them.", refs.Count - 1, negatives.Count), 12, wrap: true)
                                     .Margin(0, 10, 0, 0));
        if (indexing is not null)
            queryBody.Children.Add(Ui.Text(Ui.T("Indexing isn't finished: more photos will be found when it is."), 12, "Amber", wrap: true).Margin(0, 14, 0, 0));
        var back = Ui.Button(Ui.T("All photos"), ShowGallery);
        back.HorizontalAlignment = HorizontalAlignment.Stretch;
        back.Margin = new Thickness(0, 18, 0, 0);
        queryBody.Children.Add(back);
        queryCard.Visibility = Visibility.Visible;
    }

    /// <summary>A face cut out of the photo (1.4 times its box) in a circle, ringed in its box's colour.</summary>
    private static FrameworkElement FaceButton(BitmapSource picture, PhotoFace face, string tone, Action onClick)
    {
        var (w, h) = (picture.PixelWidth, picture.PixelHeight);
        var cx = (face.L + face.R) / 2 * w;
        var cy = (face.T + face.B) / 2 * h;
        var side = Math.Max((face.R - face.L) * w, (face.B - face.T) * h) * 1.4;
        var left = (int)Math.Clamp(cx - side / 2, 0, w - 1);
        var top = (int)Math.Clamp(cy - side / 2, 0, h - 1);
        var width = (int)Math.Clamp(side, 1, w - left);
        var height = (int)Math.Clamp(side, 1, h - top);
        var crop = new CroppedBitmap(picture, new Int32Rect(left, top, width, height));
        crop.Freeze();
        var circle = new Ellipse
        {
            Width = 60, Height = 60, Stroke = Ui.Hex(tone), StrokeThickness = 3,
            Fill = new ImageBrush(crop) { Stretch = Stretch.UniformToFill },
        };
        var button = new Border { Child = circle, Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand, ToolTip = Ui.T("Find this person") };
        button.MouseLeftButtonUp += (_, _) => onClick();
        return button;
    }

    private async Task SwitchTo(PhotoMode next)
    {
        if (next == PhotoMode.Place && queryPlace is null)
            return;
        mode = next;
        ShowQuery();
        await Search();
    }

    private async Task SearchPerson(int face)
    {
        if (queryFeatures is not { } features || face >= features.Faces.Length)
            return;
        mode = PhotoMode.Person;
        refs.Clear();
        negatives.Clear();
        refs.Add(features.Faces[face].Print);
        ShowQuery();
        await Search();
    }

    /// <summary>Run the current search over the index (in the background), then show it.</summary>
    private async Task Search(bool keepPlace = false)
    {
        if (index is null || queryFeatures is not { } features)
            return;
        var photos = index.All();
        var people = refs.ToList();
        var nots = negatives.ToList();
        var place = queryPlace;
        var found = await Task.Run(() => mode switch
        {
            PhotoMode.Place when place is { } spot => PhotoSearch.Place(photos, spot.Lat, spot.Lon),
            PhotoMode.Person when people.Count > 0 => PhotoSearch.Person(photos, people, nots),
            _ => PhotoSearch.Scene(photos, features.Scene),
        });
        if (queryFeatures != features)
            return; // another photo was chosen meanwhile
        hits = found;
        results.Title = Ui.T(mode switch { PhotoMode.Place => "Taken nearby", PhotoMode.Person => "This person", _ => "Similar places and scenes" });
        settingSlider = true;
        switch (mode)
        {
            case PhotoMode.Place:
                slider.Minimum = Math.Log10(PhotoSearch.PlaceMin);
                slider.Maximum = Math.Log10(PhotoSearch.PlaceMax);
                slider.Value = Math.Log10(placeLimit);
                break;
            case PhotoMode.Person:
                slider.Minimum = PhotoSearch.FaceMin;
                slider.Maximum = PhotoSearch.FaceMax;
                slider.Value = faceLimit;
                break;
            default:
                slider.Minimum = PhotoSearch.SceneMin;
                slider.Maximum = PhotoSearch.SceneMax;
                slider.Value = sceneLimit;
                break;
        }
        settingSlider = false;
        sliderRow.Visibility = actionBar.Visibility = Visibility.Visible;
        ((TextBlock)sliderRow.Children[0]).Text = Ui.T(mode == PhotoMode.Place ? "Within" : "At least");
        yesButton.Visibility = noButton.Visibility = mode == PhotoMode.Person ? Visibility.Visible : Visibility.Collapsed;
        grid.Picking = true;
        ShowHits(keepPlace);
    }

    private void SliderMoved()
    {
        if (settingSlider)
            return;
        switch (mode)
        {
            case PhotoMode.Place:
                placeLimit = (float)Math.Pow(10, slider.Value);
                break;
            case PhotoMode.Person:
                faceLimit = (float)slider.Value;
                break;
            default:
                sceneLimit = (float)slider.Value;
                break;
        }
        ShowHits(keepPlace: false);
    }

    /// <summary>The hits past the slider (and not moved or copied before, if hidden), with their likeness or distance.</summary>
    private void ShowHits(bool keepPlace)
    {
        if (queryFeatures is null || index is null)
            return;
        sliderText.Text = mode == PhotoMode.Place ? Metres(placeLimit) : $"{(mode == PhotoMode.Person ? faceLimit : sceneLimit) * 100:0}%";
        var handled = index.HandledCount;
        hideHandled.Visibility = handled > 0 ? Visibility.Visible : Visibility.Collapsed;
        hideHandled.Content = Ui.T("Hide moved and copied ({0})", handled);
        var hide = hideHandled.IsChecked == true && handled > 0;
        var shown = hits.Where(hit => mode == PhotoMode.Place ? hit.Score <= placeLimit
                                                                  : hit.Score >= (mode == PhotoMode.Person ? faceLimit : sceneLimit))
                        .Where(hit => !hide || !index.IsHandled(hit.Entry.Key) || WindowsPhotos.Keys.Equals(hit.Entry.Key, queryPath))
                        .Select(hit => new PhotoTile(hit.Entry.Key, mode == PhotoMode.Place ? Metres(hit.Score) : $"{hit.Score * 100:0}%"))
                        .ToList();
        if (keepPlace)
            grid.Update(shown);
        else
            grid.Show(shown, keepPicked: true);
        results.SetCount(shown.Count.ToString("N0"));
        empty.Margin = new Thickness(30);
        empty.TextAlignment = TextAlignment.Center;
        empty.Text = shown.Count == 0 ? Ui.T(mode == PhotoMode.Place ? "No photos taken this close. Move the slider to look further away."
                                                                     : "No photos this alike. Move the slider to the left to see less alike ones.")
                                      : "";
        empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string Metres(float metres) => metres >= 1000 ? Ui.T("{0} km", (metres / 1000).ToString("0.#")) : Ui.T("{0} m", Math.Round(metres));

    /// <summary>
    /// "This is them": the face in each picked photo most like the person becomes another
    /// example, so more of their photos are found. "Not them": it becomes a counter-example, and
    /// faces more like it than like the person are left out.
    /// </summary>
    private void Teach(bool them)
    {
        if (index is null || mode != PhotoMode.Person || grid.Picked.Count == 0)
            return;
        foreach (var path in grid.Picked)
        {
            if (index.Get(path) is not { } entry || PhotoSearch.ClosestFace(entry, refs) is not { } face)
                continue;
            if (them && refs.Count < PhotoSearch.MaxRefs)
                refs.Add(face);
            else if (!them && negatives.Count < PhotoSearch.MaxNegatives)
                negatives.Add(face);
        }
        grid.PickNone();
        ShowQuery();
        _ = Search(keepPlace: true);
    }

    // --- picked photos ---

    private void ShowPicked()
    {
        var count = grid.Picked.Count;
        pickedText.Text = count == 0 ? Ui.T("Click photos to pick them; double-click opens one.") : Ui.T("{0} picked", count);
        foreach (var button in ((StackPanel)actionBar.Children[1]).Children.OfType<Button>())
            button.IsEnabled = count > 0;
    }

    private List<string> Picked() => [.. grid.Tiles.Select(tile => tile.Path).Where(grid.Picked.Contains)];

    private static void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Ui.Warn("Photo Finder", error.Message);
        }
    }

    private void OpenPicked()
    {
        foreach (var path in Picked().Take(10))
            OpenFile(path);
    }

    private static void ShowInFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Ui.Warn("Photo Finder", error.Message);
        }
    }

    private void ShowPickedInFolder()
    {
        if (Picked().FirstOrDefault() is { } path)
            ShowInFolder(path);
    }

    /// <summary>
    /// Copy or move the picked photos to a folder the user picks. Moves are logged in History (Undo
    /// puts them back). Both the photo and its copy count as handled, so neither shows up again in
    /// later searches while "Hide moved and copied" is on.
    /// </summary>
    private async Task CopyOrMove(bool move)
    {
        var paths = Picked();
        if (paths.Count == 0 || index is null)
            return;
        if (Ui.PickFolder(move ? "Move the photos to" : "Copy the photos to") is not { } folder)
            return;
        var errors = new List<string>();
        var done = new List<(string From, string To)>();
        await Task.Run(() =>
        {
            foreach (var path in paths)
            {
                try
                {
                    if (System.IO.Path.GetDirectoryName(path) is { } here && WindowsPhotos.Keys.Equals(System.IO.Path.GetFullPath(here).TrimEnd('\\'), System.IO.Path.GetFullPath(folder).TrimEnd('\\')))
                        continue; // already there
                    var destination = Sorter.UniqueDestination(folder, System.IO.Path.GetFileName(path));
                    if (move)
                        File.Move(path, destination);
                    else
                        File.Copy(path, destination);
                    done.Add((path, destination));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    errors.Add($"{System.IO.Path.GetFileName(path)}: {error.Message}");
                }
            }
            if (move && done.Count > 0)
                History.AddRun([.. done.Select(pair => new List<string> { pair.From, pair.To })]);
            // The index keeps each photo's prints under its new name, so nothing is analysed again.
            foreach (var (from, to) in done)
            {
                if (index.Get(from) is { } entry && ItemOf(to) is { } item)
                {
                    index.Put(new PhotoEntry
                    {
                        Key = item.Key, Modified = item.Modified, Taken = entry.Taken, Scene = entry.Scene, SceneLength = entry.SceneLength,
                        Lat = entry.Lat, Lon = entry.Lon, Faces = entry.Faces,
                    });
                }
            }
            if (move)
                index.Remove(done.Select(pair => pair.From));
            index.MarkHandled(done.SelectMany(pair => new[] { pair.From, pair.To }));
            index.Flush(force: true);
        });
        if (move)
        {
            var moved = new HashSet<string>(done.Select(pair => pair.From), WindowsPhotos.Keys);
            var renamed = done.ToDictionary(pair => pair.From, pair => pair.To, WindowsPhotos.Keys);
            hits = [.. hits.Select(hit => renamed.TryGetValue(hit.Entry.Key, out var to) && index.Get(to) is { } entry ? hit with { Entry = entry } : hit)];
            listed = [.. listed.Select(item => moved.Contains(item.Key) ? item with { Key = renamed[item.Key] } : item)];
            if (queryPath is { } query && renamed.TryGetValue(query, out var newQuery))
                queryPath = newQuery;
            Main.RefreshPreview();
        }
        grid.PickNone();
        ShowHits(keepPlace: true);
        var verb = move ? "Moved {0} photo(s)." : "Copied {0} photo(s).";
        if (errors.Count > 0)
            Ui.ReportResult(Ui.T(verb, done.Count), errors);
        else
            status.Text = Ui.T(verb, done.Count) + "  " + Ui.T("They are hidden from later searches while “Hide moved and copied” is on.");
    }

    /// <summary>Send the picked photos to the Recycle Bin (History can bring them back), or delete them for good.</summary>
    private async Task DeletePicked()
    {
        var paths = Picked();
        if (paths.Count == 0 || index is null)
            return;
        var how = DeleteHowDialog.Ask(Window.GetWindow(this), Ui.T("Delete {0} photo(s)?", paths.Count));
        if (how is null)
            return;
        var permanent = how == "permanent";
        var (count, errors) = await Task.Run(() => Sorter.DeleteFiles(paths, permanent));
        var gone = paths.Where(path => !File.Exists(path)).ToHashSet(WindowsPhotos.Keys);
        index.Remove(gone);
        foreach (var path in gone)
            PhotoGrid.Forget(path);
        hits = [.. hits.Where(hit => !gone.Contains(hit.Entry.Key))];
        listed = [.. listed.Where(item => !gone.Contains(item.Key))];
        grid.PickNone();
        ShowHits(keepPlace: true);
        Main.RefreshPreview();
        if (errors.Count > 0)
            Ui.ReportResult(Ui.T(permanent ? "Deleted {0} photo(s) for good." : "Sent {0} photo(s) to the Recycle Bin.", count), errors);
        else
            status.Text = Ui.T(permanent ? "Deleted {0} photo(s) for good." : "Sent {0} photo(s) to the Recycle Bin.", count);
    }

    public override void Closing()
    {
        indexing?.Cancel();
        index?.Dispose();
    }
}
