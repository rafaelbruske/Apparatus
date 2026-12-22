using Apparatus.Core;
using Apparatus.Core.Notch;
using Apparatus.Native;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Apparatus.App;

/// <summary>
/// The edit mode of the panel, turned on by the pencil: the cards stop working and can be dragged, resized, removed and added, on the
/// panel itself. Dragging uses plain pointer events: the list controls that reorder by themselves want items of one size.
/// </summary>
public sealed partial class NotchWindow
{
    private const double DragStartDip = 4;
    private const double Step0 = CellDip + GapDip;

    private NotchEditor? _editor;
    private readonly List<List<EditItem>> _items = new();
    private DragState? _drag;
    private FrameworkElement? _catalog;
    // What is being dragged floats here, above the pages: it stays in the hand while they change under it.
    private readonly Canvas _float = new() { IsHitTestVisible = false };
    private Border? _edgeTop, _edgeBottom;
    private string? _edgeHint;   // what the strip says now, so that it is not written again on every tick
    private DispatcherQueueTimer? _dragTimer;
    private readonly NotchEdgeDwell _dwell = new();

    public bool IsEditing => _editor is not null;

    /// <summary>The pages as edited so far.</summary>
    public List<NotchPage> EditedPages => _editor?.Pages ?? throw new InvalidOperationException("The notch is not being edited");

    private sealed record EditItem(NotchCard Card, FrameworkElement View, Grid Layer);

    private sealed class DragState
    {
        public required int Page { get; set; }
        public required EditItem Item { get; init; }
        /// <summary>Where the pointer was when the button went down, on the panel.</summary>
        public Point Start { get; init; }
        /// <summary>Where on the card it was taken, so that it does not jump to the pointer.</summary>
        public Point Grab { get; init; }
        public bool Moving { get; set; }
        public Border? Placeholder { get; set; }
        public Grid? Ghost { get; set; }
    }

    public void BeginEdit(IReadOnlyList<NotchPage> pages)
    {
        _editor = new NotchEditor(pages, _grid);
        Redraw();
    }

    /// <summary>Leaves the edit mode, showing the pages given: the edited ones, or the saved ones when the user gave up.</summary>
    public void EndEdit(IReadOnlyList<NotchPage> pages)
    {
        DropDrag();
        _catalog = null;
        _editor = null;
        _pageHost.Visibility = Visibility.Visible;
        Rebuild(pages);
    }

    private void Redraw()
    {
        if (_editor is null) return;
        DropDrag();
        _catalog = null;
        _pageHost.Visibility = Visibility.Visible;
        Rebuild(_editor.Pages);
    }

    /// <summary>Forgets any drag in progress and takes what was floating off the panel.</summary>
    private void DropDrag()
    {
        _drag = null;
        _editor?.Drop();
        _dragTimer?.Stop();
        _dwell.Reset();
        _float.Children.Clear();
        _edgeTop = _edgeBottom = null;
        _edgeHint = null;
    }

    /// <summary>
    /// Runs after the current handler ends. An exception in a queued callback takes the program down without reaching its handler for
    /// the errors of the interface, so it is caught and logged here.
    /// </summary>
    private void Later(Action action) => DispatcherQueue.TryEnqueue(() =>
    {
        try { action(); }
        catch (Exception ex) { AppLog.Error("Notch: an edit step failed", ex); }
    });

    /// <summary>A rebuild inside a pointer or click handler would take away the element that is raising it: it waits for the handler to end.</summary>
    private void RedrawSoon(string? hintTitle = null, string? hint = null) => Later(() =>
    {
        Redraw();
        if (hintTitle is not null) ShowHint(hintTitle, hint);
    });

    // ------------------------------------------------------------------------ the layer over each card

