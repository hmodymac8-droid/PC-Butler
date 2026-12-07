// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Diagnostics;
using System.Text.Json;
using PCButler.Core;
using static PCButler.Agent.Native;

namespace PCButler.Agent;

/// <summary>
/// PC Butler's background agent: the tray icon, the shortcuts, clipboard history's recording,
/// automatic sorting and update checks, the usage monitor and its alerts, automatic Boost, the
/// usage and internet records, and Resume yesterday. No WPF: what has to appear on screen (the
/// drop zone, Courier, the overlay, the clipboard list, the report after a sort) is shown by the
/// companion, PCButler.exe --ui, which it starts when one of those is needed.
/// </summary>
internal sealed class Agent
{
    private readonly MessageLoop loop = new();
    private readonly CancellationTokenSource stop = new();
    private readonly BackgroundService background = new();
    private readonly UsageMonitor usage = new();
    private readonly Dictionary<string, string> applied = [];
    private Tray tray = null!;
    private Shortcuts shortcuts = null!;
    private ClipRecorder clipboard = null!;
    private FileSystemWatcher? watcher;
    private nuint? reapplyTimer;
    private string trayState = "";
    private string? receivedPath;
    private bool exiting;

    public void Run()
    {
        SynchronizationContext.SetSynchronizationContext(loop);
        var config = ConfigStore.Load();
        Tr.Language = config.EffectiveLanguage();
        Log.Info($"Agent started: {string.Join(", ", AgentNeeds.Of(config))}");
        // Back after a crash or a hang by itself (Windows' restart), and watched over by a small guard (see Watchdog).
        RegisterApplicationRestart("", 12);
        Watchdog.Back();
        try
        {
            File.WriteAllText(Watchdog.AgentPidFile, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        // If the program was closed the hard way while Boost was on (and no Booster has it now).
        if (!ToolRunning("booster"))
            BoostMode.Recover();
        // Start-up entries of older versions ("PCButler.exe --background") are written again for this program.
        if (Autostart.IsEnabled() && AppInfo.IsInstalled)
        {
            try
            {
                Autostart.Set(true);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                Log.Warning($"Could not change the start at sign-in: {error.Message}");
            }
        }
        if (AppInfo.IsInstalled)
            ExplorerMenu.Sync(config.ExplorerMenu, AppInfo.MainExe, english => Tr.T(english));

        tray = new Tray(loop) { Clicked = Launcher.OpenBoard, Menu = Menu, NoticeClicked = OpenReceived, NoticeGone = () => receivedPath = null };
        clipboard = new ClipRecorder(loop);
        clipboard.Apply(config.Clipboard);
        Autostart.SetClipboardKeeper(config.Clipboard.Enabled);
        shortcuts = new Shortcuts(loop, RunHotkey, ShowPicker);
        foreach (var (action, problem) in shortcuts.Apply(config.Hotkeys))
            Log.Warning($"Hotkey for {action}: {problem}");
        if (shortcuts.ApplyClipboard(config.Clipboard) is { } clipboardError)
            Log.Warning($"Clipboard manager: {clipboardError}");
        // Windows is about to shut down or restart: note once more what is open, for Resume yesterday.
        loop.Listen((message, wParam, _) =>
        {
            if (message == WM_QUERYENDSESSION && ConfigStore.Load().ResumeSession)
                SessionRestore.Freeze();
            // The shutdown was cancelled: what is open keeps being noted, or the next start would reopen an old list.
            else if (message == WM_ENDSESSION && wParam == IntPtr.Zero)
                SessionRestore.Thaw();
            return false;
        });
        StartBackground();
        RecordUsage(config.Usage.Record);
        TrackInternet(config.TrackInternet);
        StartResume();
        RestoreIndexing();
        RepairStoreApps();
        Remember(config);
        WatchConfig();
        Link.Agent.Serve(Command, stop.Token);
        Companion(config);
        // The companion is checked on now and then (started again if it ended the hard way), and the
        // memory the agent no longer uses goes back to Windows.
        loop.After(TimeSpan.FromSeconds(30), Memory.Trim);
        loop.Every(TimeSpan.FromMinutes(1), () =>
        {
            if (exiting)
                return;
            Companion(ConfigStore.Snapshot());
            Watchdog.Ensure(); // the guard that brings clipboard history back if it stops
        });
        loop.Every(TimeSpan.FromMinutes(5), Memory.Trim);
        loop.Run();
    }

    private static bool ToolRunning(string key)
    {
        try
        {
            if (!Mutex.TryOpenExisting(@"Local\PCButler.Tool." + key + CrossProcess.Scope, out var mutex))
                return false;
            mutex.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>Start the companion when something it runs is on (Courier, the drop zone, the overlay).</summary>
    private static void Companion(Config config)
    {
        if (AgentNeeds.Companion(config) && !Link.Ui.Running)
            Launcher.StartCompanion();
    }

    // --- notifications and messages ---

    private void Notify(string message, params object[] arguments) => tray.Notify(Tr.T(message, arguments));

    private void OpenReceived()
    {
        if (receivedPath is not { } path)
            return;
        receivedPath = null;
        if (File.Exists(path))
            Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose();
        else if (Directory.Exists(path))
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    private static void Report(string message, List<string> errors)
    {
        var text = errors.Count == 0 ? message : message + "\n\n" + string.Join("\n", errors.Take(15));
        var flags = 0x30u /* MB_ICONWARNING */ | 0x40000u /* MB_TOPMOST */ | (Tr.IsArabic ? 0x100000u | 0x80000u : 0); // RTL reading, right-aligned
        Task.Run(() => MessageBox(IntPtr.Zero, text, AppInfo.Name, flags));
    }

    // --- the tray menu ---

    private List<MenuEntry> Menu()
    {
        var config = ConfigStore.Load();
        var entries = new List<MenuEntry> { new(Tr.T($"Open {AppInfo.Name}"), Launcher.OpenBoard, Bold: true), MenuEntry.Separator };
        if (trayState.Length > 0)
            entries.Add(new MenuEntry(trayState, null, Enabled: false));
        if (usage.Latest is { } sample)
            entries.Add(new MenuEntry(Tr.T("Processor {0}%  ·  Memory {1}%", sample.Cpu, sample.MemoryPercent), null, Enabled: false));
        if (entries.Count > 2)
            entries.Add(MenuEntry.Separator);
        entries.Add(new(Tr.T("Automatic sorting"), () => SetFeature("sort", !config.AutoSortOn), config.AutoSortOn));
        entries.Add(new(Tr.T("Clipboard history"), () => SetFeature("clipboard", !config.Clipboard.Enabled), config.Clipboard.Enabled));
        entries.Add(new(Tr.T("Performance overlay"), () => SetFeature("overlay", !config.Overlay.Enabled), config.Overlay.Enabled));
        entries.Add(new(Tr.T("Courier"), () => SetFeature("courier", !AgentNeeds.CourierOn(config)), AgentNeeds.CourierOn(config)));
        entries.Add(new(Tr.T("Boost"), () => SetFeature("boost", BoostMode.Active is null), BoostMode.Active is not null));
        entries.Add(new(Tr.T("Drop zone"), () => SetFeature("dropzone", !config.DropZone), config.DropZone));
        entries.Add(new(Tr.T("Usage alerts"), () => SetFeature("alerts", !config.UsageAlerts), config.UsageAlerts));
        entries.Add(new(Tr.T("Start with Windows"), () => SetFeature("autostart", !Autostart.IsEnabled()), Autostart.IsEnabled()));
        entries.Add(new(Tr.T("Resume yesterday"), () => SetFeature("resume", !config.ResumeSession), config.ResumeSession));
        entries.Add(MenuEntry.Separator);
        entries.Add(new(Tr.T("Sort now"), background.RequestSort));
        if (config.ResumeSession && SessionRestore.Previous() is not null)
            entries.Add(new(Tr.T("Open again what was open before the restart"), ResumeYesterday));
        if (background.Update is { } update)
            entries.Add(new(Tr.T("Install version {0}", update.Version), () => Task.Run(() => InstallUpdate(update))));
        entries.Add(MenuEntry.Separator);
        entries.Add(new(Tr.T("Exit"), Exit));
        return entries;
    }

    private static void ChangeConfig(Action<Config> change)
    {
        var config = ConfigStore.Load();
        change(config);
        ConfigStore.Save(config);
    }

    /// <summary>Switch a background feature from the tray menu (the same setting its own switch changes).</summary>
    private void SetFeature(string key, bool on)
    {
        switch (key)
        {
            case "sort" when on:
                // Turning it on moves files, so the Sorter asks first, as its own switch does.
                Launcher.Open("preview", "--auto-sort");
                break;
            case "sort":
                ChangeConfig(config => config.AutoSort = false);
                break;
            case "clipboard":
                ChangeConfig(config => config.Clipboard.Enabled = on);
                break;
            case "overlay":
                ChangeConfig(config => config.Overlay.Enabled = on);
                break;
            case "courier":
                ChangeConfig(config =>
                {
                    config.Portal.AutoStart = on;
                    if (on)
                        config.Portal.Used = true;
                });
                break;
            case "boost":
                if (on != (BoostMode.Active is not null))
                    ToggleBoost();
                break;
            case "dropzone":
                ChangeConfig(config => config.DropZone = on);
                break;
            case "alerts":
                ChangeConfig(config => config.UsageAlerts = on);
                break;
            case "autostart":
                try
                {
                    Autostart.Set(on);
                }
                catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                {
                    Log.Warning($"Could not change the start at sign-in: {error.Message}");
                }
                break;
            case "resume":
                ChangeConfig(config => config.ResumeSession = on);
                if (!on)
                    SessionRestore.Forget();
                break;
        }
        Reapply();
    }

    // --- the shortcuts ---

    private void RunHotkey(string action)
    {
        if (exiting)
            return;
        if (Opens(action))
        {
            OpenFor(action);
            return;
        }
        switch (action)
        {
            case "sort":
                background.RequestSort();
                break;
            case "dropzone":
                SetFeature("dropzone", !ConfigStore.Load().DropZone);
                break;
            case "overlay":
                var on = !ConfigStore.Load().Overlay.Enabled;
                SetFeature("overlay", on);
                Notify(on ? "The performance overlay is on." : "The performance overlay is off.");
                break;
            case "boost":
                ToggleBoost();
                break;
        }
    }

    /// <summary>Shortcuts that only open a window: they keep working while only clipboard history runs (see ClipKeeper).</summary>
    internal static bool Opens(string action) => action is "open" or "palette" or "search" or "searchpage" or "courier";

    /// <summary>Open the window of one of those shortcuts.</summary>
    internal static void OpenFor(string action)
    {
        switch (action)
        {
            case "open":
                Launcher.OpenBoard();
                break;
            case "palette":
            case "search":
                // In a small process of its own that loads the saved index (it is not kept here).
                Launcher.OpenPopup(palette: action == "palette");
                break;
            case "searchpage":
                Launcher.Open("search");
                break;
            case "courier":
                Launcher.Open("portal");
                break;
        }
    }

    /// <summary>The clipboard list, for the program in front (the companion shows it and pastes into that program).</summary>
    internal static void ShowPicker()
    {
        var target = GetForegroundWindow().ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
        AllowSetForegroundWindow(-1);
        if (Link.Ui.Running)
        {
            if (Link.Ui.Send("show-picker", 2000, target) is not null)
                return;
            // It runs but does not answer (hung, or its pipe broke): the shortcut would do nothing. It is ended
            // and started fresh, showing the list.
            Log.Warning("Clipboard list: the companion did not answer, so it is started again");
            EndCompanion();
        }
        Launcher.StartCompanion("--picker", target);
    }

    /// <summary>End a companion that no longer answers (its process id is in companion.pid, written when it starts).</summary>
    private static void EndCompanion()
    {
        try
        {
            if (!int.TryParse(File.ReadAllText(Launcher.CompanionPidFile).Trim(), out var id))
                return;
            using var process = Process.GetProcessById(id);
            if (!process.ProcessName.Equals("PCButler", StringComparison.OrdinalIgnoreCase))
                return;
            process.Kill();
            process.WaitForExit(3000);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
                                          or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Warning($"The companion could not be ended: {error.Message}");
        }
    }

    /// <summary>Boost the program that is in front; done again, everything goes back.</summary>
    private void ToggleBoost()
    {
        var front = GameDetector.Foreground();
        var settings = ConfigStore.Load().Boost;
        Task.Run(() =>
        {
            if (BoostMode.Active is not null)
            {
                BoostMode.Stop();
                loop.Post(() => Notify("Boost is off: everything is back as it was."));
                return;
            }
            var state = BoostMode.Start(settings, front is null || front.Pid == Environment.ProcessId ? 0 : front.Pid);
            loop.Post(() =>
            {
                if (state.Favoured.Length > 0)
                    Notify("Boost is on for {0}.", state.Favoured);
                else
                    Notify("Boost is on.");
            });
        });
    }

    // --- the pipe: the board, the tools and the companion ---

    private string Command(string command, string data)
    {
        switch (command)
        {
            case "ping":
                return "agent";
            case "alive":
                // Answered from the agent's own thread: the watchdog asks this to tell a hung agent from a busy pipe.
                return loop.Invoke(() => "yes");
            case "hotkey":
                loop.Post(() => RunHotkey(data));
                return "ok";
            case "apply-hotkeys":
                // The Settings tool asks for its shortcuts now, to show at once which could not be used.
                return loop.Invoke(() =>
                {
                    var wanted = JsonSerializer.Deserialize<Dictionary<string, string>>(data) ?? [];
                    var problems = shortcuts.Apply(wanted);
                    applied["hotkeys"] = JsonSerializer.Serialize(wanted);
                    return JsonSerializer.Serialize(problems);
                });
            case "apply-clipboard":
                return loop.Invoke(() =>
                {
                    var wanted = JsonSerializer.Deserialize<ClipboardSettings>(data) ?? new ClipboardSettings();
                    clipboard.Apply(wanted);
                    Autostart.SetClipboardKeeper(wanted.Enabled);
                    var problem = shortcuts.ApplyClipboard(wanted);
                    applied["clipboard"] = JsonSerializer.Serialize(wanted);
                    return problem ?? "";
                });
            case "update":
                return background.Update?.Version ?? "";
            case "notify":
                loop.Post(() =>
                {
                    try
                    {
                        if (JsonSerializer.Deserialize<TrayNotice>(data) is { } notice)
                        {
                            tray.Notify(notice.Text);
                            if (notice.Path.Length > 0)
                                receivedPath = notice.Path;
                        }
                    }
                    catch (JsonException)
                    {
                    }
                });
                return "ok";
            case "config-changed":
                loop.Post(QueueReapply);
                return "ok";
            case "clear-app-usage":
                AppUsageLog.Clear();
                return "ok";
            case "clear-net-usage":
                NetUsageLog.Clear();
                return "ok";
            case "boost-off":
                // Booster's button, for a Boost switched on here (automatically, or from the tray).
                if (BoostMode.Stop() is not null)
                    loop.Post(() => Notify("Boost is off: everything is back as it was."));
                return "ok";
            case "check-updates":
                background.CheckUpdatesNow();
                return "ok";
            case "exit":
                loop.Post(Exit);
                return "ok";
            default:
                return "unknown";
        }
    }

    // --- settings changed by a tool ---

    private void WatchConfig()
    {
        try
        {
            Directory.CreateDirectory(AppInfo.DataDir);
            watcher = new FileSystemWatcher(AppInfo.DataDir, "config.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
            };
            watcher.Changed += (_, _) => loop.Post(QueueReapply);
            watcher.Created += (_, _) => loop.Post(QueueReapply);
            watcher.Renamed += (_, _) => loop.Post(QueueReapply);
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
        {
            Log.Warning($"Agent: cannot watch the settings file: {error.Message}");
        }
    }

    private void QueueReapply()
    {
        if (exiting)
            return;
        if (reapplyTimer is { } running)
            loop.Stop(running);
        reapplyTimer = loop.Every(TimeSpan.FromMilliseconds(600), () =>
        {
            if (reapplyTimer is { } timer)
                loop.Stop(timer);
            reapplyTimer = null;
            Reapply();
        });
    }

    private void Remember(Config config)
    {
        applied["clipboard"] = JsonSerializer.Serialize(config.Clipboard);
        applied["hotkeys"] = JsonSerializer.Serialize(config.Hotkeys);
        applied["resume"] = config.ResumeSession.ToString();
        applied["language"] = config.EffectiveLanguage();
    }

    private bool Changed(string key, string now) => !applied.TryGetValue(key, out var before) || before != now;

    /// <summary>The settings changed on disk: switch the background features to match, or close when none is left.</summary>
    private void Reapply()
    {
        if (exiting)
            return;
        var config = ConfigStore.Load();
        if (!AgentNeeds.Any(config))
        {
            Log.Info("Agent: every background feature is off now; closing");
            Leave(false); // the windows that are open (Settings, where they were switched off) stay
            return;
        }
        if (Changed("language", config.EffectiveLanguage()))
            Tr.Language = config.EffectiveLanguage();
        if (Changed("clipboard", JsonSerializer.Serialize(config.Clipboard)))
        {
            clipboard.Apply(config.Clipboard);
            Autostart.SetClipboardKeeper(config.Clipboard.Enabled);
            if (shortcuts.ApplyClipboard(config.Clipboard) is { } clipboardError)
                Log.Warning($"Clipboard manager: {clipboardError}");
        }
        if (Changed("hotkeys", JsonSerializer.Serialize(config.Hotkeys)))
            foreach (var (action, problem) in shortcuts.Apply(config.Hotkeys))
                Log.Warning($"Hotkey for {action}: {problem}");
        TrackInternet(config.TrackInternet);
        RecordUsage(config.Usage.Record);
        if (Changed("resume", config.ResumeSession.ToString()))
        {
            if (config.ResumeSession)
                SessionRestore.StartOfRun();
            RememberSession(config.ResumeSession);
        }
        Remember(config);
        Companion(config);
        if (Link.Ui.Running)
            Task.Run(() => Link.Ui.Send("config-changed"));
    }

    // --- automatic sorting, updates, the usage monitor ---

    private void StartBackground()
    {
        background.Notify += (message, arguments) => loop.Post(() => Notify(message, arguments));
        background.ReportWanted += () => loop.Post(() =>
        {
            if (!Link.Ui.Running || Link.Ui.Send("show-report", 2000) is null)
                Launcher.StartCompanion("--report");
        });
        background.StateChanged += (state, arguments) => loop.Post(() =>
        {
            trayState = Tr.T(state, arguments);
            ShowTip();
        });
        // The tray icon's tooltip doubles as a small monitor, and warns when the PC is under strain.
        usage.Updated += _ => loop.Post(ShowTip);
        usage.Alert += (message, arguments) => loop.Post(() =>
        {
            if (ConfigStore.Snapshot().UsageAlerts)
                Notify(message, arguments);
        });
        // The same two-second tick watches for the programs that switch Boost on by themselves.
        var ticks = 0;
        usage.Updated += _ =>
        {
            if (++ticks % 3 != 0 || exiting)
                return;
            var change = BoostMode.AutoCheck(ConfigStore.Snapshot().Boost);
            if (change is null)
                return;
            loop.Post(() =>
            {
                if (change.Length > 0)
                    Notify("Boost is on for {0}.", change);
                else
                    Notify("Boost is off: everything is back as it was.");
            });
        };
        usage.Start();
        background.WindowIsOpen = () => false;
        background.InstallUpdate = InstallUpdate;
        background.Start();
    }

    private void ShowTip()
    {
        var text = trayState.Length > 0 ? $"{AppInfo.Name}: {trayState}" : AppInfo.Name;
        if (usage.Latest is { } sample)
            text += "\n" + Tr.T("Processor {0}%  ·  Memory {1}%", sample.Cpu, sample.MemoryPercent);
        tray.SetTip(text);
    }

    /// <summary>Download the new version and hand over to its installer. Runs off the loop's thread.</summary>
    private void InstallUpdate(UpdateInfo update)
    {
        if (!AppInfo.IsInstalled)
        {
            // Not an installed copy: nothing to replace, so show the release page.
            Process.Start(new ProcessStartInfo(update.Page) { UseShellExecute = true })?.Dispose();
            return;
        }
        loop.Post(() => Notify("Downloading version {0}…", update.Version));
        try
        {
            var installer = Updater.Download(update);
            Log.Info($"Installing update {update.Version}");
            Updater.Apply(installer);
        }
        catch (Exception error) // a blocked or failed download must not take the agent down
        {
            Log.Warning($"Update failed: {error.Message}");
            loop.Post(() => Notify("The update could not be downloaded. It will be tried again later."));
            return;
        }
        loop.Post(() => Leave(true, keepClipboard: false)); // the installer needs the program closed
    }

    // --- the records of what each app uses and of internet use ---

    private AppUsageRecorder? usageRecorder;
    private nuint? usageWatch;
    private bool netAsked;
    private NetUsageRecorder? netTracker;

    private void RecordUsage(bool on)
    {
        if (on && usageRecorder is null)
        {
            usageRecorder = new AppUsageRecorder();
            usageWatch = loop.Every(TimeSpan.FromSeconds(10), WatchUsage);
        }
        else if (!on && usageRecorder is not null)
        {
            if (usageWatch is { } watch)
                loop.Stop(watch);
            usageWatch = null;
            usageRecorder.Dispose();
            usageRecorder = null;
            if (netAsked && AdminHelper.Running)
                Task.Run(() => AdminHelper.Send("net", ["off"], 10));
            netAsked = false;
        }
    }

    /// <summary>While the administrator helper runs, it is asked to count internet use per app too.</summary>
    private void WatchUsage()
    {
        var running = AdminHelper.Running;
        if (running && !netAsked && ConfigStore.Snapshot().CountAppTraffic)
        {
            netAsked = true;
            Task.Run(() => AdminHelper.Send("net", ["on"], 10));
        }
        else if (!running)
            netAsked = false; // a helper started later is asked again
    }

    private void TrackInternet(bool on)
    {
        if (on && netTracker is null)
            netTracker = new NetUsageRecorder();
        else if (!on && netTracker is not null)
        {
            netTracker.Dispose();
            netTracker = null;
        }
    }

    // --- Resume yesterday ---

    private Timer? sessionTimer;
    private int noting;

    private void StartResume()
    {
        if (!ConfigStore.Load().ResumeSession)
            return;
        SessionRestore.StartOfRun();
        RememberSession(true);
        if (SessionRestore.Previous() is null)
            return;
        // A little later, once Windows has settled after signing in.
        loop.After(TimeSpan.FromSeconds(15), () =>
        {
            if (!exiting && ConfigStore.Load().ResumeSession)
                ResumeYesterday();
        });
    }

    private void RememberSession(bool on)
    {
        sessionTimer?.Dispose();
        sessionTimer = null;
        if (on)
            sessionTimer = new Timer(_ =>
            {
                // A slow look (Windows' process list can take a while) is never stacked up under the next one.
                if (exiting || Interlocked.Exchange(ref noting, 1) == 1)
                    return;
                try
                {
                    SessionRestore.Remember();
                }
                finally
                {
                    Volatile.Write(ref noting, 0);
                }
            }, null, TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(1));
    }

    private void ResumeYesterday()
    {
        if (SessionRestore.Previous() is not { } previous)
            return;
        SessionRestore.Forget(previousOnly: true);
        Task.Run(() =>
        {
            var (opened, errors) = SessionRestore.Resume(previous);
            loop.Post(() =>
            {
                if (errors.Count > 0)
                    Report(Tr.T("Opened {0} again.", opened), errors);
                else
                    Notify("Opened {0} again.", opened);
            });
        });
    }

    // --- Search indexing switched off by an older Extreme tune-up ---

    /// <summary>
    /// Before 1.22.15, Extreme switched off Windows Search, which can stop Store apps from
    /// starting. When a preset still has it off, it is switched back on, once, without asking.
    /// </summary>
    private void RestoreIndexing()
    {
        if (ConfigStore.Load().IndexingBackRestored || TuneUp.ServiceStart("WSearch").Start != 4)
            return;
        string note;
        try
        {
            note = File.Exists(TuneUp.StatePath) ? File.ReadAllText(TuneUp.StatePath) : "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            note = "";
        }
        if (!note.Contains("\"indexing\"", StringComparison.Ordinal))
        {
            Log.Info("Search indexing is off, but not by PC Butler: left as it is");
            return;
        }
        Log.Info("Search indexing was switched off by an older Extreme tune-up; switching it back on");
        Task.Run(async () =>
        {
            try
            {
                var sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                                                 $"/c {sc} config WSearch start= delayed-auto & {sc} start WSearch")
                {
                    UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
                };
                try
                {
                    using var process = Process.Start(start);
                    if (process is not null)
                        await process.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    Log.Warning("Search indexing stays off: the permission prompt was declined");
                    return;
                }
                if (TuneUp.ServiceStart("WSearch").Start == 4)
                {
                    Log.Warning("Search indexing stays off: Windows did not switch it on");
                    return;
                }
                TuneUp.Forget("indexing");
                Log.Info("Search indexing switched back on");
                loop.Post(() => Notify("Search indexing is back on, so Store apps such as Terminal and Photos start again."));
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Log.Warning($"Search indexing stays off: {error.Message}");
            }
            finally
            {
                // Tried once, whatever came of it: the permission prompt is not shown at every start.
                loop.Post(() => ChangeConfig(config => config.IndexingBackRestored = true));
            }
        });
    }

    // --- Store apps an older Cleaner damaged ---

    /// <summary>
    /// Before 2.0.4, cleaning "Program log files" also removed every empty folder under AppData,
    /// including the AC folder each Store app keeps in AppData\Local\Packages, and without it
    /// Photos, Terminal, Notepad and others no longer open. Registering such an app again (as
    /// Windows' own Reset does, but keeping its data) brings the folder back. Done once, quietly,
    /// for the user's own Store apps only (not Windows' system ones).
    /// </summary>
    private void RepairStoreApps()
    {
        if (ConfigStore.Load().StoreAppsRepaired)
            return;
        var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
        List<string> damaged;
        try
        {
            damaged = Directory.Exists(packages)
                ? Directory.GetDirectories(packages).Where(folder => !Directory.Exists(Path.Combine(folder, "AC")))
                           .Select(Path.GetFileName).OfType<string>().ToList()
                : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            damaged = [];
        }
        if (damaged.Count == 0)
        {
            ChangeConfig(config => config.StoreAppsRepaired = true);
            return;
        }
        Log.Info($"Store apps missing their AC folder: {damaged.Count}; registering them again");
        var names = string.Join(",", damaged.Select(name => "'" + name.Replace("'", "''") + "'"));
        var script = "$names = @(" + names + "); "
                     + "Get-AppxPackage | Where-Object { $names -contains $_.PackageFamilyName -and -not $_.IsFramework "
                     + "-and $_.SignatureKind -ne 'System' -and $_.InstallLocation } | ForEach-Object { $p = $_; "
                     + "try { Add-AppxPackage -DisableDevelopmentMode -Register (Join-Path $p.InstallLocation 'AppxManifest.xml') "
                     + "-ErrorAction Stop; 'ok ' + $p.Name } catch { 'failed ' + $p.Name + ': ' + $_.Exception.Message } }";
        Task.Run(async () =>
        {
            try
            {
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand "
                    + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)))
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                };
                using var process = Process.Start(start);
                if (process is null)
                    return;
                var output = process.StandardOutput.ReadToEndAsync();
                _ = process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromMinutes(10)).Token);
                var lines = (await output).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var line in lines)
                    Log.Info($"Store app repair: {line}");
                var fixedCount = lines.Count(line => line.StartsWith("ok ", StringComparison.Ordinal));
                if (fixedCount > 0)
                    loop.Post(() => Notify("Repaired {0} Store app(s), such as Photos and Terminal, that an older clean-up had stopped from opening.", fixedCount));
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Log.Warning($"Store app repair: {error.Message}");
            }
            finally
            {
                loop.Post(() => ChangeConfig(config => config.StoreAppsRepaired = true));
            }
        });
    }

    // --- leaving ---

    /// <summary>The tray's Exit (also Quit in the command palette): stop everything, close every PC Butler
    /// window and remove the icon. Clipboard history, when it is on, goes on recording in a small process
    /// of its own (see ClipKeeper).</summary>
    public void Exit() => Leave(true, keepClipboard: true);

    /// <summary>Stop everything and remove the icon; closeWindows also closes the board and every tool.
    /// keepClipboard hands clipboard history to its own recorder when it is on (not before an update).</summary>
    private void Leave(bool closeWindows, bool keepClipboard = false)
    {
        if (exiting)
            return;
        exiting = true;
        // Left on purpose: the watchdog does not bring it back (an update's installer starts it again itself).
        Watchdog.Left(closeWindows && !keepClipboard ? "update" : "exit");
        stop.Cancel();
        watcher?.Dispose();
        background.Stop();
        usage.Stop();
        BoostMode.Stop(); // Boost only lasts while PC Butler is running
        RecordUsage(false);
        sessionTimer?.Dispose();
        TrackInternet(false);
        clipboard.Dispose();
        shortcuts.Dispose();
        if (Link.Ui.Running)
            Link.Ui.Send("exit", 2000);
        tray.Dispose();
        if (closeWindows)
            CloseAllWindows();
        if (keepClipboard && ConfigStore.Load().Clipboard.Enabled)
            Launcher.StartClipboardKeeper();
        loop.Quit();
    }

    /// <summary>
    /// Close every other PC Butler process of this copy in this session: the board, each tool's window,
    /// the quick search box and the companion. Each is asked to close its window first; one still
    /// running a few seconds later is ended.
    /// </summary>
    private static void CloseAllWindows()
    {
        var folder = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
        var self = Environment.ProcessId;
        var session = Process.GetCurrentProcess().SessionId;
        var open = new List<Process>();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (process.Id == self || process.SessionId != session
                    || !process.ProcessName.StartsWith("PCButler", StringComparison.OrdinalIgnoreCase)
                    || process.ProcessName.Equals("PCButler.Agent", StringComparison.OrdinalIgnoreCase))
                {
                    process.Dispose();
                    continue;
                }
                var path = process.MainModule?.FileName;
                if (path is null || !string.Equals(Path.GetDirectoryName(Path.GetFullPath(path))?.TrimEnd(Path.DirectorySeparatorChar), folder, StringComparison.OrdinalIgnoreCase))
                {
                    process.Dispose();
                    continue;
                }
                open.Add(process);
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                process.Dispose(); // gone already, or out of reach (started as administrator)
            }
        }
        if (open.Count == 0)
            return;
        Log.Info($"Exit: closing {open.Count} PC Butler window(s)");
        foreach (var process in open)
        {
            try
            {
                process.CloseMainWindow();
            }
            catch (InvalidOperationException)
            {
            }
        }
        var deadline = DateTime.UtcNow.AddSeconds(4);
        foreach (var process in open)
        {
            try
            {
                var left = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalMilliseconds);
                if (!process.WaitForExit(left))
                    process.Kill();
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {
                Log.Warning($"Exit: could not close {process.ProcessName}: {error.Message}");
            }
            finally
            {
                process.Dispose();
            }
        }
    }
}
