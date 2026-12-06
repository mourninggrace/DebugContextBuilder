using System.Windows;
using System.Windows.Interop;
using DebugContextBuilder.Core;
using DebugContextBuilder.Services;

namespace DebugContextBuilder;

/// <summary>
/// Interaction logic for MainWindow.xaml.
/// Owns the global hotkey (Ctrl+Shift+D) and the clipboard capture flow, builds the structured
/// debugging prompt from the captured error plus recent Event Viewer context (step 6), the
/// file open in VS Code (step 7) and basic system info (step 8), and offers a
/// copy-to-clipboard fallback that works with no LLM running.
/// </summary>
public partial class MainWindow : Window
{
    private readonly HotkeyManager _hotkey = new();
    private readonly ClipboardCaptureService _capture = new();
    private bool _isCapturing;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Closing += OnClosing;
        Closed += OnClosed;
        _hotkey.HotkeyPressed += OnHotkeyPressed;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        if (!_hotkey.Attach(hwnd))
        {
            TxtStatus.Text = "Could not register Ctrl+Shift+D (another app may already own it).";
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _hotkey.Detach();
    }

    // ---- step 11: tray residency ---------------------------------------------------------------

    /// <summary>
    /// Closing the main window hides it to the tray instead of exiting: the global hotkey
    /// stays registered (it lives on this window's handle) and the app keeps answering
    /// Ctrl+Shift+D from anywhere. A real exit happens only via the tray menu's Exit item
    /// (which sets <see cref="TrayService.IsExiting"/> before shutting the app down).
    /// If the tray itself could not be created, closing behaves normally — the app is never
    /// hidden somewhere the user cannot reach it.
    /// </summary>
    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (TrayService.Instance.IsExiting || !TrayService.Instance.IsTrayAvailable)
        {
            return; // real shutdown (or no tray): allow the window to close.
        }

