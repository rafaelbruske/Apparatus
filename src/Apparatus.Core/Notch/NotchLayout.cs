namespace Apparatus.Core.Notch;

/// <summary>A card the user placed on a page of the notch.</summary>
public sealed class NotchCard
{
    /// <summary>
    /// The id of an entry of <see cref="NotchCatalog"/>. A string, not an enum, so a settings file written by a newer version (with a
    /// kind this one does not know) still loads: <see cref="NotchLayout.Normalize"/> drops what it does not know.
    /// </summary>
    public string Kind { get; set; } = "";

    public int Cols { get; set; } = 1;

    public int Rows { get; set; } = 1;

    /// <summary>What the kind needs to know: the Uid of the action to run (the same on every computer, unlike its row id), the drive to show. Empty for the kinds that need nothing.</summary>
    public string Arg { get; set; } = "";

    public NotchCard Clone() => new() { Kind = Kind, Cols = Cols, Rows = Rows, Arg = Arg };
}

/// <summary>One screen of cards; the notch pages through them.</summary>
public sealed class NotchPage
{
    public List<NotchCard> Cards { get; set; } = new();
}

/// <summary>A card's size in grid cells.</summary>
public readonly record struct NotchSize(int Cols, int Rows);

/// <summary>Where a card sits on its page, in grid cells.</summary>
public readonly record struct NotchPlacement(int Column, int Row, int Cols, int Rows);

/// <summary>What a kind of card is: its name, its icon, the sizes it can take and whether it needs an argument.</summary>
public sealed record NotchCardKind(string Id, string Name, string Glyph, IReadOnlyList<NotchSize> Sizes, string? ArgLabel = null)
{
    /// <summary>The size a new card of this kind starts with.</summary>
    public NotchSize DefaultSize => Sizes[0];

    public bool AllowsSize(int cols, int rows) => Sizes.Contains(new NotchSize(cols, rows));
}

/// <summary>The kinds of card there are. Adding a kind is adding a line here and a builder in the app.</summary>
public static class NotchCatalog
{
    /// <summary>The argument of a media card that shows the cover over the whole card (blurred); empty is the small cover beside the texts.</summary>
    public const string MediaCover = "cover";

    public const string Clock = "clock", Date = "date", Timer = "timer", Counter = "counter", Media = "media", Clipboard = "clipboard",
        Disk = "disk", Launcher = "launcher", Capture = "capture", Settings = "settings", Action = "action",
        Notes = "notes", Tasks = "tasks", Metrics = "metrics", Weather = "weather", Shutdown = "shutdown", App = "app";

    private static NotchSize S(int cols, int rows) => new(cols, rows);

    public static IReadOnlyList<NotchCardKind> Kinds { get; } = new NotchCardKind[]
    {
        new(Timer, "Timer", "\uE916", new[] { S(2, 1) }),
        new(Media, "Mídia que está tocando", "\uE8D6", new[] { S(2, 2), S(3, 1), S(4, 1) }),
        new(Clipboard, "Área de transferência", "\uE8C8", new[] { S(2, 2), S(2, 1), S(3, 1) }),
        new(Clock, "Relógio", "\uE823", new[] { S(2, 2), S(1, 1), S(2, 1) }),
        new(Date, "Data", "\uE787", new[] { S(1, 1), S(2, 1) }),
        new(Counter, "Contador", "\uE710", new[] { S(1, 1) }),
        new(Notes, "Nota rápida", "\uE70B", new[] { S(2, 2), S(3, 2), S(4, 2) }),
        new(Tasks, "Tarefas", "\uE9D5", new[] { S(2, 2), S(3, 2) }),
        new(Disk, "Espaço em disco", "\uEDA2", new[] { S(2, 1), S(1, 1) }, "Unidade (por exemplo C:)"),
        new(Metrics, "Desempenho do PC", "\uE9D9", new[] { S(2, 2), S(2, 1) }),
        new(Weather, "Previsão do tempo", "\uE753", new[] { S(2, 1), S(2, 2) }),
        new(Shutdown, "Desligar o PC", "\uE7E8", new[] { S(2, 2) }),
        new(Launcher, "Busca do Apparatus", "\uE721", new[] { S(1, 1), S(2, 1) }),
        new(Capture, "Captura de tela", "\uE722", new[] { S(1, 1), S(2, 1) }),
        new(Settings, "Configurações", "\uE713", new[] { S(1, 1), S(2, 1) }),
        new(Action, "Uma das suas ações", "\uE768", new[] { S(1, 1), S(2, 1) }, "Ação"),
        new(App, "Abrir um aplicativo", "\uE71D", new[] { S(1, 1), S(2, 1) }, "Aplicativo"),
    };

