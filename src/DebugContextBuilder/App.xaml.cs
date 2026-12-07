using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using DebugContextBuilder.Services;

namespace DebugContextBuilder;

/// <summary>
/// Interaction logic for App.xaml.
/// Wires the three global exception handlers and initializes logging.
/// The app must never close silently: every unhandled exception is logged to
/// %LOCALAPPDATA%\DebugContextBuilder\logs\app.log and shown to the user.
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        AppLogger.Initialize();
        AppLogger.Info("Debug Context Builder starting.");

        // Step 11: tray icon (Open / Settings… / Exit) + balloon notifications. Created on
        // the UI thread, which also owns the message pump NotifyIcon needs.
        TrayService.Instance.Initialize();

        // Decide which window to show. Default is the main window; the
        // --settings flag opens the Settings window directly (useful for
        // verifying the settings UI renders without a resource error).
        var openSettings = e.Args.Any(a => string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase));
        Window window = openSettings ? new SettingsWindow() : new MainWindow();

        // Start hidden in the tray (default on): when launched from the Windows startup
        // folder at login the user wants no window on screen. The window is still created —
        // shown once in the Minimized state so the HWND exists and SourceInitialized fires
        // (that is where the Ctrl+Shift+D hotkey registers) — but a minimized window never
        // paints on screen, and we hide it again immediately. The existing tray-hidden
        // machinery (ShowFromTray, capture-then-show) handles it from here. Only honoured
        // when the tray icon exists, so the app is never hidden somewhere unreachable.
        if (!openSettings
            && SettingsService.Instance.Current.StartMinimizedToTray
            && TrayService.Instance.IsTrayAvailable)
        {
            window.WindowState = WindowState.Minimized;
            window.Show();
            window.Hide();
            AppLogger.Info("Started hidden in the tray (StartMinimizedToTray); hotkey Ctrl+Shift+D active.");
        }
        else
        {
            window.Show();
            AppLogger.Info(openSettings ? "Opened Settings window (--settings)." : "Opened main window.");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppLogger.Info("Debug Context Builder exiting.");
        TrayService.Instance.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLogger.Error("Unhandled exception on the UI thread.", e.Exception);
        ShowCrashMessage(e.Exception, "The app hit an error but will keep running.");
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            AppLogger.Error($"Unhandled exception (IsTerminating={e.IsTerminating}).", ex);
        }

        ShowCrashMessage(e.ExceptionObject as Exception, "A fatal error occurred. The app must close.");
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        AppLogger.Error("Unobserved task exception.", e.Exception);
        e.SetObserved();
    }

    private static void ShowCrashMessage(Exception? ex, string prefix)
    {
        try
        {
            var detail = ex is null ? "Unknown error." : ex.Message;
            MessageBox.Show($"{prefix}{Environment.NewLine}{Environment.NewLine}{detail}",
                "Debug Context Builder", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch
        {
            // Never let the crash reporter itself crash the app silently.
        }
    }
}