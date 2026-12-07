// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Text.Json;
using PCButler.Core;

namespace PCButler.Agent;

/// <summary>
/// Clipboard history on its own (PCButler.Agent.exe --clipboard): it keeps recording copies, and keeps
/// the clipboard list's shortcut, while the rest of PC Butler is closed (the tray's Exit, or PC Butler not
/// set to start with Windows). It works like a service but runs in the signed-in user's session, since a
/// real Windows service cannot see anyone's clipboard. No tray icon, a few MB of memory. It ends by itself
/// as soon as the full agent runs (which records then) or clipboard history is switched off. The shortcuts
/// that only open a window (the board, the search box, the command palette) keep working here too.
/// </summary>
internal sealed class ClipKeeper
{
    private readonly MessageLoop loop = new();
    private ClipRecorder recorder = null!;
    private Shortcuts shortcuts = null!;
    private string applied = "", appliedKeys = "";
    private bool leaving;

    public static string MutexName => @"Local\PCButler.ClipKeeper" + CrossProcess.Scope;

    public void Run()
    {
        SynchronizationContext.SetSynchronizationContext(loop);
        var config = ConfigStore.Load();
        Tr.Language = config.EffectiveLanguage();
        Log.Info("Clipboard history: recording on its own while PC Butler is closed");
        // Back by itself after a crash or a hang (Windows' restart); the guard (see Watchdog) covers the rest.
        Native.RegisterApplicationRestart("--clipboard", 12);
        recorder = new ClipRecorder(loop);
        shortcuts = new Shortcuts(loop, OpenFor, Agent.ShowPicker);
        Apply(config.Clipboard);
        ApplyKeys(config.Hotkeys);
        loop.Every(TimeSpan.FromSeconds(2), Check);
        loop.Every(TimeSpan.FromMinutes(1), Watchdog.Ensure);
        loop.After(TimeSpan.FromSeconds(5), Watchdog.Ensure);
        loop.Every(TimeSpan.FromMinutes(5), Memory.Trim);
        loop.After(TimeSpan.FromSeconds(20), Memory.Trim);
        loop.Run();
    }

    private void Apply(ClipboardSettings wanted)
    {
        applied = JsonSerializer.Serialize(wanted);
        recorder.Apply(wanted);
        if (shortcuts.ApplyClipboard(wanted) is { } problem)
            Log.Warning($"Clipboard manager: {problem}");
    }

    private void ApplyKeys(Dictionary<string, string> wanted)
    {
        appliedKeys = JsonSerializer.Serialize(wanted);
        foreach (var (action, problem) in shortcuts.Apply(wanted, Agent.Opens))
            Log.Warning($"Hotkey for {action}: {problem}");
    }

    private void OpenFor(string action)
    {
        if (!leaving && Agent.Opens(action))
            Agent.OpenFor(action);
    }

    private void Check()
    {
        if (leaving)
            return;
        if (Link.Agent.Running)
        {
            Log.Info("Clipboard history: PC Butler's agent is back and records now");
            Leave();
            return;
        }
        var snapshot = ConfigStore.Snapshot();
        var wanted = snapshot.Clipboard;
        if (!wanted.Enabled)
        {
            Log.Info("Clipboard history was switched off: its recorder stops");
            Autostart.SetClipboardKeeper(false);
            Leave();
            return;
        }
        if (JsonSerializer.Serialize(wanted) != applied)
            Apply(wanted);
        if (JsonSerializer.Serialize(snapshot.Hotkeys) != appliedKeys)
            ApplyKeys(snapshot.Hotkeys);
    }

    private void Leave()
    {
        leaving = true;
        recorder.Dispose();
        shortcuts.Dispose();
        loop.Quit();
    }
}
