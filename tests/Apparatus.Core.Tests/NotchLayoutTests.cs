using Apparatus.Core.Notch;
using Apparatus.Core.Settings;

namespace Apparatus.Core.Tests;

public class NotchLayoutTests
{
    private static NotchSize S(int c, int r) => new(c, r);

    [Fact]
    public void Arrange_FillsTheFirstRowLeftToRight_ThenTheNext()
    {
        // The first page of the concept: three wide cards and two small ones fill row 1 exactly; the next card starts row 2.
        var placements = NotchLayout.Arrange(new[] { S(2, 1), S(2, 1), S(2, 1), S(1, 1), S(1, 1), S(2, 1) });

        Assert.Equal(new NotchPlacement(0, 0, 2, 1), placements[0]);
        Assert.Equal(new NotchPlacement(2, 0, 2, 1), placements[1]);
        Assert.Equal(new NotchPlacement(4, 0, 2, 1), placements[2]);
        Assert.Equal(new NotchPlacement(6, 0, 1, 1), placements[3]);
        Assert.Equal(new NotchPlacement(7, 0, 1, 1), placements[4]);
        Assert.Equal(new NotchPlacement(0, 1, 2, 1), placements[5]);
    }

    [Fact]
    public void Arrange_ATallCardHoldsTwoRows_AndTheNextCardsGoBesideIt()
    {
        // The clock of the second page: 2 wide, 2 tall, with cards beside and under it.
        var placements = NotchLayout.Arrange(new[] { S(2, 2), S(2, 1), S(2, 1), S(1, 1), S(1, 1) });

        Assert.Equal(new NotchPlacement(0, 0, 2, 2), placements[0]);
        Assert.Equal(new NotchPlacement(2, 0, 2, 1), placements[1]);
        Assert.Equal(new NotchPlacement(4, 0, 2, 1), placements[2]);
        Assert.Equal(new NotchPlacement(6, 0, 1, 1), placements[3]);
        Assert.Equal(new NotchPlacement(7, 0, 1, 1), placements[4]);
    }

    [Fact]
    public void Arrange_NoCellIsUsedTwice()
    {
        var sizes = new[] { S(2, 2), S(3, 1), S(1, 1), S(2, 1), S(2, 2), S(1, 1), S(3, 1), S(2, 1), S(2, 1), S(1, 1) };
        var placements = NotchLayout.Arrange(sizes);

        var cells = new HashSet<(int, int)>();
        foreach (var p in placements.Where(p => p is not null).Select(p => p!.Value))
            for (int r = 0; r < p.Rows; r++)
                for (int c = 0; c < p.Cols; c++)
                    Assert.True(cells.Add((p.Column + c, p.Row + r)), "a cell was given to two cards");
    }

    [Fact]
    public void Arrange_ACardThatDoesNotFitGetsNull_AndSmallerOnesAfterItStillPlace()
    {
        var sizes = Enumerable.Repeat(S(2, 2), 3).Append(S(3, 1)).Append(S(1, 1)).ToList();   // three 2x2 leave 2 of the 8 columns free
        var placements = NotchLayout.Arrange(sizes);

        Assert.Null(placements[3]);   // no room 3 wide is left
        Assert.NotNull(placements[4]);
    }

    [Fact]
    public void Arrange_ASizeBiggerThanTheGridIsNotPlaced()
    {
        var placements = NotchLayout.Arrange(new[] { S(9, 1), S(1, 4), S(0, 1) });
        Assert.All(placements, p => Assert.Null(p));
    }

    [Fact]
    public void Normalize_CardsSavedOnAThirdRowGoToTheNextPage()
    {
        var page = new NotchPage();
        for (int i = 0; i < 5; i++) page.Cards.Add(NotchCatalog.NewCard(NotchCatalog.Clock));   // four 2x2 fill a page

        var pages = NotchLayout.Normalize(new[] { page });

        Assert.Equal(new[] { 4, 1 }, pages.Select(p => p.Cards.Count));
    }

    [Fact]
    public void Default_IsValid_AndEveryCardFits()
    {
        var pages = NotchLayout.CreateDefault();

        Assert.Equal(2, pages.Count);
        foreach (var page in pages)
        {
            var placements = NotchLayout.Arrange(page.Cards.Select(c => new NotchSize(c.Cols, c.Rows)).ToList());
            Assert.All(placements, p => Assert.NotNull(p));
            Assert.All(page.Cards, c => Assert.True(NotchCatalog.Find(c.Kind)!.AllowsSize(c.Cols, c.Rows)));
        }
        Assert.Equal(pages.Select(p => p.Cards.Count), NotchLayout.Normalize(pages).Select(p => p.Cards.Count));   // already normal
    }

