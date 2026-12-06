// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia.Controls;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>Language, start at sign-in, the vault's lock and the clipboard's size.</summary>
internal sealed class SettingsPage : Page
{
    public override string Title => T("Settings");

    public SettingsPage()
    {
        var config = ConfigStore.Load();

        var language = new ComboBox { MinWidth = 220 };
        language.Items.Add(T("Same as the system"));
        language.Items.Add("English");
        language.Items.Add("العربية");
        language.SelectedIndex = config.Language switch { "en" => 1, "ar" => 2, _ => 0 };
        language.SelectionChanged += (_, _) =>
        {
            var chosen = language.SelectedIndex switch { 1 => "en", 2 => "ar", _ => "" };
            Change(saved => saved.Language = chosen);
            var effective = ConfigStore.Load().EffectiveLanguage();
            if (effective != Tr.Language)
            {
                Tr.Language = effective;
                MainWindow.Rebuild();
            }
        };

        var autostart = Ui.Check(T("Start PC Butler when I sign in (in the background, for Courier and the clipboard)"), LinuxAutostart.IsEnabled(), on =>
        {
            try
            {
                LinuxAutostart.Set(on);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                _ = Dialogs.Message(T("Settings"), error.Message);
            }
        });

        var lockTime = new ComboBox { MinWidth = 160 };
        foreach (var minutes in VaultSettings.Choices)
            lockTime.Items.Add(minutes == 0 ? T("Only when I lock it") : T("After {0} min", minutes));
        lockTime.SelectedIndex = Math.Max(0, Array.IndexOf(VaultSettings.Choices, config.Vault.LockMinutes));
        lockTime.SelectionChanged += (_, _) => Change(saved => saved.Vault.LockMinutes = VaultSettings.Choices[Math.Max(0, lockTime.SelectedIndex)]);
        var lockOnClose = Ui.Check(T("Lock the vault when I leave its page"), config.Vault.LockOnClose, on => Change(saved => saved.Vault.LockOnClose = on));

        var limit = Ui.Field(config.Clipboard.Limit.ToString(), "", 90);
        limit.LostFocus += (_, _) =>
        {
            if (int.TryParse(limit.Text, out var value) && value is >= ClipboardSettings.MinLimit and <= ClipboardSettings.MaxLimit)
                Change(saved => saved.Clipboard.Limit = value);
        };

        Content = Scroll(Ui.Column(0,
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Language")), language)),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Start")), autostart)),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Vault")), Ui.Row(10, Ui.Muted(T("Lock by itself:")), lockTime), lockOnClose)),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Clipboard")), Ui.Row(10, Ui.Muted(T("Items to keep:")), limit))),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Your data")),
                Ui.Muted(T("Settings, history and the vault are kept in {0}.", AppInfo.DataDir)),
                Ui.Row(8, Ui.Button(T("Open the folder"), () => Shell.Open(AppInfo.DataDir)),
                       Ui.Button(T("Open the log"), () => Shell.Open(AppInfo.LogFile)))))));
    }

    private static void Change(Action<Config> change)
    {
        var config = ConfigStore.Load();
        change(config);
        ConfigStore.Save(config);
    }
}

/// <summary>Start at sign-in the freedesktop way: a .desktop file in ~/.config/autostart.</summary>
internal static class LinuxAutostart
{
    private static string File_ => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } config ? config : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"),
        "autostart", "pcbutler.desktop");

    public static bool IsEnabled() => File.Exists(File_);

    /// <summary>The program to start: the AppImage when running from one (its own files move on each start), else this program.</summary>
    private static string Program =>
        Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image ? image : Environment.ProcessPath ?? "pcbutler";

    public static void Set(bool on)
    {
        if (!on)
        {
            File.Delete(File_);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, $"""
            [Desktop Entry]
            Type=Application
            Name=PC Butler
            Exec="{Program}" --background
            Icon=pcbutler
            X-GNOME-Autostart-enabled=true
            NoDisplay=false
            """ + "\n");
    }
}
