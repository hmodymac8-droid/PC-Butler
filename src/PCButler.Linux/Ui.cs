// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using PCButler.Core;

namespace PCButler.Linux;

/// <summary>The look shared by every page: the Windows app's dark theme and its green accent, and small builders for controls.</summary>
internal static class Ui
{
    public const string FontName = "avares://pcbutler/Assets/Fonts#Nunito";
    public const string ArabicFontName = "avares://pcbutler/Assets/Fonts#Almarai";

    public static readonly IBrush Background = Brush("#080a0e");
    public static readonly IBrush Card = Brush("#101216");
    public static readonly IBrush Secondary = Brush("#181b1f");
    public static readonly IBrush Raised = Brush("#23272c");
    public static readonly IBrush Line = Brush("#22252b");
    public static readonly IBrush TextBrush = Brush("#e8ebf0");
    public static readonly IBrush MutedBrush = Brush("#8a9098");
    public static readonly IBrush Dim = Brush("#5c5f64");
    public static readonly IBrush Primary = Brush("#42d8a5");
    public static readonly IBrush PrimaryText = Brush("#06150f");
    public static readonly IBrush PrimaryTint = Brush("#0a231b");
    public static readonly IBrush Amber = Brush("#edb755");
    public static readonly IBrush Red = Brush("#f45a56");
    public static readonly IBrush Blue = Brush("#5aabf1");
    public static readonly IBrush Lilac = Brush("#b697f1");

    public static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

    public static FontFamily Font { get; } = new($"{FontName}, {ArabicFontName}");

    public static string T(string english, params object[] arguments) => Tr.T(english, arguments);

