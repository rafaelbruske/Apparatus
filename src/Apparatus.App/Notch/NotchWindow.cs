using System.Diagnostics;
using Apparatus.Core;
using Apparatus.Core.Capture;
using Apparatus.Core.Notch;
using Apparatus.Native;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace Apparatus.App;

/// <summary>
/// The panel that comes out of an edge of the screen. It is created once and reused (a closed WinUI window is never really gone), never
/// takes the focus, and slides in from past that edge so only the part inside the screen is ever visible. On the top and bottom edges it
/// is wide; on the sides it is tall, with the cards still upright.
/// </summary>
public sealed partial class NotchWindow : Window
{
    public const double CellDip = 84, GapDip = 8, PadDip = 16, RadiusDip = 22;

    // Tall panel: room beside the two columns for the dots, the catalog and the lists, and two rows of strip below (the line and the buttons).
    private const double TallWidthDip = 264;
    // The narrow panel wraps the line at the bottom; four lines hold the longest fixed text (the weather one). The buttons sit below it.
    private const int TallHintLines = 4;
    private const double TallFooterDip = 104;

    private static readonly TimeSpan SlideIn = TimeSpan.FromMilliseconds(220), SlideOut = TimeSpan.FromMilliseconds(170);

    private readonly NotchService _owner;
    private readonly nint _hwnd;
    // A transparent background is what lets the empty parts of the panel receive the mouse wheel.
    private readonly Grid _root = new() { RequestedTheme = ElementTheme.Dark, Background = new SolidColorBrush(Colors.Transparent) };
    private readonly Grid _pageHost = new();
    private readonly Viewbox _view = new() { Stretch = Stretch.None };   // shrinks the whole panel on a screen too small for it
    private NotchEdge _edge = NotchEdge.Top;
    private NotchGrid _grid = NotchGrid.Wide;
    private double _fit = 1;
    private readonly StackPanel _dots = new() { Orientation = Orientation.Vertical, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
    private Storyboard? _pageSlide;
    private Grid? _footer;
    private readonly TextBlock _hint = new()
    {
        FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        MaxWidth = 560, Margin = new Thickness(0, 0, 0, 4), IsHitTestVisible = false,
    };
    private readonly DispatcherQueueTimer _animation, _live;
    private readonly List<List<NotchCardView>> _views = new();
    private readonly List<Grid> _pages = new();
    private int _page;
    private bool _firstShow = true;
    private PointInt32 _shownAt, _hiddenAt, _slideFrom, _slideTo;
    private readonly Stopwatch _clock = new();
    private TimeSpan _duration;
    private bool _hiding;
    private long _lastSlow;

    public NotchWindow(NotchService owner)
    {
        _owner = owner;
        SystemBackdrop = new DesktopAcrylicBackdrop();
        _view.Child = _root;
        Content = _view;

        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        AppWindow.IsShownInSwitchers = false;
        _hwnd = WindowNative.GetWindowHandle(this);
        // The rounded corners come from a region (below), so the system's own rounding is switched off: it would round the top too.
        WindowHelpers.UseRoundedCorners(_hwnd, rounded: false);
        NotchNative.MakeNoActivate(_hwnd);

        _animation = DispatcherQueue.CreateTimer();
        _animation.Interval = TimeSpan.FromMilliseconds(15);
        _animation.Tick += (_, _) => Step();
        _live = DispatcherQueue.CreateTimer();
        _live.Interval = TimeSpan.FromMilliseconds(200);
        _live.Tick += (_, _) => TickLive();

        // A click somewhere else while typing: the focus is already gone, and the panel goes back to never taking it.
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) EndTyping(giveFocusBack: false);
        };

