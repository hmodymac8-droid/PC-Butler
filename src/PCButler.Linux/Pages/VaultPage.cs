// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>
/// The vault: files encrypted with a password (AES-256-GCM, scrypt), in the same format as the
/// Windows app's, so a vault folder copied from Windows opens here too.
/// </summary>
internal sealed class VaultPage : Page
{
    private readonly ContentControl body = new();
    private string dir = "";
    private readonly TextBlock status = Ui.Muted("");
    private readonly ProgressBar progress = new() { IsVisible = false, Minimum = 0, Maximum = 1 };

    public override string Title => T("Vault");

    public VaultPage()
    {
        Content = Scroll(Ui.Column(0, body, progress, status));
        VaultSession.Locked += OnLocked;
        Show();
    }

    public override void Leave()
    {
        VaultSession.Locked -= OnLocked;
        if (ConfigStore.Load().Vault.LockOnClose)
            VaultSession.Lock();
    }

    private void OnLocked() => Ui.OnUi(Show);

    private void Show()
    {
        if (VaultSession.Current is { } vault)
            ShowOpen(vault);
        else if (Vault.Exists)
            ShowLocked();
        else
            ShowCreate();
    }

    private void ShowCreate()
    {
        var first = Ui.Field("", T("Password"), 260);
        var again = Ui.Field("", T("The same password again"), 260);
        first.PasswordChar = again.PasswordChar = '•';
        body.Content = Ui.CardOf(Ui.Column(10,
            Ui.Heading(T("Make your vault")),
            Ui.Muted(T("Files you put in the vault are encrypted with this password. Without it (or a recovery key) nobody can open them, not even you, so keep it safe.")),
            first, again,
            Ui.Button(T("Make the vault"), async () =>
            {
                var password = first.Text ?? "";
                if (password.Length < Vault.MinPassword)
                    status.Text = T("The password needs at least {0} characters.", Vault.MinPassword);
                else if (password != again.Text)
                    status.Text = T("The two passwords are not the same.");
                else
                {
                    VaultSession.Opened(await Task.Run(() => Vault.Create(password)));
                    status.Text = "";
                    Show();
                }
            }, "primary")));
    }

