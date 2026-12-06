// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia.Controls;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>Version, what changed lately, and where to get the other apps.</summary>
internal sealed class AboutPage : Page
{
    public override string Title => T("Help & about");

    public AboutPage()
    {
        var changes = Ui.Column(10);
        foreach (var entry in Changelog.Entries(Tr.IsArabic).Take(6))
        {
            var lines = Ui.Column(4, Ui.Text(entry.Version, 14.5, bold: true, brush: Ui.Primary));
            foreach (var change in entry.Changes.Take(8))
                lines.Children.Add(Ui.Muted("•  " + Changelog.Headline(change), 12.5));
            changes.Children.Add(lines);
        }
        Content = Scroll(Ui.Column(0,
            Ui.CardOf(Ui.Row(16, Ui.Logo(64), Ui.Column(4,
                Ui.Text(AppInfo.Name, 22, bold: true),
                Ui.Muted(T("Version {0} for Linux", LinuxInfo.Version)),
                Ui.Muted("© 2026 hmodymac8-droid", 12)))),
            Ui.CardOf(Ui.Column(10,
                Ui.Heading(T("PC Butler everywhere")),
                Ui.Muted(T("The same Courier, vault and clipboard sharing work between this PC, your Windows PCs and your Android phone.")),
                Ui.Row(8, Ui.Button(T("GitHub page"), () => Shell.Open($"https://github.com/{AppInfo.Repo}")),
                       Ui.Button(T("Get the phone app"), () => Shell.Open($"https://github.com/{AppInfo.Repo}/raw/main/dist/android/PCButler.apk"))))),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("What's new")), changes))));
    }
}