    [Fact]
    public void Default_FirstPage_LooksLikeTheConcept()
    {
        var page = NotchLayout.CreateDefault()[0];
        var placements = NotchLayout.Arrange(page.Cards.Select(c => new NotchSize(c.Cols, c.Rows)).ToList());
        var byKind = page.Cards.Zip(placements, (c, p) => (c.Kind, p)).ToDictionary(x => x.Kind, x => x.p!.Value);

        Assert.Equal(new NotchPlacement(0, 0, 2, 1), byKind[NotchCatalog.Timer]);
        Assert.Equal(new NotchPlacement(0, 1, 2, 1), byKind[NotchCatalog.Disk]);       // under the timer
        Assert.Equal(new NotchPlacement(2, 0, 2, 2), byKind[NotchCatalog.Media]);
        Assert.Equal(new NotchPlacement(4, 0, 2, 2), byKind[NotchCatalog.Clipboard]);
        Assert.Equal(new NotchPlacement(6, 0, 1, 1), byKind[NotchCatalog.Launcher]);
        Assert.Equal(new NotchPlacement(7, 0, 1, 1), byKind[NotchCatalog.Date]);
        Assert.Equal(new NotchPlacement(6, 1, 1, 1), byKind[NotchCatalog.Capture]);
        Assert.DoesNotContain(NotchCatalog.Settings, byKind.Keys);   // the corner button of the panel replaces the card
    }

    [Fact]
    public void Normalize_Null_GivesTheDefault()
    {
        Assert.Equal(NotchLayout.CreateDefault().Count, NotchLayout.Normalize(null).Count);
    }

    [Fact]
    public void Normalize_DropsUnknownKinds_AndKeepsAnOnePageFloor()
    {
        var pages = new List<NotchPage> { new() { Cards = { new NotchCard { Kind = "from-the-future" }, new NotchCard { Kind = "" } } } };

        var result = NotchLayout.Normalize(pages);

        Assert.Single(result);
        Assert.Empty(result[0].Cards);
    }

    [Fact]
    public void Normalize_PutsASizeTheKindCannotTakeBackToItsDefault()
    {
        var pages = new List<NotchPage> { new() { Cards = { new NotchCard { Kind = NotchCatalog.Counter, Cols = 5, Rows = 3 } } } };

        var card = NotchLayout.Normalize(pages)[0].Cards[0];

        Assert.Equal((1, 1), (card.Cols, card.Rows));
    }

    [Fact]
    public void Normalize_MovesWhatDoesNotFitOnToTheNextPage()
    {
        // Three 2x2 clocks do not fit a page (8 columns, 3 rows: 4 of 2x1 fit side by side in a row, but 2x2 needs 2 rows; two rows of 4 hold 4 clocks).
        var cards = Enumerable.Range(0, 5).Select(_ => NotchCatalog.NewCard(NotchCatalog.Clock)).ToList();   // 2x2 each

        var result = NotchLayout.Normalize(new[] { new NotchPage { Cards = cards } });

        Assert.Equal(2, result.Count);
        Assert.Equal(4, result[0].Cards.Count);
        Assert.Single(result[1].Cards);
    }

    [Fact]
    public void Normalize_NeverReturnsMoreThanTheMaximumOfPages()
    {
        var pages = Enumerable.Range(0, NotchLayout.MaxPages + 3)
            .Select(_ => new NotchPage { Cards = { NotchCatalog.NewCard(NotchCatalog.Counter) } }).ToList();

        Assert.Equal(NotchLayout.MaxPages, NotchLayout.Normalize(pages).Count);
    }

    [Fact]
    public void Normalize_DoesNotChangeWhatItWasGiven()
    {
        var pages = new List<NotchPage> { new() { Cards = { new NotchCard { Kind = "COUNTER", Cols = 9, Arg = "  x " } } } };

        var result = NotchLayout.Normalize(pages);

        Assert.Equal("COUNTER", pages[0].Cards[0].Kind);
        Assert.Equal(9, pages[0].Cards[0].Cols);
        Assert.Equal(NotchCatalog.Counter, result[0].Cards[0].Kind);
        Assert.Equal("x", result[0].Cards[0].Arg);
    }

    [Fact]
    public void Add_UsesTheFirstPageWithRoom_ThenANewPage_ThenRefuses()
    {
        var pages = new List<NotchPage> { new() };
        for (int i = 0; i < 8; i++) Assert.True(NotchLayout.Add(pages, NotchCatalog.NewCard(NotchCatalog.Clock)));   // 4 clocks a page, up to 5 pages... 2 pages here

        Assert.Equal(2, pages.Count);
        Assert.Equal(4, pages[0].Cards.Count);

        for (int i = 0; i < 12; i++) NotchLayout.Add(pages, NotchCatalog.NewCard(NotchCatalog.Clock));
        Assert.Equal(NotchLayout.MaxPages, pages.Count);
        Assert.False(NotchLayout.Add(pages, NotchCatalog.NewCard(NotchCatalog.Clock)));
    }

