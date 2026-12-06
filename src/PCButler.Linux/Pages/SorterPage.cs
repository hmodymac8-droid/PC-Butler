// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia.Controls;
using Avalonia.Layout;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>Sort the Downloads folder (and any other) into folders by file type, with a preview first and Undo after.</summary>
internal sealed class SorterPage : Page
{
    private readonly StackPanel folders = Ui.Column(6);
    private readonly StackPanel categories = Ui.Column(4);
    private readonly StackPanel plan = Ui.Column(4);
    private readonly TextBlock status = Ui.Muted("");
    private readonly CheckBox everything;
    private readonly TextBox minAge;
    private List<PlannedMove> planned = [];

    public override string Title => T("Sorter");

    public SorterPage()
    {
        var config = ConfigStore.Load();
        everything = Ui.Check(T("Sort every file now, whatever its age"), true);
        minAge = Ui.Field(config.MinAgeDays.ToString(), "", 70);
        minAge.LostFocus += (_, _) =>
        {
            if (int.TryParse(minAge.Text, out var days) && days is >= 0 and <= 3650)
                Change(saved => saved.MinAgeDays = days);
        };
        var preview = Ui.Button(T("Preview"), Preview);
        var sort = Ui.Button(T("Sort now"), Sort, "primary");
        var undo = Ui.Button(T("Undo last sort"), Undo);

        Content = Scroll(Ui.Column(0,
            Ui.Muted(T("Files are moved into folders by type (Documents, Pictures, Videos…) inside the folder they are in. Nothing is deleted unless a type is set to be.")).WithMargin(0, 0, 0, 14),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Folders to sort")), folders,
                Ui.Row(8, Ui.Button(T("Add a folder…"), AddFolder)))),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Where each type goes")), categories,
                Ui.Row(8, Ui.Muted(T("Only move files older than (days):")), minAge))),
            Ui.CardOf(Ui.Column(10, everything, Ui.Row(8, preview, sort, undo), status, plan))));
        Refresh();
    }

    private static void Change(Action<Config> change)
    {
        var config = ConfigStore.Load();
        change(config);
        ConfigStore.Save(config);
    }

    private void Refresh()
    {
        var config = ConfigStore.Load();
        folders.Children.Clear();
        for (var index = 0; index < config.Folders.Count; index++)
        {
            var at = index;
            var shown = config.Folders[index].Length > 0 ? config.Folders[index] : ConfigStore.DetectDownloadsFolder() + "  " + T("(Downloads)");
            var remove = config.Folders.Count > 1 ? Ui.Button(T("Remove"), () => { Change(saved => saved.Folders.RemoveAt(at)); Refresh(); }, "link") : null;
            folders.Children.Add(Ui.Row(10, Ui.Text(shown, 13.5), remove));
        }
        categories.Children.Clear();
        foreach (var category in config.Categories)
            categories.Children.Add(Ui.Row(10, Ui.Text(category.Delete ? T("Delete") : T(category.Folder), 13.5, bold: true).WithWidth(170),
                                           Ui.Muted(string.Join("  ", category.Extensions), 12.5)));
        if (config.OtherFolder.Length > 0)
            categories.Children.Add(Ui.Row(10, Ui.Text(T(config.OtherFolder), 13.5, bold: true).WithWidth(170), Ui.Muted(T("Every other type"), 12.5)));
    }

    private async Task AddFolder()
    {
        if (await Ui.PickFolder(T("Add a folder…")) is { } folder)
        {
            Change(saved =>
            {
                if (!saved.WatchedFolders().Contains(folder))
                    saved.Folders.Add(folder);
            });
            Refresh();
        }
    }

    private async Task Preview()
    {
        var config = ConfigStore.Load();
        var all = everything.IsChecked == true;
        status.Text = T("Looking…");
        planned = await Task.Run(() => Sorter.PlanMoves(config, everything: all));
        plan.Children.Clear();
        status.Text = planned.Count == 0 ? T("Nothing to sort.") : T("{0} file(s) would move.", planned.Count);
        foreach (var move in planned.Take(300))
            plan.Children.Add(Ui.Row(8, Ui.Text(move.Name, 13, wrap: false).WithWidth(360),
                                     Ui.Muted(move.Delete ? T("to the Trash") : "→ " + Path.GetFileName(move.Folder), 12.5)));
        if (planned.Count > 300)
            plan.Children.Add(Ui.Muted(T("…and {0} more.", planned.Count - 300)));
    }

    private async Task Sort()
    {
        var config = ConfigStore.Load();
        var all = everything.IsChecked == true;
        status.Text = T("Sorting…");
        var result = await Task.Run(() => Sorter.MoveFiles(Sorter.PlanMoves(config, everything: all)));
        plan.Children.Clear();
        status.Text = result.Count == 0 && result.Errors.Count == 0 ? T("Nothing to sort.") : T("Moved {0} file(s).", result.Count);
        foreach (var error in result.Errors.Take(20))
            plan.Children.Add(Ui.Text(error, 12.5, brush: Ui.Amber));
    }

    private async Task Undo()
    {
        var (count, errors) = await Task.Run(() => Sorter.UndoLast());
        status.Text = count == 0 && errors.Count == 0 ? T("There is nothing to undo.") : T("Put back {0} file(s).", count);
        plan.Children.Clear();
        foreach (var error in errors.Take(20))
            plan.Children.Add(Ui.Text(error, 12.5, brush: Ui.Amber));
    }
}
