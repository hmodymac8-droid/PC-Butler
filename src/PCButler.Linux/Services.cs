// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia.Threading;
using PCButler.Core;

namespace PCButler.Linux;

/// <summary>
/// What runs while the window is open: Courier (so PCs and the phone can reach this one) and
/// the clipboard watcher (history, and sharing copied text with connected devices).
/// </summary>
internal static class Services
{
    private static bool started;
    private static DispatcherTimer? clipboardTimer;
    private static string lastText = "";
    private static string fromPeer = "";

    public static PortalNode? Node => Portal.Current is { Stopped: false } node ? node : null;

    /// <summary>Courier started, stopped or changed.</summary>
    public static event Action? CourierChanged;

    public static void Start()
    {
        if (started)
            return;
        started = true;
        var config = ConfigStore.Load();
        ClipboardHistory.Apply(config.Clipboard);
        clipboardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        clipboardTimer.Tick += async (_, _) => await WatchClipboard();
        clipboardTimer.Start();
        if (config.Portal.AutoStart && (config.Portal.Used || config.Portal.Role.Length > 0))
            _ = StartCourier();
    }

    public static void Shutdown()
    {
        clipboardTimer?.Stop();
        if (Node is { } node)
            Task.Run(() => node.Stop()).Wait(TimeSpan.FromSeconds(3));
        var vault = VaultSession.Current;
        if (vault is not null)
            VaultSession.Lock();
    }

    /// <summary>One line for the board's footer.</summary>
    public static string Running()
    {
        var on = new List<string>();
        if (Node is not null)
            on.Add(Tr.T("Courier"));
        if (ConfigStore.Load().Clipboard.Enabled)
            on.Add(Tr.T("Clipboard history"));
        return on.Count > 0 ? Tr.T("Running while PC Butler is open: {0}", string.Join(Tr.IsArabic ? "، " : ", ", on))
                            : Tr.T("Courier and clipboard history work while PC Butler is open.");
    }

    // --- Courier ---

    private static bool starting;

    public static PortalSettings CourierSettings => ConfigStore.Load().Portal;

    public static void UpdateCourier(Action<PortalSettings> change)
    {
        var config = ConfigStore.Load();
        change(config.Portal);
        ConfigStore.Save(config);
    }

    /// <summary>Start with the saved settings; returns why it could not, or null.</summary>
    public static async Task<string?> StartCourier()
    {
        if (Node is not null || starting)
            return null;
        starting = true;
        UpdateCourier(saved => saved.Used = true);
        var settings = CourierSettings;
        try
        {
            Portal.ClearParts(Portal.ReceiveFolder(settings));
            var node = await PortalNode.Start(settings, () => UpdateCourier(saved => (saved.Devices, saved.Saved, saved.Role, saved.HostNumber)
                                                                                     = (settings.Devices.ToList(), settings.Saved.ToList(), "", "")));
            node.ClipboardReceived = ClipboardReceived;
            node.Changed += () => Dispatcher.UIThread.Post(() => CourierChanged?.Invoke());
            node.Received += transfer => Log.Info($"Courier received {transfer.Name}");
            Portal.Current = node;
            return null;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Log.Warning($"Courier could not start: {error.Message}");
            return Tr.T("Courier could not start.") + "\n\n" + error.Message;
        }
        finally
        {
            starting = false;
            CourierChanged?.Invoke();
        }
    }

    public static async Task StopCourier()
    {
        if (Node is { } node)
            await node.Stop();
        Portal.Current = null;
        CourierChanged?.Invoke();
    }

    /// <summary>Text copied on a connected device: put on this clipboard (and so into the history).</summary>
    private static bool ClipboardReceived(PortalPeer peer, string text)
    {
        if (!ConfigStore.Load().Portal.ShareClipboard)
            return false;
        Dispatcher.UIThread.Post(async () =>
        {
            fromPeer = text;
            await Ui.CopyText(text);
        });
        return true;
    }

    // --- clipboard ---

    private static bool watching;

    private static async Task WatchClipboard()
    {
        if (watching || Ui.Main?.Clipboard is not { } clipboard)
            return;
        watching = true;
        try
        {
            var text = await clipboard.GetTextAsync() ?? "";
            if (text.Length == 0 || text == lastText)
                return;
            var first = lastText.Length == 0 && !seenOnce;
            lastText = text;
            seenOnce = true;
            if (first)
                return; // what was already there when PC Butler started is not a new copy
            var config = ConfigStore.Load();
            if (config.Clipboard.Enabled && text.Length <= ClipboardHistory.MaxText)
                ClipboardHistory.Add(new ClipEntry { Kind = "text", Text = text }, config.Clipboard.Limit);
            // Shared with connected devices, unless it came from one of them.
            if (text != fromPeer && config.Portal.ShareClipboard && Node is { } node && text.Length <= PortalNode.MaxClipboard)
                foreach (var peer in node.Ready)
                    _ = node.SendClipboard(peer, text);
        }
        catch (Exception error)
        {
            Log.Seldom("clipboard-read", TimeSpan.FromHours(1), $"The clipboard could not be read: {error.Message}");
        }
        finally
        {
            watching = false;
        }
    }

    private static bool seenOnce;
}

/// <summary>The unlocked vault, while it is open, and its lock timer.</summary>
internal static class VaultSession
{
    public static Vault? Current { get; private set; }
    private static DispatcherTimer? timer;
    private static DateTime lastUse;

    public static void Opened(Vault vault)
    {
        Current = vault;
        Touch();
        timer ??= new DispatcherTimer(TimeSpan.FromSeconds(20), DispatcherPriority.Background, (_, _) => CheckIdle());
        timer.Start();
    }

    public static void Touch() => lastUse = DateTime.UtcNow;

    private static void CheckIdle()
    {
        var minutes = ConfigStore.Load().Vault.LockMinutes;
        if (Current is not null && minutes > 0 && DateTime.UtcNow - lastUse > TimeSpan.FromMinutes(minutes))
        {
            Lock();
            Locked?.Invoke();
        }
    }

    public static event Action? Locked;

    public static void Lock()
    {
        if (Current is { } vault)
        {
            try
            {
                vault.CloseAll();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or VaultException)
            {
                Log.Warning($"Vault: open copies could not all be saved back: {error.Message}");
            }
        }
        Current = null;
        timer?.Stop();
    }
}
