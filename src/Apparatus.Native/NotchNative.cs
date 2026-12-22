using System.Runtime.InteropServices;
using Apparatus.Core.Capture;
using Apparatus.Core.Notch;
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
    /// Lets the panel take the focus, so that the user can type in it: a window that never activates gets no keys. Returns the window that
    /// had the focus, to hand it back with <see cref="EndTyping"/>. Call it from a click on the panel, or Windows refuses the focus.
    /// </summary>
    public static nint BeginTyping(nint hwnd)
    {
        var window = new HWND(hwnd);
        nint previous = PInvoke.GetForegroundWindow();
        nint style = PInvoke.GetWindowLongPtr(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        PInvoke.SetWindowLongPtr(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style & ~WsExNoActivate);
        PInvoke.SetForegroundWindow(window);
        return previous;
    }

    /// <summary>Back to never taking the focus. <paramref name="giveFocusTo"/> gets it, if the panel still has it (0 to leave it where it is).</summary>
    public static void EndTyping(nint hwnd, nint giveFocusTo)
    {
        var window = new HWND(hwnd);
        nint style = PInvoke.GetWindowLongPtr(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        PInvoke.SetWindowLongPtr(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style | WsExNoActivate);
        if (giveFocusTo != 0 && PInvoke.GetForegroundWindow() == window) PInvoke.SetForegroundWindow(new HWND(giveFocusTo));
    }

    /// <summary>
    /// Gives the window rounded corners on the side away from the screen's edge. The corners on the edge are left square on purpose: the
    /// rectangle goes past the window there, so they are never seen. Windows has no soft-edged window shape, so the curve is not
    /// anti-aliased; the cost of this is a slightly stepped edge.
    /// </summary>
    public static void SetRevealRegion(nint hwnd, int widthPx, int heightPx, int radiusPx, NotchEdge edge)
    {
        if (widthPx <= 0 || heightPx <= 0) return;
        int diameter = Math.Max(2, radiusPx * 2), past = radiusPx + 1;
        int left = edge == NotchEdge.Left ? -past : 0, top = edge == NotchEdge.Top ? -past : 0;
        int right = widthPx + 1 + (edge == NotchEdge.Right ? past : 0), bottom = heightPx + 1 + (edge == NotchEdge.Bottom ? past : 0);
        // After a successful call Windows owns the region and frees it.
        var region = PInvoke.CreateRoundRectRgn(left, top, right, bottom, diameter, diameter);
        PInvoke.SetWindowRgn(new HWND(hwnd), region, true);
    }

    // ------------------------------------------------------------------------ what covers the desktop

    private const nint WsExTransparent = 0x20, WsExTopmost = 0x8, WsCaption = 0x00C00000, WsMaximize = 0x01000000;
    private const uint GwOwner = 4;
    private const int DwmwaExtendedFrameBounds = 9, DwmwaCloaked = 14;

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left, Top, Right, Bottom;
    }

    private delegate bool EnumWindow(nint hwnd, nint data);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindow callback, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetStyle(nint hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd, char[] name, int length);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Bounds rect);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out Bounds value, int size);

    /// <summary>
    /// The windows of programs on screen, front to back, in device pixels: visible, not minimized and not hidden away by the system. The
    /// desktop itself and the taskbar do not count, nor do see-through overlays that let clicks pass, nor <paramref name="except"/>.
    /// </summary>
    public static IReadOnlyList<DesktopWindow> WindowsOverDesktop(nint except)
    {
        var found = new List<DesktopWindow>();
        var name = new char[64];
        EnumWindows((hwnd, _) =>
        {
            if (hwnd == except || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
            nint extended = GetStyle(hwnd, -20);
            if ((extended & WsExTransparent) != 0) return true;
            if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            string kind = new(name, 0, GetClassNameW(hwnd, name, name.Length));
            if (kind is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            // The frame as it is seen: the window's own rectangle includes an invisible border that reaches into the next screen.
            if (DwmGetWindowAttribute(hwnd, DwmwaExtendedFrameBounds, out Bounds b, Marshal.SizeOf<Bounds>()) != 0 && !GetWindowRect(hwnd, out b)) return true;
            if (b.Right <= b.Left || b.Bottom <= b.Top) return true;
            nint style = GetStyle(hwnd, -16);
            found.Add(new DesktopWindow(new RectD(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top),
                Caption: (style & WsCaption) == WsCaption, Maximized: (style & WsMaximize) != 0,
                Floating: (extended & (WsExTopmost | WsExToolWindow)) != 0 || GetWindow(hwnd, GwOwner) != 0));
            return true;
        }, 0);
        return found;
    }

    /// <summary>Shows the whole window again.</summary>
    public static void ClearRegion(nint hwnd) => PInvoke.SetWindowRgn(new HWND(hwnd), HRGN.Null, true);
}
