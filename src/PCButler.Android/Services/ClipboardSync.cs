// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Text.Json;
using Android.App;
using Android.Content;
using Android.OS;
using PCButler.Core;

namespace PCButler.Android;

/// <summary>A bit of text kept on the Clipboard page.</summary>
public sealed class Snippet
{
    public long Id { get; set; }
    public string Text { get; set; } = "";
    public bool Pinned { get; set; }
    public DateTime Saved { get; set; }
    /// <summary>The PC it came from, or "" for text saved on this phone.</summary>
    public string From { get; set; } = "";
}

/// <summary>
/// Clipboard sharing with the PCs connected through Courier. Text a PC copies lands on this
/// phone's clipboard (and in the saved snippets), and files it copies are saved in
/// Download/PC Butler Courier. Pictures it copies (screenshots) land on this phone's
/// clipboard, and screenshots taken here go to the PCs' clipboards; what this phone copies goes to the PCs when
/// the user sends it, or by itself when PC Butler comes back to the screen (Android lets an
/// app read the clipboard only while it is in front, so nothing is read in the background).
/// </summary>
public static class ClipboardSync
{
    private static string StoreFile => Path.Combine(PCButler.Core.AppInfo.DataDir, "snippets.json");
    private static readonly object gate = new();
    private static readonly object fileGate = new();
    private static List<Snippet>? snippets;
    private static string last = ""; // the last text sent or received: the same text never goes back and forth
    private static int receivedId = 7300;
    private const string ReceivedChannel = "clipboard-received";

    /// <summary>The snippets changed (one arrived from a PC, or the page changed them).</summary>
    public static event Action? Changed;

    // Asked at every new picture in the gallery and every return to the app: the settings file is parsed only when it changed.
    public static bool On => ConfigStore.Snapshot().Portal.ShareClipboard;

    public static void SetOn(bool on) => Courier.Update(settings => settings.ShareClipboard = on);

    public static List<Snippet> Snippets
    {
        get
        {
            lock (gate)
            {
                if (snippets is null)
                {
                    snippets = Load();
                    Trim(snippets);
                }
                return snippets;
            }
        }
    }

    private static List<Snippet> Load()
    {
        try
        {
            return File.Exists(StoreFile) ? JsonSerializer.Deserialize<List<Snippet>>(File.ReadAllText(StoreFile)) ?? [] : [];
        }
        catch (Exception error) when (error is IOException or JsonException)
        {
            return [];
        }
    }

    /// <summary>The most kept: older unpinned snippets beyond this are let go, so the list stays quick to show.</summary>
    public const int MaxKept = 200;

    /// <summary>A copy of the snippets, pinned first then newest, safe to read on any thread.</summary>
    public static List<Snippet> Snapshot()
    {
        lock (gate)
            return [.. Snippets.OrderByDescending(item => item.Pinned).ThenByDescending(item => item.Id)];
    }

    public static void TogglePin(Snippet snippet)
    {
        lock (gate)
            snippet.Pinned = !snippet.Pinned;
        Save();
    }

    public static void Remove(Snippet snippet)
    {
        lock (gate)
            Snippets.Remove(snippet);
        Save();
    }

    /// <summary>The snippets to the file, off the UI thread (a long list or a big text would stall the page).</summary>
    public static void Save()
    {
        Changed?.Invoke();
        _ = Task.Run(() =>
        {
            try
            {
                string json;
                lock (gate)
                    json = JsonSerializer.Serialize(Snippets);
                lock (fileGate)
                {
                    Directory.CreateDirectory(PCButler.Core.AppInfo.DataDir);
                    SafeFile.WriteAllText(StoreFile, json); // never left cut short, which lost every snippet
                }
            }
            catch (Exception error)
            {
                Log.Warning($"The saved snippets could not be written: {error.Message}");
            }
        });
    }

