// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
#if !PLAY_STORE
using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using PCButler.Core;
using Uri = Android.Net.Uri;

namespace PCButler.Android;

/// <summary>
/// What Photo Finder does with picked photos, through MediaStore so Android asks the user
/// itself (Android 11 and later): to the bin (30 days to bring them back) or deleted for good,
/// moved to another album, copied, or shared. Albums are the gallery's folders under DCIM/ and
/// Pictures/, the only ones Android lets an app move photos into.
/// </summary>
public static class PhotoActions
{
    private static readonly Dictionary<int, TaskCompletionSource<bool>> Waiting = [];
    private static int next = 7500;

    private static Context Context => Platform.CurrentActivity ?? global::Android.App.Application.Context;
    private static ContentResolver Resolver => Context.ContentResolver!;

    /// <summary>Delete, move and the bin need Android 11 or later.</summary>
    public static bool CanChange => Build.VERSION.SdkInt >= BuildVersionCodes.R;

    /// <summary>Show Android's own question (a PendingIntent from MediaStore); true when the user agreed.</summary>
    private static Task<bool> Ask(PendingIntent request)
    {
        var activity = Platform.CurrentActivity;
        if (activity is null)
            return Task.FromResult(false);
        var code = Interlocked.Increment(ref next);
        var answer = new TaskCompletionSource<bool>();
        lock (Waiting)
            Waiting[code] = answer;
        try
        {
            App.LeavingOnPurpose();
            activity.StartIntentSenderForResult(request.IntentSender, code, null, 0, 0, 0);
        }
        catch (Exception error) when (error is IntentSender.SendIntentException or Java.Lang.Exception)
        {
            lock (Waiting)
                Waiting.Remove(code);
            answer.TrySetResult(false);
        }
        return answer.Task;
    }

    /// <summary>Called by the activity: true when the answer was for one of these.</summary>
    public static bool Done(int code, Result result)
    {
        TaskCompletionSource<bool>? answer;
        lock (Waiting)
        {
            if (!Waiting.Remove(code, out answer))
                return false;
        }
        answer.TrySetResult(result == Result.Ok);
        return true;
    }

    /// <summary>To the bin (permanent: false) or deleted for good. True when Android did it.</summary>
    public static async Task<bool> Delete(IReadOnlyList<PhonePhoto> photos, bool permanent)
    {
        if (!CanChange || photos.Count == 0)
            return false;
        var uris = photos.Select(photo => photo.Uri).ToList();
        try
        {
            var request = permanent ? MediaStore.CreateDeleteRequest(Resolver, uris) : MediaStore.CreateTrashRequest(Resolver, uris, true);
            return await Ask(request);
        }
        catch (Java.Lang.Exception error)
        {
            Log.Warning($"Photo Finder: Android refused to delete: {error.Message}");
            return false;
        }
    }

    /// <summary>
    /// Move photos into an album ("Pictures/Trips/"): Android asks once for all of them, then each
    /// gets its new folder; a name already taken there gets the photo's number added. The id stays the same.
    /// </summary>
    public static async Task<(int Moved, List<string> Errors)> Move(IReadOnlyList<PhonePhoto> photos, string album)
    {
        var errors = new List<string>();
        if (!CanChange || photos.Count == 0)
            return (0, errors);
        try
        {
            if (!await Ask(MediaStore.CreateWriteRequest(Resolver, photos.Select(photo => photo.Uri).ToList())))
                return (0, errors);
        }
        catch (Java.Lang.Exception error)
        {
            errors.Add(error.Message ?? "");
            return (0, errors);
        }
        var moved = 0;
        await Task.Run(() =>
        {
            foreach (var photo in photos)
            {
                try
                {
                    var values = new ContentValues();
                    values.Put("relative_path", album);
                    if (Resolver.Update(photo.Uri, values, null, null) > 0)
                    {
                        moved++;
                        continue;
                    }
                }
                catch (Java.Lang.Exception)
                {
                    // Most often a photo of the same name is there already: try again with another name.
                }
                try
                {
                    var values = new ContentValues();
                    values.Put("relative_path", album);
                    values.Put("_display_name", $"{System.IO.Path.GetFileNameWithoutExtension(photo.Name)}_{photo.Id}{System.IO.Path.GetExtension(photo.Name)}");
                    if (Resolver.Update(photo.Uri, values, null, null) > 0)
                        moved++;
                    else
                        errors.Add(photo.Name);
                }
                catch (Java.Lang.Exception error)
                {
                    errors.Add($"{photo.Name}: {error.Message}");
                }
            }
        });
        return (moved, errors);
    }

