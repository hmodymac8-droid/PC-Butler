// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
#if WINDOWS
using Microsoft.Win32;
#endif

namespace PCButler.Core;

/// <summary>One destination folder and the file types that go there.</summary>
public sealed class Category
{
    /// <summary>Relative to the sorted folder unless it is an absolute path.</summary>
    [JsonPropertyName("folder")] public string Folder { get; set; } = "";
    [JsonPropertyName("extensions")] public List<string> Extensions { get; set; } = [];
    /// <summary>null uses the general setting.</summary>
    [JsonPropertyName("min_age_days")] public int? MinAgeDays { get; set; }
    /// <summary>
    /// Files this program put there go to the Recycle Bin that many days after it moved them; 0 = never.
    /// </summary>
    [JsonPropertyName("recycle_after_days")] public int RecycleAfterDays { get; set; }
    /// <summary>Files of these types are not moved but deleted (to the Recycle Bin, so History can bring them back). The folder is then not used.</summary>
    [JsonPropertyName("delete")] public bool Delete { get; set; }

    public Category Clone() => new()
    {
        Folder = Folder, Extensions = [.. Extensions], MinAgeDays = MinAgeDays, RecycleAfterDays = RecycleAfterDays, Delete = Delete,
    };
}

/// <summary>What the Duplicates page remembers between runs.</summary>
public sealed class DuplicatesSettings
{
    /// <summary>"sorted" = the sorted folders, "folder" = the one below.</summary>
    [JsonPropertyName("source")] public string Source { get; set; } = "sorted";
    [JsonPropertyName("folder")] public string Folder { get; set; } = "";
    [JsonPropertyName("recursive")] public bool Recursive { get; set; } = true;
    [JsonPropertyName("mode")] public string Mode { get; set; } = "content";
    [JsonPropertyName("extension")] public string Extension { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("min_mb")] public string MinMb { get; set; } = "";
    /// <summary>The folder "Check copies in folder" looks at; "" = the folder above.</summary>
    [JsonPropertyName("check_folder")] public string CheckFolder { get; set; } = "";
    [JsonPropertyName("check_subfolders")] public bool CheckSubfolders { get; set; } = true;
}

/// <summary>When automatic sorting and automatic cleaning run.</summary>
public sealed class ScheduleSettings
{
    /// <summary>"interval" = every scan_interval_minutes, "daily" or "weekly" = at the time below.</summary>
    [JsonPropertyName("sort")] public string Sort { get; set; } = "interval";
    /// <summary>"off", "daily" or "weekly": clean the items ticked on the Cleaner page at the time below.</summary>
    [JsonPropertyName("clean")] public string Clean { get; set; } = "off";
    /// <summary>"HH:mm", for daily and weekly runs.</summary>
    [JsonPropertyName("time")] public string Time { get; set; } = "09:00";
    /// <summary>Day of the week for weekly runs: 0 = Sunday ... 6 = Saturday.</summary>
    [JsonPropertyName("day")] public int Day { get; set; } = 1;
    /// <summary>"yyyy-MM-dd HH:mm" of the last scheduled run of each kind ("" = none yet).</summary>
    [JsonPropertyName("last_sort")] public string LastSort { get; set; } = "";
    [JsonPropertyName("last_clean")] public string LastClean { get; set; } = "";

    public const string Stamp = "yyyy-MM-dd HH:mm";

    /// <summary>The most recent moment a "daily" or "weekly" run was scheduled for, at or before now.</summary>
    public DateTime LastSlot(string mode, DateTime now)
    {
        var time = TimeSpan.TryParseExact(Time, @"hh\:mm", System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            ? parsed : TimeSpan.FromHours(9);
        var slot = now.Date + time;
        if (mode == "weekly")
        {
            slot = slot.AddDays(-(((int)slot.DayOfWeek - Day) % 7 + 7) % 7);
            return slot > now ? slot.AddDays(-7) : slot;
        }
        return slot > now ? slot.AddDays(-1) : slot;
    }

    /// <summary>
    /// True when a scheduled moment has passed since the last run. A PC that was off at
    /// the scheduled time catches up when it is next on.
    /// </summary>
    public bool IsDue(string mode, string lastRun, DateTime now) =>
        mode is "daily" or "weekly"
        && DateTime.TryParseExact(lastRun, Stamp, System.Globalization.CultureInfo.InvariantCulture,
                                  System.Globalization.DateTimeStyles.None, out var last)
        && last < LastSlot(mode, now);
}

/// <summary>The clipboard manager: what it keeps, for how many items, and the shortcut that opens its list.</summary>
public sealed class ClipboardSettings
{
    public const int MinLimit = 10, MaxLimit = 10000;
    /// <summary>Win+V, the key Windows' own clipboard history uses: PC Butler takes it over while the manager is on.</summary>
    public const string DefaultShortcut = "Win+V";