        _root.PointerWheelChanged += (_, e) =>
        {
            if (_drag is not null || _catalog is not null) return;
            int delta = e.GetCurrentPoint(_root).Properties.MouseWheelDelta;
            if (delta != 0) ShowPage(_page + (delta < 0 ? 1 : -1));
        };
    }

    /// <summary>True from the start of the slide in until the slide out has finished.</summary>
    public bool IsShown { get; private set; }

    /// <summary>The scale of the screen the panel is on (1 at 100 %).</summary>
    public double Scale => WindowHelpers.GetScale(_hwnd);

    private static double Cells(int count) => count * CellDip + (count - 1) * GapDip;

    private static bool IsTall(NotchGrid grid) => grid == NotchGrid.Tall;

    private static double FooterFor(NotchGrid grid) => IsTall(grid) ? TallFooterDip : 36;

    private static (double Width, double Height) SizeDip(NotchGrid grid) =>
        (IsTall(grid) ? TallWidthDip : PadDip * 2 + Cells(grid.Columns), PadDip + Cells(grid.Rows) + (IsTall(grid) ? 4 : 8) + FooterFor(grid));

    private bool Tall => IsTall(_grid);
    private double GridWidth => Cells(_grid.Columns);
    private double GridHeight => Cells(_grid.Rows);
    private double WidthDip => SizeDip(_grid).Width;
    private double HeightDip => SizeDip(_grid).Height;
    private double GridLeft => (WidthDip - GridWidth) / 2;

    /// <summary>
    /// The size of the open panel in device pixels on a screen, and how much it was shrunk to fit its work area. It is the same for any page
    /// and in any mode.
    /// </summary>
    public static (int Width, int Height, double Fit) SizePx(NotchGrid grid, double scale, RectD work)
    {
        var (w, h) = SizeDip(grid);
        double fit = NotchDock.Fit(work, w * scale, h * scale);
        return ((int)Math.Round(w * scale * fit), (int)Math.Round(h * scale * fit), fit);
    }

    /// <summary>The edge the panel is to come out of. Call before <see cref="Rebuild"/> when it changes: the grid goes with it.</summary>
    public void Dock(NotchEdge edge)
    {
        if (edge == _edge) return;
        HideNow();
        _edge = edge;
        _grid = NotchGrid.For(edge);
        _firstShow = true;
    }

    public nint Handle => _hwnd;

    // ------------------------------------------------------------------------ typing

    // The panel is the one window of the app that never takes the focus, and a text box needs it: it is taken for as long as the user types.

    private TextBox? _typingIn;
    private nint _focusBefore;

    public bool IsTypingIn(TextBox box) => ReferenceEquals(_typingIn, box);

    /// <summary>Takes the focus for a text box the user clicked.</summary>
    public void BeginTyping(TextBox box)
    {
        // The cards do not work while editing, but the list that opens over them (the city search) has a box of its own.
        if ((_editor is not null && _catalog is null) || !IsShown || _hiding) return;
        if (_typingIn is null)
        {
            _focusBefore = NotchNative.BeginTyping(_hwnd);
            _owner.TypingStarted();
        }
        _typingIn = box;
        box.Focus(FocusState.Programmatic);
        // The window may only be told it is active after this handler: ask again then.
        Later(() => { if (IsTypingIn(box)) box.Focus(FocusState.Programmatic); });
    }

    /// <summary>Gives the focus up: on Esc, or when what was being typed in goes away.</summary>
    public void EndTyping(bool giveFocusBack)
    {
        if (_typingIn is null) return;
        _typingIn = null;
        NotchNative.EndTyping(_hwnd, giveFocusBack ? _focusBefore : 0);
        _owner.TypingEnded();
    }

    // ------------------------------------------------------------------------ content

    /// <summary>Builds the pages again from the layout; keeps the page the user was on when it still exists.</summary>
    public void Rebuild(IReadOnlyList<NotchPage> pages)
    {
        // The hint line is used again by the next footer, and an element cannot be in two: the old footer lets go of it first. Taking the
        // footer out of the panel is not enough.
        EndTyping(giveFocusBack: true);
        _footer?.Children.Clear();
        _root.Children.Clear();
        _pageHost.Children.Clear();
        _views.Clear();
        _pages.Clear();
        _items.Clear();

        foreach (var page in pages)
        {
            var items = new List<EditItem>();
            var grid = new Grid { ColumnSpacing = GapDip, RowSpacing = GapDip, Visibility = Visibility.Collapsed };
            for (int c = 0; c < _grid.Columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(CellDip) });
            for (int r = 0; r < _grid.Rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(CellDip) });

            var views = new List<NotchCardView>();
            var placements = NotchLayout.Arrange(page.Cards, _grid);
            for (int i = 0; i < page.Cards.Count; i++)
            {
                if (placements[i] is not { } p) continue;
                var view = _owner.CreateView(page.Cards[i]);
                if (view is null) continue;
                view.WireHints();
                view.Element.SetValue(Grid.ColumnProperty, p.Column);
                view.Element.SetValue(Grid.RowProperty, p.Row);
                view.Element.SetValue(Grid.ColumnSpanProperty, p.Cols);
                view.Element.SetValue(Grid.RowSpanProperty, p.Rows);
                grid.Children.Add(view.Element);
                views.Add(view);

                if (_editor is null) continue;
                var layer = BuildEditLayer(_pages.Count, page.Cards[i]);
                At(layer, p);
                grid.Children.Add(layer);
                items.Add(new EditItem(page.Cards[i], view.Element, layer));
            }
            _items.Add(items);
            _views.Add(views);
            _pages.Add(grid);
            _pageHost.Children.Add(grid);
        }

        _root.RowDefinitions.Clear();
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(FooterFor(_grid)) });
        _root.Width = WidthDip;
        _root.Height = HeightDip;
        _pageHost.Margin = new Thickness(PadDip, PadDip, PadDip, 0);
        _pageHost.HorizontalAlignment = HorizontalAlignment.Center;
        _pageHost.VerticalAlignment = VerticalAlignment.Top;
        _root.Children.Add(_pageHost);
        var footer = BuildFooter(pages.Count);
        _root.Children.Add(_dots);
        _root.Children.Add(footer);
        _pageHost.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, GridWidth, GridHeight) };
        _pageSlide?.Stop();
        ShowPage(Math.Min(_page, pages.Count - 1), animate: false);
    }

    private Grid BuildFooter(int pageCount)
    {
        BuildDots(pageCount);
        // Wide: the hint sits between the buttons, in the middle of the bottom strip. Tall: it has lines of its own above them.
        _hint.MaxWidth = Tall ? TallWidthDip - 20 : _editor is null ? 560 : 430;
        _hint.TextWrapping = Tall ? TextWrapping.Wrap : TextWrapping.NoWrap;
        _hint.MaxLines = Tall ? TallHintLines : 1;
        _hint.TextAlignment = TextAlignment.Center;
        ShowHint(null, null);
        var footer = _editor is null ? BuildNormalFooter() : BuildEditFooter();
        if (Tall)
        {
            footer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            footer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            foreach (var child in footer.Children.OfType<FrameworkElement>()) Grid.SetRow(child, ReferenceEquals(child, _hint) ? 0 : 1);
        }
        Grid.SetRow(footer, 1);
        return _footer = footer;
    }

    private Grid BuildNormalFooter()
    {
        var edit = FooterButton("\uE70F", "Editar o notch", "Arraste, remova e adicione cartões aqui mesmo.");
        edit.Margin = new Thickness(PadDip - 6, 0, 0, 4);
        edit.HorizontalAlignment = HorizontalAlignment.Left;
        edit.Click += (_, _) => Later(_owner.BeginEdit);

        var gear = FooterButton("\uE713", "Configurações do notch", "Abre as configurações do Apparatus já no grupo Notch.");
        gear.Margin = new Thickness(0, 0, PadDip - 6, 4);
        gear.HorizontalAlignment = HorizontalAlignment.Right;
        gear.Click += (_, _) => _owner.OpenSettings();

        var footer = new Grid();
        footer.Children.Add(edit);
        footer.Children.Add(gear);
        footer.Children.Add(_hint);
        return footer;
    }

    /// <summary>
    /// The page dots are stacked down the left edge, beside the cards, because the pages slide up and down. While editing they are also
    /// where a card can be dropped to go to that page.
    /// </summary>
    private void BuildDots(int pageCount)
    {
        _dots.Children.Clear();
        _dots.Margin = new Thickness(1, PadDip, 0, 0);
        for (int i = 0; i < pageCount && (pageCount > 1 || _editor is not null); i++)
        {
            int index = i;
            var dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Colors.White), Opacity = 0.3 };
            var hit = new Border { Child = dot, Padding = new Thickness(3), Background = new SolidColorBrush(Colors.Transparent) };
            hit.Tapped += (_, _) => ShowPage(index);
            string about = _editor is null
                ? $"Vai para a página {index + 1} de {pageCount}. A roda do mouse também troca de página."
                : "Solte um cartão aqui para levá-lo a esta página.";
            hit.PointerEntered += (_, _) => ShowHint($"Página {index + 1}", about);
            hit.PointerExited += (_, _) => ShowHint(null, null);
            _dots.Children.Add(hit);
        }

    }

    private Button FooterButton(string glyph, string title, string summary)
    {
        var b = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 13 },
            Width = 30, Height = 28, Padding = new Thickness(0), CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0),
            IsTabStop = false, AllowFocusOnInteraction = false, VerticalAlignment = VerticalAlignment.Center,
        };
        b.PointerEntered += (_, _) => ShowHint(title, summary);
        b.PointerExited += (_, _) => ShowHint(null, null);
        return b;
    }

    /// <summary>The name of what the pointer is over, in bold, and what it does; empty when the pointer is over nothing with a hint.</summary>
    public void ShowHint(string? title, string? summary)
    {
        _hint.Inlines.Clear();
        if (string.IsNullOrEmpty(title))
        {
            if (_editor is null) return;
            (title, summary) = ("Editando", "Arraste um cartão; na borda de cima ou de baixo, muda de página.");
        }
        _hint.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        if (!string.IsNullOrEmpty(summary)) _hint.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "  " + summary, Foreground = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)) });
    }

    private void ShowPage(int index, bool animate = true)
    {
        if (_pages.Count == 0) return;
        int old = _page;
        _page = Math.Clamp(index, 0, _pages.Count - 1);
        if (_page != old) EndTyping(giveFocusBack: true);
        HighlightDot(-1);

        // A change in the middle of another one: the earlier slide ends where it is, then this one starts from the settled state.
        _pageSlide?.Stop();
        foreach (var page in _pages) page.RenderTransform = null;

        if (!animate || old == _page || old >= _pages.Count || !IsShown)
        {
            for (int i = 0; i < _pages.Count; i++) _pages[i].Visibility = i == _page ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            SlidePages(_pages[old], _pages[_page], forward: _page > old);
        }
        _ = RefreshSlowAsync();
    }

    /// <summary>The next page comes up from below and the old one leaves upward; going back is the other way round.</summary>
    private void SlidePages(Grid from, Grid to, bool forward)
    {
        double distance = GridHeight + GapDip;
        var outgoing = new TranslateTransform();
        var incoming = new TranslateTransform { Y = forward ? distance : -distance };
        from.RenderTransform = outgoing;
        to.RenderTransform = incoming;
        from.Visibility = Visibility.Visible;
        to.Visibility = Visibility.Visible;
        foreach (var page in _pages) if (page != from && page != to) page.Visibility = Visibility.Collapsed;

        var storyboard = new Storyboard();
        Animate(storyboard, outgoing, forward ? -distance : distance);
        Animate(storyboard, incoming, 0);
        storyboard.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_pageSlide, storyboard)) return;   // replaced by a newer change
            from.Visibility = Visibility.Collapsed;
            from.RenderTransform = null;
            to.RenderTransform = null;
        };
        _pageSlide = storyboard;
        storyboard.Begin();
    }

    private static void Animate(Storyboard storyboard, TranslateTransform target, double to)
    {
        var animation = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(240)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, "Y");
        storyboard.Children.Add(animation);
    }

    // ------------------------------------------------------------------------ showing and hiding

    /// <summary>
    /// Slides the panel in from its edge of a screen. <paramref name="screen"/> and <paramref name="work"/> are that screen's bounds and
    /// work area in device pixels.
    /// </summary>
    public void Present(RectD screen, RectD work, double scale)
    {
        var (w, h, fit) = SizePx(_grid, scale, work);
        var (shown, hidden) = Places(screen, work, w, h);

        if (_firstShow || !IsShown || shown.X != _shownAt.X || shown.Y != _shownAt.Y)
        {
            AppWindow.MoveAndResize(new RectInt32(hidden.X, hidden.Y, w, h));   // picks up the monitor's scale before the real size
            scale = WindowHelpers.GetScale(_hwnd);
            (w, h, fit) = SizePx(_grid, scale, work);
            (shown, hidden) = Places(screen, work, w, h);
            AppWindow.MoveAndResize(new RectInt32(hidden.X, hidden.Y, w, h));
            NotchNative.SetRevealRegion(_hwnd, w, h, (int)Math.Round(RadiusDip * scale * fit), _edge);
            _firstShow = false;
        }
        _fit = fit;
        _view.Stretch = fit < 1 ? Stretch.Uniform : Stretch.None;
        (_shownAt, _hiddenAt) = (shown, hidden);
        IsShown = true;
        _hiding = false;
        AppLog.Info($"Notch: presenting {w}x{h} on the {NotchDock.Name(_edge)} edge at {shown.X},{shown.Y}");
        _ = RefreshSlowAsync();
        TickLive();
        AppLog.Info("Notch: showing");
        AppWindow.Show(activateWindow: false);   // never take the focus from what the user is doing
        Slide(_hiddenAt, _shownAt, SlideIn);
        _live.Start();
    }

    private (PointInt32 Shown, PointInt32 Hidden) Places(RectD screen, RectD work, int width, int height)
    {
        var shown = NotchDock.Panel(screen, work, _edge, width, height);
        var hidden = NotchDock.Hidden(shown, _edge);
        return (new PointInt32((int)Math.Round(shown.X), (int)Math.Round(shown.Y)), new PointInt32((int)Math.Round(hidden.X), (int)Math.Round(hidden.Y)));
    }

    /// <summary>Slides the panel back up and hides it.</summary>
    public void Dismiss()
    {
        if (!IsShown || _hiding) return;
        EndTyping(giveFocusBack: true);
        _hiding = true;
        Slide(AppWindow.Position, _hiddenAt, SlideOut);
    }

    /// <summary>Hides it at once, without the slide (a game started, the feature was switched off).</summary>
    public void HideNow()
    {
        _animation.Stop();
        _live.Stop();
        EndTyping(giveFocusBack: true);
        _hiding = false;
        ShowHint(null, null);
        if (IsShown)
        {
            AppWindow.Hide();
            AppLog.Info("Notch: hidden");
        }
        IsShown = false;
    }

    private void Slide(PointInt32 from, PointInt32 to, TimeSpan duration)
    {
        _slideFrom = from;
        _slideTo = to;
        _duration = duration;
        _clock.Restart();
        _animation.Start();
        Step();
    }

    private void Step()
    {
        double t = Math.Min(1.0, _clock.Elapsed / _duration);
        double eased = _hiding ? t * t : 1 - Math.Pow(1 - t, 3);   // quick start, soft landing coming down; the other way going up
        int x = (int)Math.Round(_slideFrom.X + (_slideTo.X - _slideFrom.X) * eased);
        int y = (int)Math.Round(_slideFrom.Y + (_slideTo.Y - _slideFrom.Y) * eased);
        AppWindow.Move(new PointInt32(x, y));
        if (t < 1.0) return;
        _animation.Stop();
        if (_hiding) HideNow();
    }

    // ------------------------------------------------------------------------ live content

    private void TickLive()
    {
        var now = DateTime.Now;
        if (_page < _views.Count) foreach (var v in _views[_page]) v.Tick(now);
        if (Environment.TickCount64 - _lastSlow >= 1000) _ = RefreshSlowAsync();
    }

    private async Task RefreshSlowAsync()
    {
        _lastSlow = Environment.TickCount64;
        if (_page >= _views.Count) return;
        foreach (var v in _views[_page].ToList())
        {
            try { await v.RefreshAsync(); }
            catch (Exception ex) { AppLog.Warn($"Notch: refreshing a card failed: {ex.Message}"); }
        }
    }
}
