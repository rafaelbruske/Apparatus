using Apparatus.Core.Capture;
using Apparatus.Core.Notch;

namespace Apparatus.Core.Tests;

public class NotchHandleTests
{
    // A 1920x1080 screen at 100 %, the notch on the top: a 320 px strip, a 120x18 handle and a 640x200 panel.
    private static readonly RectD Screen = new(0, 0, 1920, 1080);
    private static readonly RectD Zone = NotchDock.Zone(Screen, NotchEdge.Top, 320, 3);
    private static readonly RectD Panel = NotchDock.Panel(Screen, Screen, NotchEdge.Top, 640, 200, forgive: 12);
    private static readonly RectD Grab = NotchHandleShape.Grab(Screen, NotchEdge.Top, 1);
    private static readonly RectD Keep = NotchHandleShape.Keep(Screen, NotchEdge.Top, Zone, 1);

    private static NotchAction Tick(NotchTrigger t, double x, double y, long ms, bool down = false, bool away = false) =>
        t.Tick(x, y, down, away, Zone, Panel, ms, Grab, Keep);

    private static NotchTrigger WithHandleUp()
    {
        var t = new NotchTrigger(openDelayMs: 500) { UseHandle = true };
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 1000));
        Assert.Equal(NotchAction.ShowHandle, Tick(t, 960, 0, 1500));
        return t;
    }

    [Fact]
    public void TheRestAtTheEdge_OnlyBringsUpTheHandle()
    {
        var t = WithHandleUp();

        Assert.True(t.HandleShown);
        Assert.False(t.IsOpen);
        // The pointer is at the middle of the edge, under the handle: staying there opens nothing, however long.
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 2000));
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 60_000));
        Assert.True(t.HandleShown);
    }

    [Fact]
    public void GoingOntoTheHandle_OpensThePanel()
    {
        var t = WithHandleUp();

        Assert.Equal(NotchAction.None, Tick(t, 960, 10, 2000));
        Assert.Equal(NotchAction.Open, Tick(t, 960, 10, 2000 + NotchTrigger.HandleDwellMs));
        Assert.True(t.IsOpen);
        Assert.False(t.HandleShown);
    }

    [Fact]
    public void OnlyCrossingTheHandle_DoesNotOpen()
    {
        var t = WithHandleUp();

        Tick(t, 960, 10, 2000);
        Tick(t, 960, 40, 2060);                                              // already below it
        Assert.Equal(NotchAction.None, Tick(t, 960, 10, 2400));              // back on it: counting from here
        Assert.Equal(NotchAction.None, Tick(t, 960, 10, 2460));
        Assert.False(t.IsOpen);
    }

    [Fact]
    public void WanderingOff_TakesTheHandleAway_AfterAMoment()
    {
        var t = WithHandleUp();

        Assert.Equal(NotchAction.None, Tick(t, 960, 300, 2000));
        Assert.Equal(NotchAction.None, Tick(t, 960, 300, 2000 + NotchTrigger.HandleLingerMs - 1));
        Assert.Equal(NotchAction.HideHandle, Tick(t, 960, 300, 2000 + NotchTrigger.HandleLingerMs));
        Assert.False(t.HandleShown);
        // A new rest at the edge brings it back.
        Tick(t, 960, 0, 5000);
        Assert.Equal(NotchAction.ShowHandle, Tick(t, 960, 0, 5500));
    }

    [Fact]
    public void AClickNearTheHandle_PutsItAway_UntilThePointerLeavesTheStrip()
    {
        var t = WithHandleUp();

        Assert.Equal(NotchAction.HideHandle, Tick(t, 960, 0, 2000, down: true));
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 2100));
        Assert.Equal(NotchAction.None, Tick(t, 960, 0, 9000));
        Assert.False(t.HandleShown);

        Tick(t, 960, 300, 9100);
        Tick(t, 960, 0, 9200);
        Assert.Equal(NotchAction.ShowHandle, Tick(t, 960, 0, 9700));
    }

    [Fact]
    public void SomethingFullScreen_PutsTheHandleAway()
    {
        var t = WithHandleUp();

        Assert.Equal(NotchAction.HideHandle, Tick(t, 960, 10, 2000, away: true));
        Assert.False(t.HandleShown);
        Assert.False(t.IsOpen);
    }

    [Fact]
    public void SwitchingTheHandleOff_WithItUp_PutsItAway()
    {
        var t = WithHandleUp();
        t.UseHandle = false;

        Assert.Equal(NotchAction.HideHandle, Tick(t, 960, 10, 2000));
        Assert.False(t.HandleShown);
    }

    [Fact]
    public void ResetAndMarkOpen_ForgetTheHandle()
    {
        var t = WithHandleUp();
        t.Reset();
        Assert.False(t.HandleShown);

        t = WithHandleUp();
        t.MarkOpen();
        Assert.False(t.HandleShown);
    }

    [Theory]
    [InlineData(NotchEdge.Top, 900, 0, 120, 18, 960, 0, 960, 10)]
    [InlineData(NotchEdge.Bottom, 900, 1062, 120, 18, 960, 1079, 960, 1070)]
    [InlineData(NotchEdge.Left, 0, 480, 18, 120, 0, 540, 10, 540)]
    [InlineData(NotchEdge.Right, 1902, 480, 18, 120, 1919, 540, 1910, 540)]
    public void OnEveryEdge_TheHandleSitsInTheMiddle_AndTheEdgeItselfDoesNotCount(
        NotchEdge edge, double x, double y, double width, double height, double atEdgeX, double atEdgeY, double onX, double onY)
    {
        Assert.Equal(new RectD(x, y, width, height), NotchHandleShape.Bounds(Screen, edge, 1));
        var grab = NotchHandleShape.Grab(Screen, edge, 1);
        Assert.False(grab.Contains(atEdgeX, atEdgeY));
        Assert.True(grab.Contains(onX, onY));
        var keep = NotchHandleShape.Keep(Screen, edge, NotchDock.Zone(Screen, edge, 320, 3), 1);
        Assert.True(keep.Contains(atEdgeX, atEdgeY));
        Assert.True(keep.Contains(onX, onY));
    }

    [Fact]
    public void TheHandleGrowsWithTheScaleOfTheScreen()
    {
        Assert.Equal(new RectD(870, 0, 180, 27), NotchHandleShape.Bounds(Screen, NotchEdge.Top, 1.5));
    }

    [Theory]
    [InlineData(NotchEdge.Top)]
    [InlineData(NotchEdge.Bottom)]
    [InlineData(NotchEdge.Left)]
    [InlineData(NotchEdge.Right)]
    public void ThePicture_IsSolidAtTheEdge_RoundedAway_AndHasAGrip(NotchEdge edge)
    {
        bool across = edge is NotchEdge.Top or NotchEdge.Bottom;
        int width = across ? 120 : 18, height = across ? 18 : 120;
        var pixels = NotchHandleShape.Render(width, height, edge, 1);
        Assert.Equal(width * height, pixels.Length);

        // u along the edge, v away from it.
        uint At(int u, int v) => edge switch
        {
            NotchEdge.Top => pixels[v * width + u],
            NotchEdge.Bottom => pixels[(height - 1 - v) * width + u],
            NotchEdge.Left => pixels[u * width + v],
            _ => pixels[u * width + (width - 1 - v)],
        };
        Assert.True(At(0, 0) >> 24 > 200);                 // the corner on the edge is square
        Assert.Equal(0u, At(0, 17));                       // the one away from it is round
        Assert.Equal(0u, At(119, 17));
        Assert.True((At(60, 9) & 0xFF) > (At(10, 9) & 0xFF));   // the grip is lighter than the body
        Assert.All(pixels, p => Assert.True((p & 0xFF) <= p >> 24));   // color already multiplied by the alpha
    }
}
