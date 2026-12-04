// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
#if !PLAY_STORE
using Android.Content;
using Android.Database;
using Android.OS;
using Android.Provider;
using PCButler.Core;

[assembly: global::Android.App.UsesPermission("android.permission.READ_MEDIA_IMAGES")]

namespace PCButler.Android;

/// <summary>
/// A screenshot taken on this phone goes to the connected PCs' clipboards, ready for Ctrl+V,
/// while clipboard sharing is on. Android says when a picture is added to the gallery; a new
/// one in a Screenshots folder is sent. Reading the gallery needs the user's yes, asked once.
/// Left out of the Google Play build, which may not read the photos for this.
/// </summary>
public static class ScreenshotWatcher
{
    private static Observer? observer;
    private static long lastId = -1;
    private const string AskedKey = "screenshot-access-asked";

    private sealed class Read : Permissions.BasePlatformPermission
    {
        public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
            Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu ? [("android.permission.READ_MEDIA_IMAGES", true)]
                                                              : [("android.permission.READ_EXTERNAL_STORAGE", true)];
    }

    private static bool Allowed
    {
        get
        {
            try
            {
                return Permissions.CheckStatusAsync<Read>().GetAwaiter().GetResult() == PermissionStatus.Granted;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>In front, with sharing on: ask once whether screenshots may be read, then follow them.</summary>
    public static async Task AskOnce()
    {
        if (!ClipboardSync.On)
            return;
        if (!Allowed && !Preferences.Default.Get(AskedKey, false))
        {
            Preferences.Default.Set(AskedKey, true);
            try
            {
                await Permissions.RequestAsync<Read>();
            }
            catch (Exception error)
            {
                Log.Warning($"Access to screenshots could not be asked for: {error.Message}");
            }
        }
        Start();
    }

    /// <summary>Follow new pictures in the gallery, once access is given. Safe to call again.</summary>
    public static void Start()
    {
        if (observer is not null || !Allowed)
            return;
        try
        {
            observer = new Observer(new Handler(Looper.MainLooper!));
            global::Android.App.Application.Context.ContentResolver!.RegisterContentObserver(MediaStore.Images.Media.ExternalContentUri!, true, observer);
        }
        catch (Java.Lang.Exception error)
        {
            observer = null;
            Log.Warning($"Screenshots could not be followed: {error.Message}");
        }
    }

    private sealed class Observer(Handler handler) : ContentObserver(handler)
    {
        private int busy;

        public override void OnChange(bool selfChange)
        {
            if (!ClipboardSync.On || Courier.Node is not { } node || !Courier.Targets(node).Any(target => target.Ready))
                return;
            if (Interlocked.Exchange(ref busy, 1) == 1)
                return;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Check(node);
                }
                catch (Exception error)
                {
                    Log.Warning($"A screenshot could not be sent: {error.Message}");
                }
                finally
                {
                    busy = 0;
                }
            });
        }
    }

    /// <summary>The newest picture: when it is a screenshot taken just now, it goes to the PCs.</summary>
    private static async Task Check(PortalNode node)
    {
        // The screenshot app writes the file a moment after it is announced.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            await Task.Delay(attempt == 0 ? 600 : 500);
            if (Newest() is not { } shot)
                return;
            if (shot.Id == lastId || DateTimeOffset.UtcNow.ToUnixTimeSeconds() - shot.Added > 20)
                return;
            if (shot.Pending || shot.Size == 0)
                continue;
            lastId = shot.Id;
            if (shot.Size > PortalNode.MaxClipboardImage)
            {
                Log.Info("Clipboard sharing: the screenshot is too big to send");
                return;
            }
            var address = ContentUris.WithAppendedId(MediaStore.Images.Media.ExternalContentUri!, shot.Id);
            byte[] bytes;
            using (var input = global::Android.App.Application.Context.ContentResolver!.OpenInputStream(address)!)
            using (var copy = new MemoryStream())
            {
                await input.CopyToAsync(copy);
                bytes = copy.ToArray();
            }
            await ClipboardSync.SendPicture(bytes);
            return;
        }
    }

    private sealed record Shot(long Id, long Added, long Size, bool Pending);

    private static Bundle Newest1()
    {
        var query = new Bundle();
        // ContentResolver's QUERY_ARG_* keys, spelled out (their names differ between binding versions).
        query.PutStringArray("android:query-arg-sort-columns", ["date_added"]);
        query.PutInt("android:query-arg-sort-direction", 1); // QUERY_SORT_DIRECTION_DESCENDING
        query.PutInt("android:query-arg-limit", 1);
        return query;
    }

    private static Shot? Newest()
    {
        var q = Build.VERSION.SdkInt >= BuildVersionCodes.Q;
        string[] columns = q ? ["_id", "date_added", "_size", "_display_name", "relative_path", "is_pending"]
                             : ["_id", "date_added", "_size", "_display_name", "_data"];
        var resolver = global::Android.App.Application.Context.ContentResolver!;
        // Only the newest row: without a limit, every new picture listed the whole gallery (tens of thousands of photos).
        using var cursor = Build.VERSION.SdkInt >= BuildVersionCodes.R
            ? resolver.Query(MediaStore.Images.Media.ExternalContentUri!, columns, Newest1(), null)
            : resolver.Query(MediaStore.Images.Media.ExternalContentUri!, columns, null, null, "date_added DESC");
        if (cursor is null || !cursor.MoveToFirst())
            return null;
        var name = cursor.GetString(3) ?? "";
        var where = cursor.GetString(4) ?? "";
        if (!(name + "/" + where).Contains("screenshot", StringComparison.OrdinalIgnoreCase))
            return null;
        return new Shot(cursor.GetLong(0), cursor.GetLong(1), cursor.GetLong(2), q && cursor.GetInt(5) == 1);
    }
}
#endif
