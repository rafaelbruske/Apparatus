using Apparatus.Core.Capture;
using Apparatus.Core.Notch;

namespace Apparatus.Core.Tests;

public class NotchTriggerTests
{
    // A 1920x1080 screen: the zone is the 320 px strip at the middle of the top, 3 px tall; the open panel is 640x200.
    private static readonly RectD Screen = new(0, 0, 1920, 1080);
    private static readonly RectD Zone = NotchDock.Zone(Screen, NotchEdge.Top, 320, 3);
    private static readonly RectD Panel = NotchDock.Panel(Screen, Screen, NotchEdge.Top, 640, 200, forgive: 12);

    private static NotchAction Tick(NotchTrigger t, double x, double y, long ms, bool down = false, bool away = false) =>
        t.Tick(x, y, down, away, Zone, Panel, ms);

    [Fact]
    public void Zone_IsCenteredOnTheTopEdge()
    {
        Assert.Equal(new RectD(800, 0, 320, 3), Zone);
        Assert.Equal(new RectD(1920 / 2 - 320, 0, 640, 200), NotchDock.Panel(Screen, Screen, NotchEdge.Top, 640, 200));
    }

    [Fact]
    public void Zone_KeepsInsideAScreenNarrowerThanAsked()
    {
        var small = NotchDock.Zone(new RectD(0, 0, 200, 100), NotchEdge.Top, 500, 3);
        Assert.Equal(new RectD(0, 0, 200, 3), small);
    }

