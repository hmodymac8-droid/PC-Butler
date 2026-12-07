// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
#if !PLAY_STORE
using Android.App;
using Android.Content;
using Android.OS;
using PCButler.Core;
using PCButler.Core.Photos;

namespace PCButler.Android;

/// <summary>
/// Photo Finder's state in the app: the index (opened once), the models (loaded once, on first
/// need), the gallery's photos, and the indexing job, which runs in <see cref="PhotoIndexService"/>
/// so it goes on with the screen off. Pages listen to Changed.
/// </summary>
public static class PhotoLibrary
{
    private static PhotoIndex? index;
    private static PhotoModels? models;
    private static PhotoAnalyzer? analyzer;
    private static readonly object Gate = new();
    private static CancellationTokenSource? running;

    /// <summary>The gallery's photos, newest first, as last listed.</summary>
    public static List<PhonePhoto> Photos { get; private set; } = [];

    public static bool Indexing => running is not null;
    public static int Done { get; private set; }
    public static int Total { get; private set; }

    /// <summary>Something changed: the list, the progress, the end of indexing. Raised on any thread.</summary>
    public static event Action? Changed;

    public static PhotoIndex Index
    {
        get
        {
            lock (Gate)
                return index ??= new PhotoIndex(PhonePhotos.DataFolder, PhonePhotos.Keys);
        }
    }

    /// <summary>The analyser, the models loaded the first time. Null when they can't be loaded.</summary>
    public static PhotoAnalyzer? Analyzer
    {
        get
        {
            lock (Gate)
            {
                if (analyzer is not null)
                    return analyzer;
                try
                {
                    models = new PhotoModels();
                    analyzer = new PhotoAnalyzer(models);
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    Log.Error($"Photo Finder: the models could not be loaded: {error}");
                }
                return analyzer;
            }
        }
    }

    public static void Tell()
    {
        try
        {
            Changed?.Invoke();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Log.Warning($"Photo Finder: a page could not show the change: {error.Message}");
        }
    }

    /// <summary>List the gallery again; remove from the index what is gone. Returns how many photos wait for analysis.</summary>
    public static int Refresh()
    {
        if (!PhonePhotos.AllAllowed && !PhonePhotos.SomeAllowed)
            return 0;
        Photos = PhonePhotos.List();
        Tell();
        var current = Photos.Select(photo => photo.Item).ToList();
        // Photos the user did not share with the app (partial access) are not "gone": keep them indexed.
        if (PhonePhotos.AllAllowed)
        {
            var here = new HashSet<string>(current.Select(item => item.Key), PhonePhotos.Keys);
            Index.Remove(Index.Known(PhonePhotos.Keys).Keys.Where(key => !here.Contains(key)).ToList());
        }
        var known = Index.Known(PhonePhotos.Keys);
        return current.Count(item => !known.TryGetValue(item.Key, out var modified) || modified != item.Modified);
    }

    /// <summary>When the app or the page opens: list again, and index in the background if anything is new or changed.</summary>
    public static async Task CheckAndIndex()
    {
        if (Indexing)
            return;
        int waiting;
        try
        {
            waiting = await Task.Run(Refresh);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Log.Warning($"Photo Finder: could not list the photos: {error.Message}");
            return;
        }
        if (waiting > 0)
            PhotoIndexService.Begin();
    }

    /// <summary>The job itself (called by the service): analyse what is new or changed, newest first, three at a time.</summary>
    public static async Task Run(Action<int, int> progress)
    {
        CancellationTokenSource cancel;
        lock (Gate)
        {
            if (running is not null)
                return;
            running = cancel = new CancellationTokenSource();
        }
        try
        {
            Done = Total = 0;
            Tell();
            await Task.Run(Refresh);
            var current = Photos.Select(photo => photo.Item).ToList();
            if (await Task.Run(() => Analyzer) is not { } working)
                return;
            var indexer = new PhotoIndexer(Index, working, PhonePhotos.ReadPhoto, PhonePhotos.Keys);
            var pending = indexer.Pending(current).OrderByDescending(item => item.Taken).ToList();
            Total = pending.Count;
            var last = 0L;
            await indexer.Run(pending, 3, cancel.Token, (done, total) =>
            {
                Done = done;
                var now = System.Environment.TickCount64;
                if (done < total && now - Interlocked.Read(ref last) < 700)
                    return;
                Interlocked.Exchange(ref last, now);
                progress(done, total);
                Tell();
            }, onWorker: () =>
            {
                // Indexing gives way to the screen: at background priority the scrolling and the
                // small pictures come first, and the photos are analysed with the time left over.
                try
                {
                    global::Android.OS.Process.SetThreadPriority(global::Android.OS.ThreadPriority.Background);
                }
                catch (Java.Lang.Exception)
                {
                }
            });
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Log.Warning($"Photo Finder: indexing stopped: {error.Message}");
        }
        finally
        {
            lock (Gate)
                running = null;
            cancel.Dispose();
            Tell();
        }
    }

    public static void Stop()
    {
        lock (Gate)
            running?.Cancel();
    }

