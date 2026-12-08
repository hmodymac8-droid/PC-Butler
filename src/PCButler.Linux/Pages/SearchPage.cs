// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>
/// Linux file search: the names of everything in the home folder and on mounted drives are kept
/// in memory (walked again in the background now and then), so matches show as you type.
/// The Windows version reads the NTFS file table instead, which Linux file systems don't have.
/// </summary>
internal static class FileIndex
{
    private static string[] paths = [];
    private static string[] names = [];
    private static Task? walking;
    private static DateTime walked = DateTime.MinValue;

    public static int Count => paths.Length;
    public static bool Ready => paths.Length > 0;
    public static bool Walking => walking is { IsCompleted: false };
    public static event Action? Changed;

    private static readonly HashSet<string> SkipFolders = new(StringComparer.Ordinal)
        { "node_modules", "__pycache__", "site-packages", "proc" };

    public static IEnumerable<string> Roots()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return home;
        foreach (var mounts in new[] { "/media", "/mnt", "/run/media/" + Environment.UserName })
            if (Directory.Exists(mounts))
                yield return mounts;
    }

    /// <summary>Walk again unless a walk ran in the last few minutes.</summary>
    public static void Refresh(bool force = false)
    {
        if (Walking || (!force && DateTime.UtcNow - walked < TimeSpan.FromMinutes(5)))
            return;
        walking = Task.Run(Walk);
    }

    private static void Walk()
    {
        var found = new List<string>(200_000);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var root in Roots())
        {
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var folder = pending.Pop();
                if (!seen.Add(folder))
                    continue;
                try
                {
                    foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
                    {
                        // Hidden files and folders (settings, caches) are left out, as file managers do.
                        if (entry.Name.StartsWith('.'))
                            continue;
                        found.Add(entry.FullName);
                        if (entry is DirectoryInfo && !SkipFolders.Contains(entry.Name))
                            pending.Push(entry.FullName);
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                }
                if (found.Count > 3_000_000)
                    break;
            }
        }
        var sorted = found.OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase).ToArray();
        names = sorted.Select(path => Path.GetFileName(path).ToLowerInvariant()).ToArray();
        paths = sorted;
        walked = DateTime.UtcNow;
        Dispatcher.UIThread.Post(() => Changed?.Invoke());
    }

    /// <summary>Forget the list while the window is closed (it can hold millions of paths); Search walks again when opened.</summary>
    public static void Release()
    {
        if (Walking)
            return;
        (paths, names) = ([], []);
        walked = DateTime.MinValue;
    }

    /// <summary>
    /// Every word must be in the name; "ext:pdf" keeps one type, a word with "/" must be in the
    /// folder path. Names that start with the first word come first.
    /// </summary>
    public static (List<string> Results, int Total) Find(string query, int limit = 400)
    {
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var extensions = words.Where(word => word.StartsWith("ext:", StringComparison.Ordinal))
                              .SelectMany(word => word[4..].Split(',', ';')).Where(word => word.Length > 0).Select(word => "." + word.TrimStart('.')).ToList();
        var inPath = words.Where(word => word.Contains('/')).ToList();
        var inName = words.Where(word => !word.StartsWith("ext:", StringComparison.Ordinal) && !word.Contains('/')).ToList();
        if (inName.Count == 0 && extensions.Count == 0 && inPath.Count == 0)
            return ([], 0);
        var (allPaths, allNames) = (paths, names);
        var first = new List<string>();
        var rest = new List<string>();
        var total = 0;
        for (var index = 0; index < allNames.Length; index++)
        {
            var name = allNames[index];
            var ok = true;
            foreach (var word in inName)
                if (!name.Contains(word, StringComparison.Ordinal))
                {
                    ok = false;
                    break;
                }
            if (!ok || (extensions.Count > 0 && !extensions.Any(extension => name.EndsWith(extension, StringComparison.Ordinal))))
                continue;
            if (inPath.Count > 0 && !inPath.All(word => allPaths[index].ToLowerInvariant().Contains(word, StringComparison.Ordinal)))
                continue;
            total++;
            if (inName.Count > 0 && name.StartsWith(inName[0], StringComparison.Ordinal))
            {
                if (first.Count < limit)
                    first.Add(allPaths[index]);
            }
            else if (rest.Count < limit)
                rest.Add(allPaths[index]);
        }
        return ([.. first.Concat(rest).Take(limit)], total);
    }
}

