namespace Apparatus.Core.Search;

/// <summary>Where the launcher goes, top to bottom, so that its footer never leaves the screen. All values in screen pixels.</summary>
/// <param name="Top">The top of the window.</param>
/// <param name="MaxHeight">How tall it may grow from there; anything longer scrolls inside it.</param>
public readonly record struct LauncherPlacement(int Top, int MaxHeight)
{
    /// <summary>
    /// The launcher opens a fraction of the way down the work area and grows downwards. On a small or highly scaled screen that leaves
    /// too little room, so it starts higher: far enough up for its tallest form to fit, which also keeps the search box still while
    /// results come and go. When even the whole work area is not enough, it takes all of it.
    /// </summary>
    /// <param name="areaTop">Top of the monitor's work area (the screen without the taskbar).</param>
    /// <param name="tallest">The height the window can reach while it is open.</param>
    /// <param name="margin">Room wanted above and below; less is accepted when the window barely fits.</param>
    /// <param name="preferredRatio">Where it opens when there is room: 0.16 is 16% of the way down.</param>
    public static LauncherPlacement In(int areaTop, int areaHeight, int tallest, int margin, double preferredRatio)
    {
        if (tallest >= areaHeight) return new LauncherPlacement(areaTop, areaHeight);

        int gap = Math.Clamp(margin, 0, (areaHeight - tallest) / 2);
        int preferred = areaTop + (int)(areaHeight * preferredRatio);
        int top = Math.Max(areaTop + gap, Math.Min(preferred, areaTop + areaHeight - gap - tallest));
        return new LauncherPlacement(top, areaTop + areaHeight - gap - top);
    }
}