    /// <summary>Copy photos into an album. Returns the ids of the copies (the new photos).</summary>
    public static async Task<(List<long> Copies, List<string> Errors)> Copy(IReadOnlyList<PhonePhoto> photos, string album)
    {
        var copies = new List<long>();
        var errors = new List<string>();
        if (Build.VERSION.SdkInt < BuildVersionCodes.Q)
        {
            errors.Add(Tr.T("Copying needs Android 10 or later."));
            return (copies, errors);
        }
        await Task.Run(() =>
        {
            foreach (var photo in photos)
            {
                Uri? made = null;
                try
                {
                    var values = new ContentValues();
                    values.Put("_display_name", photo.Name);
                    values.Put("mime_type", Resolver.GetType(photo.Uri) ?? "image/jpeg");
                    values.Put("relative_path", album);
                    values.Put("is_pending", 1);
                    made = Resolver.Insert(MediaStore.Images.Media.GetContentUri("external_primary")!, values);
                    if (made is null)
                    {
                        errors.Add(photo.Name);
                        continue;
                    }
                    using (var input = Resolver.OpenInputStream(photo.Uri))
                    using (var output = Resolver.OpenOutputStream(made))
                    {
                        if (input is null || output is null)
                            throw new IOException(Tr.T("Android didn't open the photo."));
                        input.CopyTo(output);
                    }
                    var done = new ContentValues();
                    done.Put("is_pending", 0);
                    Resolver.Update(made, done, null, null);
                    copies.Add(ContentUris.ParseId(made));
                }
                catch (Exception error) when (error is Java.Lang.Exception or IOException)
                {
                    errors.Add($"{photo.Name}: {error.Message}");
                    if (made is not null)
                    {
                        try
                        {
                            Resolver.Delete(made, null, null);
                        }
                        catch (Java.Lang.Exception)
                        {
                        }
                    }
                }
            }
        });
        return (copies, errors);
    }

    /// <summary>Share the photos with another app.</summary>
    public static void Share(IReadOnlyList<PhonePhoto> photos)
    {
        if (photos.Count == 0)
            return;
        try
        {
            Intent intent;
            if (photos.Count == 1)
            {
                intent = new Intent(Intent.ActionSend);
                intent.PutExtra(Intent.ExtraStream, photos[0].Uri);
            }
            else
            {
                intent = new Intent(Intent.ActionSendMultiple);
                intent.PutParcelableArrayListExtra(Intent.ExtraStream, [.. photos.Select(photo => (IParcelable)photo.Uri)]);
            }
            intent.SetType("image/*");
            intent.AddFlags(ActivityFlags.GrantReadUriPermission);
            App.LeavingOnPurpose();
            var chooser = Intent.CreateChooser(intent, Tr.T("Share"))!;
            chooser.AddFlags(ActivityFlags.NewTask);
            Context.StartActivity(chooser);
        }
        catch (ActivityNotFoundException)
        {
        }
    }

    /// <summary>Open one photo in the phone's own viewer.</summary>
    public static void View(PhonePhoto photo)
    {
        try
        {
            var intent = new Intent(Intent.ActionView);
            intent.SetDataAndType(photo.Uri, "image/*");
            intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
            App.LeavingOnPurpose();
            Context.StartActivity(intent);
        }
        catch (ActivityNotFoundException)
        {
        }
    }

    /// <summary>The albums a photo can be moved or copied into: (folder, photos in it), the largest first.</summary>
    public static List<(string Folder, int Count)> Albums(IEnumerable<PhonePhoto> photos) =>
        [.. photos.Where(photo => photo.Folder.StartsWith("DCIM/", StringComparison.OrdinalIgnoreCase)
                                  || photo.Folder.StartsWith("Pictures/", StringComparison.OrdinalIgnoreCase))
                  .GroupBy(photo => photo.Folder.EndsWith('/') ? photo.Folder : photo.Folder + "/")
                  .Select(group => (group.Key, group.Count()))
                  .OrderByDescending(album => album.Item2)];

    /// <summary>A new album under Pictures/, its name cleaned of the characters Android refuses.</summary>
    public static string? NewAlbum(string name)
    {
        var clean = new string([.. name.Trim().Where(c => !"\\/:*?\"<>|".Contains(c) && !char.IsControl(c))]).Trim().Trim('.');
        return clean.Length == 0 ? null : $"Pictures/{clean}/";
    }
}
#endif