    [Fact]
    public void Opens_OnlyAfterThePointerRestedForTheWholeDelay()
    {
        var t = new NotchTrigger(openDelayMs: 500);

        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 1000));
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 1300));
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 1499));
        Assert.Equal(NotchAction.Open, Tick(t, 960, 0, 1500));
        Assert.True(t.IsOpen);
    }

    [Fact]
    public void LeavingTheZoneBeforeTheDelay_StartsTheCountOver()
    {
        var t = new NotchTrigger(openDelayMs: 500);

        Tick(t, 960, 0, 1000);
        Assert.Equal(NotchAction.None, Tick(t, 960, 40, 1300));     // left the strip
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 1400));      // came back: counting from here
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 1800));      // would have opened if the first rest still counted
        Assert.Equal(NotchAction.Open, Tick(t, 960, 0, 1900));
    }

    [Theory]
    [InlineData(700, 0)]      // left of the strip
    [InlineData(1200, 0)]     // right of the strip
    [InlineData(960, 3)]      // just under it
    [InlineData(960, 50)]
    public void NeverOpens_OutsideTheZone(double x, double y)
    {
        var t = new NotchTrigger(openDelayMs: 100);
        for (long ms = 0; ms < 3000; ms += 100) Assert.Equal(NotchAction.None, Tick(t, x, y, ms));
        Assert.False(t.IsOpen);
    }

    [Fact]
    public void NeverOpens_WithTheButtonHeld_ForExampleWhileDraggingAWindow()
    {
        var t = new NotchTrigger(openDelayMs: 100);
        for (long ms = 0; ms < 3000; ms += 100) Assert.Equal(NotchAction.None, Tick(t, 960, 0, ms, down: true));
    }

    [Fact]
    public void AClickInTheZone_MeansTheNotchWaitsForThePointerToLeave()
    {
        var t = new NotchTrigger(openDelayMs: 300);

        Tick(t, 960, 0, 1000, down: true);                          // a click on a tab at the very top
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 1100));      // button released, pointer still there
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 5000));      // however long it stays
        Tick(t, 960, 400, 5100);                                    // leaves
        Tick(t, 960, 0, 5200);                                      // returns
        Assert.Equal(NotchAction.Open, Tick(t, 960, 0, 5500));
    }

    [Fact]
    public void NeverOpens_WhileAGameOrAPresentationHasTheScreen()
    {
        var t = new NotchTrigger(openDelayMs: 100);
        for (long ms = 0; ms < 3000; ms += 100) Assert.Equal(NotchAction.None, Tick(t, 960, 0, ms, away: true));

        // Once it ends, the rest starts counting from there.
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 3000));
        Assert.Equal(NotchAction.Open, Tick(t, 960, 0, 3100));
    }

    [Fact]
    public void StaysOpen_WhileThePointerIsOverThePanel()
    {
        var t = Opened();
        for (long ms = 2000; ms < 20000; ms += 250) Assert.Equal(NotchAction.None, Tick(t, 960, 150, ms));
        Assert.True(t.IsOpen);
    }

    [Fact]
    public void ForgivesAFewPixelsAroundThePanel()
    {
        var t = Opened();
        // The panel is 640 wide at x 640..1280; 6 px past its side is inside the margin.
        for (long ms = 2000; ms < 5000; ms += 250) Assert.Equal(NotchAction.None, Tick(t, 1286, 100, ms));
        Assert.True(t.IsOpen);
    }

    [Fact]
    public void Closes_OnlyAfterThePointerStayedOutForTheCloseDelay()
    {
        var t = Opened(closeDelayMs: 350);

        Assert.Equal(NotchAction.None, Tick(t, 960, 600, 2000));
        Assert.Equal(NotchAction.None, Tick(t, 960, 600, 2300));
        Assert.Equal(NotchAction.Close, Tick(t, 960, 600, 2350));
        Assert.False(t.IsOpen);
    }

    [Fact]
    public void ComingBackIntoThePanel_CancelsTheClose()
    {
        var t = Opened(closeDelayMs: 350);

        Tick(t, 960, 600, 2000);
        Assert.Equal(NotchAction.None, Tick(t, 960, 100, 2200));    // back in
        Assert.Equal(NotchAction.None, Tick(t, 960, 600, 2300));    // out again: counting from 2300
        Assert.Equal(NotchAction.None, Tick(t, 960, 600, 2600));
        Assert.Equal(NotchAction.Close, Tick(t, 960, 600, 2650));
    }

    [Fact]
    public void AGameStartingWhileOpen_ClosesAtOnce()
    {
        var t = Opened();
        Assert.Equal(NotchAction.Close, Tick(t, 960, 100, 2000, away: true));
        Assert.False(t.IsOpen);
    }

    [Fact]
    public void AfterClosing_ThePointerHasToLeaveTheZoneBeforeItOpensAgain()
    {
        var t = Opened(closeDelayMs: 100);
        Tick(t, 960, 600, 2000);
        Assert.Equal(NotchAction.Close, Tick(t, 960, 600, 2100));

        // The pointer goes straight back to the top and rests there: no new opening.
        for (long ms = 2200; ms < 6000; ms += 100) Assert.Equal(NotchAction.None, Tick(t, 960, 0, ms));

        Tick(t, 960, 300, 6100);                                    // leaves the strip
        Tick(t, 960, 0, 6200);
        Assert.Equal(NotchAction.Open, Tick(t, 960, 0, 6700));
    }

    [Fact]
    public void Reset_ClosesWithoutAnAction_AndWaitsForThePointerToLeave()
    {
        var t = Opened();

        t.Reset(pointerInZone: true);

        Assert.False(t.IsOpen);
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 9000));
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 19000));
    }

    [Fact]
    public void MarkOpen_LetsACommandOpenThePanel_ThenItClosesLikeAnyOther()
    {
        var t = new NotchTrigger(closeDelayMs: 200);
        t.MarkOpen();

        Assert.True(t.IsOpen);
        Tick(t, 100, 900, 1000);
        Assert.Equal(NotchAction.Close, Tick(t, 100, 900, 1200));
    }

    [Fact]
    public void ADelayChange_AppliesToTheNextCount()
    {
        var t = new NotchTrigger(openDelayMs: 500);
        t.OpenDelayMs = 100;

        Tick(t, 960, 0, 1000);
        Assert.Equal(NotchAction.Open, Tick(t, 960, 0, 1100));
    }

    private static NotchTrigger Opened(int closeDelayMs = 350)
    {
        var t = new NotchTrigger(openDelayMs: 100, closeDelayMs: closeDelayMs);
        Tick(t, 960, 0, 0);
        Assert.Equal(NotchAction.Open, Tick(t, 960, 0, 100));
        return t;
    }
}

public class NotchScreensTests
{
    private static readonly RectD Main = new(0, 0, 1920, 1080);

    // The strip from 800 to 1120 on the top edge of the main screen.
    private static bool Top(params RectD[] screens) => NotchDock.HasEdge(screens[0], screens, NotchEdge.Top, new RectD(800, 0, 320, 3));

    [Fact]
    public void ALoneScreen_HasATopEdge() => Assert.True(Top(Main));

    [Fact]
    public void AScreenRightAboveTheStrip_TakesTheEdgeAway()
    {
        var above = new RectD(0, -1080, 1920, 1080);
        Assert.False(Top(Main, above));
    }