    private Grid BuildEditLayer(int page, NotchCard card)
    {
        var kind = NotchCatalog.Find(card.Kind)!;
        var layer = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)), CornerRadius = new CornerRadius(14) };
        layer.Children.Add(new Rectangle
        {
            RadiusX = 14, RadiusY = 14, Stroke = new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 3, 3 }, IsHitTestVisible = false,
        });
        layer.Children.Add(new FontIcon
        {
            Glyph = "", FontSize = 12, IsHitTestVisible = false, Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        });

        var remove = EditButton("", "Remover", $"Tira o cartão “{kind.Name}” do notch.", () =>
        {
            _editor?.Remove(page, _editor.Pages[page].Cards.IndexOf(card));
            RedrawSoon();
        });
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        remove.VerticalAlignment = VerticalAlignment.Top;
        layer.Children.Add(remove);

        if (kind.Sizes.Count > 1)
        {
            var resize = EditButton("", "Tamanho", "Passa para o próximo tamanho deste cartão.", () =>
            {
                if (_editor?.NextSize(page, _editor.Pages[page].Cards.IndexOf(card)) == true) RedrawSoon();
                else ShowHint("Sem espaço", "A página não tem lugar para outro tamanho deste cartão.");
            });
            resize.HorizontalAlignment = HorizontalAlignment.Right;
            resize.VerticalAlignment = VerticalAlignment.Bottom;
            layer.Children.Add(resize);
        }

        if (card.Kind == NotchCatalog.Disk)
        {
            var drive = EditButton("\uE8AB", "Trocar a unidade", $"Mostra a unidade {NotchDrive.Name(card.Arg)}. Clique para escolher outra.",
                () => Later(() => PickDrive(chosen => SetArg(page, card, chosen))));
            drive.HorizontalAlignment = HorizontalAlignment.Left;
            drive.VerticalAlignment = VerticalAlignment.Bottom;
            layer.Children.Add(drive);
        }
        else if (card.Kind == NotchCatalog.Action)
        {
            string now = _owner.FindAction(card.Arg) is { } action ? $"Roda “{action.Name}”." : "A ação deste cartão não existe mais.";
            var swap = EditButton("\uE8AB", "Trocar a ação", now + " Clique para escolher outra.",
                () => Later(() => PickAction(uid => SetArg(page, card, uid))));
            swap.HorizontalAlignment = HorizontalAlignment.Left;
            swap.VerticalAlignment = VerticalAlignment.Bottom;
            layer.Children.Add(swap);
        }

        else if (card.Kind == NotchCatalog.Media)
        {
            var current = NotchMediaLook.Parse(card.Arg);
            var look = EditButton("\uE713", "Desfoque da capa", $"A capa cobre o cartão, com {current.Blur}% de desfoque. Clique para mudar.",
                () => Later(() => PickMediaLook(chosen => SetArg(page, card, chosen), current)));
            look.HorizontalAlignment = HorizontalAlignment.Left;
            look.VerticalAlignment = VerticalAlignment.Bottom;
            layer.Children.Add(look);
        }
        else if (card.Kind == NotchCatalog.App)
        {
            string now = card.Arg.Length == 0 ? "Nenhum aplicativo escolhido."
                : $"Abre {Apparatus.Core.Actions.AppSuggestions.NameOf(_owner.Services.Apps.All, card.Arg) ?? NotchApps.NameOfFile(card.Arg)}.";
            var swap = EditButton("\uE8AB", "Trocar o aplicativo", now + " Clique para escolher outro.", () => Later(() => PickApp(target => SetArg(page, card, target))));
            swap.HorizontalAlignment = HorizontalAlignment.Left;
            swap.VerticalAlignment = VerticalAlignment.Bottom;
            layer.Children.Add(swap);
        }
        else if (card.Kind == NotchCatalog.Weather)
        {
            string now = _owner.PlaceInUse is { } place ? $"Mostra {place.Label}." : "Nenhuma cidade escolhida.";
            var city = EditButton("\uE721", "Escolher a cidade", now + " Clique para buscar outra.", () => Later(PickCity));
            city.HorizontalAlignment = HorizontalAlignment.Left;
            city.VerticalAlignment = VerticalAlignment.Bottom;
            layer.Children.Add(city);
        }

        layer.PointerEntered += (_, _) => { if (_drag is null) ShowHint(kind.Name, "Arraste para mover; na borda, muda de página."); };
        layer.PointerExited += (_, _) => { if (_drag is null) ShowHint(null, null); };
        layer.PointerPressed += (_, e) => StartDrag(page, card, e);
        return layer;
    }

    private Button EditButton(string glyph, string title, string summary, Action click)
    {
        var b = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 10 },
            Width = 22, Height = 22, MinWidth = 0, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(4), CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x20, 0x20, 0x20)), IsTabStop = false, AllowFocusOnInteraction = false,
        };
        b.PointerEntered += (_, _) => ShowHint(title, summary);
        b.PointerExited += (_, _) => ShowHint(null, null);
        b.Click += (_, _) => click();
        return b;
    }

    // ------------------------------------------------------------------------ dragging

    // The drag follows the system pointer on a timer, not the pointer events of the card: those stop at the edge of a window that never
    // takes the focus, and the card changes parents when it is lifted and when the page changes.

    private void StartDrag(int page, NotchCard card, PointerRoutedEventArgs e)
    {
        if (_editor is null || _drag is not null || _catalog is not null) return;
        if (!e.GetCurrentPoint(_root).Properties.IsLeftButtonPressed) return;
        if (_items[page].FirstOrDefault(i => ReferenceEquals(i.Card, card)) is not { } item || Spot(page, card) is not { } spot) return;

        var at = e.GetCurrentPoint(_root).Position;
        _drag = new DragState { Page = page, Item = item, Start = at, Grab = new Point(at.X - GridLeft - spot.Column * Step0, at.Y - PadDip - spot.Row * Step0) };
        if (_dragTimer is null)
        {
            _dragTimer = DispatcherQueue.CreateTimer();
            _dragTimer.Interval = TimeSpan.FromMilliseconds(15);
            _dragTimer.Tick += (_, _) =>
            {
                try { DragTick(); }
                catch (Exception ex)
                {
                    AppLog.Error("Notch: dragging a card failed", ex);
                    Redraw();
                }
            };
        }
        _dragTimer.Start();
        e.Handled = true;
    }

    private Point PointerOnPanel()
    {
        var (x, y) = WindowHelpers.CursorPosition();
        double scale = WindowHelpers.GetScale(_hwnd) * _fit;
        return new Point((x - AppWindow.Position.X) / scale, (y - AppWindow.Position.Y) / scale);
    }

    private void DragTick()
    {
        if (_editor is null || _drag is not { } drag)
        {
            _dragTimer?.Stop();
            return;
        }
        var at = PointerOnPanel();
        if (!NotchNative.IsPrimaryButtonDown())
        {
            EndDrag(at);
            return;
        }
        if (!drag.Moving)
        {
            if (Math.Abs(at.X - drag.Start.X) < DragStartDip && Math.Abs(at.Y - drag.Start.Y) < DragStartDip) return;
            drag.Moving = true;
            Lift(drag);
        }

        // Kept inside the panel: past an edge the window would cut it off, and it should stay in sight while the page turns.
        Canvas.SetLeft(drag.Ghost!, Math.Clamp(at.X - drag.Grab.X, 0, WidthDip - drag.Ghost!.Width));
        Canvas.SetTop(drag.Ghost!, Math.Clamp(at.Y - drag.Grab.Y, 0, HeightDip - drag.Ghost!.Height));

        int dot = DotAt(at);
        HighlightDot(dot);
        drag.Ghost!.Opacity = dot < 0 ? 1 : 0.4;   // let the dot under it show
        int side = dot < 0 && at.X >= 0 && at.X < WidthDip ? NotchEdgeDwell.Side(at.Y, PadDip, PadDip + GridHeight) : 0;
        ShowEdge(drag, side);

        int turn = _dwell.Tick(side, Environment.TickCount64);
        if (turn != 0)
        {
            FlipPage(drag, turn);
        }
        else if (side == 0 && dot < 0 && at.X >= GridLeft && at.X < GridLeft + GridWidth)
        {
            // The cell the corner of the card in the hand is nearest to, so that it lands where it is seen.
            int column = (int)Math.Round((Canvas.GetLeft(drag.Ghost) - GridLeft) / Step0), row = (int)Math.Round((Canvas.GetTop(drag.Ghost) - PadDip) / Step0);
            if (_editor.Drag(drag.Page, _editor.Pages[drag.Page].Cards.IndexOf(drag.Item.Card), column, row)) Place(drag);
        }
    }

    /// <summary>Takes the card off the page to float under the pointer, and marks the place it would be dropped on.</summary>
    private void Lift(DragState drag)
    {
        var (view, layer) = (drag.Item.View, drag.Item.Layer);
        var spot = Spot(drag.Page, drag.Item.Card)!.Value;
        _pages[drag.Page].Children.Remove(view);
        _pages[drag.Page].Children.Remove(layer);

        drag.Ghost = new Grid { Width = spot.Cols * Step0 - GapDip, Height = spot.Rows * Step0 - GapDip };
        drag.Ghost.Children.Add(view);
        drag.Ghost.Children.Add(layer);

        _edgeTop = EdgeBar(5);
        _edgeBottom = EdgeBar(PadDip + GridHeight + 3);
        _float.Children.Add(_edgeTop);
        _float.Children.Add(_edgeBottom);
        _float.Children.Add(drag.Ghost);
        ShowFloat();
        MarkPlace(drag);
    }

    private void ShowFloat()
    {
        Grid.SetRowSpan(_float, 2);
        Canvas.SetZIndex(_float, 30);
        if (!_root.Children.Contains(_float)) _root.Children.Add(_float);
    }

    private void MarkPlace(DragState drag)
    {
        drag.Placeholder = new Border
        {
            CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), IsHitTestVisible = false,
            BorderBrush = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"],
        };
        _pages[drag.Page].Children.Add(drag.Placeholder);
        Place(drag);
    }

    /// <summary>The strips above and below the cards that turn the page, shown faintly while dragging.</summary>
    private Border EdgeBar(double top)
    {
        var bar = new Border
        {
            Width = GridWidth, Height = 5, CornerRadius = new CornerRadius(2.5), Opacity = 0.25,
            Background = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"],
        };
        Canvas.SetLeft(bar, GridLeft);
        Canvas.SetTop(bar, top);
        return bar;
    }

    private void ShowEdge(DragState drag, int side)
    {
        if (_edgeTop is not null) _edgeTop.Opacity = side < 0 ? 1 : 0.25;
        if (_edgeBottom is not null) _edgeBottom.Opacity = side > 0 ? 1 : 0.25;
        var (title, summary) = ("Movendo", "Segure na borda de cima ou de baixo para mudar de página.");
        if (side != 0)
        {
            bool there = side < 0 ? drag.Page > 0 : drag.Page < _editor!.Pages.Count - 1;
            // No new page past the end for a card that already is alone there, or when all the pages there can be are in use.
            bool none = !there && (_editor!.Pages[drag.Page].Cards.Count == 1 || _editor.Pages.Count >= NotchLayout.MaxPages);
            (title, summary) = none
                ? ("Fim das páginas", "Não há para onde levar o cartão deste lado.")
                : (!there ? "Página nova" : side < 0 ? "Página anterior" : "Próxima página", "Segure um instante para levar o cartão.");
        }
        if (title == _edgeHint) return;
        _edgeHint = title;
        ShowHint(title, summary);
    }

    /// <summary>Carries the card in the hand to the page before or after, and shows that page sliding in.</summary>
    private void FlipPage(DragState drag, int direction)
    {
        var editor = _editor!;
        var source = editor.Pages[drag.Page];
        int index = source.Cards.IndexOf(drag.Item.Card);
        if (editor.Flip(drag.Page, index, direction) is not { } target) return;

        _page = target;
        Rebuild(editor.Pages);
        // The page was built again with a new copy of the card being held: the one in the hand stays, the new one goes.
        int at = _items[target].FindIndex(i => ReferenceEquals(i.Card, drag.Item.Card));
        if (at < 0)
        {
            Redraw();
            return;
        }
        _pages[target].Children.Remove(_items[target][at].View);
        _pages[target].Children.Remove(_items[target][at].Layer);
        _items[target][at] = drag.Item;
        drag.Page = target;
        ShowFloat();   // the rebuild cleared the panel
        _edgeHint = null;   // and put the usual line back at the bottom
        MarkPlace(drag);

        int from = editor.Pages.IndexOf(source);   // gone when the card was the last one on it
        if (from >= 0 && from != target) SlidePages(_pages[from], _pages[target], forward: direction > 0);
    }

    /// <summary>Puts every card of the page where it is now, and the mark where the held one would land.</summary>
    private void Place(DragState drag)
    {
        foreach (var item in _items[drag.Page])
        {
            if (Spot(drag.Page, item.Card) is not { } spot) continue;
            if (ReferenceEquals(item.Card, drag.Item.Card))
            {
                if (drag.Placeholder is { } placeholder) At(placeholder, spot);
                continue;
            }
            At(item.View, spot);
            At(item.Layer, spot);
        }
    }

    private static void At(FrameworkElement element, NotchPlacement spot)
    {
        Grid.SetColumn(element, spot.Column);
        Grid.SetRow(element, spot.Row);
        Grid.SetColumnSpan(element, spot.Cols);
        Grid.SetRowSpan(element, spot.Rows);
    }

    private NotchPlacement? Spot(int page, NotchCard card)
    {
        var cards = _editor!.Pages[page].Cards;
        int index = cards.IndexOf(card);
        return index < 0 ? null : NotchLayout.Arrange(cards, _grid)[index];
    }

    /// <summary>Ends the drag with the button released at a point of the panel.</summary>
    private void EndDrag(Point at)
    {
        if (_editor is null || _drag is not { } drag) return;
        _drag = null;
        _dragTimer?.Stop();
        _dwell.Reset();
        if (!drag.Moving) return;

        int target = DotAt(at);
        if (target >= 0 && target != drag.Page)
        {
            int from = _editor.Pages[drag.Page].Cards.IndexOf(drag.Item.Card);
            if (_editor.MoveToPage(drag.Page, from, target) is { } moved) _page = moved;
            else
            {
                RedrawSoon("Sem espaço", "O cartão não cabe nessa página.");
                return;
            }
        }
        RedrawSoon();
    }

    /// <summary>The page dot under a point of the panel, or -1.</summary>
    private int DotAt(Point at)
    {
        for (int i = 0; i < _dots.Children.Count; i++)
        {
            var dot = (FrameworkElement)_dots.Children[i];
            var area = dot.TransformToVisual(_root).TransformBounds(new Rect(0, 0, dot.ActualWidth, dot.ActualHeight));
            if (at.X >= area.X - 8 && at.X <= area.X + area.Width + 6 && at.Y >= area.Y - 1 && at.Y <= area.Y + area.Height + 1) return i;
        }
        return -1;
    }

    private void HighlightDot(int dot)
    {
        for (int i = 0; i < _dots.Children.Count; i++)
        {
            var mark = (FrameworkElement)((Border)_dots.Children[i]).Child;
            mark.Opacity = i == dot ? 1 : i == _page ? 0.95 : 0.3;
            mark.RenderTransform = i == dot ? new ScaleTransform { ScaleX = 1.6, ScaleY = 1.6, CenterX = mark.ActualWidth / 2, CenterY = mark.ActualHeight / 2 } : null;
        }
    }

    // ------------------------------------------------------------------------ the bottom strip and the catalog

    private Grid BuildEditFooter()
    {
        var add = TextButton("", "Adicionar", "Escolhe um cartão novo para o notch.", OpenCatalog, iconOnly: Tall);
        // Only the icon: the strip has no room for a second word beside the line of hints.
        var pageMenu = TextButton("\uE7C3", "Página", "Muda esta página de lugar ou a remove.", OpenPageMenu, iconOnly: true);
        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Tall ? 10 : PadDip, 0, 0, 4),
        };
        left.Children.Add(add);
        left.Children.Add(pageMenu);

        var cancel = TextButton(null, "Cancelar", "Sai da edição sem salvar as mudanças.", () => Later(() => _owner.FinishEdit(save: false)));
        var done = TextButton(null, "Concluir", "Salva as mudanças e volta ao uso normal.", () => Later(() => _owner.FinishEdit(save: true)));
        done.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        done.Height = 28;
        done.MinHeight = 0;
        done.Padding = new Thickness(10, 0, 10, 0);
        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, Tall ? 10 : PadDip, 4),
        };
        right.Children.Add(cancel);
        right.Children.Add(done);

        var footer = new Grid();
        footer.Children.Add(left);
        footer.Children.Add(right);
        footer.Children.Add(_hint);
        return footer;
    }

    private Button TextButton(string? glyph, string text, string summary, Action click, bool iconOnly = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (glyph is not null) content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 11 });
        if (!iconOnly) content.Children.Add(new TextBlock { Text = text, FontSize = 12 });
        var b = new Button
        {
            Content = content, Height = 28, MinWidth = 0, MinHeight = 0, Padding = new Thickness(iconOnly ? 9 : 10, 0, iconOnly ? 9 : 10, 0), IsTabStop = false, AllowFocusOnInteraction = false,
            VerticalAlignment = VerticalAlignment.Center,
        };
        b.PointerEntered += (_, _) => ShowHint(text, summary);
        b.PointerExited += (_, _) => ShowHint(null, null);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>The list of cards to add, over the page: a popup would fight with a window that never takes the focus.</summary>
    private void OpenCatalog()
    {
        if (_drag is not null) return;
        if (_catalog is not null) { CloseCatalog(); return; }
        var tiles = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = Tall ? 3 : 9, ItemWidth = 80, ItemHeight = 74, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var kind in NotchCatalog.Kinds) tiles.Children.Add(Tile(kind));
        ShowCatalog("Adicionar cartão", tiles);
    }

    private Button Tile(NotchCardKind kind)
    {
        var content = new StackPanel { Spacing = 6 };
        content.Children.Add(new FontIcon { Glyph = kind.Glyph, FontSize = 20 });
        content.Children.Add(new TextBlock { Text = kind.Name, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxLines = 2 });
        var b = new Button
        {
            Content = content, Width = 76, Height = 70, Padding = new Thickness(2), CornerRadius = new CornerRadius(10),
            IsTabStop = false, AllowFocusOnInteraction = false,
        };
        b.Click += (_, _) => Choose(kind);
        return b;
    }

    private void Choose(NotchCardKind kind)
    {
        if (kind.Id == NotchCatalog.Disk)
        {
            Later(() => PickDrive(chosen => AddCard(NotchCatalog.Disk, chosen)));   // the list takes the place of the tile just clicked
            return;
        }
        if (kind.Id == NotchCatalog.App)
        {
            Later(() => PickApp(target => AddCard(NotchCatalog.App, target)));
            return;
        }
        if (kind.Id != NotchCatalog.Action)
        {
            AddCard(kind.Id, "");
            return;
        }

        Later(() => PickAction(uid => AddCard(NotchCatalog.Action, uid)));
    }

    /// <summary>The saved actions, to add a card that runs one or to change which one a card runs.</summary>
    private void PickAction(Action<string> chosen)
    {
        if (_drag is not null) return;
        var actions = _owner.Services.Actions.All.Where(a => !string.IsNullOrWhiteSpace(a.Uid)).ToList();
        if (actions.Count == 0)
        {
            ShowHint("Nenhuma ação", "Crie uma ação nas configurações para colocá-la aqui.");
            return;
        }
        var list = ChoiceList();
        foreach (var action in actions)
        {
            string uid = action.Uid;
            list.Children.Add(Choice(action.Name, () => chosen(uid)));
        }
        ShowCatalog("Escolha a ação", new ScrollViewer { Content = list });
    }

    /// <summary>The drives there are now, to add a disk card or to change the one it shows.</summary>
    /// <summary>How blurred the cover behind the media card is. Kept with the edit like the rest: "Concluir" saves it and "Cancelar" drops it.</summary>
    private void PickMediaLook(Action<string> chosen, NotchMediaLook current)
    {
        if (_drag is not null) return;
        // How blurred the cover behind the card is, in percent.
        var levels = new StackPanel { Orientation = Tall ? Orientation.Vertical : Orientation.Horizontal, Spacing = 6 };
        levels.Children.Add(new TextBlock { Text = "Desfoque da capa:", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        foreach (int level in NotchMediaLook.BlurLevels)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = (current.Blur == level ? "✓ " : "") + level + "%", FontSize = 12 },
                Width = 74, Height = 30, IsTabStop = false, AllowFocusOnInteraction = false,
            };
            int picked = level;
            button.Click += (_, _) => chosen(NotchMediaLook.Format(picked));
            levels.Children.Add(button);
        }
        ShowCatalog("Desfoque da capa do cartão de mídia", new ScrollViewer { Content = levels });
    }

    private void PickDrive(Action<string> chosen)
    {
        if (_drag is not null) return;
        var list = ChoiceList();
        foreach (var drive in DriveInfo.GetDrives())
        {
            // Only the letter and the kind: asking for the label of a sleeping disk or an unplugged share can hang.
            string name = NotchDrive.Name(drive.Name), kind = drive.DriveType switch
            {
                DriveType.Fixed => "Disco local",
                DriveType.Removable => "Disco removível",
                DriveType.Network => "Unidade de rede",
                DriveType.CDRom => "CD ou DVD",
                _ => "Unidade",
            };
            list.Children.Add(Choice($"{name}   {kind}", () => chosen(name)));
        }
        ShowCatalog("Escolha a unidade", new ScrollViewer { Content = list });
    }

    /// <summary>
    /// Searches for the city of the weather card, over the cards (the settings page is not needed). The choice is kept with the edit:
    /// "Concluir" saves it and "Cancelar" drops it.
    /// </summary>
    private void PickCity()
    {
        if (_drag is not null) return;
        var box = new TextBox { PlaceholderText = "Nome da cidade", FontSize = 12, MinHeight = 0, Width = Tall ? 236 : 280, MaxLength = 80, Padding = new Thickness(8, 4, 6, 4) };
        // Clicking the box is what gives the panel the keyboard, as in the note card; Esc gives it back.
        box.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => BeginTyping(box)), handledEventsToo: true);
        var search = new Button
        {
            Content = new TextBlock { Text = "Buscar", FontSize = 12 }, Height = 30, MinHeight = 0, IsTabStop = false, AllowFocusOnInteraction = false,
        };
        var status = new TextBlock
        {
            FontSize = 12, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            Text = _owner.PlaceInUse is { } now ? $"Agora: {now.Label}" : "Nenhuma cidade escolhida.",
        };
        var results = ChoiceList();

        async void Search()
        {
            if (!search.IsEnabled) return;
            results.Children.Clear();
            if (box.Text.Trim().Length < 2)
            {
                status.Text = "Digite pelo menos 2 letras.";
                return;
            }
            search.IsEnabled = false;
            status.Text = "Buscando…";
            try
            {
                var found = await NotchWeatherWeb.Client.SearchAsync(box.Text);
                status.Text = found.Count == 0 ? "Nenhuma cidade encontrada." : "Escolha uma:";
                foreach (var place in found) results.Children.Add(Choice(place.Label, () => ChoosePlace(place)));
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Notch: searching for a city failed: {ex.Message}");
                status.Text = "Não foi possível buscar. Verifique a internet.";
            }
            finally { search.IsEnabled = true; }
        }

        search.Click += (_, _) => Search();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; Search(); }
            else if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; EndTyping(giveFocusBack: true); }
        };

        var top = new StackPanel { Orientation = Tall ? Orientation.Vertical : Orientation.Horizontal, Spacing = 8 };
        top.Children.Add(box);
        top.Children.Add(search);
        top.Children.Add(status);
        var content = new Grid { RowSpacing = 8 };
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        content.Children.Add(top);
        var scroll = new ScrollViewer { Content = results };
        Grid.SetRow(scroll, 1);
        content.Children.Add(scroll);
        ShowCatalog("Cidade do tempo", content);
        Later(() => BeginTyping(box));   // so that the name can be typed right away
    }

    /// <summary>
    /// The installed applications, narrowed as the name is typed (Enter takes the first, or a path to a program on a local drive), to add a
    /// card that opens one or to change which one a card opens.
    /// </summary>
    private void PickApp(Action<string> chosen)
    {
        if (_drag is not null) return;
        var apps = _owner.Services.Apps.All;
        var box = new TextBox { PlaceholderText = Tall ? "Nome ou caminho" : "Nome do aplicativo ou caminho do programa", FontSize = 12, MinHeight = 0, Width = Tall ? 236 : 380, MaxLength = 260, Padding = new Thickness(8, 4, 6, 4) };
        box.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => BeginTyping(box)), handledEventsToo: true);
        var status = new TextBlock { FontSize = 12, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var results = ChoiceList();

        void Show()
        {
            results.Children.Clear();
            var found = Apparatus.Core.Actions.AppSuggestions.Find(apps, box.Text, Tall ? 15 : 9);
            status.Text = box.Text.Trim().Length == 0 ? "Digite o nome; Enter escolhe o primeiro." : found.Count == 0 ? "Nenhum aplicativo com esse nome." : "";
            foreach (var app in found)
            {
                string target = app.Target;
                results.Children.Add(Choice(app.Name, () => chosen(target)));
            }
        }

        box.TextChanged += (_, _) => Show();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; EndTyping(giveFocusBack: true); }
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            string typed = box.Text.Trim().Trim('"');
            var first = Apparatus.Core.Actions.AppSuggestions.Find(apps, typed, 1);
            if (first.Count > 0) chosen(first[0].Target);
            else if (NotchApps.IsLocalFile(typed)) chosen(typed);
            else status.Text = "Não achei esse aplicativo.";
        };

        var top = new StackPanel { Orientation = Tall ? Orientation.Vertical : Orientation.Horizontal, Spacing = 8 };
        top.Children.Add(box);
        top.Children.Add(status);
        var content = new Grid { RowSpacing = 8 };
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        content.Children.Add(top);
        var scroll = new ScrollViewer { Content = results };
        Grid.SetRow(scroll, 1);
        content.Children.Add(scroll);
        Show();
        ShowCatalog("Escolha o aplicativo", content);
        Later(() => BeginTyping(box));
    }

    private void ChoosePlace(Apparatus.Core.Notch.WeatherPlace place)
    {
        _owner.ChoosePlace(place);
        RedrawSoon("Cidade escolhida", $"{place.Label}. Vale ao concluir a edição.");
    }

    private void SetArg(int page, NotchCard card, string arg)
    {
        _editor?.SetArg(page, _editor.Pages[page].Cards.IndexOf(card), arg);
        RedrawSoon();
    }

    // ------------------------------------------------------------------------ the pages themselves

    /// <summary>Moving the page on show among the others, or removing it with its cards. "Cancelar" still brings everything back.</summary>
    private void OpenPageMenu()
    {
        if (_drag is not null || _editor is null) return;
        if (_catalog is not null) { CloseCatalog(); return; }
        int page = _page, count = _editor.Pages.Count, cards = _editor.Pages[page].Cards.Count;
        var list = ChoiceList();
        if (page > 0) list.Children.Add(Choice("Mover para antes", () => MovePage(page, page - 1)));
        if (page < count - 1) list.Children.Add(Choice("Mover para depois", () => MovePage(page, page + 1)));
        if (count > 1) list.Children.Add(Choice(cards == 1 ? "Remover a página e o cartão" : $"Remover a página e os {cards} cartões", () => RemovePage(page)));
        FrameworkElement content = count > 1 ? list : new TextBlock
        {
            Text = "Só há uma página: não há o que mover nem remover.", FontSize = 12, Opacity = 0.75, Margin = new Thickness(6, 6, 0, 0),
        };
        ShowCatalog($"Página {page + 1} de {count}", content);
    }

    private void MovePage(int from, int to)
    {
        if (_editor?.MovePage(from, to) != true) return;
        _page = to;   // the page moved stays on show
        RedrawSoon();
    }

    private void RemovePage(int page)
    {
        if (_editor?.RemovePage(page) != true) return;
        _page = Math.Min(page, _editor.Pages.Count - 1);
        RedrawSoon();
    }

    private VariableSizedWrapGrid ChoiceList() => new() { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = Tall ? 1 : 3, ItemWidth = 232, ItemHeight = 36 };

    private static Button Choice(string text, Action click)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = text, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis },
            Width = 226, Height = 30, HorizontalContentAlignment = HorizontalAlignment.Left, IsTabStop = false, AllowFocusOnInteraction = false,
        };
        b.Click += (_, _) => click();
        return b;
    }

    private void AddCard(string kindId, string arg)
    {
        if (_editor?.Add(kindId, _page, arg) is not { } page)
        {
            ShowHint("Notch cheio", $"São no máximo {NotchLayout.MaxPages} páginas. Remova um cartão antes.");
            return;
        }
        _page = page;
        RedrawSoon();
    }

    private void ShowCatalog(string title, FrameworkElement content)
    {
        if (_editor is null) return;
        CloseCatalog();
        var header = new Grid { Height = 28 };
        header.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
        var close = EditButton("", "Fechar", "Volta aos cartões.", () => Later(CloseCatalog));
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0);
        header.Children.Add(close);

        double side = Tall ? 10 : PadDip;
        var panel = new Grid { Margin = new Thickness(side, PadDip, side, 0), RowSpacing = 6 };
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        panel.Children.Add(header);
        Grid.SetRow(content, 1);
        panel.Children.Add(content);
        _root.Children.Add(panel);
        _catalog = panel;
        _pageHost.Visibility = Visibility.Collapsed;
    }

    private void CloseCatalog()
    {
        if (_catalog is null) return;
        EndTyping(giveFocusBack: true);   // a box in it may have the keyboard
        _root.Children.Remove(_catalog);
        _catalog = null;
        _pageHost.Visibility = Visibility.Visible;
    }
}
