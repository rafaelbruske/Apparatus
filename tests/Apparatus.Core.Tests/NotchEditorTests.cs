using Apparatus.Core.Notch;
using Xunit;

namespace Apparatus.Core.Tests;

public class NotchEditorTests
{
    private static NotchPage Page(params string[] kinds)
    {
        var page = new NotchPage();
        foreach (var kind in kinds) page.Cards.Add(NotchCatalog.NewCard(kind));
        return page;
    }

    private static string[] Kinds(NotchEditor editor, int page) => editor.Pages[page].Cards.Select(c => c.Kind).ToArray();

    private static bool AllPlaced(NotchEditor editor) => editor.Pages.All(p =>
    {
        // Every card shown where it says it is: none left out, none moved aside because two claim the same cells.
        var spots = NotchLayout.Arrange(p.Cards);
        return p.Cards.Select((card, i) => spots[i] is { } s && s.Column == card.Column && s.Row == card.Row).All(ok => ok);
    });

    private static (int?, int?) Where(NotchEditor editor, string kind, int page = 0)
    {
        var card = editor.Pages[page].Cards.Single(c => c.Kind == kind);
        return (card.Column, card.Row);
    }

    [Fact]
    public void Edits_DoNotTouchThePagesItStartedFrom()
    {
        var saved = new[] { Page(NotchCatalog.Timer, NotchCatalog.Date) };
        var editor = new NotchEditor(saved);

        editor.Remove(0, 0);
        editor.NextSize(0, 0);

        Assert.Equal(2, saved[0].Cards.Count);
        Assert.Equal(1, saved[0].Cards[1].Cols);
    }

    // Timer 2x1 at columns 0-1, date 1x1 at 2, counter 1x1 at 3, all on the top row.
    private static NotchEditor Three() => new(new[] { Page(NotchCatalog.Timer, NotchCatalog.Date, NotchCatalog.Counter) });

    private static bool Drag(NotchEditor editor, string kind, int column, int row) =>
        editor.Drag(0, editor.Pages[0].Cards.FindIndex(c => c.Kind == kind), column, row);

    [Fact]
    public void Drag_ToAnyEmptyPlace_LeavesTheOthersWhereTheyWere()
    {
        var editor = Three();

        Assert.True(Drag(editor, NotchCatalog.Date, 6, 1));

        Assert.Equal((6, 1), Where(editor, NotchCatalog.Date));
        Assert.Equal((0, 0), Where(editor, NotchCatalog.Timer));
        Assert.Equal((3, 0), Where(editor, NotchCatalog.Counter));   // the hole left by the date stays
    }

