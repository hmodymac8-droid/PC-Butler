// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia.Controls;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>Every sorting run and every file sent to the Trash, newest first, with Undo; and what Courier sent and received.</summary>
internal sealed class HistoryPage : Page
{
    private readonly StackPanel runs = Ui.Column(0);
    private readonly StackPanel courier = Ui.Column(4);
    private readonly TextBlock status = Ui.Muted("");

    public override string Title => T("History");

    public HistoryPage()
    {
        Content = Scroll(Ui.Column(0,
            Ui.CardOf(Ui.Column(8, Ui.Row(10, Ui.Heading(T("Sorting and deleting")),
                Ui.Button(T("Clear the history"), async () =>
                {
                    if (await Dialogs.Confirm(T("History"), T("Clear the history? Files stay where they are; they just can't be put back from here any more."), "Clear"))
                    {
                        History.Clear();
                        Refresh();
                    }
                }, "link")), status, runs)),
            Ui.CardOf(Ui.Column(8, Ui.Heading(T("Courier")), courier))));
        Refresh();
    }

    private void Refresh()
    {
        runs.Children.Clear();
        var all = History.Load();
        if (all.Count == 0)
            runs.Children.Add(Ui.Muted(T("Nothing yet.")));
        foreach (var run in Enumerable.Reverse(all).Take(60))
        {
            var undoable = run.Moves.Select((move, index) => (move, index)).Where(item => History.CanUndo(item.move)).ToList();
            var lines = Ui.Column(2);
            foreach (var move in run.Moves.Take(12))
            {
                var name = Path.GetFileName(move[0]);
                var what = move.Count == 2 ? "→ " + Path.GetFileName(Path.GetDirectoryName(move[1]) ?? "")
                    : move[2] switch
                    {
                        "deleted" => T("to the Trash"),
                        "undone" or "restored" => T("put back"),
                        "erased" => T("shredded"),
                        _ => T(move[2]),
                    };
                lines.Children.Add(Ui.Row(8, Ui.Text(name, 13, wrap: false).WithWidth(380), Ui.Muted(what, 12.5)));
            }
            if (run.Moves.Count > 12)
                lines.Children.Add(Ui.Muted(T("…and {0} more.", run.Moves.Count - 12), 12));
            var head = Ui.Row(10, Ui.Text(run.Time, 14, bold: true), Ui.Muted(T("{0} file(s)", run.Moves.Count), 12.5));
            if (undoable.Count > 0)
            {
                var time = run.Time;
                head.Children.Add(Ui.Button(T("Undo"), async () =>
                {
                    var (count, errors) = await Task.Run(() => Sorter.UndoMoves(undoable.Select(item => (time, item.index))));
                    status.Text = T("Put back {0} file(s).", count) + (errors.Count > 0 ? "  " + string.Join("  ", errors.Take(3)) : "");
                    Refresh();
                }, "link"));
            }
            runs.Children.Add(Ui.Column(4, head, lines).WithMargin(0, 6, 0, 10));
        }

        courier.Children.Clear();
        var log = Portal.History();
        if (log.Count == 0)
            courier.Children.Add(Ui.Muted(T("Nothing sent or received yet.")));
        foreach (var entry in log.Take(40))
            courier.Children.Add(Ui.Row(10, Ui.Muted(entry.Time, 12).WithWidth(130),
                Ui.Text((entry.Incoming ? "↓ " : "↑ ") + entry.Name, 13, wrap: false).WithWidth(340),
                Ui.Muted($"{entry.Device}  ·  {Ui.Size(entry.Size)}", 12)));
    }
}
