using Apparatus.Core.Capture;
using Apparatus.Core.Notch;
using Apparatus.Core.Settings;
using Xunit;

namespace Apparatus.Core.Tests;

public class NotchDockTests
{
    private static readonly RectD Screen = new(0, 0, 1920, 1080);
    private static readonly RectD Work = new(0, 0, 1920, 1032);   // a taskbar at the bottom

    [Theory]
    [InlineData("left", NotchEdge.Left)]
    [InlineData("RIGHT", NotchEdge.Right)]
    [InlineData("bottom", NotchEdge.Bottom)]
    [InlineData("", NotchEdge.Top)]
    [InlineData(null, NotchEdge.Top)]
    [InlineData("7", NotchEdge.Top)]
    public void Parse_UnknownIsTheTop(string? value, NotchEdge edge) => Assert.Equal(edge, NotchDock.Parse(value));

    [Theory]
    [InlineData(NotchEdge.Left, NotchEdge.Bottom, NotchEdge.Left)]
    [InlineData(NotchEdge.Bottom, NotchEdge.Bottom, NotchEdge.Top)]
    [InlineData(NotchEdge.Top, NotchEdge.Top, NotchEdge.Bottom)]
    [InlineData(NotchEdge.Right, null, NotchEdge.Right)]
    public void Effective_NeverTheEdgeOfTheTaskbar(NotchEdge wanted, NotchEdge? taskbar, NotchEdge used) =>
        Assert.Equal(used, NotchDock.Effective(wanted, taskbar));

    [Fact]
    public void Zone_IsAThinStripInTheMiddleOfItsEdge()
    {
        Assert.Equal(new RectD(800, 0, 320, 3), NotchDock.Zone(Screen, NotchEdge.Top, 320, 3));
        Assert.Equal(new RectD(800, 1077, 320, 3), NotchDock.Zone(Screen, NotchEdge.Bottom, 320, 3));
        Assert.Equal(new RectD(0, 380, 3, 320), NotchDock.Zone(Screen, NotchEdge.Left, 320, 3));
        Assert.Equal(new RectD(1917, 380, 3, 320), NotchDock.Zone(Screen, NotchEdge.Right, 320, 3));
    }

    [Fact]
    public void Panel_IsAgainstItsEdge_AndCenteredInTheWorkArea()
    {
        Assert.Equal(new RectD(580, 0, 760, 236), NotchDock.Panel(Screen, Work, NotchEdge.Top, 760, 236));
        Assert.Equal(new RectD(580, 844, 760, 236), NotchDock.Panel(Screen, Work, NotchEdge.Bottom, 760, 236));
        Assert.Equal(new RectD(0, 106, 264, 820), NotchDock.Panel(Screen, Work, NotchEdge.Left, 264, 820));
        Assert.Equal(new RectD(1656, 106, 264, 820), NotchDock.Panel(Screen, Work, NotchEdge.Right, 264, 820));
    }

    [Fact]
    public void Panel_IsForgivingOnEverySideButTheEdge()
    {
        Assert.Equal(new RectD(568, 0, 784, 248), NotchDock.Panel(Screen, Screen, NotchEdge.Top, 760, 236, 12));
        Assert.Equal(new RectD(0, 118, 276, 844), NotchDock.Panel(Screen, Screen, NotchEdge.Left, 264, 820, 12));
    }

    [Fact]
    public void Hidden_IsJustPastTheEdge()
    {
        var shown = new RectD(100, 200, 50, 80);

        Assert.Equal(new RectD(100, 120, 50, 80), NotchDock.Hidden(shown, NotchEdge.Top));
        Assert.Equal(new RectD(100, 280, 50, 80), NotchDock.Hidden(shown, NotchEdge.Bottom));
        Assert.Equal(new RectD(50, 200, 50, 80), NotchDock.Hidden(shown, NotchEdge.Left));
        Assert.Equal(new RectD(150, 200, 50, 80), NotchDock.Hidden(shown, NotchEdge.Right));
    }

