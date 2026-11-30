using Apparatus.Core.Search;

namespace Apparatus.Core.Tests;

public class LauncherPlacementTests
{
    private const double Ratio = 0.16;

    // The launcher with 8 results is 561 units tall; a 1080-pixel screen loses 48 units to the taskbar.
    private static LauncherPlacement On1080p(double scale, int rows = 8) =>
        LauncherPlacement.In(0, 1080 - (int)(48 * scale), (int)((113 + rows * 56) * scale), (int)(8 * scale), Ratio);

    [Fact]
    public void WithRoom_ItOpensWhereItAlwaysDid()
    {
        var place = On1080p(1.0);
        Assert.Equal((int)(1032 * Ratio), place.Top);
        Assert.True(place.MaxHeight >= 561);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]   // reported by the owner: the footer was below the screen
    public void TheTallestLauncher_FitsTheWorkArea(double scale)
    {
        var place = On1080p(scale);
        int area = 1080 - (int)(48 * scale), tallest = (int)(561 * scale);
        Assert.True(place.Top >= 0);
        Assert.True(place.MaxHeight >= tallest, $"only {place.MaxHeight} px for {tallest}");
        Assert.True(place.Top + place.MaxHeight <= area);
    }

    [Fact]
    public void At175Percent_ItMovesUp_InsteadOfLosingItsFooter()
    {
        var place = On1080p(1.75);
        Assert.Equal(new LauncherPlacement(8, 981), place);   // 996 of work area, 981 of launcher: 8 left above it and 7 below
    }

    [Fact]
    public void TallerThanTheScreen_TakesAllOfItAndNoMore() =>
        Assert.Equal(new LauncherPlacement(0, 996), On1080p(1.75, rows: 12));

    [Fact]
    public void OnAnotherMonitor_EverythingFollowsItsWorkArea()
    {
        var place = LauncherPlacement.In(-1080, 1032, 561, 8, Ratio);
        Assert.Equal(-1080 + (int)(1032 * Ratio), place.Top);
        Assert.Equal(-1080 + 1032 - 8, place.Top + place.MaxHeight);
    }
}