    private void ShowLocked()
    {
        var password = Ui.Field("", T("Password"), 260);
        password.PasswordChar = '•';
        async Task Open()
        {
            try
            {
                var typed = password.Text ?? "";
                status.Text = T("Opening…");
                VaultSession.Opened(await Task.Run(() => Vault.Unlock(typed)));
                status.Text = "";
                dir = "";
                Show();
            }
            catch (WrongPasswordException)
            {
                status.Text = T("Wrong password.");
            }
            catch (VaultException error)
            {
                status.Text = error.Message;
            }
        }
        password.KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                await Open();
        };
        body.Content = Ui.CardOf(Ui.Column(10,
            Ui.Heading(T("The vault is locked")),
            password,
            Ui.Row(8, Ui.Button(T("Unlock"), Open, "primary"),
                   Ui.Button(T("Forgot the password? Use the recovery key…"), Recover, "link"))));
        password.AttachedToVisualTree += (_, _) => password.Focus();
    }

    private async Task Recover()
    {
        var files = await Ui.PickFiles(T("The recovery key file"), many: false);
        if (files.Count == 0)
            return;
        var password = await Dialogs.Prompt(T("New password"), T("At least {0} characters.", Vault.MinPassword), password: true);
        if (password is null)
            return;
        if (password.Length < Vault.MinPassword)
        {
            status.Text = T("The password needs at least {0} characters.", Vault.MinPassword);
            return;
        }
        try
        {
            VaultSession.Opened(await Task.Run(() => Vault.ResetPassword(files[0], password)));
            status.Text = T("The password was changed.");
            Show();
        }
        catch (VaultException error)
        {
            status.Text = error.Message;
        }
    }

    private void ShowOpen(Vault vault)
    {
        VaultSession.Touch();
        var crumbs = Ui.Row(4, Ui.Button(T("Vault"), () => { dir = ""; Show(); }, "link"));
        var path = "";
        foreach (var part in dir.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            path = Vault.JoinDir(path, part);
            var target = path;
            crumbs.Children.Add(Ui.Muted("›"));
            crumbs.Children.Add(Ui.Button(part, () => { dir = target; Show(); }, "link"));
        }
        var toolbar = Ui.Wrap(
            Ui.Button(T("Add files…"), async () => await AddFiles(vault, await Ui.PickFiles(T("Add files…")), []), "primary"),
            Ui.Button(T("Add a folder…"), async () => await AddFiles(vault, [], await Ui.PickFolders(T("Add a folder…")))),
            Ui.Button(T("New folder…"), async () =>
            {
                if (await Dialogs.Prompt(T("New folder…"), T("Name:")) is { Length: > 0 } name)
                    await Try(() => vault.CreateFolder(dir, name));
            }),
            Ui.Button(T("Lock"), () => { VaultSession.Lock(); Show(); }),
            Ui.Button(T("Change the password…"), () => ChangePassword(vault), "link"),
            Ui.Button(T("Make a recovery key…"), () => MakeRecovery(vault), "link"));

        var drop = new Border
        {
            Background = Ui.Secondary, CornerRadius = new CornerRadius(12), Padding = new Thickness(14),
            Child = Ui.Muted(T("Drop files or folders here to move them into the vault. The originals are removed once they are safely in."), 12.5),
        };
        Ui.AcceptDrops(drop, paths => _ = AddFiles(vault, paths.Where(File.Exists).ToList(), paths.Where(Directory.Exists).ToList()));

        var list = Ui.Column(4);
        foreach (var folder in vault.FoldersIn(dir))
        {
            var target = folder;
            list.Children.Add(Line(Ui.Text(Vault.DirName(folder) + "/", 14, bold: true), Ui.Muted(T("Folder"), 12),
                Ui.Button(T("Open"), () => { dir = target; Show(); }, "link"),
                Ui.Button(T("Rename"), async () =>
                {
                    if (await Dialogs.Prompt(T("Rename"), T("Name:"), Vault.DirName(target)) is { Length: > 0 } name)
                        await Try(() => vault.RenameFolder(target, name));
                }, "link"),
                Ui.Button(T("Move out…"), async () =>
                {
                    if (await Ui.PickFolder(T("Move out to")) is { } where)
                        await Busy(() => vault.MoveOutFolder(target, where, Progress));
                }, "link"),
                Ui.Button(T("Delete"), async () =>
                {
                    if (await Dialogs.Confirm(T("Vault"), T("Delete the folder {0} and everything in it, for good?", Vault.DirName(target)), "Delete", danger: true))
                        await Busy(() => vault.DeleteFolder(target));
                }, "link")));
        }
        foreach (var item in vault.FilesIn(dir).OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var file = item;
            list.Children.Add(Line(Ui.Text(file.Name, 14, wrap: false), Ui.Muted(Ui.Size(file.Size), 12),
                Ui.Button(T("Open"), async () => await Try(() => Shell.Open(vault.OpenCopy(file))), "link"),
                Ui.Button(T("Rename"), async () =>
                {
                    if (await Dialogs.Prompt(T("Rename"), T("Name:"), file.Name) is { Length: > 0 } name)
                        await Try(() => vault.Rename(file, name));
                }, "link"),
                Ui.Button(T("Move out…"), async () =>
                {
                    var start = Directory.Exists(file.Folder) ? file.Folder : null;
                    if (await Ui.PickFolder(T("Move out to"), start) is { } where)
                        await Busy(() => vault.MoveOut([file], where, Progress));
                }, "link"),
                Ui.Button(T("Delete"), async () =>
                {
                    if (await Dialogs.Confirm(T("Vault"), T("Delete {0} for good?", file.Name), "Delete", danger: true))
                        await Busy(() => vault.Delete([file]));
                }, "link")));
        }
        if (list.Children.Count == 0)
            list.Children.Add(Ui.Muted(dir.Length == 0 ? T("The vault is empty. Add files to encrypt them.") : T("This folder is empty.")));
        body.Content = Ui.Column(0,
            Ui.CardOf(Ui.Column(10, toolbar, drop)),
            Ui.CardOf(Ui.Column(8, crumbs, list)));
    }

    private static Control Line(Control name, Control detail, params Control[] actions)
    {
        var row = new DockPanel();
        var buttons = Ui.Row(2, actions);
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);
        row.Children.Add(Ui.Column(0, name, detail));
        return row.WithMargin(0, 2, 0, 2);
    }

    private void Progress(int number, int count, string name, long done, long size) =>
        Ui.OnUi(() =>
        {
            progress.Value = size > 0 ? (double)done / size : 0;
            status.Text = T("{0} of {1}: {2}", number, count, name);
        });

    private async Task AddFiles(Vault vault, List<string> files, List<string> folders)
    {
        if (files.Count == 0 && folders.Count == 0)
            return;
        var at = dir;
        await Busy(() =>
        {
            var (count, errors) = files.Count > 0 ? vault.Add(files, Progress, default, at) : (0, []);
            if (folders.Count > 0)
            {
                var (more, problems) = vault.AddFolders(folders, at, Progress);
                count += more;
                errors.AddRange(problems);
            }
            return (count, errors);
        });
    }

    private async Task Busy(Func<(int Count, List<string> Errors)> work)
    {
        progress.IsVisible = true;
        try
        {
            var (count, errors) = await Task.Run(work);
            status.Text = T("Done: {0} file(s).", count) + (errors.Count > 0 ? "  " + string.Join("  ", errors.Take(3)) : "");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or VaultException)
        {
            status.Text = error.Message;
        }
        finally
        {
            progress.IsVisible = false;
            Show();
        }
    }

    private async Task Try(Action work)
    {
        try
        {
            await Task.Run(work);
            status.Text = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or VaultException or ArgumentException)
        {
            status.Text = error.Message;
        }
        Show();
    }

    private async Task ChangePassword(Vault vault)
    {
        var old = await Dialogs.Prompt(T("Change the password…"), T("The current password:"), password: true);
        if (old is null)
            return;
        var fresh = await Dialogs.Prompt(T("Change the password…"), T("The new password (at least {0} characters):", Vault.MinPassword), password: true);
        if (fresh is null)
            return;
        if (fresh.Length < Vault.MinPassword)
        {
            status.Text = T("The password needs at least {0} characters.", Vault.MinPassword);
            return;
        }
        try
        {
            await Task.Run(() => vault.ChangePassword(old, fresh));
            status.Text = T("The password was changed.");
        }
        catch (VaultException error)
        {
            status.Text = error.Message;
        }
    }

    private async Task MakeRecovery(Vault vault)
    {
        var password = await Dialogs.Prompt(T("Make a recovery key…"), T("Type the vault's password to make a recovery key file. Keep that file somewhere safe, away from this PC: it can set a new password."), password: true);
        if (password is null)
            return;
        var folder = await Ui.PickFolder(T("Where to save the recovery key"));
        if (folder is null)
            return;
        var file = Path.Combine(folder, Vault.RecoveryFileName);
        try
        {
            await Task.Run(() => vault.CreateRecoveryKey(file, password));
            status.Text = T("The recovery key was saved to {0}.", file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or VaultException)
        {
            status.Text = error.Message;
        }
    }
}