        e.Cancel = true;
        Hide();
        AppLogger.Info("Main window hidden to the tray (hotkey Ctrl+Shift+D still works).");
        TrayService.Instance.ShowNotification(
            "Debug Context Builder",
            "Still running in the tray. Press Ctrl+Shift+D anywhere; Exit via the tray icon.");
    }

    /// <summary>Shows the window again after it was hidden to the tray (hotkey / tray Open).</summary>
    private void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Topmost = true; // blip: reliably beats the foreground window's activation lock
        Activate();
        Topmost = false;
        AppLogger.Info("Main window shown (was hidden in the tray).");
    }

    private async void OnHotkeyPressed()
    {
        AppLogger.Info("Hotkey Ctrl+Shift+D pressed.");
        if (_isCapturing)
        {
            return;
        }

        // Step 11: remember whether the window is hidden in the tray. It is re-shown AFTER
        // the capture — activating our window first would steal the selection from the app
        // the hotkey was pressed in.
        bool wasHidden = !IsVisible || WindowState == WindowState.Minimized;

        _isCapturing = true;
        try
        {
            TxtStatus.Text = "Capturing selection…";
            var result = await _capture.CaptureSelectedTextAsync();

            if (result.Outcome == CaptureOutcome.Captured)
            {
                var text = result.Text!;
                TxtCaptured.Text = text;

                // Step 5: parse once — the parser is pure, and the VS Code detector needs the
                // parsed error (its file:line helps resolve which file is open).
                var parsed = ErrorParser.Parse(text);

                // Step 6: recent Event Viewer context (last 30 min, Application + System,
                // Error/Warning). Read on a background thread; the service never throws and
                // degrades to "no entries" if a log is inaccessible.
                TxtStatus.Text = "Building prompt (reading recent event log entries)…";
                var events = await Task.Run(EventLogService.GetRecentEvents);

                // Step 7: the file open in VS Code, if any. Also background work (window
                // enumeration, workspace lookup, file read); never throws, degrades to a note.
                TxtStatus.Text = "Building prompt (looking for the VS Code window)…";
                var codeContext = await Task.Run(() => VsCodeService.GetActiveCodeContext(parsed));

                // Step 8: basic system info (secret-free). Background work; degrades per item.
                TxtStatus.Text = "Building prompt (collecting system info)…";
                var systemInfo = await Task.Run(SystemInfoService.Collect);

                // Step 5: build the structured prompt. The truncation limits come from settings
                // (MaxLogChars for text, MaxCodeChars for code); the logic is pure Core code.
                var settings = SettingsService.Instance.Current;
                var codeSection = CodeContextFormatter.FormatSection(codeContext, settings.MaxCodeChars);
                var systemSection = SystemInfoFormatter.FormatSection(systemInfo, settings.MaxLogChars);
                var built = PromptBuilder.Build(parsed, settings.MaxLogChars, events, codeSection, systemSection);
                TxtPrompt.Text = built.Prompt;
                BtnCopy.IsEnabled = true;
                BtnAskAi.IsEnabled = true;
                MainTabs.SelectedIndex = 0; // surface the Prompt tab

                var status = $"Captured {text.Length} characters. ";
                status += built.EventCount > 0
                    ? $"{built.EventCount} recent event(s) included."
                    : "No recent Error/Warning events found.";
                status += " " + DescribeCodeContext(codeContext);
                if (built.WasTruncated)
                {
                    status += $" Error text truncated to {built.IncludedLength} chars.";
                }

                if (built.EventsWasTruncated)
                {
                    status += " Events section truncated (see note in prompt).";
                }

                if (built.CodeWasTruncated)
                {
                    status += " Code section truncated (see note in prompt).";
                }

                if (built.SystemInfoWasTruncated)
                {
                    status += " System info truncated (see note in prompt).";
                }

                status += " Prompt ready — copy it below.";
                TxtStatus.Text = status;
            }
            else
            {
                TxtStatus.Text = "No text was copied. Select some text, then press Ctrl+Shift+D.";
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Capture failed.", ex);
            TxtStatus.Text = "Capture failed (see log).";
        }
        finally
        {
            _isCapturing = false;
        }

        if (wasHidden)
        {
            ShowFromTray();
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        // The copy-to-clipboard path is the no-LLM fallback: it must work with the server off.
        var prompt = TxtPrompt.Text;
        if (string.IsNullOrEmpty(prompt))
        {
            return;
        }

        try
        {
            Clipboard.SetText(prompt);
            TxtStatus.Text = "Prompt copied to clipboard.";
            AppLogger.Info($"Prompt copied to clipboard ({prompt.Length} characters).");
        }
        catch (Exception ex)
        {
            // Clipboard can be transiently locked by another process.
            AppLogger.Error("Clipboard copy failed.", ex);
            TxtStatus.Text = "Could not copy to clipboard (see log).";
        }
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow { Owner = this };
        win.ShowDialog();
    }

    private void OnAskAiClick(object sender, RoutedEventArgs e)
    {
        // Step 9: send the built prompt to the local llama.cpp server and show the streamed
        // answer. The copy-to-clipboard button remains the no-server fallback either way.
        var prompt = TxtPrompt.Text;
        if (string.IsNullOrEmpty(prompt))
        {
            TxtStatus.Text = "Nothing to ask yet — capture an error first (Ctrl+Shift+D).";
            return;
        }

        var win = new ChatWindow(prompt) { Owner = this };
        win.Show();
    }

    private void OnHistoryClick(object sender, RoutedEventArgs e)
    {
        // Step 10: browse, reopen or delete saved chat sessions (SQLite history).
        var win = new HistoryWindow { Owner = this };
        win.Show();
    }

    /// <summary>One-line summary of what step 7 found, for the status bar.</summary>
    private static string DescribeCodeContext(CodeContext context)
    {
        if (!context.VsCodeWindowFound)
        {
            return "No VS Code window open.";
        }

        if (context.FileName is null)
        {
            return "VS Code open, no file editor active.";
        }

        if (context.FilePath is null)
        {
            return $"VS Code open on {context.FileName} (path unresolved).";
        }

        if (context.ReadError is not null)
        {
            return $"VS Code open on {context.FileName} (unreadable: {context.ReadError}).";
        }

        return $"VS Code file included: {context.FileName}";
    }
}