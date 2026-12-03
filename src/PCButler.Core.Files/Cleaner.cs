// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Text.RegularExpressions;

namespace PCButler.Core;

/// <summary>One kind of junk the Cleaner page can remove.</summary>
public sealed record CleanerCategory(string Key, string Label, string Description, Func<List<string>> Folders,
                                     bool Checked = true)
{
    /// <summary>Traces of what you did (not junk): cleaned whatever their age, since the point is that they go.</summary>
    public bool Privacy { get; init; }
    /// <summary>How many folders deep to look below each root (0 = only the root itself).</summary>
    public int MaxDepth { get; init; } = int.MaxValue;
    /// <summary>
    /// Whether folders the clean-up emptied may be removed afterwards. Only for folders that are
    /// junk through and through (temp, caches): never for settings folders such as AppData,
    /// where programs and Store apps need their empty folders (Photos and Terminal stop opening
    /// when the empty folders under AppData\Local\Packages go).
    /// </summary>
    public bool RemoveEmpty { get; init; } = true;
}

/// <summary>What a scan found for one category.</summary>
public sealed class CleanerFound(CleanerCategory category)
{
    public CleanerCategory Category { get; } = category;
    public List<string> Files { get; } = [];
    public long Size { get; set; }
    public List<string> Folders { get; } = [];
}

