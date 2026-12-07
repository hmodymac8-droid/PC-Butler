// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Runtime.InteropServices;
using System.Windows;
using System.IO;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PCButler.Core;

namespace PCButler;

/// <summary>
/// Clipboard sharing through Courier: text copied on this PC goes to every connected PC and
/// phone, and text they send lands on this PC's clipboard, ready for Ctrl+V. Files copied in
/// File Explorer go to the connected phones too, after a Yes / No question, saved in their
/// Download/PC Butler Courier folder (PCs leave them: a copy there is usually just for pasting
/// into another folder).
/// Pictures copied here (a screenshot with Print Screen or Win+Shift+S, mostly) go to every
/// connected PC and phone's clipboard, and pictures they send land on this one. On while
/// Courier's "Share the clipboard" setting is on. What password managers mark as private is
/// never sent. Before something from a PC or phone replaces this PC's clipboard, what was on it
/// is saved in clipboard history first, so nothing copied here is ever lost. Lives as long as
/// the program.
/// </summary>
public sealed class ClipboardShare
{
    private const int WM_CLIPBOARDUPDATE = 0x031D;
    private readonly HwndSource source;
    private bool listening;
    private string last = ""; // the last text sent or received: the same text never goes back and forth
    private DateTime ignoreUntil;

    public ClipboardShare()
    {
        source = new HwndSource(new HwndSourceParameters("PC Butler clipboard sharing") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        source.AddHook(WndProc);
    }

    /// <summary>Whether copied text is shared, read from the saved settings when Courier starts or the setting changes.</summary>
    public static bool On { get; set; } = true;

    /// <summary>Follow the clipboard, or stop.</summary>
    public void Apply(bool on)
    {
        On = on;
        if (!App.Current.RunsServices)
            return; // the background agent follows the clipboard; it reads the switch from the saved settings
        if (on && !listening)
            listening = AddClipboardFormatListener(source.Handle);
        else if (!on && listening)
        {
            RemoveClipboardFormatListener(source.Handle);
            listening = false;
        }
    }

    /// <summary>Text from a PC or phone: on the clipboard. Called on Courier's thread; false when sharing is off.</summary>
    public bool Received(PortalPeer peer, string text)
    {
        if (!On)
            return false;
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            KeepCurrent(text);
            last = text;
            ignoreUntil = DateTime.Now.AddMilliseconds(800);
            for (var attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text), copy: true);
                    App.Current.ClipboardArrived(peer.Name, text);
                    return;
                }
                catch (Exception error) when (error is COMException or ExternalException)
                {
                    Thread.Sleep(60); // another program has the clipboard open
                }
            }
            Log.Warning($"Text from {peer.Name} could not be put on the clipboard");
        });
        return true;
    }

    /// <summary>A picture from a PC or phone: on the clipboard, ready for Ctrl+V. Called on Courier's thread; false when sharing is off.</summary>
    public bool PictureReceived(PortalPeer peer, byte[] bytes)
    {
        if (!On)
            return false;
        BitmapSource picture;
        try
        {
            using var stream = new MemoryStream(bytes);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            picture = Detached(decoder.Frames[0]);
        }
        catch (Exception error) when (error is NotSupportedException or IOException or ArgumentException or FileFormatException or InvalidOperationException)
        {
            Log.Warning($"A picture from {peer.Name} could not be read: {error.Message}");
            return false;
        }
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            KeepCurrent(null);
            last = PictureKey(bytes);
            ignoreUntil = DateTime.Now.AddMilliseconds(800);
            for (var attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    var data = new DataObject();
                    data.SetImage(picture);
                    data.SetData("PNG", new MemoryStream(bytes[..Math.Min(bytes.Length, 8)].SequenceEqual(PngStart) ? bytes : Png(picture)), autoConvert: false);
                    Clipboard.SetDataObject(data, copy: true);
                    App.Current.ClipboardPictureArrived(peer.Name);
                    return;
                }
                catch (Exception error) when (error is COMException or ExternalException)
                {
                    Thread.Sleep(60);
                }
            }
            Log.Warning($"A picture from {peer.Name} could not be put on the clipboard");
        });
        return true;
    }

    /// <summary>
    /// A frozen copy of a decoded picture's pixels that any thread may use. A frame decoded here,
    /// on Courier's thread, still points at its decoder, which belongs to this thread even when the
    /// frame is frozen; putting that frame on the clipboard from the UI thread then failed with
    /// "The calling thread cannot access this object because a different thread owns it".
    /// </summary>
    private static BitmapSource Detached(BitmapSource frame)
    {
        var pixels = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var stride = pixels.PixelWidth * 4;
        var bgra = new byte[stride * pixels.PixelHeight];
        pixels.CopyPixels(bgra, stride, 0);
        var copy = BitmapSource.Create(pixels.PixelWidth, pixels.PixelHeight, frame.DpiX > 0 ? frame.DpiX : 96, frame.DpiY > 0 ? frame.DpiY : 96,
                                       PixelFormats.Bgra32, null, bgra, stride);
        copy.Freeze();
        return copy;
    }

    /// <summary>
    /// Save what is on this PC's clipboard now in clipboard history, before a PC or phone's copy
    /// replaces it. Done even with clipboard history off, and even for what a password manager
    /// marked private (it stays on this PC and is never sent): otherwise a password copied here
    /// and not pasted yet would be gone for good. Nothing is saved when the clipboard already
    /// holds the text that is arriving.
    /// </summary>
    private static void KeepCurrent(string? arriving)
    {
        ClipEntry? entry;
        try
        {
            entry = Current();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                                          or InvalidOperationException or FileFormatException or COMException or ExternalException)
        {
            Log.Warning($"Clipboard sharing: what was on the clipboard could not be saved first: {error.Message}");
            return;
        }
        if (entry is null || (arriving is not null && entry.Kind == "text" && entry.Text == arriving))
            return;
        var settings = ConfigStore.Load().Clipboard;
        ClipboardHistory.KeepOnDisk = settings.KeepOnDisk;
        ClipboardHistory.Add(entry, settings.Limit);
        Log.Info($"Clipboard sharing: the {entry.Kind} on the clipboard was saved in clipboard history before a copy from another device replaced it");
    }

    /// <summary>What is on the clipboard now, as a clipboard history item (a picture's PNG is written beside the history); null when empty.</summary>
    private static ClipEntry? Current()
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList().Cast<string>().Where(path => path.Length > 0).ToList();
                    return files.Count > 0 ? new ClipEntry { Kind = "files", Files = files } : null;
                }
                if (Clipboard.ContainsText())
                {
                    var text = Clipboard.GetText();
                    return string.IsNullOrWhiteSpace(text) || text.Length > ClipboardHistory.MaxText ? null : new ClipEntry { Kind = "text", Text = text };
                }
                BitmapSource? picture = null;
                byte[]? png = null;
                if (Clipboard.GetData("PNG") is MemoryStream given && given.Length > 0)
                {
                    png = given.ToArray();
                    using var stream = new MemoryStream(png);
                    picture = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                }
                else if (Clipboard.ContainsImage())
                    picture = Clipboard.GetImage();
                return picture is null ? null : PictureEntry(picture, png);
            }
            catch (Exception error) when (error is COMException or ExternalException)
            {
                Thread.Sleep(50); // another program has the clipboard open
            }
        }
        return null;
    }

    /// <summary>A picture as a clipboard history item, fingerprinted by its pixels as the history does, its PNG saved unless already kept.</summary>
    private static ClipEntry PictureEntry(BitmapSource picture, byte[]? png)
    {
        var pixels = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        var bgra = new byte[pixels.PixelWidth * pixels.PixelHeight * 4];
        pixels.CopyPixels(bgra, pixels.PixelWidth * 4, 0);
        var entry = new ClipEntry { Kind = "image", Width = pixels.PixelWidth, Height = pixels.PixelHeight };
        entry.Hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bgra));
        if (ClipboardHistory.Entries.Any(known => known.Kind == "image" && known.Hash == entry.Hash))
            return entry; // already kept: it just moves to the top
        Directory.CreateDirectory(ClipboardHistory.ImageFolder);
        File.WriteAllBytes(entry.ImageFile, png ?? Png(picture));
        return entry;
    }

    private static readonly byte[] PngStart = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static byte[] Png(BitmapSource picture)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    /// <summary>What "last" holds for a picture, so the same picture is not sent back and forth.</summary>
    private static string PictureKey(byte[] bytes) => "picture:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));

    /// <summary>A copied picture to every connected PC and phone, as PNG (JPEG when the PNG is too big to go across).</summary>
    private static async Task SendPicture(byte[] bytes)
    {
        if (Courier.Node is not { } node)
            return;
        var ready = Courier.Targets(node).Where(target => target.Ready).ToList();
        if (ready.Count == 0)
            return;
        var answers = await Task.WhenAll(ready.Select(target => node.SendClipboardImage(target.Tag, bytes)));
        foreach (var (target, problem) in ready.Zip(answers).Where(pair => pair.Second is not null and not PortalNode.OldVersion))
            Log.Info($"Clipboard sharing: the picture did not reach {target.Name}: {problem}");
    }

    /// <summary>Send this text to every connected PC and phone. Returns how many took it, and the first reason one did not.</summary>
    public static async Task<(int Sent, string? Problem)> SendToAll(string text)
    {
        if (Courier.Node is not { } node)
            return (0, Ui.T("Courier is off."));
        var ready = Courier.Targets(node).Where(target => target.Ready).ToList();
        if (ready.Count == 0)
            return (0, Ui.T("No PC or phone is connected."));
        var answers = await Task.WhenAll(ready.Select(target => node.SendClipboard(target.Tag, text)));
        var problem = answers.FirstOrDefault(answer => answer is not null);
        if (problem == PortalNode.OldVersion)
            problem = Ui.T("The other side has an older PC Butler: update it to share the clipboard.");
        return (answers.Count(answer => answer is null), problem);
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_CLIPBOARDUPDATE && On && DateTime.Now >= ignoreUntil && Courier.Node is not null)
            _ = Application.Current.Dispatcher.BeginInvoke(async () =>
            {
                await Task.Delay(80); // the program that copied may still hold the clipboard
                switch (Read())
                {
                    case string text when text != last:
                        last = text;
                        await SendToAll(text);
                        break;
                    case string[] files when Key(files) != last:
                        last = Key(files);
                        SendFiles(files);
                        break;
                    case byte[] picture when PictureKey(picture) != last:
                        last = PictureKey(picture);
                        await SendPicture(picture);
                        break;
                }
            });
        return IntPtr.Zero;
    }

    /// <summary>What "last" holds for copied files, so copying the same files twice sends them once.</summary>
    private static string Key(string[] files) => "files:" + string.Join("|", files);

    /// <summary>The most a copy sends by itself: bigger copies are left to Courier's page.</summary>
    private const long MaxCopiedBytes = 2L << 30;
    private const int MaxCopiedFiles = 500;

    /// <summary>Copied files to every connected phone (a PC refuses them and is left alone), unless the copy is huge.</summary>
    private static void SendFiles(string[] paths)
    {
        if (Courier.Node is not { } node)
            return;
        var ready = Courier.Targets(node).Where(target => target.Ready).ToList();
        if (ready.Count == 0)
            return;
        _ = Task.Run(() =>
        {
            long bytes = 0;
            var count = 0;
            try
            {
                var options = new System.IO.EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = System.IO.FileAttributes.ReparsePoint };
                foreach (var path in paths)
                {
                    IEnumerable<System.IO.FileInfo> files = System.IO.File.Exists(path) ? [new System.IO.FileInfo(path)]
                              : System.IO.Directory.Exists(path) ? new System.IO.DirectoryInfo(path).EnumerateFiles("*", options) : [];
                    foreach (var file in files)
                    {
                        bytes += file.Length;
                        if (++count > MaxCopiedFiles || bytes > MaxCopiedBytes)
                        {
                            Log.Info($"Clipboard sharing: {count}+ copied files ({bytes >> 20} MB+) are too many to send by themselves");
                            return;
                        }
                    }
                }
            }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
            {
                Log.Warning($"Clipboard sharing: the copied files could not be read: {error.Message}");
                return;
            }
            if (count == 0)
                return;
            // Ask first (Yes / No) instead of sending each copy straight away.
            Application.Current.Dispatcher.BeginInvoke(() => CourierAsk.AskToSendCopied(paths, count, bytes, () =>
            {
                if (Courier.Node is not { } now)
                    return;
                var targets = Courier.Targets(now).Where(target => target.Ready).ToList();
                foreach (var target in targets)
                    now.SendCopied(target.Tag, paths);
                Log.Info($"Clipboard sharing: {count} copied file(s) sent to {targets.Count} device(s) (Yes)");
            }));
        });
    }

    /// <summary>
    /// The copied files (string[]), text (string) or picture (byte[], PNG or JPEG), unless empty,
    /// too long, or marked private by a password manager.
    /// </summary>
    private static object? Read()
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                if (IsClipboardFormatAvailable(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"))
                    || IsClipboardFormatAvailable(RegisterClipboardFormat("Clipboard Viewer Ignore")))
                    return null;
                if (Clipboard.GetData("CanIncludeInClipboardHistory") is System.IO.MemoryStream flag && flag.Length >= 4 && new System.IO.BinaryReader(flag).ReadInt32() == 0)
                    return null;
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList().Cast<string>().Where(path => path.Length > 0).ToArray();
                    return files.Length > 0 ? files : null;
                }
                if (Clipboard.ContainsText())
                {
                    var text = Clipboard.GetText();
                    return string.IsNullOrWhiteSpace(text) || text.Length > PortalNode.MaxClipboard ? null : text;
                }
                return ReadPicture();
            }
            catch (Exception error) when (error is COMException or ExternalException)
            {
                Thread.Sleep(50);
            }
        }
        return null;
    }

    /// <summary>The copied picture as PNG (as the Snipping Tool gives it, or encoded here), JPEG when that is too big; null when there is none.</summary>
    private static byte[]? ReadPicture()
    {
        if (Clipboard.GetData("PNG") is MemoryStream given && given.Length is > 0 and <= PortalNode.MaxClipboardImage)
            return given.ToArray();
        if (!Clipboard.ContainsImage() || Clipboard.GetImage() is not { } picture)
            return null;
        var png = Png(picture);
        if (png.Length <= PortalNode.MaxClipboardImage)
            return png;
        var jpeg = new JpegBitmapEncoder { QualityLevel = 85 };
        jpeg.Frames.Add(BitmapFrame.Create(picture));
        using var output = new MemoryStream();
        jpeg.Save(output);
        return output.Length <= PortalNode.MaxClipboardImage ? output.ToArray() : null;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
}
