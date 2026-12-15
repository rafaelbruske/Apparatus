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
using Windows.Graphics;
using WinRT.Interop;

namespace Apparatus.App;

/// <summary>
/// The panel that comes down from the top edge of the screen. It is created once and reused (a closed WinUI window is never really
/// gone), never takes the focus, and slides in from above the screen so only the part inside the screen is ever visible.
/// </summary>
public sealed class NotchWindow : Window
{
    public const double CellDip = 84, GapDip = 8, PadDip = 16, FooterDip = 36, RadiusDip = 22;

    private static readonly TimeSpan SlideIn = TimeSpan.FromMilliseconds(220), SlideOut = TimeSpan.FromMilliseconds(170);

    private readonly NotchService _owner;
    private readonly nint _hwnd;
    // A transparent background is what lets the empty parts of the panel receive the mouse wheel.
    private readonly Grid _root = new() { RequestedTheme = ElementTheme.Dark, Background = new SolidColorBrush(Colors.Transparent) };
    private readonly Grid _pageHost = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherQueueTimer _animation, _live;
    private readonly List<List<NotchCardView>> _views = new();
    private readonly List<Grid> _pages = new();
    private int _page, _rows = 1;
    private bool _firstShow = true;
    private int _width, _height, _fromY, _toY;
    private readonly Stopwatch _clock = new();
    private TimeSpan _duration;
    private bool _hiding;
    private long _lastSlow;

    public NotchWindow(NotchService owner)
    {
        _owner = owner;
        SystemBackdrop = new DesktopAcrylicBackdrop();
        Content = _root;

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

        _root.PointerWheelChanged += (_, e) =>
        {
            int delta = e.GetCurrentPoint(_root).Properties.MouseWheelDelta;
            if (delta != 0) ShowPage(_page + (delta < 0 ? 1 : -1));
        };
    }

    /// <summary>True from the start of the slide in until the slide out has finished.</summary>
    public bool IsShown { get; private set; }

    public static double WidthDip => PadDip * 2 + NotchLayout.Columns * CellDip + (NotchLayout.Columns - 1) * GapDip;

    public static double HeightDipFor(int rows) => PadDip + rows * CellDip + (rows - 1) * GapDip + 8 + FooterDip;

    /// <summary>The size of the open panel in device pixels at a scale. The panel is as tall as the tallest page, so paging does not resize it.</summary>
    public (int Width, int Height) SizePx(double scale) => ((int)Math.Round(WidthDip * scale), (int)Math.Round(HeightDipFor(_rows) * scale));

    // ------------------------------------------------------------------------ content

    /// <summary>Builds the pages again from the layout; keeps the page the user was on when it still exists.</summary>
    public void Rebuild(IReadOnlyList<NotchPage> pages)
    {
        _root.Children.Clear();
        _pageHost.Children.Clear();
        _views.Clear();
        _pages.Clear();
        _rows = Math.Max(1, pages.Max(p => NotchLayout.RowsUsed(p)));

        foreach (var page in pages)
        {
            var grid = new Grid { ColumnSpacing = GapDip, RowSpacing = GapDip, Visibility = Visibility.Collapsed };
            for (int c = 0; c < NotchLayout.Columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(CellDip) });
            for (int r = 0; r < _rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(CellDip) });

