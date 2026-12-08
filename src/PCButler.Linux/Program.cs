// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls;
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
                  // Drawn by the processor: PC Butler's pages are simple, and OpenGL would load the
                  // graphics driver (Mesa and LLVM, about 50 MB) into the process for nothing.
                  .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] })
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
            // Closing the window hides it in the tray; only Quit ends the program.
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
            var window = new MainWindow();
            if (desktop.Args?.Contains("--background") == true)
                window.WindowState = Avalonia.Controls.WindowState.Minimized;
            desktop.MainWindow = window;
            AddTrayIcon(desktop);
            // Starting PC Butler again (from the menu, say) brings this one back, also from the tray.
            SingleInstance.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => Ui.Main?.Restore()));
            desktop.ShutdownRequested += (_, _) => Services.Shutdown();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void AddTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var open = new NativeMenuItem(Tr.T($"Open {AppInfo.Name}"));
        open.Click += (_, _) => Ui.Main?.Restore();
        var quit = new NativeMenuItem(Tr.T($"Quit {AppInfo.Name}"));
        quit.Click += (_, _) => Quit(desktop);
        var tray = new TrayIcon
        {
            Icon = Ui.WindowIcon(),
            ToolTipText = AppInfo.Name,
            Menu = new NativeMenu { Items = { open, new NativeMenuItemSeparator(), quit } },
        };
        tray.Clicked += (_, _) => Ui.Main?.Restore();
        TrayIcon.SetIcons(this, new TrayIcons { tray });
    }

    private static void Quit(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (Ui.Main is { } main)
        {
            main.Ending = true;
            main.Close();
        }
        desktop.Shutdown();
    }
}

/// <summary>Gives memory back to the system once the window is hidden.</summary>
internal static class Memory
{
    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "malloc_trim")]
    private static extern int MallocTrim(nuint pad);

    private static Avalonia.Threading.DispatcherTimer? timer;

    /// <summary>In a few seconds, when the hidden window's pages and drawings have been let go.</summary>
    public static void TrimSoon()
    {
        timer?.Stop();
        timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) =>
        {
            timer?.Stop();
            if (Ui.Main is { IsVisible: true })
                return;
            Task.Run(Trim);
        };
        timer.Start();
    }

    private static void Trim()
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        try
        {
            MallocTrim(0); // glibc keeps freed native memory (fonts, pictures) unless asked
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
        }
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
