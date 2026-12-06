// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>What takes up the space: the drives, then a folder's biggest folders and files, and the biggest files of all.</summary>
internal sealed class StoragePage : Page
{
    private readonly StackPanel drives = Ui.Column(10);
    private readonly StackPanel view = Ui.Column(6);
    private readonly StackPanel bigFiles = Ui.Column(4);
    private readonly TextBlock status = Ui.Muted("");
    private readonly TextBlock where = Ui.Text("", 14, bold: true);
    private readonly ProgressBar busy = new() { IsIndeterminate = true, IsVisible = false };
    private readonly Button up;
    private CancellationTokenSource? cancel;
    private StorageNode? current;

    public override string Title => T("Storage");

    public StoragePage()
    {
        up = Ui.Button("↑  " + T("Up"), () => { if (current?.Parent is { } parent) ShowNode(parent); });
        up.IsVisible = false;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Content = Scroll(Ui.Column(0,
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Drives")), drives)),
            Ui.CardOf(Ui.Column(10,
                Ui.Row(8, Ui.Button(T("Look in your home folder"), () => Scan(home), "primary"),
                       Ui.Button(T("Pick a folder…"), async () => { if (await Ui.PickFolder(T("Pick a folder…")) is { } folder) await Scan(folder); }),
                       Ui.Button(T("Stop"), () => cancel?.Cancel())),
                busy, status)),
            Ui.CardOf(Ui.Column(8, Ui.Row(10, up, where), view)).Hidden(),
            Ui.CardOf(Ui.Column(8, Ui.Heading(T("Biggest files")), bigFiles)).Hidden()));
        ShowDrives();
    }

    public override void Leave() => cancel?.Cancel();

    private static Control Bar(double share, IBrush color, double width = 220) => new Border
    {
        Width = width, Height = 8, CornerRadius = new CornerRadius(4), Background = Ui.Raised, HorizontalAlignment = HorizontalAlignment.Left,
        Child = new Border { Width = Math.Max(2, width * Math.Clamp(share, 0, 1)), CornerRadius = new CornerRadius(4), Background = color, HorizontalAlignment = HorizontalAlignment.Left },
    };

    private void ShowDrives()
    {
        drives.Children.Clear();
        var shown = new HashSet<string>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady || drive.TotalSize < 1L << 30 || drive.DriveType is DriveType.Ram or DriveType.Unknown or DriveType.NoRootDirectory)
                    continue;
                var root = drive.RootDirectory.FullName;
                if (root.StartsWith("/snap", StringComparison.Ordinal) || root.StartsWith("/boot", StringComparison.Ordinal)
                    || root.StartsWith("/var/lib", StringComparison.Ordinal) || drive.DriveFormat is "squashfs" or "overlay" or "tmpfs")
                    continue;
                // The same disk mounted twice is shown once.
                if (!shown.Add($"{drive.TotalSize}:{drive.AvailableFreeSpace}"))
                    continue;
                var used = drive.TotalSize - drive.AvailableFreeSpace;
                var share = (double)used / drive.TotalSize;
                var name = root == "/" ? T("System disk") : root;
                var scan = Ui.Button(T("Look inside"), () => Scan(root), "link");
                drives.Children.Add(Ui.Column(4,
                    Ui.Row(10, Ui.Text(name, 14, bold: true), Ui.Muted(drive.DriveFormat, 12), scan),
                    Bar(share, share > 0.9 ? Ui.Red : share > 0.75 ? Ui.Amber : Ui.Primary, 420),
                    Ui.Muted(T("{0} free of {1}", Ui.Size(drive.AvailableFreeSpace), Ui.Size(drive.TotalSize)), 12)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private async Task Scan(string root)
    {
        cancel?.Cancel();
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        busy.IsVisible = true;
        status.Text = T("Measuring…");
        try
        {
            var result = await Task.Run(() => Storage.Scan(root, token, folder => Ui.OnUi(() => status.Text = folder)), token);
            status.Text = T("{0} in {1} file(s).", Ui.Size(result.Root.Size), result.Root.Files.ToString("N0"))
                          + (result.Skipped > 0 ? "  " + T("{0} folder(s) could not be read.", result.Skipped) : "");
            ShowNode(result.Root);
            ShowBigFiles(result);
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

    private void ShowNode(StorageNode node)
    {
        current = node;
        ((Control)view.Parent!.Parent!).IsVisible = true;
        up.IsVisible = node.Parent is not null;
        where.Text = $"{node.Path}  ·  {Ui.Size(node.Size)}";
        view.Children.Clear();
        foreach (var child in node.Children.Take(60))
        {
            var share = node.Size > 0 ? (double)child.Size / node.Size : 0;
            var name = child.Name.Length > 0 ? child.Name : T("{0} smaller file(s)", child.Files);
            var label = Ui.Text(name, 13.5, bold: child.IsFolder, wrap: false).WithWidth(320);
            Control open = child.IsFolder && child.Children.Count > 0
                ? Ui.Button(T("Open"), () => ShowNode(child), "link")
                : child.Path.Length > 0 ? Ui.Button(T("Show"), () => Shell.Reveal(child.Path), "link") : new Panel();
            view.Children.Add(Ui.Row(12, label, Bar(share, child.IsFolder ? Ui.Primary : Ui.Blue), Ui.Muted(Ui.Size(child.Size), 12.5).WithWidth(80), open));
        }
    }

    private void ShowBigFiles(StorageResult result)
    {
        ((Control)bigFiles.Parent!.Parent!).IsVisible = true;
        bigFiles.Children.Clear();
        if (result.BigFiles.Count == 0)
            bigFiles.Children.Add(Ui.Muted(T("No file over {0}.", Ui.Size(Storage.BigFileMinimum))));
        foreach (var file in result.BigFiles.Take(50))
        {
            var row = Ui.Row(12, Ui.Column(0, Ui.Text(file.Name, 13.5, bold: true, wrap: false), Ui.Muted(Path.GetDirectoryName(file.Path) ?? "", 12)).WithWidth(420),
                             Ui.Muted(Ui.Size(file.Size), 12.5).WithWidth(80), Ui.Muted(T("Last used {0:yyyy-MM-dd}", file.LastUsed), 12));
            row.Children.Add(Ui.Button(T("Show"), () => Shell.Reveal(file.Path), "link"));
            row.Children.Add(Ui.Button(T("Move to Trash"), async () =>
            {
                if (!await Dialogs.Confirm(T("Storage"), T("Move {0} to the Trash?", file.Name), "Move to Trash"))
                    return;
                var (count, errors) = Sorter.DeleteFiles([file.Path]);
                if (count > 0)
                    bigFiles.Children.Remove(row);
                else if (errors.Count > 0)
                    await Dialogs.Message(T("Storage"), errors[0]);
            }, "link"));
            bigFiles.Children.Add(row);
        }
    }
}
