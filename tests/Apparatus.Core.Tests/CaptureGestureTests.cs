using Apparatus.Core.Capture;
using Xunit;

namespace Apparatus.Core.Tests;

public class CaptureGestureTests
{
    private static readonly RectD Window = new(100, 100, 800, 600);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 3)]
    [InlineData(30, 0)]    // the hand moved sideways only: this used to select nothing
    [InlineData(0, 30)]
    [InlineData(200, 3)]
    public void Released_WithoutAnArea_TakesTheOfferedWindow(double width, double height)
    {
        Assert.Equal(Window, SelectionGeometry.Released(new RectD(400, 300, width, height), Window));
    }

    [Fact]
    public void Released_WithADraggedArea_KeepsIt()
    {
        var dragged = new RectD(400, 300, 4, 4);
        Assert.Equal(dragged, SelectionGeometry.Released(dragged, default));
    }

    [Fact]
    public void Released_WithNothingOfferedAndNoArea_SelectsNothing()
    {
        Assert.True(SelectionGeometry.Released(new RectD(400, 300, 50, 1), default).IsEmpty);
    }

    [Fact]
    public void Trace_CountsCrossingsOfTheStartingPoint_NotItsWobble()
    {
        var trace = new GestureTrace(500, 500, 0);
        trace.Move(503, 497, 10);
        trace.Move(496, 504, 20);
        Assert.Equal(0, trace.SideChanges);

        trace.Move(600, 600, 30);
        trace.Move(400, 610, 40);   // across horizontally
        trace.Move(410, 400, 50);   // across vertically
        Assert.Equal(2, trace.SideChanges);
    }

    [Fact]
    public void Trace_KeepsTheLargestStepAndHowLongItTook()
    {
        var trace = new GestureTrace(0, 0, 1000);
        trace.Move(3, 4, 1008);
        trace.Move(303, 404, 1090);
        trace.Move(304, 404, 1098);

        Assert.Equal(500, trace.LargestStep);
        Assert.Equal(82, trace.LargestStepMs);
        Assert.Equal(3, trace.Moves);
    }

    [Fact]
    public void Trace_DescribesHowItEnded()
    {
        var trace = new GestureTrace(0, 0, 1000);
        trace.Move(10, 0, 1008, otherPointer: true);

        Assert.Equal("ended by CaptureLost after 90 ms, 1 moves, largest step 10 px in 8 ms, side changes 0, 1 moves from another pointer",
            trace.Describe(GestureEnd.CaptureLost, 1090));
    }
}