    /// <summary>Unpinned snippets past <see cref="MaxKept"/> go, oldest first. Called under the lock.</summary>
    private static void Trim(List<Snippet> list)
    {
        var extra = list.Count(item => !item.Pinned) - MaxKept;
        for (var index = list.Count - 1; index >= 0 && extra > 0; index--)
            if (!list[index].Pinned)
            {
                list.RemoveAt(index);
                extra--;
            }
    }

    /// <summary>Keep a text, the same text once, on top.</summary>
    public static void Add(string text, string from = "")
    {
        text = text.Trim();
        if (text.Length == 0)
            return;
        lock (gate)
        {
            var list = Snippets;
            var pinned = list.Any(item => item.Text == text && item.Pinned);
            list.RemoveAll(item => item.Text == text);
            list.Insert(0, new Snippet { Id = DateTime.UtcNow.Ticks, Text = text, Saved = DateTime.Now, From = from, Pinned = pinned });
            Trim(list);
        }
        Save();
    }

    /// <summary>Text from a PC: on this phone's clipboard, kept, and a notification says so. False when sharing is off.</summary>
    public static bool Received(PortalPeer peer, string text)
    {
        if (!On)
            return false;
        last = text;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await Clipboard.Default.SetTextAsync(text);
            }
            catch (Exception error)
            {
                Log.Warning($"Text from {peer.Name} could not be put on the clipboard: {error.Message}");
            }
        });
        Add(text, peer.Name);
        ActivityLog.Record("clipboard", "Text received from a PC", peer.Name);
        Notify(peer.Name, text);
        return true;
    }

    /// <summary>
    /// Files a PC copied (in File Explorer) and sent along with clipboard sharing: taken without
    /// asking while sharing is on, saved in Download/PC Butler Courier like any received file.
    /// </summary>
    public static bool FilesWanted(PortalPeer peer)
    {
        if (!On)
            return false;
        ActivityLog.Record("clipboard", "Copied files received from a PC", peer.Name);
        return true;
    }

    /// <summary>
    /// A picture a PC copied (a screenshot, mostly): on this phone's clipboard, ready to paste,
    /// and a notification says so. False when sharing is off.
    /// </summary>
    public static bool PictureReceived(PortalPeer peer, byte[] bytes)
    {
        if (!On)
            return false;
        var context = global::Android.App.Application.Context;
        try
        {
            var jpeg = bytes.Length > 2 && bytes[0] == 0xFF && bytes[1] == 0xD8;
            var folder = Path.Combine((context.ExternalCacheDir ?? context.CacheDir)!.AbsolutePath, "clipboard-pictures");
            Directory.CreateDirectory(folder);
            // The last few stay, in case one is pasted later; older ones go.
            foreach (var old in new DirectoryInfo(folder).GetFiles().OrderByDescending(file => file.LastWriteTimeUtc).Skip(5))
                old.Delete();
            var path = Path.Combine(folder, $"Picture {DateTime.Now:yyyy-MM-dd HH.mm.ss}.{(jpeg ? "jpg" : "png")}");
            File.WriteAllBytes(path, bytes);
            var address = AndroidX.Core.Content.FileProvider.GetUriForFile(context, context.PackageName + ".fileProvider", new Java.IO.File(path));
            var clip = ClipData.NewUri(context.ContentResolver, Tr.T("Picture from {0}", peer.Name), address);
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    ((global::Android.Content.ClipboardManager)context.GetSystemService(Context.ClipboardService)!).PrimaryClip = clip;
                }
                catch (Java.Lang.Exception error)
                {
                    Log.Warning($"The picture from {peer.Name} could not be put on the clipboard: {error.Message}");
                }
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Java.Lang.Exception)
        {
            Log.Warning($"The picture from {peer.Name} could not be kept: {error.Message}");
            return false;
        }
        ActivityLog.Record("clipboard", "Picture received from a PC", peer.Name);
        Notify(peer.Name, Tr.T("A picture: paste it in any app."));
        return true;
    }

    /// <summary>A picture (a screenshot taken on this phone) to every connected PC's clipboard. Returns how many took it.</summary>
    public static async Task<int> SendPicture(byte[] bytes)
    {
        if (!On || Courier.Node is not { } node || bytes.Length == 0 || bytes.Length > PortalNode.MaxClipboardImage)
            return 0;
        var ready = Courier.Targets(node).Where(target => target.Ready).ToList();
        if (ready.Count == 0)
            return 0;
        var answers = await Task.WhenAll(ready.Select(target => node.SendClipboardImage(target.Tag, bytes)));
        var sent = ready.Where((_, index) => answers[index] is null).Select(target => target.Name).ToList();
        if (sent.Count > 0)
            ActivityLog.Record("clipboard", "Screenshot sent to a PC", string.Join(", ", sent));
        return sent.Count;
    }

    /// <summary>Send text to every connected PC. Returns how many took it, and the first reason one did not.</summary>
    public static async Task<(int Sent, string? Problem)> SendToAll(string text)
    {
        if (Courier.Node is not { } node)
            return (0, Tr.T("Connect to a PC on the Courier page first."));
        var ready = Courier.Targets(node).Where(target => target.Ready).ToList();
        if (ready.Count == 0)
            return (0, Tr.T("Connect to a PC on the Courier page first."));
        last = text;
        var answers = await Task.WhenAll(ready.Select(target => node.SendClipboard(target.Tag, text)));
        var problem = answers.FirstOrDefault(answer => answer is not null);
        if (problem == PortalNode.OldVersion)
            problem = Tr.T("The PC has an older PC Butler: update it to share the clipboard.");
        var sent = answers.Count(answer => answer is null);
        if (sent > 0)
            ActivityLog.Record("clipboard", "Text sent to a PC", string.Join(", ", ready.Where((_, index) => answers[index] is null).Select(target => target.Name)));
        return (sent, problem);
    }

    /// <summary>
    /// PC Butler is in front again: what was copied meanwhile in another app goes to the
    /// connected PCs, when sharing is on and it is new.
    /// </summary>
    public static async Task CheckCopied()
    {
        if (!On || Courier.Node is not { } node || !Courier.Targets(node).Any(target => target.Ready))
            return;
        string? text;
        try
        {
            text = await Clipboard.Default.GetTextAsync();
        }
        catch (Exception)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(text) || text == last || text.Length > PortalNode.MaxClipboard)
            return;
        var (sent, _) = await SendToAll(text);
        if (sent > 0)
            Add(text);
    }

    /// <summary>
    /// Text read from the clipboard outside the app (the floating button, or a copy noticed in
    /// another app) goes to the connected PCs. Unless <paramref name="again"/>, text already sent
    /// or received is not sent once more.
    /// </summary>
    public static async Task<(int Sent, string? Problem)> SendCopied(string? text, bool again = false)
    {
        if (string.IsNullOrWhiteSpace(text))
            return (0, null);
        if (text.Length > PortalNode.MaxClipboard || !again && text == last)
            return (0, null);
        var result = await SendToAll(text);
        if (result.Sent > 0)
            Add(text);
        return result;
    }

    private static void Notify(string peer, string text)
    {
        try
        {
            var context = global::Android.App.Application.Context;
            var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
                manager.CreateNotificationChannel(new NotificationChannel(ReceivedChannel, Tr.T("Text from a PC"), NotificationImportance.Low));
            var open = PendingIntent.GetActivity(context, 0, new Intent(context, typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop | ActivityFlags.NewTask),
                                                 PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
            var builder = Build.VERSION.SdkInt >= BuildVersionCodes.O ? new Notification.Builder(context, ReceivedChannel) : new Notification.Builder(context);
            builder.SetContentTitle(Tr.T("Copied from {0}", peer)).SetContentText(text.ReplaceLineEndings(" "))
                   .SetSmallIcon(Resource.Drawable.notification_icon).SetContentIntent(open).SetAutoCancel(true).SetTimeoutAfter(60_000);
            manager.Notify(Interlocked.Increment(ref receivedId), builder.Build());
        }
        catch (Java.Lang.Exception error)
        {
            Log.Warning($"The notification for received text could not be shown: {error.Message}");
        }
    }
}