    public static void AddStyles(Styles styles)
    {
        styles.Add(new Style(x => x.OfType<Window>())
        {
            Setters = { new Setter(TemplatedControl.BackgroundProperty, Background), new Setter(TemplatedControl.FontFamilyProperty, Font),
                        new Setter(TemplatedControl.ForegroundProperty, TextBrush) },
        });
        styles.Add(new Style(x => x.OfType<TextBlock>())
        {
            Setters = { new Setter(TextBlock.FontFamilyProperty, Font) },
        });
        styles.Add(new Style(x => x.OfType<Button>())
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Raised), new Setter(TemplatedControl.ForegroundProperty, TextBrush),
                new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(8)), new Setter(TemplatedControl.PaddingProperty, new Thickness(14, 7)),
                new Setter(TemplatedControl.FontFamilyProperty, Font), new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Hand)),
            },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("primary"))
        {
            Setters = { new Setter(TemplatedControl.BackgroundProperty, Primary), new Setter(TemplatedControl.ForegroundProperty, PrimaryText),
                        new Setter(TemplatedControl.FontWeightProperty, FontWeight.Bold) },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("primary").Class(":pointerover").Template().OfType<ContentPresenter>())
        {
            Setters = { new Setter(ContentPresenter.BackgroundProperty, Brush("#5fe0b6")), new Setter(ContentPresenter.ForegroundProperty, PrimaryText) },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("danger"))
        {
            Setters = { new Setter(TemplatedControl.ForegroundProperty, Red) },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("link"))
        {
            Setters = { new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent), new Setter(TemplatedControl.ForegroundProperty, Primary),
                        new Setter(TemplatedControl.PaddingProperty, new Thickness(4, 2)) },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("tile"))
        {
            Setters = { new Setter(TemplatedControl.BackgroundProperty, Secondary), new Setter(TemplatedControl.PaddingProperty, new Thickness(12)),
                        new Setter(Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
                        new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch),
                        new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(12)) },
        });
        styles.Add(new Style(x => x.OfType<TextBox>())
        {
            Setters = { new Setter(TemplatedControl.FontFamilyProperty, Font), new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(8)) },
        });
        styles.Add(new Style(x => x.OfType<ProgressBar>())
        {
            Setters = { new Setter(TemplatedControl.ForegroundProperty, Primary), new Setter(Layoutable.MinHeightProperty, 6.0) },
        });
        styles.Add(new Style(x => x.OfType<CheckBox>())
        {
            Setters = { new Setter(TemplatedControl.FontFamilyProperty, Font) },
        });
    }

    // --- text ---

    public static TextBlock Text(string text, double size = 14, bool bold = false, IBrush? brush = null, bool wrap = true) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal, Foreground = brush ?? TextBrush,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
    };

    public static TextBlock Muted(string text, double size = 13) => Text(text, size, brush: MutedBrush);

    public static TextBlock Heading(string text) => Text(text, 17, bold: true);

    // --- containers ---

    public static Border CardOf(Control content, double padding = 18) => new()
    {
        Background = Card, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
        Padding = new Thickness(padding), Child = content, Margin = new Thickness(0, 0, 0, 14),
    };

    public static StackPanel Column(double spacing, params Control?[] children)
    {
        var panel = new StackPanel { Spacing = spacing };
        foreach (var child in children)
            if (child is not null)
                panel.Children.Add(child);
        return panel;
    }

    public static StackPanel Row(double spacing, params Control?[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var child in children)
            if (child is not null)
            {
                if (child is Layoutable layoutable && layoutable.VerticalAlignment == VerticalAlignment.Stretch)
                    layoutable.VerticalAlignment = VerticalAlignment.Center;
                panel.Children.Add(child);
            }
        return panel;
    }

    public static WrapPanel Wrap(params Control[] children)
    {
        var panel = new WrapPanel();
        foreach (var child in children)
        {
            child.Margin = new Thickness(0, 0, 8, 8);
            panel.Children.Add(child);
        }
        return panel;
    }

    // --- controls ---

    public static Button Button(string text, Action click, string? kind = null)
    {
        var button = new Button { Content = text };
        if (kind is not null)
            button.Classes.Add(kind);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button Button(string text, Func<Task> click, string? kind = null)
    {
        var button = new Button { Content = text };
        if (kind is not null)
            button.Classes.Add(kind);
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            try
            {
                await click();
            }
            catch (Exception error)
            {
                Log.Warning($"{text}: {error}");
                await Dialogs.Message(T("Something went wrong"), error.Message);
            }
            finally
            {
                button.IsEnabled = true;
            }
        };
        return button;
    }

    public static TextBox Field(string text = "", string watermark = "", double width = double.NaN) => new()
    {
        Text = text, Watermark = watermark, Width = width, MinWidth = double.IsNaN(width) ? 120 : 0,
    };

    public static CheckBox Check(string text, bool on, Action<bool>? changed = null)
    {
        var box = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on };
        if (changed is not null)
            box.IsCheckedChanged += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    /// <summary>A small coloured badge with a few letters: the tools' icons (Linux has no shared icon font to rely on).</summary>
    public static Border Badge(string letters, IBrush color, double size = 40) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28), Background = color,
        Child = new TextBlock
        {
            Text = letters, FontSize = size * 0.38, FontWeight = FontWeight.Bold, Foreground = PrimaryText,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    public static Image Logo(double size)
    {
        using var stream = AssetLoader.Open(new Uri("avares://pcbutler/Assets/icon.png"));
        return new Image { Source = new Bitmap(stream), Width = size, Height = size };
    }

    public static WindowIcon WindowIcon()
    {
        using var stream = AssetLoader.Open(new Uri("avares://pcbutler/Assets/icon.png"));
        return new WindowIcon(stream);
    }

    // --- numbers ---

    public static string Size(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes} {T(units[0])}" : $"{value:0.#} {T(units[unit])}";
    }

    public static string Speed(double bytesPerSecond) => Size((long)bytesPerSecond) + T("/s");

    public static void OnUi(Action action) => Dispatcher.UIThread.Post(action);

    /// <summary>The window everything is shown in.</summary>
    public static MainWindow? Main { get; set; }

    // --- pickers ---

    public static async Task<List<string>> PickFiles(string title, bool many = true)
    {
        if (Main is null)
            return [];
        var files = await Main.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = many });
        return files.Select(file => file.TryGetLocalPath()).OfType<string>().ToList();
    }

    public static async Task<string?> PickFolder(string title, string? start = null)
    {
        if (Main is null)
            return null;
        var options = new FolderPickerOpenOptions { Title = title, AllowMultiple = false };
        if (start is not null && Directory.Exists(start))
            options.SuggestedStartLocation = await Main.StorageProvider.TryGetFolderFromPathAsync(start);
        var folders = await Main.StorageProvider.OpenFolderPickerAsync(options);
        return folders.Select(folder => folder.TryGetLocalPath()).OfType<string>().FirstOrDefault();
    }

    public static async Task<List<string>> PickFolders(string title)
    {
        if (Main is null)
            return [];
        var folders = await Main.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = true });
        return folders.Select(folder => folder.TryGetLocalPath()).OfType<string>().ToList();
    }

    /// <summary>Files dropped on a control, as local paths.</summary>
    public static void AcceptDrops(Control target, Action<List<string>> dropped)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None);
        target.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            var paths = e.Data.GetFiles()?.Select(item => item.TryGetLocalPath()).OfType<string>().ToList() ?? [];
            if (paths.Count > 0)
                dropped(paths);
        });
    }

    public static async Task CopyText(string text)
    {
        if (Main?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }
}

