using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using DebugContextBuilder.Core;

namespace DebugContextBuilder.Services;

/// <summary>
/// Captures the currently selected text from the foreground app:
/// snapshot the clipboard, clear it, inject Ctrl+C via SendInput, poll for the
/// copied text, then restore the original clipboard.
///
/// All clipboard access happens on the UI (STA) thread. The polling loop uses
/// <c>await Task.Delay</c> so the UI stays responsive and continuations resume on
/// the UI thread. Clearing the clipboard first means any text that appears is
/// guaranteed to be freshly copied (no stale-content false positives).
/// </summary>
public sealed class ClipboardCaptureService
{
    private const int PollIntervalMs = 60;
    private const int MaxPollMs = 1500;

    private bool _isCapturing;

    public async Task<CaptureResult> CaptureSelectedTextAsync(CancellationToken cancellationToken = default)
    {
        if (_isCapturing)
        {
            AppLogger.Warn("Capture already in progress; ignoring duplicate request.");
            return CaptureResult.NoText();
        }

        _isCapturing = true;
        var snapshot = TakeSnapshot();
        try
        {
            TryClearClipboard();
            SendCtrlC();

            string? polled = null;
            var elapsed = 0;
            while (elapsed < MaxPollMs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(PollIntervalMs, cancellationToken);
                elapsed += PollIntervalMs;
                polled = TryGetText();
                if (CaptureDetector.HasContent(polled))
                {
                    break;
                }
            }

            var result = CaptureDetector.DetermineResult(polled);
            AppLogger.Info(result.Outcome == CaptureOutcome.Captured
                ? $"Captured {result.Text!.Length} characters from the clipboard."
                : "Capture found no new text on the clipboard.");
            return result;
        }
        finally
        {
            Restore(snapshot);
            _isCapturing = false;
        }
    }

    private sealed record ClipboardSnapshot(string? Text, BitmapSource? Image);

    private static ClipboardSnapshot TakeSnapshot()
    {
        string? text = null;
        BitmapSource? image = null;

        try
        {
            if (Clipboard.ContainsImage())
            {
                image = Clipboard.GetImage();
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("Could not snapshot clipboard image: " + ex.Message);
        }

        try
        {
            if (Clipboard.ContainsText())
            {
                text = Clipboard.GetText();
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("Could not snapshot clipboard text: " + ex.Message);
        }

        return new ClipboardSnapshot(text, image);
    }

    private static void TryClearClipboard()
    {
        try
        {
            Clipboard.Clear();
        }
        catch (Exception ex)
        {
            // Without a clear, polling could read stale content. Let the caller know.
            AppLogger.Error("Clipboard.Clear failed; capture may be unreliable.", ex);
            throw;
        }
    }

    private static string? TryGetText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : null;
        }
        catch
        {
            // The clipboard may be briefly locked by another app; treat as "not yet".
            return null;
        }
    }

    private static void Restore(ClipboardSnapshot snapshot)
    {
        try
        {
            if (snapshot.Text is not null)
            {
                Clipboard.SetText(snapshot.Text);
            }
            else if (snapshot.Image is not null)
            {
                Clipboard.SetImage(snapshot.Image);
            }
            else
            {
                Clipboard.Clear();
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Clipboard restore failed.", ex);
        }
    }

    private static void SendCtrlC()
    {
        var inputs = new[]
        {
            NativeMethods.Key(NativeMethods.VK_CONTROL, keyUp: false),
            NativeMethods.Key(NativeMethods.VK_C, keyUp: false),
            NativeMethods.Key(NativeMethods.VK_C, keyUp: true),
            NativeMethods.Key(NativeMethods.VK_CONTROL, keyUp: true),
        };

        uint sent = NativeMethods.SendInput((uint)inputs.Length, inputs, NativeMethods.InputSize);
        if (sent != inputs.Length)
        {
            var err = Marshal.GetLastWin32Error();
            AppLogger.Error($"SendInput sent {sent}/{inputs.Length} events (Win32Error={err}).");
        }
    }
}