            var views = new List<NotchCardView>();
            var placements = NotchLayout.Arrange(page.Cards.Select(c => new NotchSize(c.Cols, c.Rows)).ToList());
            for (int i = 0; i < page.Cards.Count; i++)
            {
                if (placements[i] is not { } p) continue;
                var view = _owner.CreateView(page.Cards[i]);
                if (view is null) continue;
                view.Element.SetValue(Grid.ColumnProperty, p.Column);
                view.Element.SetValue(Grid.RowProperty, p.Row);
                view.Element.SetValue(Grid.ColumnSpanProperty, p.Cols);
                view.Element.SetValue(Grid.RowSpanProperty, p.Rows);
                grid.Children.Add(view.Element);
                views.Add(view);
            }
            _views.Add(views);
            _pages.Add(grid);
            _pageHost.Children.Add(grid);
        }

        _root.RowDefinitions.Clear();
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(FooterDip) });
        _pageHost.Margin = new Thickness(PadDip, PadDip, PadDip, 0);
        _pageHost.HorizontalAlignment = HorizontalAlignment.Center;
        _pageHost.VerticalAlignment = VerticalAlignment.Top;
        _root.Children.Add(_pageHost);
        _root.Children.Add(BuildFooter(pages.Count));
        ShowPage(Math.Min(_page, pages.Count - 1));
    }

    private Grid BuildFooter(int pageCount)
    {
        var edit = new Button
        {
            Content = new FontIcon { Glyph = "", FontSize = 13 },
            Width = 30, Height = 28, Padding = new Thickness(0), CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0),
            IsTabStop = false, AllowFocusOnInteraction = false, Margin = new Thickness(PadDip - 6, 0, 0, 4),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(edit, "Editar o notch");
        edit.Click += (_, _) => _owner.OpenSettings();

        _dots.Children.Clear();
        _dots.Margin = new Thickness(0, 0, PadDip + 4, 4);
        _dots.HorizontalAlignment = HorizontalAlignment.Right;
        for (int i = 0; i < pageCount && pageCount > 1; i++)
        {
            int index = i;
            var dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Colors.White), Opacity = 0.3 };
            var hit = new Border { Child = dot, Padding = new Thickness(3), Background = new SolidColorBrush(Colors.Transparent) };
            hit.Tapped += (_, _) => ShowPage(index);
            _dots.Children.Add(hit);
        }

        var footer = new Grid();
        footer.Children.Add(edit);
        footer.Children.Add(_dots);
        Grid.SetRow(footer, 1);
        return footer;
    }

    private void ShowPage(int index)
    {
        if (_pages.Count == 0) return;
        _page = Math.Clamp(index, 0, _pages.Count - 1);
        for (int i = 0; i < _pages.Count; i++) _pages[i].Visibility = i == _page ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < _dots.Children.Count; i++)
            ((Microsoft.UI.Xaml.Shapes.Ellipse)((Border)_dots.Children[i]).Child).Opacity = i == _page ? 0.95 : 0.3;
        _ = RefreshSlowAsync();
    }

    // ------------------------------------------------------------------------ showing and hiding

    /// <summary>Slides the panel down from the top edge of a screen. <paramref name="screen"/> is that screen's bounds in device pixels.</summary>
    public void Present(RectD screen, double scale)
    {
        var (w, h) = SizePx(scale);
        _width = w;
        _height = h;
        int x = (int)Math.Round(screen.X + (screen.Width - w) / 2);
        _toY = (int)Math.Round(screen.Y);
        _fromY = _toY - h;

        if (_firstShow || !IsShown)
        {
            AppWindow.MoveAndResize(new RectInt32(x, _fromY, w, h));   // picks up the monitor's scale before the real size
            scale = WindowHelpers.GetScale(_hwnd);
            (w, h) = SizePx(scale);
            _width = w; _height = h; _fromY = _toY - h;
            AppWindow.MoveAndResize(new RectInt32(x, _fromY, w, h));
            NotchNative.SetRevealRegion(_hwnd, w, h, (int)Math.Round(RadiusDip * scale));
            _firstShow = false;
        }
        IsShown = true;
        _hiding = false;
        AppLog.Info($"Notch: presenting {w}x{h} at y={_fromY}");
        _ = RefreshSlowAsync();
        TickLive();
        AppLog.Info("Notch: showing");
        AppWindow.Show(activateWindow: false);   // never take the focus from what the user is doing
        Slide(_fromY, _toY, SlideIn);
        _live.Start();
    }

    /// <summary>Slides the panel back up and hides it.</summary>
    public void Dismiss()
    {
        if (!IsShown || _hiding) return;
        _hiding = true;
        Slide(AppWindow.Position.Y, _fromY, SlideOut);
    }

    /// <summary>Hides it at once, without the slide (a game started, the feature was switched off).</summary>
    public void HideNow()
    {
        _animation.Stop();
        _live.Stop();
        _hiding = false;
        if (IsShown) AppWindow.Hide();
        IsShown = false;
    }

    private void Slide(int from, int to, TimeSpan duration)
    {
        _slideFrom = from;
        _slideTo = to;
        _duration = duration;
        _clock.Restart();
        _animation.Start();
        Step();
    }

    private int _slideFrom, _slideTo;

    private void Step()
    {
        double t = Math.Min(1.0, _clock.Elapsed / _duration);
        double eased = _hiding ? t * t : 1 - Math.Pow(1 - t, 3);   // quick start, soft landing coming down; the other way going up
        int y = (int)Math.Round(_slideFrom + (_slideTo - _slideFrom) * eased);
        AppWindow.Move(new PointInt32(AppWindow.Position.X, y));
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
