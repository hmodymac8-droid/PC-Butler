// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>Delete files so they can't be brought back: each is written over before it is removed.</summary>
internal sealed class ShredderPage : Page
{
    private readonly List<string> chosen = [];
    private readonly StackPanel list = Ui.Column(4);
    private readonly TextBlock status = Ui.Muted("");
    private readonly ProgressBar progress = new() { IsVisible = false, Minimum = 0, Maximum = 1 };

    public override string Title => T("Shredder");

    public ShredderPage()
    {
        var drop = new Border
        {
            Background = Ui.Secondary, CornerRadius = new CornerRadius(12), Padding = new Thickness(18), MinHeight = 90,
            Child = Ui.Column(4, Ui.Text(T("Drop files or folders here"), 15, bold: true), Ui.Muted(T("or pick them below. Nothing is shredded until you confirm."))),
        };
        Ui.AcceptDrops(drop, Add);
        Content = Scroll(Ui.Column(0,
            Ui.Muted(T("Shredded files are written over and then deleted: no undelete tool can bring them back. On SSDs and some file systems a copy may still survive in places the disk keeps to itself.")).WithMargin(0, 0, 0, 14),
            Ui.CardOf(Ui.Column(12, drop,
                Ui.Row(8, Ui.Button(T("Add files…"), async () => Add(await Ui.PickFiles(T("Add files…")))),
                       Ui.Button(T("Add a folder…"), async () => Add(await Ui.PickFolders(T("Add a folder…")))),
                       Ui.Button(T("Clear the list"), () => { chosen.Clear(); Refresh(); })),
                list)),
            Ui.CardOf(Ui.Column(10, Ui.Button(T("Shred"), Shred, "danger"), progress, status))));
        Refresh();
    }

    private void Add(List<string> paths)
    {
        var refused = paths.Where(Shredder.IsProtected).ToList();
        foreach (var path in paths.Except(refused))
            if (!chosen.Contains(path))
                chosen.Add(path);
        status.Text = refused.Count > 0 ? T("{0} item(s) were left out: system folders, your home folder and whole drives are never shredded.", refused.Count) : "";
        Refresh();
    }

    private void Refresh()
    {
        list.Children.Clear();
        foreach (var path in chosen)
        {
            var item = path;
            list.Children.Add(Ui.Row(8, Ui.Text(path, 13, wrap: false), Ui.Button(T("Remove"), () => { chosen.Remove(item); Refresh(); }, "link")));
        }
        if (chosen.Count == 0)
            list.Children.Add(Ui.Muted(T("Nothing chosen yet.")));
    }

    private async Task Shred()
    {
        if (chosen.Count == 0)
            return;
        var (files, size) = await Task.Run(() => Shredder.Measure(chosen));
        if (!await Dialogs.Confirm(T("Shredder"), T("Shred {0} file(s) ({1}) for good?\n\nThey can't be brought back.", files, Ui.Size(size)), "Shred", danger: true))
            return;
        progress.IsVisible = true;
        var paths = chosen.ToList();
        var (count, errors) = await Task.Run(() => Shredder.Shred(paths, (done, all) => Ui.OnUi(() => progress.Value = all > 0 ? (double)done / all : 1)));
        progress.IsVisible = false;
        chosen.Clear();
        Refresh();
        status.Text = T("Shredded {0} file(s).", count) + (errors.Count > 0 ? "  " + string.Join("  ", errors.Take(3)) : "");
    }
}
