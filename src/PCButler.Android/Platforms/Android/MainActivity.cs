// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;

namespace PCButler.Android;

/// <summary>
/// The app's one screen. Files shared to PC Butler from any other app ("Share" -> PC Butler)
/// arrive here too, and go to Courier to be sent to the PC. In the Share menu this is
/// "PC Butler File Sharing", with an icon of its own; Photo Finder is a second icon there
/// (PhotoShareActivity), and ShareShortcuts keeps the two apart on phones that fold them into one.
/// </summary>
[Activity(Name = "com.hmodymac8droid.pcbutler.MainActivity", Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTask,
          ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout
                                 | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionSend, Intent.ActionSendMultiple], Categories = [Intent.CategoryDefault], DataMimeType = "*/*",
              Label = "@string/share_file_sharing", Icon = "@mipmap/share_courier")]
[MetaData("android.app.shortcuts", Resource = "@xml/share_targets")]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SharedFiles.Take(this, Intent);
        ShareShortcuts.Publish(this);
#if !PLAY_STORE
        PhotoShareActivity.Take(Intent);
        // Photos added since Photo Finder last looked are indexed in the background, once it has been used.
        if (Directory.Exists(PhonePhotos.DataFolder))
            _ = PhotoLibrary.CheckAndIndex();
#endif
        if (Intent?.GetBooleanExtra("selftest", false) == true)
            _ = Task.Run(SelfTest.Run);
    }

    /// <summary>Android's folder and file pickers answer here.</summary>
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
#if !PLAY_STORE
        if (PhotoActions.Done(requestCode, resultCode))
            return;
#endif
        if (!Results.Done(requestCode, resultCode, data))
            base.OnActivityResult(requestCode, resultCode, data);
    }

    /// <summary>Any touch counts as use, so the vault doesn't lock under the user's finger.</summary>
    public override bool DispatchTouchEvent(MotionEvent? e)
    {
        App.Used();
        return base.DispatchTouchEvent(e);
    }

    /// <summary>A real keyboard's keys go first to the ID pad, when it is on the screen.</summary>
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        App.Used();
        if (e is not null && Pages.KeyInput.Handler?.Invoke(e) == true)
            return true;
        return base.DispatchKeyEvent(e);
    }

    /// <summary>Back in front: Android lets the app read the clipboard now, and what was copied meanwhile goes to the PCs.</summary>
    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (!hasFocus)
            return;
        _ = ClipboardSync.CheckCopied();
#if !PLAY_STORE
        _ = ScreenshotWatcher.AskOnce();
#endif
        ClipBubble.CameBack();
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        SharedFiles.Take(this, intent);
#if !PLAY_STORE
        PhotoShareActivity.Take(intent);
#endif
    }
}