    public static NotchCardKind? Find(string? id) => Kinds.FirstOrDefault(k => string.Equals(k.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>A new card of a kind, at its default size.</summary>
    public static NotchCard NewCard(string kindId, string arg = "")
    {
        var kind = Find(kindId) ?? throw new ArgumentException("Unknown notch card kind: " + kindId, nameof(kindId));
        return new NotchCard { Kind = kind.Id, Cols = kind.DefaultSize.Cols, Rows = kind.DefaultSize.Rows, Arg = arg };
    }
}

/// <summary>The drive a disk card shows.</summary>
public static class NotchDrive
{
    public const string Default = "C:";

    /// <summary>The drive as it is shown and asked for ("D:"), from what was saved for the card; <see cref="Default"/> when nothing was.</summary>
    public static string Name(string? arg)
    {
        string drive = (arg ?? "").Trim().TrimEnd('\\', '/');
        if (drive.Length == 0) return Default;
        bool letter = char.IsAsciiLetter(drive[0]) && (drive.Length == 1 || (drive.Length == 2 && drive[1] == ':'));
        return letter ? char.ToUpperInvariant(drive[0]) + ":" : drive;
    }
}

/// <summary>
/// The grid of the notch and the rules that keep a layout valid. The layout is a list of pages; each page is a grid of
/// <see cref="Columns"/> by <see cref="MaxRows"/> cells and its cards are placed in order, each in the first free spot.
/// </summary>
public static class NotchLayout
{
    public const int Columns = 8;
    /// <summary>Every page has this many rows and the panel is always this tall, whatever is on it.</summary>
    public const int MaxRows = 2;
    public const int MaxPages = 5;

    /// <summary>
    /// Places cards on a grid, in order, each at the first free spot (left to right, then top to bottom). A card that does not fit
    /// gets null.
    /// </summary>
    public static IReadOnlyList<NotchPlacement?> Arrange(IReadOnlyList<NotchSize> cards, int columns = Columns, int maxRows = MaxRows)
    {
        var taken = new bool[maxRows, columns];
        var result = new NotchPlacement?[cards.Count];
        for (int i = 0; i < cards.Count; i++)
        {
            var (cols, rows) = (cards[i].Cols, cards[i].Rows);
            if (cols < 1 || rows < 1 || cols > columns || rows > maxRows) continue;
            for (int r = 0; r + rows <= maxRows && result[i] is null; r++)
            {
                for (int c = 0; c + cols <= columns; c++)
                {
                    if (!IsFree(taken, r, c, rows, cols)) continue;
                    for (int dr = 0; dr < rows; dr++)
                        for (int dc = 0; dc < cols; dc++) taken[r + dr, c + dc] = true;
                    result[i] = new NotchPlacement(c, r, cols, rows);
                    break;
                }
            }
        }
        return result;
    }

    private static bool IsFree(bool[,] taken, int row, int column, int rows, int cols)
    {
        for (int dr = 0; dr < rows; dr++)
            for (int dc = 0; dc < cols; dc++)
                if (taken[row + dr, column + dc]) return false;
        return true;
    }

    public static bool Fits(NotchPage page, NotchCard card)
    {
        var sizes = page.Cards.Select(c => new NotchSize(c.Cols, c.Rows)).Append(new NotchSize(card.Cols, card.Rows)).ToList();
        return Arrange(sizes)[^1] is not null;
    }

    /// <summary>
    /// The layout of a first run: two pages, close to what the notch was drawn as. The order matters, since each card takes the first free spot:
    /// timer, media and clipboard side by side, the small cards in the last columns and the disk under the timer.
    /// </summary>
    public static List<NotchPage> CreateDefault() => new()
    {
        new NotchPage
        {
            Cards =
            {
                NotchCatalog.NewCard(NotchCatalog.Timer),
                NotchCatalog.NewCard(NotchCatalog.Media),
                NotchCatalog.NewCard(NotchCatalog.Clipboard),
                NotchCatalog.NewCard(NotchCatalog.Launcher),
                NotchCatalog.NewCard(NotchCatalog.Date),
                NotchCatalog.NewCard(NotchCatalog.Disk, "C:"),
                NotchCatalog.NewCard(NotchCatalog.Capture),
            },
        },
        new NotchPage
        {
            Cards =
            {
                NotchCatalog.NewCard(NotchCatalog.Clock),
                NotchCatalog.NewCard(NotchCatalog.Counter),
            },
        },
    };

    /// <summary>
    /// A copy of the pages that is safe to draw: kinds this version does not know are dropped, a size the kind cannot take goes back to its
    /// default, a card that does not fit its page moves on to the next one (a new page, up to <see cref="MaxPages"/>; after that it is
    /// dropped) and pages left empty are removed. Never returns fewer than one page. Null gives the default layout.
    /// </summary>
    public static List<NotchPage> Normalize(IEnumerable<NotchPage>? pages)
    {
        if (pages is null) return CreateDefault();

        var pending = new List<NotchCard>();
        var result = new List<NotchPage>();
        foreach (var source in pages)
        {
            foreach (var card in source?.Cards ?? new())
            {
                if (card is null || NotchCatalog.Find(card.Kind) is not { } kind) continue;
                var clean = card.Clone();
                clean.Kind = kind.Id;
                clean.Arg = clean.Arg?.Trim() ?? "";
                if (!kind.AllowsSize(clean.Cols, clean.Rows)) (clean.Cols, clean.Rows) = (kind.DefaultSize.Cols, kind.DefaultSize.Rows);
                pending.Add(clean);
            }
            // A page boundary is kept: the cards of this source page make a page of their own. What does not fit stays in `pending`
            // and goes in front of the next page's cards.
            if (pending.Count > 0) result.Add(Fill(pending));
        }

        // What is still left after the last page goes on to new pages.
        while (pending.Count > 0 && result.Count < MaxPages) result.Add(Fill(pending));

        if (result.Count == 0) result.Add(new NotchPage());
        return result.Take(MaxPages).ToList();
    }

    /// <summary>Takes from the front of <paramref name="pending"/> the cards that fit one page; the rest stay in the list.</summary>
    private static NotchPage Fill(List<NotchCard> pending)
    {
        var page = new NotchPage();
        var rest = new List<NotchCard>();
        foreach (var card in pending)
        {
            if (Fits(page, card)) page.Cards.Add(card);
            else rest.Add(card);
        }
        pending.Clear();
        pending.AddRange(rest);
        return page;
    }

    // ------------------------------------------------------------ editing (used by the settings page)

    /// <summary>Adds a card to the first page with room, or to a new page. False when every page is full and there are already <see cref="MaxPages"/>.</summary>
    public static bool Add(List<NotchPage> pages, NotchCard card)
    {
        foreach (var page in pages)
        {
            if (!Fits(page, card)) continue;
            page.Cards.Add(card);
            return true;
        }
        if (pages.Count >= MaxPages) return false;
        pages.Add(new NotchPage { Cards = { card } });
        return true;
    }

    /// <summary>
    /// Adds a card to a page of its own after the others. False when there are already <see cref="MaxPages"/>. An empty page is not kept
    /// (see <see cref="Normalize"/>), so a new page comes into being together with its first card.
    /// </summary>
    public static bool AddOnNewPage(List<NotchPage> pages, NotchCard card)
    {
        if (pages.Count >= MaxPages) return false;
        pages.Add(new NotchPage { Cards = { card } });
        return true;
    }

    /// <summary>Whether two layouts show the same cards, in the same order, sizes and pages.</summary>
    public static bool Same(IReadOnlyList<NotchPage> first, IReadOnlyList<NotchPage> second) =>
        first.Count == second.Count && first.Zip(second).All(pair =>
            pair.First.Cards.Select(Key).SequenceEqual(pair.Second.Cards.Select(Key)));

    private static (string, int, int, string) Key(NotchCard card) => (card.Kind, card.Cols, card.Rows, card.Arg);

    /// <summary>Removes a card; a page left empty goes away too (but the last page stays).</summary>
    public static void Remove(List<NotchPage> pages, int pageIndex, int cardIndex)
    {
        if (pageIndex < 0 || pageIndex >= pages.Count || cardIndex < 0 || cardIndex >= pages[pageIndex].Cards.Count) return;
        pages[pageIndex].Cards.RemoveAt(cardIndex);
        if (pages[pageIndex].Cards.Count == 0 && pages.Count > 1) pages.RemoveAt(pageIndex);
    }

    /// <summary>Moves a card to another place in its page's order (the order is the order of the placement). Returns false when nothing moved.</summary>
    public static bool Move(List<NotchPage> pages, int pageIndex, int from, int to)
    {
        if (pageIndex < 0 || pageIndex >= pages.Count) return false;
        var cards = pages[pageIndex].Cards;
        if (from < 0 || from >= cards.Count || to < 0 || to >= cards.Count || from == to) return false;
        var card = cards[from];
        cards.RemoveAt(from);
        cards.Insert(to, card);
        return true;
    }

    /// <summary>Gives a card another size when its kind allows it and the page still has room for it. Returns false otherwise.</summary>
    public static bool Resize(List<NotchPage> pages, int pageIndex, int cardIndex, NotchSize size)
    {
        if (pageIndex < 0 || pageIndex >= pages.Count || cardIndex < 0 || cardIndex >= pages[pageIndex].Cards.Count) return false;
        var card = pages[pageIndex].Cards[cardIndex];
        if (NotchCatalog.Find(card.Kind) is not { } kind || !kind.AllowsSize(size.Cols, size.Rows)) return false;

        var trial = new NotchPage { Cards = pages[pageIndex].Cards.Select(c => c.Clone()).ToList() };
        trial.Cards[cardIndex].Cols = size.Cols;
        trial.Cards[cardIndex].Rows = size.Rows;
        var placements = Arrange(trial.Cards.Select(c => new NotchSize(c.Cols, c.Rows)).ToList());
        if (placements.Any(p => p is null)) return false;

        card.Cols = size.Cols;
        card.Rows = size.Rows;
        return true;
    }
}
