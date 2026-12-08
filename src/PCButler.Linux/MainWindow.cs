// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using PCButler.Core;
using PCButler.Linux.Pages;

namespace PCButler.Linux;

/// <summary>A tool's page. Built when it is opened; Leave is called when another page replaces it.</summary>
internal abstract class Page : UserControl
{
    public abstract string Title { get; }
    public virtual void Shown() { }
    public virtual void Leave() { }

    /// <summary>A page's usual frame: a heading line, then the content, scrolling when tall.</summary>
    protected static ScrollViewer Scroll(Control content) => new()
    {
        Content = new Border { Padding = new Thickness(26, 6, 26, 26), Child = content },
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
    };

    protected static string T(string english, params object[] arguments) => Tr.T(english, arguments);
}

/// <summary>One tool on the board.</summary>
internal sealed record Tool(string Key, string Name, string Line, string Letters, IBrush Color, Func<Page> Make);

internal sealed record ToolGroup(string Name, string Line, IBrush Color, Tool[] Tools);

internal static class Tools
{
    public static ToolGroup[] Groups =>
    [
        new("Files", "Find, sort and tidy your files", Ui.Primary,
        [
            new("search", "Search", "Find any file by name, instantly", "Se", Ui.Primary, () => new SearchPage()),
            new("sorter", "Sorter", "Sort Downloads into folders by type", "So", Ui.Primary, () => new SorterPage()),
            new("duplicates", "Duplicates", "Find copies of the same file", "Du", Ui.Primary, () => new DuplicatesPage()),
            new("storage", "Storage", "See what takes up the space", "St", Ui.Primary, () => new StoragePage()),
        ]),
        new("Clean up", "Free space safely", Ui.Amber,
        [
            new("cleaner", "Cleaner", "Caches, temporary files and logs", "Cl", Ui.Amber, () => new CleanerPage()),
            new("shredder", "Shredder", "Delete files so they can't be recovered", "Sh", Ui.Amber, () => new ShredderPage()),
        ]),
        new("Network", "Your connection and the devices on it", Ui.Blue,
        [
            new("internet", "Internet", "Speed test and your addresses", "In", Ui.Blue, () => new InternetPage()),
            new("lan", "Scan LAN", "Every device on your network", "La", Ui.Blue, () => new LanPage()),
        ]),
        new("Share & protect", "Move files between devices, keep them safe", Ui.Lilac,
        [
            new("courier", "Courier", "Send files to your PCs and phone", "Co", Ui.Lilac, () => new CourierPage()),
            new("clipboard", "Clipboard", "Everything you copied, kept", "Cb", Ui.Lilac, () => new ClipboardPage()),
            new("vault", "Vault", "Encrypted, password-protected files", "Va", Ui.Lilac, () => new VaultPage()),
        ]),
        new("History", "What PC Butler did, and undo", Ui.MutedBrush,
        [
            new("history", "History", "Undo sorting and see past runs", "Hi", Ui.MutedBrush, () => new HistoryPage()),
        ]),
    ];

    public static IEnumerable<Tool> All => Groups.SelectMany(group => group.Tools);
}

internal sealed class MainWindow : Window
{
    private readonly ContentControl body = new();
    private readonly TextBlock title = Ui.Text("", 17, bold: true, wrap: false);
    private readonly Button back;
    private readonly TextBox find;
    private Page? page;

