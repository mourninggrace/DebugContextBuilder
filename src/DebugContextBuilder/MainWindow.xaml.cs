using System.Windows;
using System.Windows.Interop;
using DebugContextBuilder.Core;
using DebugContextBuilder.Services;

namespace DebugContextBuilder;

/// <summary>
/// Interaction logic for MainWindow.xaml.
/// Owns the global hotkey (Ctrl+Shift+D) and the clipboard capture flow, and shows
/// the captured text plus a status line.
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

    private async void OnHotkeyPressed()
    {
        AppLogger.Info("Hotkey Ctrl+Shift+D pressed.");
        if (_isCapturing)
        {
            return;
        }

        _isCapturing = true;
        try
        {
            TxtStatus.Text = "Capturing selection…";
            var result = await _capture.CaptureSelectedTextAsync();

            if (result.Outcome == CaptureOutcome.Captured)
            {
                TxtCaptured.Text = result.Text;
                TxtStatus.Text = $"Captured {result.Text!.Length} characters.";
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
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow { Owner = this };
        win.ShowDialog();
    }
}