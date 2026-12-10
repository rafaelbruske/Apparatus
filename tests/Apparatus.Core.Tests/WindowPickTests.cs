using Apparatus.Core.Capture;

namespace Apparatus.Core.Tests;

public sealed class WindowPickTests
{
    private static readonly MonitorInfoData Main = new(0, new RectD(0, 0, 1920, 1080), 1.0, true);

    private static ScreenWindow Window(double x, double y, double width, double height) => new(new RectD(x, y, width, height));

    [Fact]
    public void TheFrontMostWindowUnderThePointWins()
    {
        var windows = new[] { Window(100, 100, 400, 300), Window(0, 0, 1920, 1080) };

        Assert.Equal(new RectD(100, 100, 400, 300), WindowPick.Under(windows, Main, 200, 200));
        Assert.Equal(new RectD(0, 0, 1920, 1080), WindowPick.Under(windows, Main, 900, 900));   // the desktop, behind it
    }

    [Fact]
    public void WindowsTheUserCannotSee_AreLookedThrough()
    {
        var frame = new RectD(0, 0, 1920, 1080);
        var windows = new[]
        {
            new ScreenWindow(frame, ClickThrough: true),
            new ScreenWindow(frame, Invisible: true),
            Window(495, 495, 10, 10),
            Window(100, 100, 800, 600),
        };

        Assert.Equal(new RectD(100, 100, 800, 600), WindowPick.Under(windows, Main, 500, 500));
    }

    [Fact]
    public void NoWindowThere_GivesNothing() =>
        Assert.True(WindowPick.Under(new[] { Window(100, 100, 200, 200) }, Main, 800, 800).IsEmpty);

    [Fact]
    public void OnlyThePartOnTheMonitorIsTaken()
    {
        var second = new MonitorInfoData(1, new RectD(1920, 0, 1920, 1080), 1.0, false);
        var across = new[] { Window(1700, 100, 500, 300) };

        Assert.Equal(new RectD(1700, 100, 220, 300), WindowPick.Under(across, Main, 1800, 200));
        Assert.Equal(new RectD(0, 100, 280, 300), WindowPick.Under(across, second, 50, 200));
    }

    [Fact]
    public void PositionsAreConvertedToTheScaleOfTheMonitor()
    {
        // A monitor on the left of the main one, at 150%: the overlay works in DIPs from its own corner.
        var left = new MonitorInfoData(1, new RectD(-2880, 0, 2880, 1620), 1.5, false);

        Assert.Equal(new RectD(100, 200, 400, 300), WindowPick.Under(new[] { Window(-2730, 300, 600, 450) }, left, 150, 250));
    }

    [Fact]
    public void TheRightEdgeBelongsToTheNextMonitor()
    {
        var windows = new[] { Window(0, 0, 1920, 1080), Window(1920, 0, 1920, 1080) };
        var second = new MonitorInfoData(1, new RectD(1920, 0, 1920, 1080), 1.0, false);

        Assert.Equal(new RectD(0, 0, 1920, 1080), WindowPick.Under(windows, second, 0, 500));
    }
}
