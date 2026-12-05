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
/// as soon as the full agent runs (which records then) or clipboard history is switched off.
/// </summary>
internal sealed class ClipKeeper
{
    private readonly MessageLoop loop = new();
    private ClipRecorder recorder = null!;
    private Shortcuts shortcuts = null!;
    private string applied = "";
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
        shortcuts = new Shortcuts(loop, _ => { }, Agent.ShowPicker);
        Apply(config.Clipboard);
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
        var wanted = ConfigStore.Snapshot().Clipboard;
        if (!wanted.Enabled)
        {
            Log.Info("Clipboard history was switched off: its recorder stops");
            Autostart.SetClipboardKeeper(false);
            Leave();
            return;
        }
        if (JsonSerializer.Serialize(wanted) != applied)
            Apply(wanted);
    }

    private void Leave()
    {
        leaving = true;
        recorder.Dispose();
        shortcuts.Dispose();
        loop.Quit();
    }
}
