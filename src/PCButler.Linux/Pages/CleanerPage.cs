// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia.Controls;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>Junk files: caches, temporary files, crash reports and logs. Found first, then deleted for good to free the space.</summary>
internal sealed class CleanerPage : Page
{
    private readonly Dictionary<string, CheckBox> boxes = [];
    private readonly Dictionary<string, TextBlock> sizes = [];
    private readonly TextBlock status = Ui.Muted("");
    private readonly ProgressBar progress = new() { IsVisible = false, Minimum = 0, Maximum = 1 };
    private List<CleanerFound> found = [];
    private CancellationTokenSource? cancel;

    public override string Title => T("Cleaner");

    public CleanerPage()
    {
        var saved = ConfigStore.Load().Cleaner.Categories;
        var list = Ui.Column(12);
        foreach (var category in Cleaner.Categories)
        {
            var box = Ui.Check(T(category.Label), saved?.Contains(category.Key) ?? category.Checked, _ => Remember());
            boxes[category.Key] = box;
            var size = Ui.Text("", 13.5, bold: true, brush: Ui.Primary, wrap: false);
            sizes[category.Key] = size;
            var row = new DockPanel();
            DockPanel.SetDock(size, Dock.Right);
            row.Children.Add(size);
            row.Children.Add(Ui.Column(2, box, Ui.Muted(T(category.Description), 12).WithMargin(30, 0, 0, 0)));
            list.Children.Add(row);
        }
        Content = Scroll(Ui.Column(0,
            Ui.Muted(T("Only files older than a day are taken: a program may still be using newer ones. Your own documents are never touched.")).WithMargin(0, 0, 0, 14),
            Ui.CardOf(list),
            Ui.CardOf(Ui.Column(10, Ui.Row(8, Ui.Button(T("Scan"), Scan), Ui.Button(T("Clean"), Clean, "primary")), progress, status))));
    }

    public override void Leave() => cancel?.Cancel();

    private void Remember()
    {
        var config = ConfigStore.Load();
        config.Cleaner.Categories = boxes.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToList();
        ConfigStore.Save(config);
    }

    private List<string> Chosen() => boxes.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToList();

    private async Task Scan()
    {
        cancel?.Cancel();
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        var keys = Chosen();
        foreach (var size in sizes.Values)
            size.Text = "";
        progress.IsIndeterminate = true;
        progress.IsVisible = true;
        try
        {
            found = await Task.Run(() => Cleaner.Scan(keys, token, (text, values) => Ui.OnUi(() => status.Text = T(text, values.Select(value => (object)T(value.ToString() ?? "")).ToArray()))), token);
            foreach (var result in found)
                sizes[result.Category.Key].Text = result.Files.Count == 0 ? "—" : Ui.Size(result.Size);
            var total = found.Sum(result => result.Size);
            status.Text = total == 0 ? T("Nothing to clean.") : T("{0} can be freed.", Ui.Size(total));
        }
        catch (OperationCanceledException)
        {
            status.Text = T("Stopped.");
        }
        finally
        {
            progress.IsVisible = false;
        }
    }

    private async Task Clean()
    {
        if (found.Count == 0 || found.All(result => result.Files.Count == 0))
            await Scan();
        var chosen = Chosen();
        var take = found.Where(result => chosen.Contains(result.Category.Key)).ToList();
        var paths = take.SelectMany(result => result.Files).ToList();
        if (paths.Count == 0)
            return;
        var size = take.Sum(result => result.Size);
        if (!await Dialogs.Confirm(T("Cleaner"), T("Clean {0} file(s) ({1})?\n\nThey are deleted for good, not sent to the Trash, so the space is freed now.", paths.Count, Ui.Size(size)), "Clean", danger: true))
            return;
        progress.IsIndeterminate = false;
        progress.IsVisible = true;
        progress.Value = 0;
        var outcome = await Task.Run(() =>
        {
            var result = Sorter.DeleteFiles(paths, permanent: true, (number, count) => Ui.OnUi(() => progress.Value = count > 0 ? (double)number / count : 0));
            Cleaner.RemoveEmptyFolders(take);
            return result;
        });
        progress.IsVisible = false;
        status.Text = T("Cleaned {0} file(s).", outcome.Count) + (outcome.Errors.Count > 0 ? "  " + T("{0} were in use and were left.", outcome.Errors.Count) : "");
        found = [];
        foreach (var label in sizes.Values)
            label.Text = "";
    }
}