    /// <summary>Off until the user turns it on: everything copied is recorded while it is on.</summary>
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    /// <summary>How many items are kept; pinned ones never count against it.</summary>
    [JsonPropertyName("limit")] public int Limit { get; set; } = 500;
    /// <summary>The keys that open the list, such as "Win+V"; "" = none.</summary>
    [JsonPropertyName("shortcut")] public string Shortcut { get; set; } = DefaultShortcut;
    /// <summary>2 since Win+V became the default; settings without it still have the old default, Ctrl+Alt+V, which moves to Win+V once.</summary>
    [JsonPropertyName("shortcut_version")] public int ShortcutVersion { get; set; } = 2;
    /// <summary>Keep the history on disk, so it survives a restart.</summary>
    [JsonPropertyName("keep_on_disk")] public bool KeepOnDisk { get; set; } = true;
    /// <summary>Record copied pictures too, not only text and files.</summary>
    [JsonPropertyName("pictures")] public bool Pictures { get; set; } = true;
    /// <summary>After picking an item, paste it into the window that was in front (else only copy it).</summary>
    [JsonPropertyName("paste_on_pick")] public bool PasteOnPick { get; set; } = true;
}

/// <summary>When the vault locks itself (both apps).</summary>
public sealed class VaultSettings
{
    /// <summary>Lock after this many minutes without use; 0 = only by hand (or when the app closes, below).</summary>
    [JsonPropertyName("lock_minutes")] public int LockMinutes { get; set; } = 10;
    /// <summary>Lock when the app is closed (on the PC, to the tray as well; on the phone, when it leaves the screen).</summary>
    [JsonPropertyName("lock_on_close")] public bool LockOnClose { get; set; } = true;