    [Fact]
    public void Remove_DropsAPageThatBecomesEmpty_ButNotTheLastPage()
    {
        var pages = new List<NotchPage>
        {
            new() { Cards = { NotchCatalog.NewCard(NotchCatalog.Date) } },
            new() { Cards = { NotchCatalog.NewCard(NotchCatalog.Counter) } },
        };

        NotchLayout.Remove(pages, 0, 0);
        Assert.Single(pages);

        NotchLayout.Remove(pages, 0, 0);
        Assert.Single(pages);
        Assert.Empty(pages[0].Cards);
    }

    [Fact]
    public void Remove_OutOfRange_DoesNothing()
    {
        var pages = NotchLayout.CreateDefault();
        int count = pages[0].Cards.Count;

        NotchLayout.Remove(pages, 7, 0);
        NotchLayout.Remove(pages, 0, 99);
        NotchLayout.Remove(pages, -1, -1);

        Assert.Equal(count, pages[0].Cards.Count);
    }

    private static NotchCard At(string kind, int column, int row)
    {
        var card = NotchCatalog.NewCard(kind);
        (card.Column, card.Row) = (column, row);
        return card;
    }

    [Fact]
    public void Arrange_CardsStayAtTheirPlace_AndTheOthersFillWhatIsFree()
    {
        var cards = new[] { NotchCatalog.NewCard(NotchCatalog.Date), At(NotchCatalog.Counter, 0, 0), At(NotchCatalog.Launcher, 6, 1) };

        var spots = NotchLayout.Arrange(cards);

        Assert.Equal(new NotchPlacement(1, 0, 1, 1), spots[0]);   // no place yet: the first free one, not the counter's
        Assert.Equal(new NotchPlacement(0, 0, 1, 1), spots[1]);
        Assert.Equal(new NotchPlacement(6, 1, 1, 1), spots[2]);
    }

    [Fact]
    public void Arrange_APlaceThatIsTakenOrOutsideTheGrid_GivesTheFirstFreeOne()
    {
        var spots = NotchLayout.Arrange(new[] { At(NotchCatalog.Date, 2, 0), At(NotchCatalog.Counter, 2, 0), At(NotchCatalog.Launcher, 8, 0) });

        Assert.Equal(new NotchPlacement(2, 0, 1, 1), spots[0]);
        Assert.Equal(new NotchPlacement(0, 0, 1, 1), spots[1]);
        Assert.Equal(new NotchPlacement(1, 0, 1, 1), spots[2]);
    }

    [Fact]
    public void Normalize_GivesEveryCardAPlace_AndKeepsTheOnesItHad()
    {
        var saved = new[] { new NotchPage { Cards = { NotchCatalog.NewCard(NotchCatalog.Date), At(NotchCatalog.Counter, 5, 1) } } };

        var cards = NotchLayout.Normalize(saved)[0].Cards;

        Assert.Equal((0, 0), (cards[0].Column, cards[0].Row));
        Assert.Equal((5, 1), (cards[1].Column, cards[1].Row));
        Assert.False(NotchLayout.Same(NotchLayout.Normalize(saved), NotchLayout.Normalize(new[] { new NotchPage { Cards = { NotchCatalog.NewCard(NotchCatalog.Date), At(NotchCatalog.Counter, 4, 1) } } })));
    }

    [Fact]
    public void Resize_GrowsAroundWhereTheCardIs_OrTheOnesInTheWayGiveRoom()
    {
        var pages = new List<NotchPage> { new() { Cards = { At(NotchCatalog.Date, 7, 1), At(NotchCatalog.Counter, 0, 1), At(NotchCatalog.Launcher, 3, 0), At(NotchCatalog.Capture, 4, 0) } } };

        Assert.True(NotchLayout.Resize(pages, 0, 0, new NotchSize(2, 1)));   // at the right edge: it grows to the left
        Assert.Equal((6, 1), (pages[0].Cards[0].Column, pages[0].Cards[0].Row));

        Assert.True(NotchLayout.Resize(pages, 0, 2, new NotchSize(2, 1)));   // the capture card is to the right: it grows to the left too
        Assert.Equal((2, 0), (pages[0].Cards[2].Column, pages[0].Cards[2].Row));
        Assert.Equal((4, 0), (pages[0].Cards[3].Column, pages[0].Cards[3].Row));   // nobody else moved
        Assert.Equal((0, 1), (pages[0].Cards[1].Column, pages[0].Cards[1].Row));
    }

