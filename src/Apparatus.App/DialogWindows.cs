using Apparatus.Core;
using Apparatus.Native;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;

namespace Apparatus.App;

/// <summary>What the smaller windows (first setup, one module's settings) share: icon, title bar, size and place.</summary>
internal static class DialogWindows
{
    public const double TitleBarHeight = 40;

    public static nint Prepare(Window window, UIElement titleBar, double widthDip, double heightDip)
    {
        nint hwnd = WindowNative.GetWindowHandle(window);
        var app = window.AppWindow;
        app.SetIcon(AppPaths.AssetPath("apparatus.ico"));

        // The title bar is part of the window, as in the settings window: the system one does not follow the theme.
        window.ExtendsContentIntoTitleBar = true;
        window.SetTitleBar(titleBar);
        var clear = Windows.UI.Color.FromArgb(0, 0, 0, 0);
        app.TitleBar.ButtonBackgroundColor = clear;
        app.TitleBar.ButtonInactiveBackgroundColor = clear;

        var (cx, cy) = WindowHelpers.CursorPosition();
        var area = DisplayArea.GetFromPoint(new PointInt32(cx, cy), DisplayAreaFallback.Nearest).WorkArea;
        app.Move(new PointInt32(area.X + 40, area.Y + 40));   // so the window takes that monitor's DPI before it is sized
        double scale = WindowHelpers.GetScale(hwnd);
        int width = Math.Min((int)(widthDip * scale), area.Width - 40);
        int height = Math.Min((int)(heightDip * scale), area.Height - 40);
        app.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        return hwnd;
    }

    public static void Show(Window window)
    {
        window.AppWindow.Show();
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        window.Activate();
        WindowHelpers.BringToForeground(WindowNative.GetWindowHandle(window));
    }

    public static void Minimize(Window? window)
    {
        if (window?.AppWindow.Presenter is OverlappedPresenter p) p.Minimize();
    }
}
