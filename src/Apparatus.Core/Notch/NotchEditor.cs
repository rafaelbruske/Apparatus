namespace Apparatus.Core.Notch;

/// <summary>
/// The changes made to the notch while it is in edit mode, on a copy of the pages: nothing is saved until the user says so, and giving up
/// is just throwing this away. Every operation leaves every card with a place of its own.
/// </summary>
public sealed class NotchEditor
{
    // The card in the hand and where the cards of its page were when it got there: the others make room from those places, so that passing
    // over them leaves no trace.
    private NotchCard? _held;
    private Dictionary<NotchCard, NotchPlacement>? _before;
    private bool _dragged;

    public NotchEditor(IEnumerable<NotchPage> pages, NotchGrid? grid = null)
    {
        Grid = grid ?? NotchGrid.Wide;
        Pages = NotchLayout.Normalize(pages, Grid);
    }

    /// <summary>The grid the pages are laid on: wide on the top and bottom edges, tall on the sides.</summary>
    public NotchGrid Grid { get; }

    public List<NotchPage> Pages { get; private set; }

    /// <summary>
    /// A card being dragged has its top-left corner at this cell now: it takes that place (kept inside the grid), and the cards in its way
    /// make room. True when something moved; false also when they cannot make room, and then everything stays as it was. Call
    /// <see cref="Drop"/> when the card is let go.
    /// </summary>
    public bool Drag(int page, int card, int column, int row)
    {
        if (!Has(page, card)) return false;
        var cards = Pages[page].Cards;
        if (!ReferenceEquals(cards[card], _held) || _before is null)
        {
            var now = NotchLayout.Arrange(cards, Grid);
            if (now.Any(spot => spot is null)) return false;
            _held = cards[card];
            _before = cards.Select((c, i) => (c, spot: now[i]!.Value)).ToDictionary(x => x.c, x => x.spot);
        }
        if (NotchLayout.TryPlace(cards.Select(c => _before[c]).ToList(), card, column, row, Grid) is not { } after) return false;

        bool moved = false;
        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i].Column == after[i].Column && cards[i].Row == after[i].Row) continue;
            (cards[i].Column, cards[i].Row) = (after[i].Column, after[i].Row);
            moved = true;
        }
        _dragged |= moved;
        return moved;
    }

    /// <summary>The card in the hand was let go: the cards are listed in the order they are read on the panel.</summary>
    public void Drop()
    {
        if (_dragged)
        {
            foreach (var page in Pages)
            {
                var ordered = page.Cards.OrderBy(c => c.Row).ThenBy(c => c.Column).ToList();
                page.Cards.Clear();
                page.Cards.AddRange(ordered);
            }
        }
        _held = null;
        _before = null;
        _dragged = false;
    }

    /// <summary>The cards or their sizes changed: the places remembered for the card in the hand are no longer theirs.</summary>
    private void Forget() => (_held, _before) = (null, null);

    /// <summary>The held card is leaving its page: the cards that made room for it go back.</summary>
    private void PutBack()
    {
        if (_before is not null)
        {
            foreach (var (card, spot) in _before) (card.Column, card.Row) = (spot.Column, spot.Row);
        }
        _held = null;
        _before = null;
    }

    /// <summary>Removes a card; a page left empty goes away too (but the last page stays).</summary>
    public bool Remove(int page, int card)
    {
        if (!Has(page, card)) return false;
        Forget();
        NotchLayout.Remove(Pages, page, card);
        Repack();
        return true;
    }

    /// <summary>Gives the card the next of the sizes its kind has that the page has room for. False when there is no other.</summary>
    public bool NextSize(int page, int card)
    {
        if (!Has(page, card) || NotchCatalog.Find(Pages[page].Cards[card].Kind) is not { } kind) return false;
        Forget();
        var now = new NotchSize(Pages[page].Cards[card].Cols, Pages[page].Cards[card].Rows);
        int at = kind.Sizes.ToList().IndexOf(now);
        for (int step = 1; step < kind.Sizes.Count; step++)
        {
            if (NotchLayout.Resize(Pages, page, card, kind.Sizes[(at + step) % kind.Sizes.Count], Grid)) return true;
        }
        return false;
    }

    /// <summary>
    /// Adds a new card to the page on show when it fits there, or else to the first page with room, or to a new one. Returns the page it
    /// went to, or null when the notch is full.
    /// </summary>
    public int? Add(string kindId, int preferredPage, string arg = "")
    {
        Forget();
        var card = NotchCatalog.NewCard(kindId, arg);
        if (preferredPage >= 0 && preferredPage < Pages.Count && NotchLayout.Fits(Pages[preferredPage], card, Grid))
        {
            Pages[preferredPage].Cards.Add(card);
            NotchLayout.Pin(Pages[preferredPage], Grid);
            return preferredPage;
        }
        if (!NotchLayout.Add(Pages, card, Grid)) return null;
        return Pages.FindIndex(p => p.Cards.Contains(card));
    }

    /// <summary>
    /// Takes a card to the end of another page. A <paramref name="target"/> one past the last page makes a new one there, and -1 makes a
    /// new one before the first. Returns the page the card ended up on (indices change when the page it left goes away), or null when
    /// nothing moved: no room, too many pages, or the card would end up where it was.
    /// </summary>
    public int? MoveToPage(int page, int card, int target)
    {
        if (!Has(page, card) || target == page || target < -1 || target > Pages.Count) return null;
        var moving = Pages[page].Cards[card];
        NotchPage to;
        if (target == -1 || target == Pages.Count)
        {
            // A card alone on the page at that end would only get the same page again; alone elsewhere, its page goes away.
            bool alone = Pages[page].Cards.Count == 1;
            if (alone ? page == (target < 0 ? 0 : Pages.Count - 1) : Pages.Count >= NotchLayout.MaxPages) return null;
            to = new NotchPage();
            if (target < 0)
            {
                Pages.Insert(0, to);
                page++;
            }
            else Pages.Add(to);
        }
        else
        {
            to = Pages[target];
            if (!NotchLayout.Fits(to, moving, Grid)) return null;
        }
        PutBack();
        to.Cards.Add(moving);
        NotchLayout.Pin(to, Grid);   // at the same place when it is free there
        NotchLayout.Remove(Pages, page, card);
        int index = Pages.IndexOf(to);   // before repacking, which copies the pages
        Repack();
        return index;
    }

    /// <summary>The cards that lost their room go to the next page instead of vanishing.</summary>
    private void Repack()
    {
        if (Pages.Any(p => NotchLayout.Arrange(p.Cards, Grid).Any(spot => spot is null))) Pages = NotchLayout.Normalize(Pages, Grid);
    }

    /// <summary>
    /// Carries a card one page on in a direction (1 forward, -1 back): to the next page there with room for it, or else to a new page
    /// past that end. Returns the page it ended up on, or null when there is nowhere to go.
    /// </summary>
    public int? Flip(int page, int card, int direction)
    {
        if (!Has(page, card) || direction is not (1 or -1)) return null;
        for (int target = page + direction; target >= 0 && target < Pages.Count; target += direction)
        {
            if (MoveToPage(page, card, target) is { } moved) return moved;
        }
        return MoveToPage(page, card, direction > 0 ? Pages.Count : -1);
    }

    /// <summary>Puts a page, with its cards, at another place among the pages. False when nothing moved.</summary>
    public bool MovePage(int from, int to)
    {
        if (from < 0 || from >= Pages.Count || to < 0 || to >= Pages.Count || from == to) return false;
        var page = Pages[from];
        Pages.RemoveAt(from);
        Pages.Insert(to, page);
        return true;
    }

    /// <summary>Removes a page and the cards on it. The only page stays.</summary>
    public bool RemovePage(int page)
    {
        if (page < 0 || page >= Pages.Count || Pages.Count == 1) return false;
        Pages.RemoveAt(page);
        return true;
    }

    /// <summary>Changes what a card needs to know (the drive it shows, the action it runs). False when nothing changed.</summary>
    public bool SetArg(int page, int card, string arg)
    {
        if (!Has(page, card) || Pages[page].Cards[card].Arg == arg) return false;
        Pages[page].Cards[card].Arg = arg;
        return true;
    }

    private bool Has(int page, int card) => page >= 0 && page < Pages.Count && card >= 0 && card < Pages[page].Cards.Count;
}