    /// <summary>The choices offered for LockMinutes.</summary>
    public static readonly int[] Choices = [1, 5, 10, 15, 30, 60, 0];
}

public sealed class CleanerSettings
{
    /// <summary>Keys ticked on the Cleaner page; null = the defaults.</summary>
    [JsonPropertyName("categories")] public List<string>? Categories { get; set; }
}

/// <summary>Everything in config.json. The file format is the one Downloads Sorter used.</summary>
public sealed class Config
{
    /// <summary>Folders to sort; "" = the Downloads folder, detected automatically.</summary>
    [JsonPropertyName("folders")] public List<string> Folders { get; set; } = [""];
    [JsonPropertyName("min_age_days")] public int MinAgeDays { get; set; } = 7;
    /// <summary>Sort in the background on a schedule.</summary>
    [JsonPropertyName("auto_sort")] public bool AutoSort { get; set; }
    /// <summary>How often automatic sorting checks; 0 also turns it off.</summary>
    [JsonPropertyName("scan_interval_minutes")] public int ScanIntervalMinutes { get; set; } = 60;
    [JsonPropertyName("categories")] public List<Category> Categories { get; set; } = DefaultCategories();
    /// <summary>Where every other file type goes; "" = leave them.</summary>
    [JsonPropertyName("other_folder")] public string OtherFolder { get; set; } = "Other";
    /// <summary>File names or patterns (*.torrent) that are never moved.</summary>
    [JsonPropertyName("ignore")] public List<string> Ignore { get; set; } = [];
    /// <summary>"yyyy-MM-dd HH:mm"; automatic runs wait until then.</summary>
    [JsonPropertyName("paused_until")] public string PausedUntil { get; set; } = "";
    /// <summary>"window" = report window, "notify" = tray notification only.</summary>
    [JsonPropertyName("after_run")] public string AfterRun { get; set; } = "window";
    [JsonPropertyName("duplicates")] public DuplicatesSettings Duplicates { get; set; } = new();
    [JsonPropertyName("cleaner")] public CleanerSettings Cleaner { get; set; } = new();
    [JsonPropertyName("schedule")] public ScheduleSettings Schedule { get; set; } = new();
#if WINDOWS
    [JsonPropertyName("boost")] public BoostSettings Boost { get; set; } = new();
#endif
    [JsonPropertyName("clipboard")] public ClipboardSettings Clipboard { get; set; } = new();
#if WINDOWS
    [JsonPropertyName("overlay")] public OverlaySettings Overlay { get; set; } = new();
    [JsonPropertyName("usage")] public UsageSettings Usage { get; set; } = new();
    /// <summary>File search: what is indexed and how names are matched.</summary>
    [JsonPropertyName("search")] public global::PCButler.Core.Search.SearchSettings Search { get; set; } = new();
#endif
    /// <summary>Keyboard shortcuts that work in any program: action -> keys ("Ctrl+Alt+B"). An action without one is not listed.</summary>
    [JsonPropertyName("hotkeys")] public Dictionary<string, string> Hotkeys { get; set; } = [];
    /// <summary>Letters PC Butler asked File Explorer to give up as Win + letter shortcuts (when its keyboard hook could not be used), to give back later.</summary>
    [JsonPropertyName("hotkeys_from_explorer")] public string HotkeysFromExplorer { get; set; } = "";
    [JsonPropertyName("portal")] public PortalSettings Portal { get; set; } = new();
    [JsonPropertyName("vault")] public VaultSettings Vault { get; set; } = new();
    /// <summary>Show a tray notification when the processor or the memory stays nearly full.</summary>
    [JsonPropertyName("usage_alerts")] public bool UsageAlerts { get; set; } = true;
    /// <summary>Show the drop zone, the small always-on-top tile that files can be dragged onto.</summary>
    [JsonPropertyName("drop_zone")] public bool DropZone { get; set; } = true;
    /// <summary>"Resume yesterday": note the open apps and folders, so they can be opened again after a restart.</summary>
    [JsonPropertyName("resume_session")] public bool ResumeSession { get; set; }
    /// <summary>Search indexing, switched off by an older Extreme tune-up, was switched back on (tried once).
    /// A new name: 1.22.35 to 1.22.37 set the old one without managing to.</summary>
    [JsonPropertyName("indexing_restored")] public bool IndexingBackRestored { get; set; }
    /// <summary>Store apps whose empty folders an older Cleaner removed were registered again (tried once).</summary>
    [JsonPropertyName("store_apps_repaired")] public bool StoreAppsRepaired { get; set; }
    /// <summary>The Internet page's tracker: count what goes over the network each day.</summary>
    [JsonPropertyName("track_internet")] public bool TrackInternet { get; set; } = true;
    /// <summary>The Internet page's "Which apps use it": the helper counts each app's traffic. Off until started there.</summary>
    [JsonPropertyName("count_app_traffic")] public bool CountAppTraffic { get; set; }
    /// <summary>Show "Process with PC Butler" when a file or folder is right-clicked in File Explorer.</summary>
    [JsonPropertyName("explorer_menu")] public bool ExplorerMenu { get; set; } = true;
    /// <summary>The version whose What's new list was last shown; a different one means the program was updated.</summary>
    [JsonPropertyName("last_seen_version")] public string LastSeenVersion { get; set; } = "";
    /// <summary>The main window's last size and position, as "WIDTHxHEIGHT+LEFT+TOP".</summary>
    [JsonPropertyName("window_geometry")] public string WindowGeometry { get; set; } = "";
    /// <summary>true = install new versions by itself; false = notify and offer.</summary>
    [JsonPropertyName("auto_update")] public bool AutoUpdate { get; set; }
    /// <summary>"en", "ar", or "" to follow Windows.</summary>
    [JsonPropertyName("language")] public string Language { get; set; } = "";

