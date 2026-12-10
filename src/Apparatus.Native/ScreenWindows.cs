using System.Runtime.InteropServices;
using Apparatus.Core.Capture;

namespace Apparatus.Native;

/// <summary>The windows on screen, so the capture can offer to take one of them whole.</summary>
public static unsafe class ScreenWindows
{
    private const long WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000;
    private const uint LWA_ALPHA = 0x2;

    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(nint hwnd, out uint colorKey, out byte alpha, out uint flags);

    /// <summary>The ones that are showing, front to back, with their visible frames in physical pixels. Includes the taskbar and the desktop.</summary>
    public static IReadOnlyList<ScreenWindow> List()
    {
        var found = new List<ScreenWindow>();
        Interop.EnumWindows((hwnd, data) =>
        {
            if (!Interop.IsWindowVisible(hwnd) || Interop.IsIconic(hwnd)) return true;
            // "Cloaked" windows count as visible but are not on screen (suspended Store applications, other virtual desktops).
            if (Interop.DwmGetWindowInt(hwnd, Interop.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if (Interop.DwmGetWindowAttribute(hwnd, Interop.DWMWA_EXTENDED_FRAME_BOUNDS, out var f, sizeof(Rect)) != 0 && !Interop.GetWindowRect(hwnd, out f))
                return true;

            long style = Interop.GetWindowLongPtr(hwnd, Interop.GWL_EXSTYLE);
            bool layered = (style & WS_EX_LAYERED) != 0;
            bool invisible = layered && GetLayeredWindowAttributes(hwnd, out _, out byte alpha, out uint flags) && (flags & LWA_ALPHA) != 0 && alpha == 0;
            found.Add(new ScreenWindow(new RectD(f.Left, f.Top, f.Width, f.Height), layered && (style & WS_EX_TRANSPARENT) != 0, invisible));
            return true;
        }, 0);
        return found;
    }
}
