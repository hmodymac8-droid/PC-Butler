// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
#if !PLAY_STORE
using Android.Content;
using Android.Graphics;
using Android.Media;
using Android.OS;
using Android.Provider;
using PCButler.Core;
using PCButler.Core.Photos;
using Uri = Android.Net.Uri;

[assembly: global::Android.App.UsesPermission("android.permission.READ_MEDIA_IMAGES")]
[assembly: global::Android.App.UsesPermission("android.permission.READ_MEDIA_VISUAL_USER_SELECTED")]
[assembly: global::Android.App.UsesPermission("android.permission.ACCESS_MEDIA_LOCATION")]

namespace PCButler.Android;

/// <summary>A photo in the phone's gallery (MediaStore), as Photo Finder lists it.</summary>
public sealed record PhonePhoto(long Id, long Modified, long Taken, string Folder, string Name)
{
    public string Key => Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public Uri Uri => ContentUris.WithAppendedId(MediaStore.Images.Media.ExternalContentUri!, Id);
    public PhotoItem Item => new(Key, Modified, Taken);
}

/// <summary>
/// Photo Finder's photos on the phone: the gallery listed through MediaStore, a photo read the
/// right way up at most 1280 px with where it was taken (EXIF GPS, which Android hands over
/// only with ACCESS_MEDIA_LOCATION), and small pictures for the grids, kept in a cache.
/// </summary>
public static class PhonePhotos
{
    public static readonly StringComparer Keys = StringComparer.Ordinal;

    private static Context Context => global::Android.App.Application.Context;
    private static ContentResolver Resolver => Context.ContentResolver!;

    public static string DataFolder => System.IO.Path.Combine(FileSystem.AppDataDirectory, "photos");

    // --- access ---

    private sealed class Read : Permissions.BasePlatformPermission
    {
        public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
            Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
                ? [("android.permission.READ_MEDIA_IMAGES", true), ("android.permission.ACCESS_MEDIA_LOCATION", true)]
                : Build.VERSION.SdkInt >= BuildVersionCodes.Q
                    ? [("android.permission.READ_EXTERNAL_STORAGE", true), ("android.permission.ACCESS_MEDIA_LOCATION", true)]
                    : [("android.permission.READ_EXTERNAL_STORAGE", true)];
    }

    private static bool Granted(string permission) =>
        AndroidX.Core.Content.ContextCompat.CheckSelfPermission(Context, permission) == global::Android.Content.PM.Permission.Granted;

    /// <summary>All photos may be read (not only some the user picked).</summary>
    public static bool AllAllowed => Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
                                         ? Granted("android.permission.READ_MEDIA_IMAGES")
                                         : Granted("android.permission.READ_EXTERNAL_STORAGE");

    /// <summary>Android 14 and later: the user let the app see only some photos.</summary>
    public static bool SomeAllowed => !AllAllowed && Build.VERSION.SdkInt >= BuildVersionCodes.UpsideDownCake
                                      && Granted("android.permission.READ_MEDIA_VISUAL_USER_SELECTED");

    /// <summary>Ask Android for the photos (and where they were taken). True when at least some may be read.</summary>
    public static async Task<bool> Ask()
    {
        if (AllAllowed)
            return true;
        try
        {
            App.LeavingOnPurpose();
            await Permissions.RequestAsync<Read>();
        }
        catch (Exception error) when (error is PermissionException or InvalidOperationException)
        {
            Log.Warning($"Photo Finder: could not ask for the photos: {error.Message}");
        }
        return AllAllowed || SomeAllowed;
    }

    /// <summary>Android's settings page of this app, where a refused permission can be given after all.</summary>
    public static void OpenSettings()
    {
        try
        {
            App.LeavingOnPurpose();
            var intent = new Intent(Settings.ActionApplicationDetailsSettings, Uri.Parse("package:" + Context.PackageName));
            intent.AddFlags(ActivityFlags.NewTask);
            Context.StartActivity(intent);
        }
        catch (ActivityNotFoundException)
        {
        }
    }

    // --- listing ---

    /// <summary>Every photo in the gallery, newest first.</summary>
    public static List<PhonePhoto> List(CancellationToken cancel = default)
    {
        var list = new List<PhonePhoto>();
        string[] columns = Build.VERSION.SdkInt >= BuildVersionCodes.Q
            ? ["_id", "date_modified", "datetaken", "date_added", "_size", "relative_path", "_display_name"]
            : ["_id", "date_modified", "datetaken", "date_added", "_size", "_data", "_display_name"];
        try
        {
            using var cursor = Resolver.Query(MediaStore.Images.Media.ExternalContentUri!, columns, null, null, "datetaken DESC, date_added DESC");
            if (cursor is null)
                return list;
            while (cursor.MoveToNext())
            {
                cancel.ThrowIfCancellationRequested();
                var id = cursor.GetLong(0);
                var modified = cursor.GetLong(1);
                var taken = cursor.IsNull(2) ? 0 : cursor.GetLong(2);
                if (taken <= 0)
                    taken = cursor.GetLong(3) * 1000;
                var size = cursor.GetLong(4);
                var folder = cursor.GetString(5) ?? "";
                if (Build.VERSION.SdkInt < BuildVersionCodes.Q)
                    folder = System.IO.Path.GetDirectoryName(folder) ?? "";
                list.Add(new PhonePhoto(id, modified ^ (size << 20), taken, folder, cursor.GetString(6) ?? ""));
            }
        }
        catch (Java.Lang.SecurityException error)
        {
            Log.Warning($"Photo Finder: Android refused the photo list: {error.Message}");
        }
        return list;
    }

