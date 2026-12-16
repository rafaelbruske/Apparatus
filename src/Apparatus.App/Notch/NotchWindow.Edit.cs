using Apparatus.Core;
using Apparatus.Core.Notch;
using Apparatus.Native;
using Microsoft.UI;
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

    public bool IsEditing => _editor is not null;

    /// <summary>The pages as edited so far.</summary>
    public List<NotchPage> EditedPages => _editor?.Pages ?? throw new InvalidOperationException("The notch is not being edited");

    private sealed record EditItem(NotchCard Card, FrameworkElement View, Grid Layer);

    private sealed class DragState
    {
        public required int Page { get; init; }
        public required EditItem Item { get; init; }
        public Point Start { get; init; }
        /// <summary>Where on the card it was taken, so that it does not jump to the pointer.</summary>
        public Point Grab { get; init; }
        public bool Moving { get; set; }
        public Border? Placeholder { get; set; }
    }

    public void BeginEdit(IReadOnlyList<NotchPage> pages)
    {
        _editor = new NotchEditor(pages);
        Redraw();
    }

    /// <summary>Leaves the edit mode, showing the pages given: the edited ones, or the saved ones when the user gave up.</summary>
    public void EndEdit(IReadOnlyList<NotchPage> pages)
    {
        _drag = null;
        _catalog = null;
        _editor = null;
        _pageHost.Visibility = Visibility.Visible;
        _heldRows = NotchLayout.MaxRows;
        Rebuild(pages);
    }

    private void Redraw()
    {
        if (_editor is null) return;
        _drag = null;
        _catalog = null;
        _pageHost.Visibility = Visibility.Visible;
        Rebuild(_editor.Pages);
        ApplySize();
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

    /// <summary>Editing uses all the rows, so the panel changes height while it stays open.</summary>
    private void ApplySize()
    {
        if (!IsShown) return;
        double scale = WindowHelpers.GetScale(_hwnd);
        var (w, h) = SizePx(scale);
        _width = w;
        _height = h;
        _fromY = _toY - h;
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(AppWindow.Position.X, _toY, w, h));
        NotchNative.SetRevealRegion(_hwnd, w, h, (int)Math.Round(RadiusDip * scale));
    }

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

        layer.PointerEntered += (_, _) => { if (_drag is null) ShowHint(kind.Name, "Arraste para mover; numa bolinha, muda de página."); };
        layer.PointerExited += (_, _) => { if (_drag is null) ShowHint(null, null); };
        layer.PointerPressed += (_, e) => StartDrag(page, card, e);
        layer.PointerMoved += (_, e) => ContinueDrag(e);
        layer.PointerReleased += (_, e) => EndDrag(e.GetCurrentPoint(_root).Position);
        layer.PointerCaptureLost += (_, _) => EndDrag(null);
        layer.PointerCanceled += (_, _) => EndDrag(null);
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

    private void StartDrag(int page, NotchCard card, PointerRoutedEventArgs e)
    {
        if (_editor is null || _drag is not null || _catalog is not null) return;
        var point = e.GetCurrentPoint(_pages[page]);
        if (!point.Properties.IsLeftButtonPressed || _items[page].FirstOrDefault(i => ReferenceEquals(i.Card, card)) is not { } item) return;
        if (Spot(page, card) is not { } spot) return;

        _drag = new DragState
        {
            Page = page, Item = item, Start = point.Position,
            Grab = new Point(point.Position.X - spot.Column * Step0, point.Position.Y - spot.Row * Step0),
        };
        item.Layer.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void ContinueDrag(PointerRoutedEventArgs e)
    {
        if (_editor is null || _drag is not { } drag) return;
        var point = e.GetCurrentPoint(_pages[drag.Page]);
        var at = e.GetCurrentPoint(_root).Position;
        if (!point.Properties.IsLeftButtonPressed) { EndDrag(at); return; }   // the release never came

        var p = point.Position;
        if (!drag.Moving)
        {
            if (Math.Abs(p.X - drag.Start.X) < DragStartDip && Math.Abs(p.Y - drag.Start.Y) < DragStartDip) return;
            drag.Moving = true;
            Lift(drag);
        }

        int dot = DotAt(at);
        HighlightDot(dot);
        drag.Item.View.Opacity = drag.Item.Layer.Opacity = dot < 0 ? 1 : 0.4;   // let the dot under it show
        if (dot < 0 && p.X >= 0 && p.Y >= 0)
        {
            int column = Math.Min((int)(p.X / Step0), NotchLayout.Columns - 1), row = Math.Min((int)(p.Y / Step0), NotchLayout.MaxRows - 1);
            int from = _editor.Pages[drag.Page].Cards.IndexOf(drag.Item.Card);
            if (_editor.Drag(drag.Page, from, column, row) != from) Place(drag);
        }

        // The card follows the pointer, wherever its place in the grid is.
        if (Spot(drag.Page, drag.Item.Card) is not { } spot) return;
        var shift = new TranslateTransform { X = p.X - drag.Grab.X - spot.Column * Step0, Y = p.Y - drag.Grab.Y - spot.Row * Step0 };
        drag.Item.View.RenderTransform = shift;
        drag.Item.Layer.RenderTransform = shift;
    }

    /// <summary>Raises the dragged card over the others and marks the place it would be dropped on.</summary>
    private void Lift(DragState drag)
    {
        _pageHost.Clip = null;   // the card must stay visible over the page dots; the clip is only for the slide between pages
        Canvas.SetZIndex(drag.Item.View, 10);
        Canvas.SetZIndex(drag.Item.Layer, 11);
        drag.Placeholder = new Border
        {
            CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), IsHitTestVisible = false,
            BorderBrush = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"],
        };
        _pages[drag.Page].Children.Add(drag.Placeholder);
        Place(drag);
    }

    /// <summary>Puts every card of the page where the order now puts it.</summary>
    private void Place(DragState drag)
    {
        foreach (var item in _items[drag.Page])
        {
            if (Spot(drag.Page, item.Card) is not { } spot) continue;
            At(item.View, spot);
            At(item.Layer, spot);
            if (ReferenceEquals(item, drag.Item) && drag.Placeholder is { } placeholder) At(placeholder, spot);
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
        return index < 0 ? null : NotchLayout.Arrange(cards.Select(c => new NotchSize(c.Cols, c.Rows)).ToList())[index];
    }

    /// <summary>Ends the drag. <paramref name="at"/> is where the button came up, on the panel; null when that is not known.</summary>
    private void EndDrag(Point? at)
    {
        if (_editor is null || _drag is not { } drag) return;
        _drag = null;
        drag.Item.Layer.ReleasePointerCaptures();
        if (!drag.Moving) return;

        int target = at is { } point ? DotAt(point) : -1;
        if (target >= 0 && target != drag.Page)
        {
            int from = _editor.Pages[drag.Page].Cards.IndexOf(drag.Item.Card);
            if (_editor.MoveToPage(drag.Page, from, target) is { } moved) _page = moved;
            else { RedrawSoon("Sem espaço", "O cartão não cabe nessa página."); return; }
        }
        RedrawSoon();
    }

    /// <summary>The page dot under a point of the panel (the one after the last page is "new page"), or -1.</summary>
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
        var add = TextButton("", "Adicionar", "Escolhe um cartão novo para o notch.", OpenCatalog);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Margin = new Thickness(PadDip, 0, 0, 4);

        var cancel = TextButton(null, "Cancelar", "Sai da edição sem salvar as mudanças.", () => Later(() => _owner.FinishEdit(save: false)));
        var done = TextButton(null, "Concluir", "Salva as mudanças e volta ao uso normal.", () => Later(() => _owner.FinishEdit(save: true)));
        done.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        done.Height = 28;
        done.MinHeight = 0;
        done.Padding = new Thickness(10, 0, 10, 0);
        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, PadDip, 4),
        };
        right.Children.Add(cancel);
        right.Children.Add(done);

        var footer = new Grid();
        footer.Children.Add(add);
        footer.Children.Add(right);
        footer.Children.Add(_hint);
        return footer;
    }

    private Button TextButton(string? glyph, string text, string summary, Action click)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (glyph is not null) content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 11 });
        content.Children.Add(new TextBlock { Text = text, FontSize = 12 });
        var b = new Button
        {
            Content = content, Height = 28, MinWidth = 0, MinHeight = 0, Padding = new Thickness(10, 0, 10, 0), IsTabStop = false, AllowFocusOnInteraction = false,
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
        var tiles = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = 6, ItemWidth = 118, ItemHeight = 92 };
        foreach (var kind in NotchCatalog.Kinds) tiles.Children.Add(Tile(kind));
        ShowCatalog("Adicionar cartão", tiles);
    }

    private Button Tile(NotchCardKind kind)
    {
        var content = new StackPanel { Spacing = 6 };
        content.Children.Add(new FontIcon { Glyph = kind.Glyph, FontSize = 20 });
        content.Children.Add(new TextBlock { Text = kind.Name, FontSize = 11, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxLines = 2 });
        var b = new Button
        {
            Content = content, Width = 112, Height = 86, Padding = new Thickness(4), CornerRadius = new CornerRadius(10),
            IsTabStop = false, AllowFocusOnInteraction = false,
        };
        b.Click += (_, _) => Choose(kind);
        return b;
    }

    private void Choose(NotchCardKind kind)
    {
        if (kind.Id != NotchCatalog.Action)
        {
            AddCard(kind.Id, kind.Id == NotchCatalog.Disk ? "C:" : "");
            return;
        }

        var actions = _owner.Services.Actions.All.Where(a => !string.IsNullOrWhiteSpace(a.Uid)).ToList();
        if (actions.Count == 0)
        {
            ShowHint("Nenhuma ação", "Crie uma ação nas configurações para colocá-la aqui.");
            return;
        }
        var list = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = 3, ItemWidth = 232, ItemHeight = 36 };
        foreach (var action in actions)
        {
            var b = new Button
            {
                Content = new TextBlock { Text = action.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis },
                Width = 226, Height = 30, HorizontalContentAlignment = HorizontalAlignment.Left, IsTabStop = false, AllowFocusOnInteraction = false,
            };
            string uid = action.Uid;
            b.Click += (_, _) => AddCard(NotchCatalog.Action, uid);
            list.Children.Add(b);
        }
        Later(() => ShowCatalog("Escolha a ação", new ScrollViewer { Content = list }));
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
        var close = EditButton("", "Fechar", "Volta aos cartões sem adicionar.", () => Later(CloseCatalog));
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0);
        header.Children.Add(close);

        var panel = new Grid { Margin = new Thickness(PadDip, PadDip, PadDip, 0), RowSpacing = 6 };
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
        _root.Children.Remove(_catalog);
        _catalog = null;
        _pageHost.Visibility = Visibility.Visible;
    }
}