    public static List<Category> DefaultCategories() =>
    [
        new() { Folder = "Documents", Extensions = [".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".csv"] },
        new() { Folder = "Pictures", Extensions = [".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".svg", ".heic", ".tif", ".tiff", ".ico"] },
        new() { Folder = "Installers Archive", Extensions = [".exe", ".msi", ".msix", ".appx"], RecycleAfterDays = 90 },
        new() { Folder = "Archives", Extensions = [".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".iso"] },
        new() { Folder = "Videos", Extensions = [".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".m4v", ".flv"] },
        new() { Folder = "Audio", Extensions = [".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".wma", ".opus"] },
    ];

    /// <summary>The folders to sort, with "" resolved to the real Downloads folder.</summary>
    public List<string> WatchedFolders() =>
        Folders.Select(folder => folder.Length > 0 ? folder : ConfigStore.DetectDownloadsFolder()).ToList();

    /// <summary>An interval of 0 turns sorting off; daily and weekly schedules don't use the interval.</summary>
    public bool AutoSortOn => AutoSort && (Schedule.Sort != "interval" || ScanIntervalMinutes > 0);

    public bool IsPaused => string.CompareOrdinal(PausedUntil, DateTime.Now.ToString("yyyy-MM-dd HH:mm")) > 0;

    /// <summary>The interface language: the saved choice, or Arabic when Windows itself is in Arabic.</summary>
    public string EffectiveLanguage()
    {
        if (Language is "en" or "ar")
            return Language;
#if WINDOWS
        const int LangArabic = 0x01; // primary language id, the low 10 bits of the UI language
        try
        {
            return (ConfigStore.GetUserDefaultUILanguage() & 0x3FF) == LangArabic ? "ar" : "en";
        }
        catch (EntryPointNotFoundException)
        {
            return "en";
        }
#else
        return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" ? "ar" : "en";
#endif
    }
}

public static class ConfigStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keep Arabic and other non-ASCII text readable
    };

#if WINDOWS
    [DllImport("kernel32.dll")]
    internal static extern ushort GetUserDefaultUILanguage();
#endif

    public static Config Load()
    {
        Config config;
        JsonObject? saved = null;
        try
        {
            string text;
            using (CrossProcess.Lock("config"))
                text = File.ReadAllText(AppInfo.ConfigFile);
            saved = JsonNode.Parse(text) as JsonObject;
            if (saved is not null && saved.ContainsKey("downloads_folder"))
            {
                // Setting from before several folders were supported.
                var old = saved["downloads_folder"]?.GetValue<string>() ?? "";
                saved.Remove("downloads_folder");
                if (!saved.ContainsKey("folders"))
                    saved["folders"] = new JsonArray(old);
            }
            config = saved?.Deserialize<Config>(Options) ?? new Config();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException
                                          or InvalidOperationException or FormatException)
        {
            config = new Config();
            saved = null;
        }
        if (saved is null || !saved.ContainsKey("auto_sort"))
        {
            // Settings from before this option existed: automatic sorting was on
            // exactly when the program was set to start at sign-in.
            config.AutoSort = Autostart.IsEnabled();
        }
        config.Folders ??= [];
        if (config.Folders.Count == 0)
            config.Folders = [""];
        config.Categories ??= Config.DefaultCategories();
        config.Ignore ??= [];
        config.Duplicates ??= new DuplicatesSettings();
        config.Cleaner ??= new CleanerSettings();
        config.Schedule ??= new ScheduleSettings();
        config.Clipboard ??= new ClipboardSettings();
#if WINDOWS
        config.Search ??= new global::PCButler.Core.Search.SearchSettings();
        config.Search.Folders ??= [];
        config.Search.Exclude ??= global::PCButler.Core.Search.SearchSettings.DefaultExclusions();
#endif
        if (saved?["clipboard"] is JsonObject clipboard && !clipboard.ContainsKey("shortcut_version"))
        {
            if (config.Clipboard.Shortcut == "Ctrl+Alt+V")
                config.Clipboard.Shortcut = ClipboardSettings.DefaultShortcut;
            config.Clipboard.ShortcutVersion = 2;
        }
        config.Clipboard.Limit = Math.Clamp(config.Clipboard.Limit, ClipboardSettings.MinLimit, ClipboardSettings.MaxLimit);
        return config;
    }

    private static readonly object SnapshotGate = new();
    private static Config? snapshot;
    private static (DateTime Written, long Length) snapshotStamp;
    private static long snapshotTaken;

    /// <summary>
    /// The settings as they are on disk, for code that only reads them and asks often (the
    /// background loops). The file is read and parsed again only when it changed (or a minute
    /// has passed); otherwise the same object is returned, so it must never be changed: use
    /// Load to change and Save settings.
    /// </summary>
    public static Config Snapshot()
    {
        var stamp = FileStamp(); // taken before reading, so a write in between is caught next time
        lock (SnapshotGate)
        {
            if (snapshot is null || stamp == default || stamp != snapshotStamp
                || Environment.TickCount64 - snapshotTaken > 60_000)
            {
                snapshot = Load();
                snapshotStamp = stamp;
                snapshotTaken = Environment.TickCount64;
            }
            return snapshot;
        }
    }

    private static (DateTime, long) FileStamp()
    {
        try
        {
            var info = new FileInfo(AppInfo.ConfigFile);
            return info.Exists ? (info.LastWriteTimeUtc, info.Length) : default;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    /// <summary>Write the settings, unless the file holds exactly these already (reading costs the disk nothing; writing does).</summary>
    public static void Save(Config config)
    {
        var text = JsonSerializer.Serialize(config, Options);
        using var held = CrossProcess.Lock("config");
        try
        {
            if (File.Exists(AppInfo.ConfigFile) && File.ReadAllText(AppInfo.ConfigFile) == text)
                return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        Directory.CreateDirectory(AppInfo.DataDir);
        SafeFile.WriteAllText(AppInfo.ConfigFile, text);
        held.Dispose();
        lock (SnapshotGate)
            snapshot = null;
        Saved?.Invoke();
    }

    /// <summary>
    /// The settings file was written by this process (on whatever thread wrote it). The tools
    /// pass that on to the background agent, which runs in a process of its own.
    /// </summary>
    public static event Action? Saved;

    /// <summary>Look up a per-user Windows folder, honouring a relocated one.</summary>
    public static string ShellFolder(string valueName, string fallback)
    {
#if !WINDOWS
        return fallback;
#else
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
            if (key?.GetValue(valueName) is string value && value.Length > 0)
                return Environment.ExpandEnvironmentVariables(value);
        }
        catch (Exception error) when (error is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
        }
        return fallback;
#endif
    }

#if ANDROID
    /// <summary>The phone's shared Download folder.</summary>
    public static string DetectDownloadsFolder() =>
        global::Android.OS.Environment.GetExternalStoragePublicDirectory(global::Android.OS.Environment.DirectoryDownloads)?.AbsolutePath ?? "/storage/emulated/0/Download";
#else
    public static string DetectDownloadsFolder() => ShellFolder(
        "{374DE290-123F-4565-9164-39C4925E467B}",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
#endif

    /// <summary>"Pause for today": the timestamp of the coming midnight.</summary>
    public static string PauseUntilTomorrow() => DateTime.Now.AddDays(1).ToString("yyyy-MM-dd 00:00");
}

/// <summary>The per-user entry that starts the program at sign-in.</summary>
public static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "PCButler";

    public static bool IsEnabled()
    {
#if !WINDOWS
        return false;
#else
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(ValueName) is not null;
        }
        catch (Exception error) when (error is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
#endif
    }

    public static void Set(bool enabled)
    {
#if WINDOWS
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (enabled)
            key.SetValue(ValueName, File.Exists(Launcher.AgentExe) ? $"\"{Launcher.AgentExe}\"" : $"\"{AppInfo.MainExe}\" --agent");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
#endif
    }

    /// <summary>
    /// While clipboard history is on, it also starts at sign-in on its own (PCButler.Agent.exe --clipboard),
    /// whether or not PC Butler itself starts with Windows. Off, the entry is taken away. Errors are logged.
    /// </summary>
    public static void SetClipboardKeeper(bool enabled)
    {
#if WINDOWS
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (enabled && AppInfo.IsInstalled && File.Exists(Launcher.AgentExe))
            {
                var wanted = $"\"{Launcher.AgentExe}\" --clipboard";
                if (key.GetValue(ClipboardValueName) as string != wanted)
                    key.SetValue(ClipboardValueName, wanted);
            }
            else if (!enabled)
                key.DeleteValue(ClipboardValueName, throwOnMissingValue: false);
        }
        catch (Exception error) when (error is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not change clipboard history's start at sign-in: {error.Message}");
        }
        SetWatchdog(enabled && AppInfo.IsInstalled && File.Exists(Launcher.AgentExe));
#endif
    }

    private const string ClipboardValueName = "PCButler.Clipboard";

    /// <summary>The scheduled task that runs "PCButler.Agent.exe --watchdog" every few minutes (the installer turns it off while it works).</summary>
    public const string WatchdogTask = "PC Butler watchdog";
    private static bool? watchdogSet;
    private static readonly object watchdogLock = new();

    /// <summary>
    /// While clipboard history is on, a task of Windows' Task Scheduler checks every 5 minutes that it
    /// still runs (the agent, or clipboard history's own recorder) and starts it again if it stopped.
    /// It runs as the signed-in user, without administrator rights, and only while they are signed in.
    /// Done once per process and state, on a thread of its own (schtasks takes a moment).
    /// </summary>
    private static void SetWatchdog(bool on)
    {
        lock (watchdogLock)
        {
            if (watchdogSet == on)
                return;
            watchdogSet = on;
        }
        Task.Run(() =>
        {
            var xml = Path.Combine(Path.GetTempPath(), $"pcbutler-watchdog-{Environment.ProcessId}.xml");
            try
            {
                string arguments;
                if (on)
                {
                    var user = System.Security.SecurityElement.Escape($"{Environment.UserDomainName}\\{Environment.UserName}");
                    var command = System.Security.SecurityElement.Escape(Launcher.AgentExe);
                    File.WriteAllText(xml, $"""
                        <?xml version="1.0" encoding="UTF-16"?>
                        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
                          <RegistrationInfo><Description>Starts PC Butler's clipboard history again if it stopped.</Description></RegistrationInfo>
                          <Triggers>
                            <TimeTrigger>
                              <Repetition><Interval>PT5M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>
                              <StartBoundary>2026-01-01T00:00:00</StartBoundary>
                              <Enabled>true</Enabled>
                            </TimeTrigger>
                          </Triggers>
                          <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
                          <Settings>
                            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                            <StartWhenAvailable>false</StartWhenAvailable>
                            <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                            <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
                            <AllowStartOnDemand>true</AllowStartOnDemand>
                            <Enabled>true</Enabled>
                            <Hidden>true</Hidden>
                            <RunOnlyIfIdle>false</RunOnlyIfIdle>
                            <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>
                            <Priority>7</Priority>
                          </Settings>
                          <Actions Context="Author"><Exec><Command>{command}</Command><Arguments>--watchdog</Arguments></Exec></Actions>
                        </Task>
                        """, System.Text.Encoding.Unicode);
                    arguments = $"/Create /TN \"{WatchdogTask}\" /XML \"{xml}\" /F";
                }
                else
                    arguments = $"/Delete /TN \"{WatchdogTask}\" /F";
                var start = new System.Diagnostics.ProcessStartInfo("schtasks.exe", arguments)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                };
                using var process = System.Diagnostics.Process.Start(start)!;
                var problem = process.StandardError.ReadToEnd();
                process.WaitForExit(15_000);
                // Deleting a task that is not there is no problem.
                if (process.ExitCode != 0 && on)
                    Log.Warning($"Clipboard history's watchdog task could not be set up: {problem.Trim()}");
                else if (on)
                    Log.Info("Clipboard history's watchdog task is set (every 5 minutes)");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Log.Warning($"Clipboard history's watchdog task: {error.Message}");
            }
            finally
            {
                try
                {
                    File.Delete(xml);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                }
            }
        });
    }
}