    // --- reading ---

    /// <summary>A photo for analysis: at most 1280 px, the right way up, with where it was taken. Null when it can't be read.</summary>
    public static PhotoSource? ReadPhoto(PhotoItem item)
    {
        if (!long.TryParse(item.Key, out var id))
            return null;
        return ReadUri(ContentUris.WithAppendedId(MediaStore.Images.Media.ExternalContentUri!, id), isMediaStore: true);
    }

    /// <summary>Any picture (one shared from another app, too), read for analysis.</summary>
    public static PhotoSource? ReadUri(Uri uri, bool isMediaStore)
    {
        using var bitmap = Decode(uri, PhotoAnalyzer.MaxSide, out var orientation);
        if (bitmap is null)
            return null;
        using var turnedNew = Turned(bitmap, orientation);
        var turned = turnedNew ?? bitmap;
        var (w, h) = (turned.Width, turned.Height);
        var pixels = new int[w * h];
        turned.GetPixels(pixels, 0, w, 0, 0, w, h);
        var (lat, lon) = Place(uri, isMediaStore);
        return new PhotoSource(new PhotoPixels(w, h, pixels), lat, lon);
    }

    /// <summary>A picture decoded at most <paramref name="side"/> px on its longest side (not yet turned), with its EXIF orientation.</summary>
    public static Bitmap? Decode(Uri uri, int side, out int orientation)
    {
        orientation = 1;
        try
        {
            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            using (var stream = Resolver.OpenInputStream(uri))
            {
                if (stream is null)
                    return null;
                BitmapFactory.DecodeStream(stream, null, bounds);
            }
            if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
                return null;
            var sample = 1;
            while (Math.Max(bounds.OutWidth, bounds.OutHeight) / (sample * 2) >= side)
                sample *= 2;
            Bitmap? bitmap;
            using (var stream = Resolver.OpenInputStream(uri))
                bitmap = BitmapFactory.DecodeStream(stream, null, new BitmapFactory.Options { InSampleSize = sample, InPreferredConfig = Bitmap.Config.Argb8888 });
            if (bitmap is null)
                return null;
            var longest = Math.Max(bitmap.Width, bitmap.Height);
            if (longest > side)
            {
                var factor = (double)side / longest;
                var scaled = Bitmap.CreateScaledBitmap(bitmap, Math.Max(1, (int)Math.Round(bitmap.Width * factor)),
                                                       Math.Max(1, (int)Math.Round(bitmap.Height * factor)), true)!;
                if (scaled != bitmap)
                {
                    bitmap.Recycle();
                    bitmap.Dispose();
                    bitmap = scaled;
                }
            }
            try
            {
                using var stream = Resolver.OpenInputStream(uri);
                if (stream is not null)
                    orientation = new ExifInterface(stream).GetAttributeInt(ExifInterface.TagOrientation, 1);
            }
            catch (Exception error) when (error is Java.Lang.Exception or IOException)
            {
            }
            return bitmap;
        }
        catch (Exception error) when (error is Java.Lang.Exception or IOException or Java.Lang.Throwable)
        {
            return null;
        }
    }

    /// <summary>Turned and flipped as EXIF orientation 2 to 8 says: a new bitmap, or null when it is upright already.</summary>
    public static Bitmap? Turned(Bitmap bitmap, int orientation)
    {
        var matrix = new Matrix();
        switch (orientation)
        {
            case 2: matrix.SetScale(-1, 1); break;
            case 3: matrix.SetRotate(180); break;
            case 4: matrix.SetScale(1, -1); break;
            case 5: matrix.SetRotate(90); matrix.PostScale(-1, 1); break;
            case 6: matrix.SetRotate(90); break;
            case 7: matrix.SetRotate(270); matrix.PostScale(-1, 1); break;
            case 8: matrix.SetRotate(270); break;
            default: return null;
        }
        return Bitmap.CreateBitmap(bitmap, 0, 0, bitmap.Width, bitmap.Height, matrix, true)!;
    }

    /// <summary>Where the photo was taken. Android 10 and later strip it unless the original is asked for, which needs ACCESS_MEDIA_LOCATION.</summary>
    private static (double Lat, double Lon) Place(Uri uri, bool isMediaStore)
    {
        foreach (var source in Build.VERSION.SdkInt >= BuildVersionCodes.Q && isMediaStore ? [Original(uri), uri] : new[] { uri })
        {
            if (source is null)
                continue;
            try
            {
                using var stream = Resolver.OpenInputStream(source);
                if (stream is null)
                    continue;
                var exif = new ExifInterface(stream);
                var spot = new float[2];
#pragma warning disable CA1422 // GetLatLong(float[]) works on every Android version the app runs on
                if (exif.GetLatLong(spot) && PhotoSearch.IsPlace(spot[0], spot[1]))
                    return (spot[0], spot[1]);
#pragma warning restore CA1422
            }
            catch (Exception error) when (error is Java.Lang.Exception or IOException)
            {
            }
        }
        return (double.NaN, double.NaN);
    }

