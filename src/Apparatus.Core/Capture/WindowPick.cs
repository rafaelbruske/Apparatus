namespace Apparatus.Core.Capture;

/// <summary>A window on screen when the capture started: its visible frame, in physical pixels of the virtual desktop.</summary>
/// <param name="Frame">What the user sees of it, without the invisible resize borders.</param>
/// <param name="ClickThrough">The mouse goes through it, as through the overlays of graphics cards and screen recorders.</param>
/// <param name="Invisible">Fully transparent.</param>
public sealed record ScreenWindow(RectD Frame, bool ClickThrough = false, bool Invisible = false);

/// <summary>Which window the pointer is on, so the capture can take it whole with one click.</summary>
public static class WindowPick
{
    // Smaller than this is not something anyone means to capture: programs keep tiny helper windows around.
    private const double MinSize = 16;

    /// <summary>
    /// The area of the front-most window under the point, as far as it lies on the monitor. The point and the result are in the
    /// DIPs of that monitor's overlay. Empty when there is no window there.
    /// </summary>
    /// <param name="windows">Front to back, as Windows lists them.</param>
    public static RectD Under(IEnumerable<ScreenWindow> windows, MonitorInfoData monitor, double x, double y)
    {
        var screen = monitor.Bounds;
        double px = screen.X + x * monitor.Scale, py = screen.Y + y * monitor.Scale;
        foreach (var window in windows)
        {
            var frame = window.Frame;
            if (window.ClickThrough || window.Invisible || frame.Width < MinSize || frame.Height < MinSize) continue;
            // The right and bottom edges are outside: the next monitor starts there.
            if (px < frame.X || px >= frame.Right || py < frame.Y || py >= frame.Bottom) continue;

            var seen = frame.ClampTo(screen);
            if (seen.IsEmpty) continue;
            return new RectD((seen.X - screen.X) / monitor.Scale, (seen.Y - screen.Y) / monitor.Scale,
                seen.Width / monitor.Scale, seen.Height / monitor.Scale);
        }
        return default;
    }
}
