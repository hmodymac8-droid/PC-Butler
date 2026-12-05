// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Diagnostics;
using PCButler.Core;

namespace PCButler.Agent;

/// <summary>
/// PCButler.Agent.exe --watchdog: a small guard that runs beside clipboard history while it is on.
/// Once a minute it checks that the agent, or clipboard history's own recorder, still runs, and starts
/// the one that should again if it stopped. If the agent runs but no longer answers, the guard ends it
/// first. The agent and the recorder start the guard and check every minute that it still runs, so each
/// one brings the other back. (A Task Scheduler task would be simpler, but Windows refuses to let a
/// program without administrator rights make one.) Something left on purpose is not undone: after the
/// tray's Exit only clipboard history's recorder comes back, as Exit itself does, and an update is left alone.
/// </summary>
internal static class Watchdog
{
    private static string Marker => Path.Combine(AppInfo.DataDir, "agent-left.txt");
    private static string MutexName => @"Local\PCButler.Watchdog" + CrossProcess.Scope;

    /// <summary>The agent is leaving on purpose: "exit" or "update".</summary>
    public static void Left(string why)
    {
        try
        {
            File.WriteAllText(Marker, why + " " + DateTime.UtcNow.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The agent runs (again).</summary>
    public static void Back()
    {
        try
        {
            File.Delete(Marker);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Start the guard if clipboard history is on and it is not running (called every minute by the agent and the recorder).</summary>
    public static void Ensure()
    {
        if (!AppInfo.IsInstalled || !ConfigStore.Snapshot().Clipboard.Enabled || Held(MutexName))
            return;
        Launcher.Start(["--watchdog"], Launcher.AgentExe);
    }

    /// <summary>The guard itself, for as long as clipboard history is on.</summary>
    public static int Run()
    {
        Mutex instance;
        bool first;
        try
        {
            instance = new Mutex(true, MutexName, out first);
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
        using (instance)
        {
            if (!first)
                return 0; // one guards already
            Log.Info("Watchdog: watching over clipboard history");
            Thread.Sleep(TimeSpan.FromSeconds(20)); // whoever started it is still starting up
            var trimmed = false;
            while (AppInfo.IsInstalled && ConfigStore.Load().Clipboard.Enabled)
            {
                try
                {
                    Check();
                }
                catch (Exception error)
                {
                    Log.Seldom("watchdog " + error.Message, TimeSpan.FromHours(1), $"WARNING Watchdog: {error.Message}");
                }
                if (!trimmed)
                {
                    Memory.Trim();
                    trimmed = true;
                }
                Thread.Sleep(TimeSpan.FromMinutes(1));
            }
            Log.Info("Watchdog: clipboard history is off, so the watchdog ends");
        }
        return 0;
    }

    private static void Check()
    {
        if (Held(ClipKeeper.MutexName))
            return;
        if (Link.Agent.Running)
        {
            // Busy for a moment is fine; no answer twice in a row (about 15 seconds) is hung.
            if (Link.Agent.Send("alive", 6000) is not null || Link.Agent.Send("alive", 6000) is not null)
                return;
            Log.Warning("Watchdog: the agent runs but does not answer, so it is started again");
            EndAgents();
            if (!Link.Agent.Running)
                Launcher.Start([], Launcher.AgentExe);
            return;
        }
        var (why, when) = ReadMarker();
        if (why == "update" && DateTime.UtcNow - when < TimeSpan.FromMinutes(15))
            return; // the installer is at work, and starts the agent itself
        var config = ConfigStore.Load();
        if (why is null && Autostart.IsEnabled() && AgentNeeds.Any(config))
        {
            Log.Warning("Watchdog: the agent had stopped, so it is started again");
            Launcher.Start([], Launcher.AgentExe);
            return;
        }
        Log.Warning("Watchdog: clipboard history was not recording, so its recorder is started again");
        Launcher.StartClipboardKeeper();
    }

    private static bool Held(string name)
    {
        try
        {
            if (!Mutex.TryOpenExisting(name, out var mutex))
                return false;
            mutex.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static (string? Why, DateTime When) ReadMarker()
    {
        try
        {
            if (!File.Exists(Marker))
                return (null, default);
            var parts = File.ReadAllText(Marker).Trim().Split(' ');
            var when = parts.Length > 1 && long.TryParse(parts[1], out var ticks) ? new DateTime(ticks, DateTimeKind.Utc) : File.GetLastWriteTimeUtc(Marker);
            return (parts[0], when);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return ("exit", DateTime.UtcNow);
        }
    }

    /// <summary>The agent writes its process id here when it starts: the guard ends that one process when it hangs.</summary>
    public static string AgentPidFile => Path.Combine(AppInfo.DataDir, "agent.pid");

    /// <summary>End the agent that no longer answers (by its noted process id, so never the guard or the recorder).</summary>
    private static void EndAgents()
    {
        try
        {
            if (!int.TryParse(File.ReadAllText(AgentPidFile).Trim(), out var id) || id == Environment.ProcessId)
                return;
            using var process = Process.GetProcessById(id);
            if (!process.ProcessName.Equals("PCButler.Agent", StringComparison.OrdinalIgnoreCase))
                return;
            process.Kill();
            process.WaitForExit(5000);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
                                          or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Warning($"Watchdog: the agent could not be ended: {error.Message}");
        }
    }
}