    /// <summary>Analyse a picture now (one shared from another app, or not indexed yet), off the main thread.</summary>
    public static PhotoFeatures? AnalyseNow(PhotoSource source) => Analyzer?.Analyze(source.Pixels);
}

/// <summary>
/// Indexes the photos with the screen off, as Android asks of long jobs: a foreground service
/// with a notification that shows the progress and a Stop button, holding a partial wake lock
/// while it works. When the face models fail to load, photos are indexed without faces; nothing
/// here may close the app.
/// </summary>
[Service(ForegroundServiceType = global::Android.Content.PM.ForegroundService.TypeDataSync, Exported = false)]
public sealed class PhotoIndexService : Service
{
    private const int NotificationId = 7401;
    private const string Channel = "photofinder", StopAction = "pcbutler.photos.stop";
    private PowerManager.WakeLock? awake;
    private bool started;

    private static Context Context => global::Android.App.Application.Context;

    public static void Begin()
    {
        try
        {
            var intent = new Intent(Context, typeof(PhotoIndexService));
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
                Context.StartForegroundService(intent);
            else
                Context.StartService(intent);
        }
        catch (Exception error) when (error is Java.Lang.Exception or InvalidOperationException)
        {
            // Android refuses a foreground service once the app is in the background: next time, then.
            Log.Warning($"Photo Finder: indexing could not start now: {error.Message}");
        }
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action == StopAction)
        {
            PhotoLibrary.Stop();
            return StartCommandResult.NotSticky;
        }
        try
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
                ((NotificationManager)GetSystemService(NotificationService)!).CreateNotificationChannel(
                    new NotificationChannel(Channel, Tr.T("Photo Finder"), NotificationImportance.Low));
            if (Build.VERSION.SdkInt >= BuildVersionCodes.Q)
                StartForeground(NotificationId, Make(0, 0), global::Android.Content.PM.ForegroundService.TypeDataSync);
            else
                StartForeground(NotificationId, Make(0, 0));
        }
        catch (Exception error) when (error is Java.Lang.Exception or InvalidOperationException)
        {
            Log.Warning($"Photo Finder: the indexing notification could not be shown: {error.Message}");
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        if (started)
            return StartCommandResult.NotSticky;
        started = true;
        try
        {
            awake = ((PowerManager)GetSystemService(PowerService)!).NewWakeLock(WakeLockFlags.Partial, "pcbutler:photofinder");
            awake?.Acquire(TimeSpan.FromHours(3).Ticks / TimeSpan.TicksPerMillisecond);
        }
        catch (Java.Lang.Exception error)
        {
            Log.Warning($"Photo Finder: no wake lock: {error.Message}");
        }
        _ = Work();
        return StartCommandResult.NotSticky;
    }

    /// <summary>Android 15's daily time for indexing is up: stop at once (it goes on next time), or Android closes the app.</summary>
    public override void OnTimeout(int startId, global::Android.Content.PM.ForegroundService fgsType)
    {
        Log.Warning("Photo Finder: Android's time limit for indexing was reached; it goes on next time");
        PhotoLibrary.Stop();
        StopSelf();
    }

    private async Task Work()
    {
        try
        {
            await PhotoLibrary.Run((done, total) =>
            {
                try
                {
                    ((NotificationManager)GetSystemService(NotificationService)!).Notify(NotificationId, Make(done, total));
                }
                catch (Java.Lang.Exception)
                {
                }
            });
        }
        finally
        {
            try
            {
                if (awake?.IsHeld == true)
                    awake.Release();
            }
            catch (Java.Lang.Exception)
            {
            }
            StopForeground(StopForegroundFlags.Remove);
            StopSelf();
        }
    }

    private Notification Make(int done, int total)
    {
        var open = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop),
                                             PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var stop = PendingIntent.GetService(this, 1, new Intent(this, typeof(PhotoIndexService)).SetAction(StopAction),
                                            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
        var builder = Build.VERSION.SdkInt >= BuildVersionCodes.O ? new Notification.Builder(this, Channel) : new Notification.Builder(this);
        builder.SetContentTitle(Tr.T("Photo Finder is indexing your photos"))
               .SetContentText(total > 0 ? Tr.T("{0} of {1}", done.ToString("N0"), total.ToString("N0")) : Tr.T("Looking for photos…"))
               .SetSmallIcon(Resource.Drawable.notification_icon).SetOngoing(true).SetOnlyAlertOnce(true).SetContentIntent(open);
        if (total > 0)
            builder.SetProgress(total, done, false);
        else
            builder.SetProgress(0, 0, true);
#pragma warning disable CA1422 // the icon-number form works on every Android version the app runs on
        builder.AddAction(new Notification.Action(0, Tr.T("Stop"), stop));
#pragma warning restore CA1422
        return builder.Build()!;
    }

    public override void OnDestroy()
    {
        try
        {
            if (awake?.IsHeld == true)
                awake.Release();
        }
        catch (Java.Lang.Exception)
        {
        }
        base.OnDestroy();
    }
}
#endif
