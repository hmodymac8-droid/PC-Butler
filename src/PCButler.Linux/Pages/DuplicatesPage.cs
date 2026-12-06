// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>Find copies of the same file in a folder, keep one of each, and send the rest to the Trash.</summary>
internal sealed class DuplicatesPage : Page
{
    private readonly TextBox folder;
    private readonly ComboBox mode = new() { MinWidth = 260 };
    private readonly CheckBox recursive;
    private readonly TextBlock status = Ui.Muted("");
    private readonly StackPanel results = Ui.Column(10);
    private readonly ProgressBar busy = new() { IsIndeterminate = true, IsVisible = false };
    private readonly Dictionary<DuplicateEntry, CheckBox> picks = [];
    private CancellationTokenSource? cancel;

    public override string Title => T("Duplicates");

    public DuplicatesPage()
    {
        var settings = ConfigStore.Load().Duplicates;
        folder = Ui.Field(settings.Folder.Length > 0 ? settings.Folder : ConfigStore.DetectDownloadsFolder());
        folder.HorizontalAlignment = HorizontalAlignment.Stretch;
        recursive = Ui.Check(T("Include subfolders"), settings.Recursive);
        foreach (var (_, label) in Duplicates.Modes)
            mode.Items.Add(T(label));
        mode.SelectedIndex = Math.Max(0, Array.FindIndex(Duplicates.Modes, item => item.Key == settings.Mode));

        var browse = Ui.Button(T("Browse…"), async () =>
        {
            if (await Ui.PickFolder(T("Folder to look in"), folder.Text) is { } picked)
                folder.Text = picked;
        });
        var folderRow = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        browse.Margin = new Avalonia.Thickness(8, 0, 0, 0);
        folderRow.Children.Add(browse);
        folderRow.Children.Add(folder);

        Content = Scroll(Ui.Column(0,
            Ui.Muted(T("Copies are compared by content (or by name, if you choose). One file of each group is kept; the others go to the Trash, so they can be brought back.")).WithMargin(0, 0, 0, 14),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Where to look")), folderRow, recursive,
                Ui.Row(10, Ui.Muted(T("Compare by")), mode),
                Ui.Row(8, Ui.Button(T("Find duplicates"), Scan, "primary"), Ui.Button(T("Stop"), () => cancel?.Cancel())),
                busy, status)),
            results));
    }

    public override void Leave() => cancel?.Cancel();

    private async Task Scan()
    {
        var root = folder.Text?.Trim() ?? "";
        if (!Directory.Exists(root))
        {
            status.Text = T("That folder does not exist.");
            return;
        }
        var key = Duplicates.Modes[Math.Max(0, mode.SelectedIndex)].Key;
        var deep = recursive.IsChecked == true;
        var config = ConfigStore.Load();
        (config.Duplicates.Folder, config.Duplicates.Mode, config.Duplicates.Recursive, config.Duplicates.Source) = (root, key, deep, "folder");
        ConfigStore.Save(config);
        cancel?.Cancel();
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        busy.IsVisible = true;
        results.Children.Clear();
        picks.Clear();
        status.Text = T("Looking…");
        try
        {
            var groups = await Task.Run(() =>
            {
                var files = Duplicates.Collect([root], deep, token);
                return Duplicates.Find(files, key, token, (text, values) => Ui.OnUi(() => status.Text = T(text, values)));
            }, token);
            Show(groups);
        }
        catch (OperationCanceledException)
        {
            status.Text = T("Stopped.");
        }
        finally
        {
            busy.IsVisible = false;
        }
    }

    private void Show(List<DuplicateGroup> groups)
    {
        results.Children.Clear();
        picks.Clear();
        if (groups.Count == 0)
        {
            status.Text = T("No duplicates found.");
            return;
        }
        var spare = groups.Sum(group => group.Files.Skip(1).Sum(file => file.Size));
        status.Text = T("{0} group(s) of copies; {1} can be freed.", groups.Count, Ui.Size(spare));
        var actions = Ui.Row(8,
            Ui.Button(T("Keep the newest"), () => Pick(groups, newest: true)),
            Ui.Button(T("Keep the oldest"), () => Pick(groups, newest: false)),
            Ui.Button(T("Move ticked to the Trash"), () => Remove(groups), "primary"));
        results.Children.Add(Ui.CardOf(actions, 12));
        foreach (var group in groups.Take(400))
        {
            var rows = Ui.Column(4);
            var first = true;
            foreach (var file in group.Files)
            {
                var box = new CheckBox { IsChecked = !first, VerticalAlignment = VerticalAlignment.Center };
                first = false;
                picks[file] = box;
                var line = Ui.Column(0, Ui.Text(file.Name, 13.5, bold: true, wrap: false),
                                     Ui.Muted($"{Path.GetDirectoryName(file.Path)}  ·  {Ui.Size(file.Size)}  ·  {file.Modified:yyyy-MM-dd HH:mm}", 12));
                var reveal = Ui.Button(T("Show"), () => Shell.Reveal(file.Path), "link");
                var row = new DockPanel();
                DockPanel.SetDock(box, Dock.Left);
                DockPanel.SetDock(reveal, Dock.Right);
                row.Children.Add(box);
                row.Children.Add(reveal);
                row.Children.Add(line);
                rows.Children.Add(row);
            }
            results.Children.Add(Ui.CardOf(rows, 12));
        }
        if (groups.Count > 400)
            results.Children.Add(Ui.Muted(T("…and {0} more.", groups.Count - 400)));
    }

    private void Pick(List<DuplicateGroup> groups, bool newest)
    {
        foreach (var group in groups)
        {
            var keep = newest ? group.Files.MaxBy(file => file.Modified) : group.Files.MinBy(file => file.Modified);
            foreach (var file in group.Files)
                if (picks.TryGetValue(file, out var box))
                    box.IsChecked = file != keep;
        }
    }

    private async Task Remove(List<DuplicateGroup> groups)
    {
        // A group is never emptied: at least one file of it stays.
        var chosen = new List<string>();
        foreach (var group in groups)
        {
            var ticked = group.Files.Where(file => picks.TryGetValue(file, out var box) && box.IsChecked == true).ToList();
            if (ticked.Count == group.Files.Count)
                ticked.RemoveAt(0);
            chosen.AddRange(ticked.Select(file => file.Path));
        }
        if (chosen.Count == 0 || !await Dialogs.Confirm(T("Duplicates"), T("Move {0} file(s) to the Trash?", chosen.Count), "Move to Trash"))
            return;
        var (count, errors) = await Task.Run(() => Sorter.DeleteFiles(chosen));
        status.Text = T("Moved {0} file(s) to the Trash.", count) + (errors.Count > 0 ? "  " + errors[0] : "");
        results.Children.Clear();
    }
}
