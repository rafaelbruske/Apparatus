using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Apparatus.Native;

/// <summary>What the notch needs from Windows: the pointer's button, a monitor's scale, a window that does not take the focus, and the clip that reveals it.</summary>
public static class NotchNative
{
    private const nint WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;

    /// <summary>The primary mouse button is held (a drag or a click in progress). Follows the "swap buttons" setting.</summary>
    public static bool IsPrimaryButtonDown()
    {
        bool swapped = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_SWAPBUTTON) != 0;
        var key = swapped ? VIRTUAL_KEY.VK_RBUTTON : VIRTUAL_KEY.VK_LBUTTON;
        return (PInvoke.GetAsyncKeyState((int)key) & 0x8000) != 0;
    }

    /// <summary>
    /// A window that is clicked without taking the focus away from the program the user was in, and that has no taskbar button or Alt+Tab
    /// entry. Must be called before the window is shown.
    /// </summary>
    public static void MakeNoActivate(nint hwnd)
    {
        var window = new HWND(hwnd);
        nint style = PInvoke.GetWindowLongPtr(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        PInvoke.SetWindowLongPtr(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style | WsExNoActivate | WsExToolWindow);
    }

    /// <summary>
    /// Shows only the top part of a window, as high as <paramref name="revealedPx"/>, with the bottom corners rounded. The top corners are
    /// left square on purpose: they sit on the screen's edge. Windows has no soft-edged window shape, so the curve is not anti-aliased;
    /// the cost of this is a slightly stepped edge. Growing the reveal frame by frame is what makes the panel come down.
    /// </summary>
    public static void SetRevealRegion(nint hwnd, int widthPx, int revealedPx, int radiusPx)
    {
        if (widthPx <= 0) return;
        int diameter = Math.Max(2, radiusPx * 2);
        // The rectangle starts above the window, so its top corners are outside what is visible.
        var region = PInvoke.CreateRoundRectRgn(0, -radiusPx - 1, widthPx + 1, Math.Max(revealedPx, 1) + 1, diameter, diameter);
        // After a successful call Windows owns the region and frees it.
        PInvoke.SetWindowRgn(new HWND(hwnd), region, true);
    }

    /// <summary>Shows the whole window again.</summary>
    public static void ClearRegion(nint hwnd) => PInvoke.SetWindowRgn(new HWND(hwnd), HRGN.Null, true);
}