    [Fact]
    public void Drag_ACardOfOneRow_GoesUnderAnotherOne()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Launcher, NotchCatalog.Date) });

        Assert.True(Drag(editor, NotchCatalog.Date, 0, 1));

        Assert.Equal((0, 0), Where(editor, NotchCatalog.Launcher));
        Assert.Equal((0, 1), Where(editor, NotchCatalog.Date));
    }

    [Fact]
    public void Drag_OnAnotherCard_ThatOneMakesRoom_AndGoesBackWhenPassedOver()
    {
        var editor = Three();

        Assert.True(Drag(editor, NotchCatalog.Counter, 0, 0));   // over the timer
        Assert.Equal((0, 0), Where(editor, NotchCatalog.Counter));
        Assert.NotEqual((0, 0), Where(editor, NotchCatalog.Timer));
        Assert.True(AllPlaced(editor));

        Assert.True(Drag(editor, NotchCatalog.Counter, 5, 1));   // and on to an empty place
        Assert.Equal((0, 0), Where(editor, NotchCatalog.Timer));
    }

    [Theory]
    [InlineData(3, 0)]     // already there
    [InlineData(99, -5)]   // kept inside the grid: the last column of the top row
    public void Drag_IsKeptInsideTheGrid(int column, int row)
    {
        var editor = Three();

        Drag(editor, NotchCatalog.Counter, column, row);

        Assert.Equal((Math.Min(column, 7), 0), Where(editor, NotchCatalog.Counter));
        Assert.True(AllPlaced(editor));
    }

    [Fact]
    public void Drag_RefusesWhereTheOthersCannotMakeRoom()
    {
        // Three clocks of 2x2 and a tasks card of 2x2 leave nothing free; a 2x2 can only change places with another whole.
        var page = Page(NotchCatalog.Clock, NotchCatalog.Clock, NotchCatalog.Clock, NotchCatalog.Tasks);
        var editor = new NotchEditor(new[] { page });

        Assert.False(editor.Drag(0, 0, 1, 0));   // half over its neighbour, which would have nowhere to go
        Assert.True(AllPlaced(editor));
        Assert.True(editor.Drag(0, 0, 2, 0));    // whole over it: they change places
        Assert.True(AllPlaced(editor));
    }

    [Fact]
    public void Drop_ListsTheCardsInTheOrderTheyAreRead()
    {
        var editor = Three();
        Drag(editor, NotchCatalog.Timer, 4, 1);

        editor.Drop();

        Assert.Equal(new[] { NotchCatalog.Date, NotchCatalog.Counter, NotchCatalog.Timer }, Kinds(editor, 0));
    }

    [Fact]
    public void MoveToPage_TheCardsThatMadeRoomForItGoBack()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Timer, NotchCatalog.Date, NotchCatalog.Counter), Page(NotchCatalog.Launcher) });
        Drag(editor, NotchCatalog.Counter, 0, 0);

        Assert.Equal(1, editor.MoveToPage(0, editor.Pages[0].Cards.FindIndex(c => c.Kind == NotchCatalog.Counter), 1));

        Assert.Equal((0, 0), Where(editor, NotchCatalog.Timer));
        Assert.True(AllPlaced(editor));
    }

    [Fact]
    public void Remove_LeavesTheOthersWhereTheyAre()
    {
        var editor = Three();

        editor.Remove(0, 0);

        Assert.Equal((2, 0), Where(editor, NotchCatalog.Date));
        Assert.Equal((3, 0), Where(editor, NotchCatalog.Counter));
    }

    [Fact]
    public void Drag_NeverLeavesACardWithoutRoom()
    {
        var editor = new NotchEditor(NotchLayout.CreateDefault());
        var random = new Random(7);
        int card = 0;
        for (int i = 0; i < 500; i++)
        {
            if (i % 25 == 0)
            {
                editor.Drop();
                card = random.Next(editor.Pages[0].Cards.Count);
            }
            editor.Drag(0, card, random.Next(NotchLayout.Columns), random.Next(NotchLayout.MaxRows));
            Assert.True(AllPlaced(editor));
        }
        Assert.Equal(7, editor.Pages[0].Cards.Count);
    }

    [Fact]
    public void NextSize_GoesRoundTheSizesOfTheKind()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Date) });

        Assert.True(editor.NextSize(0, 0));
        Assert.Equal(2, editor.Pages[0].Cards[0].Cols);
        Assert.True(editor.NextSize(0, 0));
        Assert.Equal(1, editor.Pages[0].Cards[0].Cols);
    }

    [Fact]
    public void NextSize_HasNothingToOfferForAKindOfOneSize()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Timer) });
        Assert.False(editor.NextSize(0, 0));
    }

    [Fact]
    public void Add_GoesToThePageOnShow_ThenToWhereThereIsRoom()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Date), Page(NotchCatalog.Counter) });

        Assert.Equal(1, editor.Add(NotchCatalog.Date, preferredPage: 1));

        for (int i = 0; i < 60 && editor.Add(NotchCatalog.Clock, 1) is not null; i++) { }
        Assert.Null(editor.Add(NotchCatalog.Clock, 1));
        Assert.Equal(NotchLayout.MaxPages, editor.Pages.Count);
        Assert.True(AllPlaced(editor));
    }

    [Fact]
    public void Remove_KeepsEveryOtherCard()
    {
        var editor = new NotchEditor(NotchLayout.CreateDefault());
        while (editor.Pages[0].Cards.Count > 1 && editor.Pages.Count == 2)
        {
            int before = editor.Pages.Sum(p => p.Cards.Count);
            Assert.True(editor.Remove(0, 0));
            Assert.Equal(before - 1, editor.Pages.Sum(p => p.Cards.Count));
            Assert.True(AllPlaced(editor));
        }
    }

    [Fact]
    public void MoveToPage_AnotherOrANewOne()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Date, NotchCatalog.Timer), Page(NotchCatalog.Counter) });

        Assert.Equal(1, editor.MoveToPage(0, 0, 1));
        Assert.Equal(new[] { NotchCatalog.Counter, NotchCatalog.Date }, Kinds(editor, 1));

        Assert.Equal(2, editor.MoveToPage(1, 0, 2));
        Assert.Equal(new[] { NotchCatalog.Counter }, Kinds(editor, 2));
    }

    [Fact]
    public void MoveToPage_ThePageLeftEmptyGoesAway()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Date), Page(NotchCatalog.Counter) });

        Assert.Equal(0, editor.MoveToPage(0, 0, 1));
        Assert.Single(editor.Pages);
        Assert.Equal(new[] { NotchCatalog.Counter, NotchCatalog.Date }, Kinds(editor, 0));
    }

    [Fact]
    public void MoveToPage_RefusesWhatChangesNothing()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Date) });

        Assert.Null(editor.MoveToPage(0, 0, 0));
        Assert.Null(editor.MoveToPage(0, 0, 1));   // alone on its page, to a new page
        Assert.Null(editor.MoveToPage(0, 0, 5));
    }

    [Fact]
    public void MoveToPage_MakesANewPageBeforeTheFirst()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Date, NotchCatalog.Timer) });

        Assert.Equal(0, editor.MoveToPage(0, 1, -1));
        Assert.Equal(new[] { NotchCatalog.Timer }, Kinds(editor, 0));
        Assert.Equal(new[] { NotchCatalog.Date }, Kinds(editor, 1));
    }

    [Fact]
    public void Flip_GoesToTheNeighbourPage_AndPastTheEndsToANewOne()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Date, NotchCatalog.Timer), Page(NotchCatalog.Counter) });

        Assert.Equal(1, editor.Flip(0, 0, 1));    // to the second page
        Assert.Equal(2, editor.Flip(1, 1, 1));    // past the last one
        Assert.Equal(new[] { NotchCatalog.Date }, Kinds(editor, 2));
        Assert.Equal(1, editor.Flip(2, 0, -1));   // back: the page it leaves empty goes away
        Assert.Equal(2, editor.Pages.Count);
    }

    [Fact]
    public void Flip_HasNowhereToGoWithTheOnlyCardAtThatEnd()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Date) });

        Assert.Null(editor.Flip(0, 0, 1));
        Assert.Null(editor.Flip(0, 0, -1));
        Assert.Single(editor.Pages);
    }

    [Fact]
    public void Flip_SkipsAPageWithoutRoom()
    {
        var full = new NotchPage();
        for (int i = 0; i < 4; i++) full.Cards.Add(NotchCatalog.NewCard(NotchCatalog.Clock));   // four 2x2 take the first two rows
        while (NotchLayout.Fits(full, NotchCatalog.NewCard(NotchCatalog.Date))) full.Cards.Add(NotchCatalog.NewCard(NotchCatalog.Date));
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Date, NotchCatalog.Timer), full, Page(NotchCatalog.Counter) });
        Assert.Equal(3, editor.Pages.Count);

        Assert.Equal(2, editor.Flip(0, 0, 1));
        Assert.Equal(new[] { NotchCatalog.Counter, NotchCatalog.Date }, Kinds(editor, 2));
    }

    [Fact]
    public void EdgeDwell_TurnsAfterAMoment_ThenEverySoOften()
    {
        var dwell = new NotchEdgeDwell();

        Assert.Equal(0, dwell.Tick(1, 1000));
        Assert.Equal(0, dwell.Tick(1, 1000 + NotchEdgeDwell.FirstMs - 1));
        Assert.Equal(1, dwell.Tick(1, 1000 + NotchEdgeDwell.FirstMs));
        Assert.Equal(0, dwell.Tick(1, 1000 + NotchEdgeDwell.FirstMs + NotchEdgeDwell.RepeatMs - 1));
        Assert.Equal(1, dwell.Tick(1, 1000 + NotchEdgeDwell.FirstMs + NotchEdgeDwell.RepeatMs));
    }

    [Fact]
    public void EdgeDwell_StartsOverWhenTheCardLeavesTheEdge()
    {
        var dwell = new NotchEdgeDwell();
        dwell.Tick(-1, 0);
        dwell.Tick(0, 400);

        Assert.Equal(0, dwell.Tick(-1, 600));
        Assert.Equal(-1, dwell.Tick(-1, 600 + NotchEdgeDwell.FirstMs));
    }

    [Theory]
    [InlineData(5, -1)]
    [InlineData(16, 0)]
    [InlineData(283, 0)]
    [InlineData(284, 1)]
    public void EdgeDwell_KnowsWhichSideAPointIsOn(double y, int side)
    {
        Assert.Equal(side, NotchEdgeDwell.Side(y, 16, 284));
    }

    [Fact]
    public void SetArg_ChangesTheDriveOfTheCopyOnly()
    {
        var saved = new[] { Page(NotchCatalog.Disk) };
        var editor = new NotchEditor(saved);

        Assert.True(editor.SetArg(0, 0, "D:"));
        Assert.False(editor.SetArg(0, 0, "D:"));   // already that
        Assert.False(editor.SetArg(0, 5, "E:"));   // no such card
        Assert.Equal("D:", editor.Pages[0].Cards[0].Arg);
        Assert.Equal("", saved[0].Cards[0].Arg);
    }

    [Fact]
    public void MovePage_TakesThePageWithItsCards()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Timer), Page(NotchCatalog.Clock), Page(NotchCatalog.Date) });

        Assert.True(editor.MovePage(2, 0));

        Assert.Equal(new[] { NotchCatalog.Date }, Kinds(editor, 0));
        Assert.Equal(new[] { NotchCatalog.Timer }, Kinds(editor, 1));
        Assert.Equal(new[] { NotchCatalog.Clock }, Kinds(editor, 2));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    public void MovePage_OutsideThePagesDoesNothing(int from, int to)
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Timer), Page(NotchCatalog.Clock) });

        Assert.False(editor.MovePage(from, to));

        Assert.Equal(new[] { NotchCatalog.Timer }, Kinds(editor, 0));
    }

    [Fact]
    public void RemovePage_TakesItsCards_ButTheOnlyPageStays()
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Timer), Page(NotchCatalog.Clock, NotchCatalog.Date) });

        Assert.False(editor.RemovePage(2));
        Assert.True(editor.RemovePage(0));
        Assert.False(editor.RemovePage(0));

        Assert.Single(editor.Pages);
        Assert.Equal(new[] { NotchCatalog.Clock, NotchCatalog.Date }, Kinds(editor, 0));
    }

    [Fact]
    public void AddOnNewPage_PutsTheCardAloneEvenWithRoomBefore()
    {
        var pages = new List<NotchPage> { Page(NotchCatalog.Timer) };

        Assert.True(NotchLayout.AddOnNewPage(pages, NotchCatalog.NewCard(NotchCatalog.Date)));

        Assert.Equal(2, pages.Count);
        Assert.Equal(NotchCatalog.Date, Assert.Single(pages[1].Cards).Kind);
        Assert.Equal(2, NotchLayout.Normalize(pages).Count);
    }

    [Fact]
    public void AddOnNewPage_StopsAtTheLastPage()
    {
        var pages = Enumerable.Range(0, NotchLayout.MaxPages).Select(_ => Page(NotchCatalog.Timer)).ToList();

        Assert.False(NotchLayout.AddOnNewPage(pages, NotchCatalog.NewCard(NotchCatalog.Date)));

        Assert.Equal(NotchLayout.MaxPages, pages.Count);
    }

    [Fact]
    public void Same_SeesACopyAsTheSameLayout()
    {
        var pages = NotchLayout.CreateDefault();

        Assert.True(NotchLayout.Same(pages, NotchLayout.Normalize(pages)));
    }

    [Theory]
    [InlineData("arg")]
    [InlineData("size")]
    [InlineData("order")]
    [InlineData("page")]
    public void Same_SeesAChange(string change)
    {
        var before = new[] { Page(NotchCatalog.Disk, NotchCatalog.Clock) };
        var after = NotchLayout.Normalize(before);
        if (change == "arg") after[0].Cards[0].Arg = "D:";
        if (change == "size") after[0].Cards[0].Cols = 1;
        if (change == "order") after[0].Cards.Reverse();
        if (change == "page") after.Add(Page(NotchCatalog.Date));

        Assert.False(NotchLayout.Same(before, after));
    }

    [Theory]
    [InlineData(null, "C:")]
    [InlineData("  ", "C:")]
    [InlineData("d", "D:")]
    [InlineData("d:", "D:")]
    [InlineData("D:\\", "D:")]
    [InlineData(@"\\server\share\", @"\\server\share")]
    public void Drive_IsNamedFromWhatWasSaved(string? saved, string name)
    {
        Assert.Equal(name, NotchDrive.Name(saved));
    }
}
