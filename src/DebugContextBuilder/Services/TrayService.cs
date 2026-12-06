using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace DebugContextBuilder.Services;

/// <summary>
/// Step 11: tray icon + balloon notifications. Uses a WinForms NotifyIcon (the approach
/// AGENTS.md allows) inside the WPF app. The tray menu is Open / Settings… / Exit;
/// double-clicking the icon is Open.
///
/// Every notification is also written to app.log ("Notification shown: …") so the E2E
/// tests can assert on them. The tray is created once from App.OnStartup (UI thread,
/// which also owns the message pump NotifyIcon needs) and disposed on app exit.
/// A cosmetic failure (icon unreadable, balloon refused) is logged and swallowed —
/// the app must never crash over the tray.
///
/// NOTE: WPF types are fully qualified in this file because System.Windows.Forms and
/// System.Windows share type names (Application, Clipboard, …).
/// </summary>
public sealed class TrayService
{
    private static readonly Lazy<TrayService> Lazy = new(() => new TrayService());
    public static TrayService Instance => Lazy.Value;

    private NotifyIcon? _trayIcon;

    private TrayService()
    {
    }

    /// <summary>True once <see cref="Shutdown"/> was requested (tray Exit).</summary>
    public bool IsExiting { get; private set; }

    /// <summary>True when the tray icon exists (false if creation failed).</summary>
    public bool IsTrayAvailable => _trayIcon is not null;

    /// <summary>Creates the tray icon. Call once from the UI thread at app startup.</summary>
    public void Initialize()
    {
        if (_trayIcon is not null)
        {
            return;
        }

        try
        {
            var menu = new ContextMenuStrip();
            var openItem = new ToolStripMenuItem("Open");
            openItem.Click += (_, _) => OpenMainWindow();
            var settingsItem = new ToolStripMenuItem("Settings…");
            settingsItem.Click += (_, _) => OpenSettings();
            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => Shutdown();
            menu.Items.Add(openItem);
            menu.Items.Add(settingsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = LoadTrayIcon(),
                Text = "Debug Context Builder",
                Visible = true,
                ContextMenuStrip = menu,
            };
            _trayIcon.DoubleClick += (_, _) => OpenMainWindow();

            AppLogger.Info("Tray icon created (menu: Open / Settings… / Exit).");
        }
        catch (Exception ex)
        {
            // The tray is a convenience; never let it take the app down.
            AppLogger.Error("Failed to create the tray icon; the app keeps running.", ex);
        }
    }

    /// <summary>Shows a balloon notification and logs it (the log line is the test hook).</summary>
    public void ShowNotification(string title, string text)
    {
        try
        {
            AppLogger.Info($"Notification shown: {title} — {text}");
            _trayIcon?.ShowBalloonTip(3000, title, text, ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to show a tray notification.", ex);
        }
    }

    /// <summary>
    /// Notifies only when the user is NOT already looking at <paramref name="window"/>
    /// (hidden or not the active window) — a balloon on top of a window the user is
    /// watching is noise, not help.
    /// </summary>
    public void ShowNotificationWhenDistracted(System.Windows.Window? window, string title, string text)
    {
        if (window is { IsVisible: true, IsActive: true })
        {
            return;
        }

        ShowNotification(title, text);
    }

    /// <summary>Shows the main window (creating one if the app started with --settings).</summary>
    public void OpenMainWindow()
    {
        try
        {
            var main = FindOrCreateMainWindow();
            BringToFront(main);
            AppLogger.Info("Main window opened from the tray icon.");
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to open the main window from the tray.", ex);
        }
    }

    private static void OpenSettings()
    {
        try
        {
            // Show the main window first so the settings dialog has a visible owner and the
            // app is not left "tray-only" with a dialog floating over nothing.
            var main = FindOrCreateMainWindow();
            BringToFront(main);
            var settings = new SettingsWindow { Owner = main };
            settings.Show();
            AppLogger.Info("Settings window opened from the tray icon.");
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to open Settings from the tray.", ex);
        }
    }

    private static System.Windows.Window FindOrCreateMainWindow()
    {
        var app = System.Windows.Application.Current;
        return app?.Windows.OfType<MainWindow>().FirstOrDefault() ?? new MainWindow();
    }

    private static void BringToFront(System.Windows.Window window)
    {
        if (window.WindowState == System.Windows.WindowState.Minimized)
        {
            window.WindowState = System.Windows.WindowState.Normal;
        }

        window.Show();
        window.Topmost = true; // blip: reliably beats the foreground window's activation lock
        window.Activate();
        window.Topmost = false;
    }

    /// <summary>Tray Exit: hide the icon and shut the WPF app down cleanly.</summary>
    public void Shutdown()
    {
        IsExiting = true;
        AppLogger.Info("Exit requested from the tray menu.");
        try
        {
            if (_trayIcon is not null)
            {
                _trayIcon.Visible = false;
            }
        }
        catch
        {
            // Best effort; the shutdown proceeds regardless.
        }

        System.Windows.Application.Current?.Shutdown();
    }

    /// <summary>Removes the tray icon. Called from App.OnExit.</summary>
    public void Dispose()
    {
        try
        {
            if (_trayIcon is not null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to dispose the tray icon.", ex);
        }
    }

    /// <summary>
    /// Loads the embedded app icon (Assets/app.ico, embedded as an assembly resource so it
    /// survives single-file publish). Falls back to the system application icon if anything
    /// goes wrong — the tray must appear even if the icon does not.
    /// </summary>
    private static Icon LoadTrayIcon()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = assembly
                .GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("app.ico", StringComparison.OrdinalIgnoreCase));
            if (resourceName is not null)
            {
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream is not null)
                {
                    var icon = new Icon(stream);
                    AppLogger.Info($"Tray icon loaded from embedded resource '{resourceName}'.");
                    return icon;
                }
            }

            AppLogger.Error("Embedded tray icon 'app.ico' not found; using the system application icon.");
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to load the embedded tray icon; using the system application icon.", ex);
        }

        return (Icon)SystemIcons.Application.Clone();
    }
}