/// <summary>
/// Find junk files that are safe to remove: temporary files, browser caches, crash
/// reports, Windows Update downloads and the like. Deleting goes through
/// Sorter.DeleteFiles, so every removed file is logged in History.
/// </summary>
public static class Cleaner
{
    /// <summary>Files changed more recently than this are left alone: a program may still be using them.</summary>
    public const int MinAgeHours = 24;
    /// <summary>Never descend into these, wherever they turn up (this program's own data).</summary>
    private static readonly HashSet<string> SkipDirs = new(StringComparer.OrdinalIgnoreCase) { "pcbutler", "downloadssorter" };
    /// <summary>
    /// Never descend into these when looking for program logs: Store apps' private data
    /// (Packages), and databases whose ".log" files are part of the data, not activity logs
    /// (LevelDB in Electron apps and browsers, Windows' ESE databases).
    /// </summary>
    private static readonly HashSet<string> SkipLogDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "Packages", "leveldb", "IndexedDB", "Local Storage", "Session Storage", "WebCache", "databases",
    };

    private static string? Env(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;

    private static List<string> Existing(params string?[] folders) => folders.OfType<string>().ToList();

    private static string? Under(string? root, string relative) => root is null ? null : Path.Combine(root, relative);

    /// <summary>Cache folders of Chromium browsers (every profile) and Firefox.</summary>
    private static List<string> BrowserCaches()
    {
        var folders = new List<string>();
        if (Env("LOCALAPPDATA") is not { } local)
            return folders;
        foreach (var userData in new[] { @"Google\Chrome\User Data", @"Microsoft\Edge\User Data",
                     @"BraveSoftware\Brave-Browser\User Data", @"Vivaldi\User Data", @"Opera Software\Opera Stable" })
        {
            var root = Path.Combine(local, userData);
            if (!Directory.Exists(root))
                continue;
            var profiles = new List<string> { root };
            try
            {
                profiles.AddRange(Directory.GetDirectories(root));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
            foreach (var profile in profiles)
                foreach (var cache in new[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage" })
                    if (Directory.Exists(Path.Combine(profile, cache)))
                        folders.Add(Path.Combine(profile, cache));
        }
        var firefox = Path.Combine(local, @"Mozilla\Firefox\Profiles");
        if (Directory.Exists(firefox))
        {
            try
            {
                folders.AddRange(Directory.GetDirectories(firefox).Select(p => Path.Combine(p, "cache2")).Where(Directory.Exists));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
        return folders;
    }

    public static readonly IReadOnlyList<CleanerCategory> Categories =
    [
        new("user_temp", "Your temporary files", "Left behind by installers and programs (%TEMP%)",
            () => Existing(Env("TEMP"))),
        new("windows_temp", "Windows temporary files", @"C:\Windows\Temp (some files need administrator rights)",
            () => Existing(Under(Env("SystemRoot"), "Temp"))),
        new("browser_cache", "Browser caches", "Chrome, Edge, Brave, Vivaldi, Opera and Firefox. "
            + "Close the browsers first; sign-ins and history are kept", BrowserCaches),
        new("crash_reports", "Crash reports and dumps", "Windows Error Reporting files and program crash dumps",
            () => Existing(Under(Env("LOCALAPPDATA"), "CrashDumps"), Under(Env("LOCALAPPDATA"), @"Microsoft\Windows\WER"),
                           Under(Env("ProgramData"), @"Microsoft\Windows\WER"))),
        new("thumbnails", "Thumbnail cache", "Explorer rebuilds it as needed (files in use are skipped)",
            () => Existing(Under(Env("LOCALAPPDATA"), @"Microsoft\Windows\Explorer"))) { RemoveEmpty = false },
        new("update_cache", "Windows Update downloads", "Already-installed update files (needs administrator rights)",
            () => Existing(Under(Env("SystemRoot"), @"SoftwareDistribution\Download")), Checked: false),
        // Privacy: traces of what was opened. Off until the user asks for them.
        new("recent_files", "Recent files list", "Windows' list of files you opened lately and the taskbar jump lists. "
            + "The files themselves are not touched",
            () => Existing(Under(Env("APPDATA"), @"Microsoft\Windows\Recent")), Checked: false) { Privacy = true, RemoveEmpty = false },
        new("program_logs", "Program log files", "Activity logs (.log) that programs leave in their settings folders",
            () => Existing(Env("LOCALAPPDATA"), Env("APPDATA")), Checked: false) { Privacy = true, MaxDepth = 3, RemoveEmpty = false },
    ];

    public static CleanerCategory ByKey(string key) => Categories.First(category => category.Key == key);

    private static bool Wanted(CleanerCategory category, string path)
    {
        if (category.Key == "program_logs")
            return Path.GetExtension(path).Equals(".log", StringComparison.OrdinalIgnoreCase) && !IsDatabaseLog(path);
        if (category.Key != "thumbnails")
            return true;
        var name = Path.GetFileName(path);
        return name.StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("iconcache_", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// ".log" files that hold data rather than activity: LevelDB's numbered logs (000003.log)
    /// and the transaction logs of Windows' ESE databases (edb.log, V01.log, edb00012.log).
    /// </summary>
    private static bool IsDatabaseLog(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return name.All(char.IsAsciiDigit)
               || Regex.IsMatch(name, @"^(edb|[a-z]\d\d)(\d+|tmp|res\d+)?$", RegexOptions.IgnoreCase);
    }

    private static bool IsLink(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>Collect the junk files of the chosen categories. Nothing is deleted here.</summary>
    public static List<CleanerFound> Scan(IEnumerable<string> keys, CancellationToken cancel,
                                          Action<string, object[]>? progress = null)
    {
        var cutoff = DateTime.UtcNow.AddHours(-MinAgeHours);
        var results = new List<CleanerFound>();
        var seen = new HashSet<string>();
        foreach (var key in keys)
        {
            var category = ByKey(key);
            var found = new CleanerFound(category);
            foreach (var root in category.Folders())
            {
                if (!Directory.Exists(root))
                    continue;
                found.Folders.Add(root);
                progress?.Invoke("Scanning: {0}…", [category.Label]);
                var pending = new Stack<(string Folder, int Depth)>();
                pending.Push((root, 0));
                while (pending.Count > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    var (folder, depth) = pending.Pop();
                    string[] files;
                    try
                    {
                        files = Directory.GetFiles(folder);
                        if (depth < category.MaxDepth)
                            foreach (var sub in Directory.GetDirectories(folder))
                                if (!SkipDirs.Contains(Path.GetFileName(sub)) && !IsLink(sub)
                                    && !(category.Key == "program_logs" && SkipLogDirs.Contains(Path.GetFileName(sub))))
                                    pending.Push((sub, depth + 1));
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        continue;
                    }
                    foreach (var path in files)
                    {
                        var keyPath = path.ToLowerInvariant();
                        if (seen.Contains(keyPath) || !Wanted(category, path))
                            continue;
                        try
                        {
                            var info = new FileInfo(path);
                            if (!category.Privacy && info.LastWriteTimeUtc > cutoff)
                                continue;
                            seen.Add(keyPath);
                            found.Files.Add(path);
                            found.Size += info.Length;
                        }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                        {
                        }
                    }
                }
            }
            results.Add(found);
        }
        return results;
    }

    /// <summary>
    /// Remove folders the clean-up emptied, below (never including) each root, only for the
    /// categories whose folders are pure junk (see CleanerCategory.RemoveEmpty).
    /// </summary>
    public static void RemoveEmptyFolders(IEnumerable<CleanerFound> found)
    {
        foreach (var root in found.Where(result => result.Category.RemoveEmpty).SelectMany(result => result.Folders))
        {
            if (Directory.Exists(root))
                RemoveEmptyBelow(root, isRoot: true);
        }
    }

    private static void RemoveEmptyBelow(string folder, bool isRoot)
    {
        try
        {
            foreach (var sub in Directory.GetDirectories(folder))
                if (!IsLink(sub) && !SkipDirs.Contains(Path.GetFileName(sub)))
                    RemoveEmptyBelow(sub, isRoot: false);
            // A folder made in the last day may be one a program (an installer, say) is about to use, as files are kept too.
            if (!isRoot && Directory.GetCreationTimeUtc(folder) < DateTime.UtcNow.AddHours(-MinAgeHours))
                Directory.Delete(folder); // only succeeds when it is empty
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
