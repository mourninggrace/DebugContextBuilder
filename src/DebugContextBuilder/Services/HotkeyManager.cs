using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DebugContextBuilder.Services;

/// <summary>
/// Registers a global hotkey (Ctrl+Shift+D) against a window handle and raises
/// <see cref="HotkeyPressed"/> when it fires. Must be attached from the UI thread
/// (it hooks the window's WndProc). Call <see cref="Detach"/> on window close.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    // Arbitrary, unlikely-to-collide hotkey identifier.
    private const int HotkeyId = 0x4442;

    private IntPtr _hwnd;
    private HwndSource? _hookSource;
    private bool _registered;

    /// <summary>Raised on the UI thread when the hotkey is pressed.</summary>
    public event Action? HotkeyPressed;

    public bool IsRegistered => _registered;

    /// <summary>
    /// Attaches to an existing window handle and registers the hotkey.
    /// Returns true if registration succeeded.
    /// </summary>
    public bool Attach(IntPtr hwnd)
    {
        if (_registered)
        {
            return true;
        }

        _hwnd = hwnd;
        _hookSource = HwndSource.FromHwnd(hwnd);
        if (_hookSource is null)
        {
            AppLogger.Error("Hotkey attach failed: no HwndSource for the given handle.");
            return false;
        }

        _hookSource.AddHook(WndProc);

        _registered = NativeMethods.RegisterHotKey(
            hwnd,
            HotkeyId,
            NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
            NativeMethods.VK_D);

        if (_registered)
        {
            AppLogger.Info("Hotkey Ctrl+Shift+D registered.");
        }
        else
        {
            var err = Marshal.GetLastWin32Error();
            AppLogger.Error($"Failed to register hotkey Ctrl+Shift+D (Win32Error={err}). " +
                            "Another application may already own it.");
        }

        return _registered;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            HotkeyPressed?.Invoke();
        }

        return IntPtr.Zero;
    }

    public void Detach()
    {
        if (!_registered)
        {
            return;
        }

        NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
        _hookSource?.RemoveHook(WndProc);
        _hookSource = null;
        _registered = false;
        AppLogger.Info("Hotkey Ctrl+Shift+D unregistered.");
    }

    public void Dispose() => Detach();
}