    private static Uri? Original(Uri uri)
    {
        try
        {
            return Granted("android.permission.ACCESS_MEDIA_LOCATION") ? MediaStore.SetRequireOriginal(uri) : null;
        }
        catch (Java.Lang.Exception)
        {
            return null;
        }
    }

    // --- small pictures ---

    // Ready bitmaps, most recently used first, up to a byte budget: a tile scrolled back into view
    // is drawn at once, with no decoding. Bitmaps dropped from here are not recycled (a tile may
    // still show one); Android frees them when nothing holds them.
    private static readonly Dictionary<string, LinkedListNode<(string Key, Bitmap Bitmap, int Bytes)>> Cache = [];
    private static readonly LinkedList<(string Key, Bitmap Bitmap, int Bytes)> Order = new();
    private static readonly SemaphoreSlim Readers = new(4);
    private const long CacheBudget = 48L * 1024 * 1024;
    private static long cached;

    /// <summary>The small picture already in memory, if it is: for a tile to draw without waiting.</summary>
    public static Bitmap? CachedThumbnail(string key)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(key, out var node))
                return null;
            Order.Remove(node);
            Order.AddFirst(node);
            return node.Value.Bitmap;
        }
    }

    /// <summary>
    /// A small picture of a photo (about 256 px), from memory or read now off the main thread.
    /// wanted is asked again once a reader is free: a tile scrolled past by then is skipped, so a
    /// fast fling doesn't leave a queue of pictures nobody will see.
    /// </summary>
    public static async Task<Bitmap?> Thumbnail(Uri uri, string key, Func<bool> wanted)
    {
        if (CachedThumbnail(key) is { } ready)
            return ready;
        await Readers.WaitAsync();
        Bitmap? bitmap;
        try
        {
            if (!wanted())
                return null;
            if (CachedThumbnail(key) is { } meanwhile)
                return meanwhile;
            bitmap = await Task.Run(() => MakeThumbnail(uri));
        }
        finally
        {
            Readers.Release();
        }
        if (bitmap is null)
            return null;
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var there))
                return there.Value.Bitmap;
            var bytes = bitmap.ByteCount;
            Cache[key] = Order.AddFirst((key, bitmap, bytes));
            cached += bytes;
            while (cached > CacheBudget && Order.Count > 1)
            {
                var last = Order.Last!.Value;
                Cache.Remove(last.Key);
                Order.RemoveLast();
                cached -= last.Bytes;
            }
        }
        return bitmap;
    }

    private static Bitmap? MakeThumbnail(Uri uri)
    {
        // Below the screen's own work: a tile waiting a few milliseconds more is better than a dropped frame.
        global::Android.OS.Process.SetThreadPriority(global::Android.OS.ThreadPriority.Background);
        Bitmap? bitmap = null;
        try
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.Q)
            {
                try
                {
                    bitmap = Resolver.LoadThumbnail(uri, new global::Android.Util.Size(256, 256), null);
                }
                catch (Exception error) when (error is Java.Lang.Exception or IOException)
                {
                }
            }
            if (bitmap is null)
            {
                bitmap = Decode(uri, 256, out var orientation);
                if (bitmap is not null && Turned(bitmap, orientation) is { } turned)
                {
                    bitmap.Recycle();
                    bitmap.Dispose();
                    bitmap = turned;
                }
            }
            // Drawn once more on the main thread would cost a frame; ready to draw now instead.
            bitmap?.PrepareToDraw();
            return bitmap;
        }
        catch (Exception error) when (error is Java.Lang.Exception or IOException)
        {
            bitmap?.Recycle();
            bitmap?.Dispose();
            return null;
        }
        finally
        {
            global::Android.OS.Process.SetThreadPriority(global::Android.OS.ThreadPriority.Default);
        }
    }

    /// <summary>A photo at screen size for the photo page, as JPEG bytes the right way up, with its size.</summary>
    public static (byte[] Jpeg, int Width, int Height)? Large(Uri uri, int side = 1600)
    {
        using var raw = Decode(uri, side, out var orientation);
        if (raw is null)
            return null;
        using var turnedNew = Turned(raw, orientation);
        var turned = turnedNew ?? raw;
        using var stream = new MemoryStream();
        turned.Compress(Bitmap.CompressFormat.Jpeg!, 88, stream);
        return (stream.ToArray(), turned.Width, turned.Height);
    }

    public static void Forget(string key)
    {
        lock (Cache)
        {
            if (Cache.Remove(key, out var node))
            {
                Order.Remove(node);
                cached -= node.Value.Bytes;
            }
        }
    }
}
#endif