internal sealed class SearchPage : Page
{
    private readonly TextBox box;
    private readonly StackPanel results = Ui.Column(2);
    private readonly TextBlock status = Ui.Muted("");
    private readonly DispatcherTimer typing;

    public override string Title => T("Search");

    public SearchPage()
    {
        box = Ui.Field("", T("Type part of a file's name…  (ext:pdf for one type)"));
        box.FontSize = 16;
        typing = new DispatcherTimer(TimeSpan.FromMilliseconds(140), DispatcherPriority.Background, (_, _) => { Run(); });
        box.TextChanged += (_, _) =>
        {
            typing.Stop();
            typing.Start();
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && results.Children.FirstOrDefault() is Control { Tag: string path })
                Shell.Open(path);
        };
        var again = Ui.Button(T("Look again"), () => { FileIndex.Refresh(force: true); ShowState(); }, "link");
        Content = new DockPanel
        {
            Margin = new Thickness(26, 10, 26, 0),
            Children =
            {
                Ui.Column(8, box, Ui.Row(10, status, again)).Docked(Dock.Top),
                new ScrollViewer { Content = results, Margin = new Thickness(0, 12, 0, 0) },
            },
        };
        FileIndex.Changed += OnIndexChanged;
        FileIndex.Refresh();
        ShowState();
    }

    public override void Shown() => box.Focus();

    public override void Leave() => FileIndex.Changed -= OnIndexChanged;

    private void OnIndexChanged()
    {
        ShowState();
        Run();
    }

    private void ShowState() =>
        status.Text = FileIndex.Walking && !FileIndex.Ready ? T("Reading the names of your files for the first time…")
            : FileIndex.Walking ? T("{0} files and folders known; looking for changes…", FileIndex.Count.ToString("N0"))
            : T("{0} files and folders in your home folder and drives.", FileIndex.Count.ToString("N0"));

    private void Run()
    {
        typing.Stop();
        var query = box.Text ?? "";
        var (found, total) = FileIndex.Find(query);
        results.Children.Clear();
        if (query.Trim().Length > 0)
            ShowState();
        foreach (var path in found)
            results.Children.Add(Row(path));
        if (query.Trim().Length > 0)
            status.Text = total == 0 ? T("No match.") : total > found.Count ? T("{0} matches; the first {1} are shown.", total.ToString("N0"), found.Count) : T("{0} match(es).", total);
    }

    private static Control Row(string path)
    {
        var folder = Directory.Exists(path);
        var open = Ui.Button(T("Open"), () => Shell.Open(path), "link");
        var show = Ui.Button(T("Show in folder"), () => Shell.Reveal(path), "link");
        var copy = Ui.Button(T("Copy path"), async () => await Ui.CopyText(path), "link");
        var actions = Ui.Row(2, open, show, copy);
        var row = new DockPanel { Tag = path, Background = Avalonia.Media.Brushes.Transparent };
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(actions);
        row.Children.Add(Ui.Column(0, Ui.Text(Path.GetFileName(path) + (folder ? "/" : ""), 14, bold: folder, wrap: false),
                                   Ui.Muted(Path.GetDirectoryName(path) ?? "", 12)));
        row.DoubleTapped += (_, _) => Shell.Open(path);
        return new Border { Child = row, Padding = new Thickness(8, 5), CornerRadius = new CornerRadius(8), Tag = path };
    }
}
