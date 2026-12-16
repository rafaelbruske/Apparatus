namespace Apparatus.Core.Notch;

/// <summary>
/// The changes made to the notch while it is in edit mode, on a copy of the pages: nothing is saved until the user says so, and giving up
/// is just throwing this away. Every operation leaves every card with a place, which the first-free-spot placement does not guarantee by
/// itself (taking a card away or changing the order can leave a later one without room).
/// </summary>
public sealed class NotchEditor
{
    public NotchEditor(IEnumerable<NotchPage> pages) => Pages = NotchLayout.Normalize(pages);

    public List<NotchPage> Pages { get; private set; }

    /// <summary>
    /// A card being dragged over a cell takes the place in the order that puts it there; the others move to make room. Returns its index
    /// afterwards, which is the one it had when no order puts it over the cell (or it is already there, so that it does not flicker).
    /// </summary>
    public int Drag(int page, int from, int column, int row)
    {
        if (!Has(page, from)) return from;
        var sizes = Sizes(Pages[page]);
        if (Covers(NotchLayout.Arrange(sizes)[from], column, row)) return from;

        // The nearest place in the order first: it disturbs the fewest cards.
        foreach (int to in Enumerable.Range(0, sizes.Count).Where(i => i != from).OrderBy(i => Math.Abs(i - from)))
        {
            var moved = sizes.ToList();
            moved.RemoveAt(from);
            moved.Insert(to, sizes[from]);
            var placements = NotchLayout.Arrange(moved);
            if (placements.Any(p => p is null) || !Covers(placements[to], column, row)) continue;
            NotchLayout.Move(Pages, page, from, to);
            return to;
        }
        return from;
    }

    /// <summary>Removes a card; a page left empty goes away too (but the last page stays).</summary>
    public bool Remove(int page, int card)
    {
        if (!Has(page, card)) return false;
        NotchLayout.Remove(Pages, page, card);
        Repack();
        return true;
    }

    /// <summary>Gives the card the next of the sizes its kind has that the page has room for. False when there is no other.</summary>
    public bool NextSize(int page, int card)
    {
        if (!Has(page, card) || NotchCatalog.Find(Pages[page].Cards[card].Kind) is not { } kind) return false;
        var now = new NotchSize(Pages[page].Cards[card].Cols, Pages[page].Cards[card].Rows);
        int at = kind.Sizes.ToList().IndexOf(now);
        for (int step = 1; step < kind.Sizes.Count; step++)
        {
            if (NotchLayout.Resize(Pages, page, card, kind.Sizes[(at + step) % kind.Sizes.Count])) return true;
        }
        return false;
    }

    /// <summary>
    /// Adds a new card to the page on show when it fits there, or else to the first page with room, or to a new one. Returns the page it
    /// went to, or null when the notch is full.
    /// </summary>
    public int? Add(string kindId, int preferredPage, string arg = "")
    {
        var card = NotchCatalog.NewCard(kindId, arg);
        if (preferredPage >= 0 && preferredPage < Pages.Count && NotchLayout.Fits(Pages[preferredPage], card))
        {
            Pages[preferredPage].Cards.Add(card);
            return preferredPage;
        }
        if (!NotchLayout.Add(Pages, card)) return null;
        return Pages.FindIndex(p => p.Cards.Contains(card));
    }

    /// <summary>
    /// Takes a card to the end of another page; <paramref name="target"/> equal to the number of pages makes a new one. Returns the page
    /// the card ended up on (its index changes when the page it left goes away), or null when nothing moved.
    /// </summary>
    public int? MoveToPage(int page, int card, int target)
    {
        if (!Has(page, card) || target == page || target < 0 || target > Pages.Count) return null;
        var moving = Pages[page].Cards[card];
        NotchPage to;
        if (target == Pages.Count)
        {
            // A card alone on its page going to a new one would change nothing.
            if (Pages.Count >= NotchLayout.MaxPages || Pages[page].Cards.Count == 1) return null;
            Pages.Add(to = new NotchPage());
        }
        else
        {
            to = Pages[target];
            if (!NotchLayout.Fits(to, moving)) return null;
        }
        to.Cards.Add(moving);
        NotchLayout.Remove(Pages, page, card);
        int index = Pages.IndexOf(to);   // before repacking, which copies the pages
        Repack();
        return index;
    }

    /// <summary>The cards that lost their room go to the next page instead of vanishing.</summary>
    private void Repack()
    {
        if (Pages.Any(p => NotchLayout.Arrange(Sizes(p)).Any(spot => spot is null))) Pages = NotchLayout.Normalize(Pages);
    }

    private bool Has(int page, int card) => page >= 0 && page < Pages.Count && card >= 0 && card < Pages[page].Cards.Count;

    private static List<NotchSize> Sizes(NotchPage page) => page.Cards.Select(c => new NotchSize(c.Cols, c.Rows)).ToList();

    private static bool Covers(NotchPlacement? placement, int column, int row) =>
        placement is { } p && column >= p.Column && column < p.Column + p.Cols && row >= p.Row && row < p.Row + p.Rows;
}