    [Fact]
    public void Resize_OnlyToASizeTheKindAllows_AndOnlyWhenThePageHasRoom()
    {
        var pages = new List<NotchPage> { new() { Cards = { NotchCatalog.NewCard(NotchCatalog.Date) } } };

        Assert.False(NotchLayout.Resize(pages, 0, 0, new NotchSize(3, 3)));        // the kind does not take it
        Assert.True(NotchLayout.Resize(pages, 0, 0, new NotchSize(2, 1)));
        Assert.Equal(2, pages[0].Cards[0].Cols);

        // A page with no free cell left cannot let a card grow: four 2x2 clocks fill two rows and eight dates fill the third.
        var full = new List<NotchPage> { new() };
        for (int i = 0; i < 4; i++) full[0].Cards.Add(NotchCatalog.NewCard(NotchCatalog.Clock));
        for (int i = 0; i < 8; i++) full[0].Cards.Add(NotchCatalog.NewCard(NotchCatalog.Date));

        Assert.False(NotchLayout.Resize(full, 0, 4, new NotchSize(2, 1)));
        Assert.Equal(1, full[0].Cards[4].Cols);   // the card was left as it was
    }

    [Fact]
    public void Catalog_EveryKindHasANameAGlyphAndSizes_AndTheIdsAreUnique()
    {
        Assert.Equal(NotchCatalog.Kinds.Count, NotchCatalog.Kinds.Select(k => k.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        // The catalog on the panel is a grid of 9 tiles by 2 rows (see NotchWindow.Edit.cs).
        Assert.True(NotchCatalog.Kinds.Count <= 18, "The catalog no longer fits the panel: change its layout before adding more kinds");
        Assert.All(NotchCatalog.Kinds, k =>
        {
            Assert.False(string.IsNullOrWhiteSpace(k.Name));
            Assert.False(string.IsNullOrWhiteSpace(k.Glyph));
            Assert.NotEmpty(k.Sizes);
            Assert.All(k.Sizes, s => Assert.True(s.Cols >= 1 && s.Cols <= NotchLayout.Columns && s.Rows >= 1 && s.Rows <= NotchLayout.MaxRows));
        });
    }

    [Fact]
    public void NewCard_UnknownKind_Throws() => Assert.Throws<ArgumentException>(() => NotchCatalog.NewCard("nope"));

    [Fact]
    public void Settings_SurviveTheRoundTripThroughJson()
    {
        var settings = new AppSettings { NotchEnabled = true, NotchOpenDelayMs = 700 };
        settings.NotchPages[0].Cards.Add(NotchCatalog.NewCard(NotchCatalog.Action, "42"));

        var copy = settings.Clone();

        Assert.True(copy.NotchEnabled);
        Assert.Equal(700, copy.NotchOpenDelayMs);
        Assert.Equal(settings.NotchPages.Count, copy.NotchPages.Count);
        var last = copy.NotchPages[0].Cards[^1];
        Assert.Equal((NotchCatalog.Action, "42"), (last.Kind, last.Arg));
    }

    [Fact]
    public void Settings_AnOldFileWithoutTheNotch_GetsTheSafeDefaults()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{ \"Hotkey\": \"Alt+Space\" }")!;

        Assert.False(settings.NotchEnabled);      // opt-in
        Assert.Equal(2, settings.NotchPages.Count);
    }

    [Theory]
    [InlineData(0, 150)]
    [InlineData(500, 500)]
    [InlineData(99999, 3000)]
    public void Options_KeepTheDelayInsideItsLimits(int given, int expected) =>
        Assert.Equal(expected, NotchOptions.OpenDelayMs(new AppSettings { NotchOpenDelayMs = given }));

    [Theory]
    [InlineData(-5, 120)]
    [InlineData(320, 320)]
    [InlineData(5000, 1200)]
    public void Options_KeepTheZoneInsideItsLimits(int given, int expected) =>
        Assert.Equal(expected, NotchOptions.ZoneWidthDip(new AppSettings { NotchZoneWidth = given }));

    [Theory]
    [InlineData("all", true)]
    [InlineData("primary", false)]
    [InlineData("PRIMARY", false)]
    [InlineData("anything else", true)]
    public void Options_Screens(string given, bool all) => Assert.Equal(all, NotchOptions.AllScreens(new AppSettings { NotchScreens = given }));
}

public class ClockAnglesTests
{
    [Theory]
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(3, 0, 0, 90, 0, 0)]
    [InlineData(6, 30, 0, 195, 180, 0)]      // half past six: the hour hand is halfway between 6 and 7
    [InlineData(12, 0, 30, 0.25, 3, 180)]  // the hands keep moving between the marks
    [InlineData(15, 15, 0, 97.5, 90, 0)]     // 3:15 pm reads like 3:15
    public void HandsFollowTheTime(int h, int m, int s, double hour, double minute, double second)
    {
        var a = ClockAngles.At(new DateTime(2026, 12, 15, h, m, s));

        Assert.Equal(hour, a.Hour, 3);
        Assert.Equal(minute, a.Minute, 3);
        Assert.Equal(second, a.Second, 3);
    }
}
