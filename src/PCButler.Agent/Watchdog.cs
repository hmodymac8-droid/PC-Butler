// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Diagnostics;
using PCButler.Core;

namespace PCButler.Agent;

/// <summary>
/// PCButler.Agent.exe --watchdog, run every 5 minutes by a task of Windows' Task Scheduler while
/// clipboard history is on (see Autostart.SetClipboardKeeper). If neither the agent nor clipboard
/// history's own recorder runs, the one that should is started again; an agent that runs but no longer
/// answers is ended first. Something left on purpose (the tray's Exit, an update) is not brought back
/// beyond what the user chose: after Exit only clipboard history's recorder, as Exit itself does.
/// </summary>
internal static class Watchdog
{
    private static string Marker => Path.Combine(AppInfo.DataDir, "agent-left.txt");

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

    public static int Run()
    {
        if (!AppInfo.IsInstalled)
            return 0;
        var config = ConfigStore.Load();
        if (!config.Clipboard.Enabled)
            return 0;
        if (KeeperRunning())
            return 0;
        if (Link.Agent.Running)
        {
            // Busy for a moment is fine; no answer twice in a row (about 15 seconds) is hung.
            if (Link.Agent.Send("alive", 6000) is not null || Link.Agent.Send("alive", 6000) is not null)
                return 0;
            Log.Warning("Watchdog: the agent runs but does not answer, so it is started again");
            EndAgents();
            if (Link.Agent.Running)
                return 0; // could not be ended (another user's rights): nothing more to do
            Launcher.Start([], Launcher.AgentExe);
            return 0;
        }
        var (why, when) = ReadMarker();
        if (why == "update" && DateTime.UtcNow - when < TimeSpan.FromMinutes(15))
            return 0; // the installer is at work, and starts the agent itself
        if (why is null && Autostart.IsEnabled() && AgentNeeds.Any(config))
        {
            Log.Warning("Watchdog: the agent had stopped, so it is started again");
            Launcher.Start([], Launcher.AgentExe);
            return 0;
        }
        Log.Warning("Watchdog: clipboard history was not recording, so its recorder is started again");
        Launcher.StartClipboardKeeper();
        return 0;
    }

    private static bool KeeperRunning()
    {
        try
        {
            if (!Mutex.TryOpenExisting(ClipKeeper.MutexName, out var mutex))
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

    /// <summary>End the other PCButler.Agent processes of this session (a hung agent).</summary>
    private static void EndAgents()
    {
        var self = Environment.ProcessId;
        var session = Process.GetCurrentProcess().SessionId;
        foreach (var process in Process.GetProcessesByName("PCButler.Agent"))
        {
            using (process)
            {
                try
                {
                    if (process.Id == self || process.SessionId != session)
                        continue;
                    process.Kill();
                    process.WaitForExit(5000);
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    Log.Warning($"Watchdog: the agent could not be ended: {error.Message}");
                }
            }
        }
    }
}
