// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using PCButler.Core;

namespace PCButler.Linux;

/// <summary>PC Butler for Linux: one window with the board of tools, each tool opening in place.</summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error($"Unhandled: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Warning($"Unobserved task error: {e.Exception.GetBaseException().Message}");
            e.SetObserved();
        };
        Directory.CreateDirectory(AppInfo.DataDir);
        // One PC Butler at a time: a second start brings the first one's window forward instead.
        if (!SingleInstance.Claim())
            return 0;
        var config = ConfigStore.Load();
        Tr.Language = config.EffectiveLanguage();
        Log.Info($"PC Butler {LinuxInfo.Version} for Linux started");
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
                  .UsePlatformDetect()
                  .LogToTrace();
}

internal sealed class App : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Ui.AddStyles(Styles);
        Name = "PC Butler";
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            if (desktop.Args?.Contains("--background") == true)
                window.WindowState = Avalonia.Controls.WindowState.Minimized;
            desktop.MainWindow = window;
            SingleInstance.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (Ui.Main is { } main)
                {
                    main.Show();
                    if (main.WindowState == Avalonia.Controls.WindowState.Minimized)
                        main.WindowState = Avalonia.Controls.WindowState.Normal;
                    main.Activate();
                }
            }));
            desktop.ShutdownRequested += (_, _) => Services.Shutdown();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>The Linux build's own version (the Windows one is AppInfo.Version).</summary>
internal static class LinuxInfo
{
    public static string Version => AppInfo.Version;
}

/// <summary>A Unix socket in the data folder: the running copy listens on it; a new start knocks and quits.</summary>
internal static class SingleInstance
{
    private static string SocketFile => Path.Combine(AppInfo.DataDir, "pcbutler.sock");
    private static System.Net.Sockets.Socket? listener;

    public static bool Claim()
    {
        try
        {
            using var knock = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
            knock.Connect(new System.Net.Sockets.UnixDomainSocketEndPoint(SocketFile));
            knock.Send("show\n"u8);
            return false;
        }
        catch (System.Net.Sockets.SocketException)
        {
            // Nobody listens: a socket file left by a copy that ended is removed below.
        }
        try
        {
            File.Delete(SocketFile);
            listener = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
            listener.Bind(new System.Net.Sockets.UnixDomainSocketEndPoint(SocketFile));
            listener.Listen(4);
        }
        catch (Exception error) when (error is System.Net.Sockets.SocketException or IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Single instance: {error.Message}");
            listener = null;
        }
        return true;
    }

    public static void Listen(Action show)
    {
        if (listener is null)
            return;
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    using var client = await listener.AcceptAsync();
                    show();
                }
                catch (Exception error) when (error is System.Net.Sockets.SocketException or ObjectDisposedException)
                {
                    return;
                }
            }
        });
    }
}