    [Fact]
    public void HasEdge_NotWhereAnotherScreenBegins()
    {
        var second = new RectD(1920, 0, 1920, 1080);
        var screens = new[] { Screen, second };
        bool Has(RectD screen, NotchEdge edge) => NotchDock.HasEdge(screen, screens, edge, NotchDock.Zone(screen, edge, 320, 3));

        Assert.False(Has(Screen, NotchEdge.Right));
        Assert.False(Has(second, NotchEdge.Left));
        Assert.True(Has(Screen, NotchEdge.Left));
        Assert.True(Has(second, NotchEdge.Right));
        Assert.True(Has(Screen, NotchEdge.Bottom));
    }

    [Fact]
    public void Fit_OnlyShrinksWhatDoesNotFit()
    {
        Assert.Equal(1, NotchDock.Fit(Work, 264, 820));
        Assert.Equal(1032.0 / 1230, NotchDock.Fit(Work, 396, 1230), 6);
    }

    [Theory]
    [InlineData(100, 100, 700, 500, true)]       // a window elsewhere
    [InlineData(1340, 0, 500, 500, true)]        // touching its side
    [InlineData(1300, 100, 500, 500, false)]     // over a corner of it
    [InlineData(0, 0, 1920, 1032, false)]        // maximized
    public void Desktop_IsClearWhenNoWindowCoversTheArea(int x, int y, int w, int h, bool clear)
    {
        var area = new RectD(580, 0, 760, 236);
        var window = y == 100 && x == 100 ? new RectD(x, 300, w, h) : new RectD(x, y, w, h);

        Assert.Equal(clear, NotchDesktop.IsClear(area, new[] { window }));
    }

    [Fact]
    public void PinRule_WaitsAMomentToShow_AndHidesAlmostAtOnce()
    {
        var rule = new NotchPinRule();

        Assert.False(rule.Tick(true, 1000));
        Assert.False(rule.Tick(true, 1000 + NotchPinRule.ShowAfterMs - 1));
        Assert.True(rule.Tick(true, 1000 + NotchPinRule.ShowAfterMs));
        Assert.True(rule.Tick(false, 5000));
        Assert.False(rule.Tick(false, 5000 + NotchPinRule.HideAfterMs));
    }

    [Fact]
    public void PinRule_ABriefChangeDoesNothing()
    {
        var rule = new NotchPinRule();
        rule.Tick(true, 0);
        rule.Tick(false, 100);   // a window passed by
        Assert.False(rule.Tick(true, 200));
        Assert.False(rule.Tick(true, NotchPinRule.ShowAfterMs + 100));
        Assert.True(rule.Tick(true, NotchPinRule.ShowAfterMs + 200));
    }

    [Fact]
    public void PinRule_AfterBeingClosedOnPurpose_StaysAwayForAWhile()
    {
        var rule = new NotchPinRule();
        rule.Tick(true, 0);
        rule.Tick(true, 1000);
        Assert.True(rule.Shown);

        rule.Hold(1000);

        Assert.False(rule.Shown);
        Assert.False(rule.Tick(true, 1000 + NotchPinRule.HoldMs - 1));
        rule.Tick(true, 1000 + NotchPinRule.HoldMs);
        Assert.True(rule.Tick(true, 1000 + NotchPinRule.HoldMs + NotchPinRule.ShowAfterMs));
    }
}

/// <summary>The tall grid of the sides.</summary>
public class NotchTallGridTests
{
    private static NotchPage Page(params NotchCard[] cards) => new() { Cards = cards.ToList() };

    private static NotchCard Card(string kind, int cols, int rows) => new() { Kind = kind, Cols = cols, Rows = rows };

    private static void AllFit(IEnumerable<NotchPage> pages)
    {
        foreach (var page in pages)
        {
            var spots = NotchLayout.Arrange(page.Cards, NotchGrid.Tall);
            Assert.All(spots, spot => Assert.NotNull(spot));
            Assert.All(page.Cards, c => Assert.True(NotchGrid.Tall.Takes(new NotchSize(c.Cols, c.Rows))));
        }
    }

    [Fact]
    public void EveryKindHasASizeForTheSides_AndItsDefaultIsOne()
    {
        Assert.All(NotchCatalog.Kinds, k => Assert.True(NotchGrid.Tall.Takes(k.DefaultSize), k.Id));
    }