    public MainWindow()
    {
        Ui.Main = this;
        Title = AppInfo.Name;
        Icon = Ui.WindowIcon();
        Width = 1040;
        Height = 760;
        MinWidth = 720;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FlowDirection = Tr.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        back = Ui.Button("‹  " + Ui.T("Home"), ShowBoard);
        back.IsVisible = false;
        find = Ui.Field("", Ui.T("Find a tool…"), 220);
        find.TextChanged += (_, _) => ShowBoard(find.Text ?? "");
        find.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Found(find.Text ?? "").FirstOrDefault() is { } first)
                Open(first);
        };
        var settings = Ui.Button(Ui.T("Settings"), () => Open(new SettingsPage()));
        var help = Ui.Button(Ui.T("Help & about"), () => Open(new AboutPage()));

        var names = Ui.Column(0, Ui.Text(AppInfo.Name, 17, bold: true), Ui.Muted(Ui.T("For Linux") + "  ·  " + LinuxInfo.Version, 11.5));
        var header = new DockPanel { Margin = new Thickness(22, 16, 22, 12) };
        var left = Ui.Row(12, Ui.Logo(36), names, back, title);
        var right = Ui.Row(8, find, settings, help);
        DockPanel.SetDock(right, Dock.Right);
        header.Children.Add(right);
        header.Children.Add(left);

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var line = new Border { Height = 1, Background = Ui.Line };
        DockPanel.SetDock(line, Dock.Top);
        root.Children.Add(line);
        root.Children.Add(body);
        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && page is not null)
                ShowBoard();
        };
        Opened += (_, _) => Services.Start();
        Closing += (_, e) =>
        {
            // Closing the window keeps PC Butler running in the tray, as on Windows: Courier and
            // clipboard history go on. Quit in the tray's menu really ends it.
            if (!Ending)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            page?.Leave();
        };
        ShowBoard();
    }

    /// <summary>Set before the window really closes: Quit, or a rebuild for a new language.</summary>
    public bool Ending { get; set; }

    /// <summary>
    /// Hide the window and let go of what only the window needs (the open page, the board, the
    /// file list Search keeps), so PC Butler stays small in the background.
    /// </summary>
    public void HideToTray()
    {
        page?.Leave();
        page = null;
        body.Content = null;
        find.Text = "";
        Hide();
        FileIndex.Release();
        Memory.TrimSoon();
    }

    /// <summary>Back from the tray: shown, in front, with the board built again.</summary>
    public void Restore()
    {
        if (body.Content is null)
            ShowBoard();
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    private static List<Tool> Found(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return [];
        return Tools.All.Where(tool => Matches(tool.Name, text) || Matches(tool.Line, text) || Matches(Tr.T(tool.Name), text) || Matches(Tr.T(tool.Line), text)).ToList();
    }

    private static bool Matches(string value, string text) => value.Contains(text, StringComparison.CurrentCultureIgnoreCase);

    public void ShowBoard() => ShowBoard("");

    private void ShowBoard(string filter)
    {
        page?.Leave();
        page = null;
        back.IsVisible = false;
        title.Text = "";
        var found = Found(filter);
        var panel = new StackPanel { Spacing = 0, Margin = new Thickness(22, 16, 22, 22) };
        if (filter.Trim().Length > 0)
        {
            panel.Children.Add(Ui.Muted(found.Count == 0 ? Ui.T("No tool matches that.") : Ui.T("Press Enter to open the first one."), 13));
            var grid = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var tool in found)
                grid.Children.Add(Tile(tool));
            panel.Children.Add(grid);
        }
        else
        {
            var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
            var index = 0;
            foreach (var group in Tools.Groups)
            {
                var card = GroupCard(group);
                card.Margin = new Thickness(index % 2 == 0 ? 0 : 7, 0, index % 2 == 0 ? 7 : 0, 14);
                Grid.SetColumn(card, index % 2);
                Grid.SetRow(card, index / 2);
                if (columns.RowDefinitions.Count <= index / 2)
                    columns.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                columns.Children.Add(card);
                index++;
            }
            panel.Children.Add(columns);
            panel.Children.Add(Ui.Muted(Services.Running(), 12));
        }
        body.Content = new ScrollViewer { Content = panel };
    }

    private Border GroupCard(ToolGroup group)
    {
        var list = new StackPanel { Spacing = 8, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var tool in group.Tools)
            list.Children.Add(Tile(tool));
        var head = Ui.Row(10, new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = group.Color },
                          Ui.Column(0, Ui.Text(Ui.T(group.Name), 15.5, bold: true), Ui.Muted(Ui.T(group.Line), 12)));
        return new Border
        {
            Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16),
            Padding = new Thickness(16), Child = Ui.Column(0, head, list),
        };
    }

    private Button Tile(Tool tool)
    {
        var button = new Button
        {
            Content = Ui.Row(12, Ui.Badge(tool.Letters, tool.Color, 38),
                             Ui.Column(1, Ui.Text(Ui.T(tool.Name), 14.5, bold: true), Ui.Muted(Ui.T(tool.Line), 12))),
            MinWidth = 300,
        };
        button.Classes.Add("tile");
        button.Click += (_, _) => Open(tool);
        return button;
    }

    public void Open(Tool tool) => Open(tool.Make());

    public void Open(string key)
    {
        if (Tools.All.FirstOrDefault(tool => tool.Key == key) is { } tool)
            Open(tool);
    }

    public void Open(Page next)
    {
        page?.Leave();
        page = next;
        find.Text = "";
        back.IsVisible = true;
        title.Text = next.Title;
        body.Content = next;
        next.Shown();
    }

    /// <summary>Switch language: the window is rebuilt so every text and the direction change.</summary>
    public static void Rebuild()
    {
        if (Ui.Main is not { } old)
            return;
        var fresh = new MainWindow { Width = old.Width, Height = old.Height, Position = old.Position, WindowStartupLocation = WindowStartupLocation.Manual };
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = fresh;
        fresh.Show();
        fresh.Open(new SettingsPage());
        old.Ending = true;
        old.Close();
    }
}
