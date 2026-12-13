// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Android.Content;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.OS;
using PCButler.Core;

namespace PCButler.Android;

/// <summary>
/// Two icons in Android's Share menu, "PC Butler File Sharing" and "Photo Finder", each going
/// straight to its tool. The two share targets in the manifest already do that on most phones,
/// but some (Xiaomi's, for one) fold an app's targets into a single icon with a menu behind it.
/// Sharing shortcuts are shown one icon each everywhere, so both are published as well; the
/// categories match Resources/xml/share_targets.xml. Android 10 and later.
/// </summary>
internal static class ShareShortcuts
{
    private const string FileSharing = "com.hmodymac8droid.pcbutler.category.FILE_SHARING";
    private const string PhotoFinder = "com.hmodymac8droid.pcbutler.category.PHOTO_FINDER";

    public static void Publish(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29))
            return;
        try
        {
            if (context.GetSystemService(Context.ShortcutService) is not ShortcutManager manager)
                return;
            var shortcuts = new List<ShortcutInfo>
            {
                Make(context, "share_file_sharing", Resource.String.share_file_sharing, Resource.Mipmap.share_courier, FileSharing),
            };
#if !PLAY_STORE
            shortcuts.Add(Make(context, "share_photo_finder", Resource.String.share_photo_finder, Resource.Mipmap.share_photo, PhotoFinder));
#endif
            manager.SetDynamicShortcuts(shortcuts);
        }
        catch (Exception error) when (error is Java.Lang.Exception or InvalidOperationException)
        {
            Log.Warning($"Share menu: the sharing shortcuts could not be published: {error.Message}");
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
    private static ShortcutInfo Make(Context context, string id, int label, int icon, string category)
    {
        var text = context.GetString(label);
        // Picked from the launcher (a long press on the app's icon), a shortcut just opens the app.
        var open = new Intent(Intent.ActionMain).SetClass(context, typeof(MainActivity));
        return new ShortcutInfo.Builder(context, id)
            .SetShortLabel(text)
            .SetLongLabel(text)
            .SetIcon(Icon.CreateWithResource(context, icon))
            .SetIntent(open)
            .SetCategories(new HashSet<string> { category })
            .SetLongLived(true)
            .Build()!;
    }
}