    [Theory]
    [InlineData(NotchCatalog.Media, 4, 1, 2, 2)]
    [InlineData(NotchCatalog.Media, 3, 1, 2, 2)]
    [InlineData(NotchCatalog.Notes, 4, 2, 2, 2)]
    [InlineData(NotchCatalog.Clipboard, 3, 1, 2, 1)]
    [InlineData(NotchCatalog.Timer, 2, 1, 2, 1)]
    public void Fit_MakesWideCardsSmaller(string kind, int cols, int rows, int toCols, int toRows) =>
        Assert.Equal(new NotchSize(toCols, toRows), NotchGrid.Tall.Fit(NotchCatalog.Find(kind)!, cols, rows));

    [Fact]
    public void Reflow_ReadsThePageFromLeftToRight_AndStacksIt()
    {
        var wide = new[] { Page(Card(NotchCatalog.Timer, 2, 1), Card(NotchCatalog.Media, 2, 2), Card(NotchCatalog.Date, 1, 1), Card(NotchCatalog.Counter, 1, 1)) };

        var tall = NotchLayout.Reflow(wide, NotchGrid.Tall);

        var page = Assert.Single(tall);
        var spots = NotchLayout.Arrange(page.Cards, NotchGrid.Tall);
        Assert.Equal(new[] { NotchCatalog.Timer, NotchCatalog.Media, NotchCatalog.Date, NotchCatalog.Counter }, page.Cards.Select(c => c.Kind));
        Assert.Equal(new NotchPlacement(0, 0, 2, 1), spots[0]);
        Assert.Equal(new NotchPlacement(0, 1, 2, 2), spots[1]);
        AllFit(tall);
    }

    [Fact]
    public void Reflow_OfTheDefault_LosesNoCard()
    {
        var wide = NotchLayout.CreateDefault();

        var tall = NotchLayout.Reflow(wide, NotchGrid.Tall);

        Assert.Equal(wide.Sum(p => p.Cards.Count), tall.Sum(p => p.Cards.Count));
        AllFit(tall);
    }

    [Fact]
    public void Options_TheSidesFollowTheTopUntilTheyAreEditedThere()
    {
        var s = new AppSettings { NotchPages = new() { Page(Card(NotchCatalog.Date, 1, 1)) } };
        Assert.Equal(NotchCatalog.Date, NotchOptions.Pages(s, NotchGrid.Tall)[0].Cards.Single().Kind);
        Assert.Null(s.NotchSidePages);

        NotchOptions.SetPages(s, NotchGrid.Tall, new() { Page(Card(NotchCatalog.Counter, 1, 1)) });
        s.NotchPages = new() { Page(Card(NotchCatalog.Timer, 2, 1)) };

        Assert.Equal(NotchCatalog.Counter, NotchOptions.Pages(s, NotchGrid.Tall)[0].Cards.Single().Kind);
        Assert.Equal(NotchCatalog.Timer, NotchOptions.Pages(s, NotchGrid.Wide)[0].Cards.Single().Kind);
    }

    [Fact]
    public void Editor_OnTheTallGrid_DragsDownTheTwoColumns_AndKeepsToTheSizesThatFit()
    {
        var editor = new NotchEditor(new[] { Page(Card(NotchCatalog.Date, 1, 1), Card(NotchCatalog.Media, 2, 2)) }, NotchGrid.Tall);

        Assert.True(editor.Drag(0, 0, 1, 7));
        var date = editor.Pages[0].Cards.Single(c => c.Kind == NotchCatalog.Date);
        Assert.Equal((1, 7), (date.Column, date.Row));
        Assert.False(editor.NextSize(0, editor.Pages[0].Cards.FindIndex(c => c.Kind == NotchCatalog.Media)));   // 3x1 and 4x1 do not fit
        AllFit(editor.Pages);
    }

    [Fact]
    public void Editor_OnTheTallGrid_NeverLeavesACardWithoutRoom()
    {
        var editor = new NotchEditor(NotchLayout.Reflow(NotchLayout.CreateDefault(), NotchGrid.Tall), NotchGrid.Tall);
        var random = new Random(11);
        int card = 0;
        for (int i = 0; i < 500; i++)
        {
            if (i % 25 == 0)
            {
                editor.Drop();
                card = random.Next(editor.Pages[0].Cards.Count);
            }
            editor.Drag(0, card, random.Next(2), random.Next(8));
            if (i % 40 == 7) editor.NextSize(0, card);
            AllFit(editor.Pages);
        }
    }
}