/// <summary>Message, question and text-entry windows.</summary>
internal static class Dialogs
{
    private static Window Shell(string title, Control body, double width = 440)
    {
        var window = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Icon = Ui.WindowIcon(),
            FlowDirection = Tr.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Content = new Border { Padding = new Thickness(22), Child = body },
        };
        return window;
    }

    private static async Task<T?> Show<T>(Window window)
    {
        if (Ui.Main is { IsVisible: true } owner)
            return await window.ShowDialog<T?>(owner);
        var done = new TaskCompletionSource<T?>();
        window.Closed += (_, _) => done.TrySetResult(default);
        window.Show();
        return await done.Task;
    }

    private static StackPanel Buttons(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        foreach (var button in buttons)
            row.Children.Add(button);
        return row;
    }

    public static async Task Message(string title, string text)
    {
        Window? window = null;
        var ok = Ui.Button(Ui.T("OK"), () => window!.Close(), "primary");
        window = Shell(title, Ui.Column(8, Ui.Heading(title), new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Ui.MutedBrush }, Buttons(ok)));
        await Show<object>(window);
    }

    public static async Task<bool> Confirm(string title, string text, string yes = "OK", bool danger = false)
    {
        Window? window = null;
        var answer = false;
        var go = Ui.Button(Ui.T(yes), () => { answer = true; window!.Close(); }, danger ? "danger" : "primary");
        var cancel = Ui.Button(Ui.T("Cancel"), () => window!.Close());
        window = Shell(title, Ui.Column(8, Ui.Heading(title), Ui.Muted(text, 14), Buttons(cancel, go)));
        await Show<object>(window);
        return answer;
    }

    /// <summary>Ask for a line of text; null when cancelled.</summary>
    public static async Task<string?> Prompt(string title, string label, string text = "", bool password = false, string yes = "OK")
    {
        Window? window = null;
        string? answer = null;
        var field = Ui.Field(text);
        if (password)
            field.PasswordChar = '•';
        void Done()
        {
            answer = field.Text ?? "";
            window!.Close();
        }
        field.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Done();
        };
        var go = Ui.Button(Ui.T(yes), Done, "primary");
        var cancel = Ui.Button(Ui.T("Cancel"), () => window!.Close());
        window = Shell(title, Ui.Column(10, Ui.Heading(title), label.Length > 0 ? Ui.Muted(label, 14) : null, field, Buttons(cancel, go)));
        window.Opened += (_, _) => field.Focus();
        await Show<object>(window);
        return answer;
    }

    /// <summary>Pick one of several choices; null when cancelled.</summary>
    public static async Task<int?> Choose(string title, string text, IReadOnlyList<string> choices)
    {
        Window? window = null;
        int? answer = null;
        var list = Ui.Column(6);
        for (var index = 0; index < choices.Count; index++)
        {
            var chosen = index;
            var button = Ui.Button(choices[index], () => { answer = chosen; window!.Close(); }, "tile");
            list.Children.Add(button);
        }
        var cancel = Ui.Button(Ui.T("Cancel"), () => window!.Close());
        window = Shell(title, Ui.Column(10, Ui.Heading(title), text.Length > 0 ? Ui.Muted(text, 14) : null, list, Buttons(cancel)));
        await Show<object>(window);
        return answer;
    }
}

internal static class ControlExtensions
{
    public static T WithMargin<T>(this T control, double left, double top, double right, double bottom) where T : Control
    {
        control.Margin = new Thickness(left, top, right, bottom);
        return control;
    }

    public static T WithWidth<T>(this T control, double width) where T : Control
    {
        control.Width = width;
        return control;
    }

    public static T Docked<T>(this T control, Dock dock) where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }

    public static T Hidden<T>(this T control) where T : Control
    {
        control.IsVisible = false;
        return control;
    }
}