    [Fact]
    public void AScreenAboveButNotOverTheStrip_LeavesTheEdge()
    {
        var aboveLeft = new RectD(-1000, -1080, 1200, 1080);   // ends at x = 200, the strip starts at 800
        Assert.True(Top(Main, aboveLeft));
    }

    [Fact]
    public void AScreenBesideOrBelow_DoesNotMatter()
    {
        Assert.True(Top(Main, new RectD(1920, 0, 1920, 1080), new RectD(0, 1080, 1920, 1080)));
    }

    [Theory]
    [InlineData(Apparatus.Core.Start.UserNotificationState.AcceptsNotifications, false)]
    [InlineData(Apparatus.Core.Start.UserNotificationState.Busy, true)]
    [InlineData(Apparatus.Core.Start.UserNotificationState.RunningD3dFullScreen, true)]
    [InlineData(Apparatus.Core.Start.UserNotificationState.PresentationMode, true)]
    public void StepsAsideForFullScreenPrograms(Apparatus.Core.Start.UserNotificationState state, bool away) =>
        Assert.Equal(away, NotchScreens.SomethingFullScreen(state));

    private const Apparatus.Core.Start.UserNotificationState Busy = Apparatus.Core.Start.UserNotificationState.Busy;
    private static readonly RectD Second = new(1920, 0, 1920, 1080);
    private static readonly RectD[] Both = { Main, Second };

    private static bool Away(RectD screen, params DesktopWindow[] windows) => NotchScreens.StepAside(Busy, screen, Both, windows);

    private static DesktopWindow FullScreen(RectD screen) => new(screen, Caption: false);

    [Fact]
    public void FullScreenOnOneMonitor_LeavesTheOtherItsNotch()
    {
        // What was reported: a borderless maximized program on the first screen, an ordinary maximized one on the second.
        var program = new DesktopWindow(Main, Caption: false, Maximized: true);
        var browser = new DesktopWindow(Second, Caption: true, Maximized: true);

        Assert.True(Away(Main, browser, program));
        Assert.False(Away(Second, browser, program));
        Assert.False(Away(Second, program));   // nothing on the second
    }

    [Fact]
    public void FullScreen_StillCounts_UnderThingsThatFloat()
    {
        var overlay = new DesktopWindow(new RectD(100, 100, 300, 200), Floating: true);
        var dialog = new DesktopWindow(new RectD(600, 400, 500, 300), Floating: true);

        Assert.True(Away(Main, overlay, dialog, FullScreen(Main)));
    }

    [Fact]
    public void FullScreen_BehindAnOrdinaryWindow_DoesNotCount()
    {
        var front = new DesktopWindow(new RectD(2100, 100, 800, 600));

        Assert.False(Away(Second, front, FullScreen(Second), FullScreen(Main)));
    }

    [Fact]
    public void FullScreen_NowhereToBeSeen_KeepsTheNotchAwayEverywhere()
    {
        var maximized = new DesktopWindow(Main, Caption: true, Maximized: true);

        Assert.True(Away(Main, maximized));
        Assert.True(Away(Second));
    }

    [Fact]
    public void Presentation_IsForEveryScreen_AndAnOrdinaryStateForNone()
    {
        Assert.True(NotchScreens.StepAside(Apparatus.Core.Start.UserNotificationState.PresentationMode, Second, Both, new[] { FullScreen(Main) }));
        Assert.False(NotchScreens.StepAside(Apparatus.Core.Start.UserNotificationState.AcceptsNotifications, Main, Both, new[] { FullScreen(Main) }));
    }
}

public class NotchFormatTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1536, "1,5 KB")]
    [InlineData(5L * 1024 * 1024 * 1024, "5 GB")]
    [InlineData(250L * 1024 * 1024 * 1024, "250 GB")]
    [InlineData(1_500_000_000_000L, "1,4 TB")]
    public void Bytes(long given, string expected) => Assert.Equal(expected, NotchFormat.Bytes(given));

    [Fact]
    public void OneLine_JoinsLinesAndCuts()
    {
        Assert.Equal("a b c", NotchFormat.OneLine("  a\r\n\tb   c \n", 40));
        Assert.Equal("abcd…", NotchFormat.OneLine("abcdefghij", 5));
        Assert.Equal("abcde", NotchFormat.OneLine("abcde", 5));
        Assert.Equal("", NotchFormat.OneLine(" \n ", 5));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(187, "3:07")]
    [InlineData(3725, "1:02:05")]
    public void Position(int seconds, string expected) => Assert.Equal(expected, NotchFormat.Position(TimeSpan.FromSeconds(seconds)));
}
