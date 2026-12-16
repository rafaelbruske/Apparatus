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

    private static bool AllPlaced(NotchEditor editor) =>
        editor.Pages.All(p => NotchLayout.Arrange(p.Cards.Select(c => new NotchSize(c.Cols, c.Rows)).ToList()).All(spot => spot is not null));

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

    [Fact]
    public void Drag_PutsTheCardOverThePointedCell()
    {
        // Timer 2x1 at columns 0-1, date 1x1 at 2, counter 1x1 at 3.
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Timer, NotchCatalog.Date, NotchCatalog.Counter) });

        int at = editor.Drag(0, from: 2, column: 0, row: 0);

        Assert.Equal(0, at);
        Assert.Equal(new[] { NotchCatalog.Counter, NotchCatalog.Timer, NotchCatalog.Date }, Kinds(editor, 0));
    }

    [Theory]
    [InlineData(3, 0)]   // already under the pointer
    [InlineData(7, 2)]   // nothing can be there
    public void Drag_StaysWhenThereIsNothingToDo(int column, int row)
    {
        var editor = new NotchEditor(new[] { Page(NotchCatalog.Timer, NotchCatalog.Date, NotchCatalog.Counter) });

        Assert.Equal(2, editor.Drag(0, 2, column, row));
        Assert.Equal(new[] { NotchCatalog.Timer, NotchCatalog.Date, NotchCatalog.Counter }, Kinds(editor, 0));
    }

    [Fact]
    public void Drag_NeverLeavesACardWithoutRoom()
    {
        var editor = new NotchEditor(NotchLayout.CreateDefault());
        var random = new Random(7);
        int card = 0;
        for (int i = 0; i < 500; i++)
        {
            if (i % 25 == 0) card = random.Next(editor.Pages[0].Cards.Count);
            card = editor.Drag(0, card, random.Next(NotchLayout.Columns), random.Next(NotchLayout.MaxRows));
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
}
