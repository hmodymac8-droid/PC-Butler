// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
#if !PLAY_STORE
using Android.App;
using Android.Content;
using Android.OS;
using PCButler.Core;

namespace PCButler.Android;

/// <summary>
/// "Photo Finder" in Android's Share menu (its own icon, apart from "PC Butler File Sharing"): a picture shared from any app opens Photo
/// Finder searching with it. The picture is copied into the app's cache first (the permission
/// to read it lasts only while this screen is open), then the app's own screen takes over.
/// </summary>
[Activity(Name = "com.hmodymac8droid.pcbutler.PhotoShareActivity", Label = "@string/share_photo_finder", Icon = "@mipmap/share_photo", Exported = true, NoHistory = true,
          Theme = "@android:style/Theme.Translucent.NoTitleBar", ExcludeFromRecents = true)]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = "image/*",
              Label = "@string/share_photo_finder", Icon = "@mipmap/share_photo")]
public sealed class PhotoShareActivity : Activity
{
    public const string Extra = "photofinder_file";

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        string? file = null;
        try
        {
#pragma warning disable CA1422 // the untyped form works on every Android version the app runs on
            if (Intent?.GetParcelableExtra(Intent.ExtraStream) is global::Android.Net.Uri uri)
#pragma warning restore CA1422
            {
                var folder = System.IO.Path.Combine(CacheDir!.AbsolutePath, "photofinder");
                Directory.CreateDirectory(folder);
                foreach (var old in Directory.GetFiles(folder))
                    File.Delete(old);
                file = System.IO.Path.Combine(folder, $"shared-{DateTime.UtcNow.Ticks}.img");
                using var input = ContentResolver!.OpenInputStream(uri) ?? throw new IOException("no stream");
                using var output = File.Create(file);
                input.CopyTo(output);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Java.Lang.Exception)
        {
            Log.Warning($"Photo Finder: a shared picture could not be read: {error.Message}");
            file = null;
        }
        if (file is not null)
        {
            var open = new Intent(this, typeof(MainActivity)).PutExtra(Extra, file).AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop);
            StartActivity(open);
        }
        Finish();
    }

    /// <summary>Called by MainActivity: a shared picture to search with, once the app's screen is up.</summary>
    public static void Take(Intent? intent)
    {
        if (intent?.GetStringExtra(Extra) is not { Length: > 0 } file || !File.Exists(file))
            return;
        intent.RemoveExtra(Extra);
        _ = Open(file);
    }

    private static async Task Open(string file)
    {
        // At a cold start the tabs are not there yet: wait for them, a few seconds at most.
        for (var tries = 0; tries < 50; tries++)
        {
            if (Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault()?.Page is Microsoft.Maui.Controls.Shell { CurrentPage: { } page })
            {
                await MainThread.InvokeOnMainThreadAsync(() => page.Navigation.PushAsync(new Pages.PhotoQueryPage(file)));
                return;
            }
            await Task.Delay(100);
        }
    }
}
#endif
