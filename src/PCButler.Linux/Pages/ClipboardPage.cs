// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>Clipboard history: what was copied while PC Butler was open, to copy again, pin or remove.</summary>
internal sealed class ClipboardPage : Page
{
    private readonly TextBox search;
    private readonly StackPanel list = Ui.Column(6);
    private readonly CheckBox enabled;

    public override string Title => T("Clipboard");

    public ClipboardPage()
    {
        var settings = ConfigStore.Load().Clipboard;
        enabled = Ui.Check(T("Keep a history of what I copy"), settings.Enabled, on =>
        {
            var config = ConfigStore.Load();
            config.Clipboard.Enabled = on;
            ConfigStore.Save(config);
            Refresh();
        });
        search = Ui.Field("", T("Search the history…  (#tag for tagged items)"));
        search.TextChanged += (_, _) => Refresh();
        Content = Scroll(Ui.Column(0,
            Ui.CardOf(Ui.Column(8, enabled,
                Ui.Muted(T("Copied text is recorded while PC Butler is open. With Courier on, it is shared with your connected devices too (see Courier's settings)."), 12),
                Ui.Row(8, Ui.Button(T("Clear (pinned items stay)"), async () =>
                {
                    if (await Dialogs.Confirm(T("Clipboard"), T("Clear the history? Pinned items stay."), "Clear"))
                        ClipboardHistory.Clear();
                })))),
            search.WithMargin(0, 0, 0, 12),
            list));
        ClipboardHistory.Changed += OnChanged;
        Refresh();
    }

    public override void Leave() => ClipboardHistory.Changed -= OnChanged;

    private void OnChanged() => Ui.OnUi(Refresh);

    private void Refresh()
    {
        list.Children.Clear();
        var entries = ClipboardHistory.Ordered(search.Text ?? "");
        if (entries.Count == 0)
            list.Children.Add(Ui.Muted(enabled.IsChecked == true ? T("Nothing copied yet.") : T("The history is off.")));
        foreach (var entry in entries.Take(300))
            list.Children.Add(Row(entry));
    }

    private Control Row(ClipEntry entry)
    {
        var actions = Ui.Row(2);
        if (entry.Hidden)
            actions.Children.Add(Ui.Button(T("Unlock"), async () =>
            {
                if (await Dialogs.Prompt(T("Unlock"), T("This item's password:"), password: true) is { Length: > 0 } password && !ClipboardHistory.Unlock(entry, password))
                    await Dialogs.Message(T("Clipboard"), T("That password was not right."));
                Refresh();
            }, "link"));
        else
            actions.Children.Add(Ui.Button(T("Copy"), async () =>
            {
                await Ui.CopyText(entry.Kind == "files" ? string.Join("\n", entry.Files) : entry.Text);
                ClipboardHistory.Touch(entry);
            }, "link"));
        actions.Children.Add(Ui.Button(entry.Pinned ? T("Unpin") : T("Pin"), () => ClipboardHistory.SetPinned(entry, !entry.Pinned), "link"));
        actions.Children.Add(Ui.Button(T("Remove"), () => ClipboardHistory.Remove(entry), "link"));
        var text = entry.Hidden ? T("Locked item") : entry.Kind == "image" ? T("Picture ({0} × {1})", entry.Width, entry.Height) : entry.Preview;
        var row = new DockPanel();
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(actions);
        row.Children.Add(Ui.Column(2,
            Ui.Text((entry.Pinned ? "★ " : "") + text, 13.5, wrap: false),
            Ui.Muted($"{entry.Time:yyyy-MM-dd HH:mm}" + (entry.Tags.Count > 0 ? "  ·  #" + string.Join(" #", entry.Tags) : ""), 11.5)));
        return new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8), Child = row };
    }
}
