using Apparatus.Core.Capture;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Apparatus.App;

/// <summary>
/// Where the command bar goes, and moving it by its grip. It follows the area until the user drags it: with the whole screen captured it
/// lies over the picture, sometimes right where they want to draw.
/// </summary>
public sealed partial class CaptureOverlayWindow
{
    private readonly Border _barHost = new();   // the bar of the moment (tools, text, blur, text of the picture), beside the grip
    private readonly Border _grip = new();
    private Point? _barPlace;                   // where the user left the bar; null while it follows the area
    private Point _gripStart, _barStart;
    private bool _movingBar;

    /// <summary>What the command bar holds: the grip, which stays, and the bar of the moment.</summary>
    private StackPanel BuildBarWithGrip()
    {
        _grip.Width = 28;
        _grip.Height = 36;
        _grip.CornerRadius = new CornerRadius(4);
        _grip.Background = new SolidColorBrush(Colors.Transparent);   // without a background only the drawn glyph would take the pointer
        _grip.ManipulationMode = ManipulationModes.None;              // touch: the drag is handled here, not as a pan
        _grip.Child = new FontIcon { Glyph = "\uE7C2", FontSize = 16 };
        SetTip(_grip, "Mover a barra (arraste)");
        // Every event is marked as handled: the window's own handlers would take it for a gesture on the picture.
        _grip.PointerPressed += OnGripPressed;
        _grip.PointerMoved += OnGripMoved;
        _grip.PointerReleased += OnGripReleased;
        _grip.PointerCaptureLost += (_, e) => { _movingBar = false; e.Handled = true; };

        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(_grip);
        content.Children.Add(Separator());
        content.Children.Add(_barHost);
        return content;
    }

    private void PlaceToolbar()
    {
        _toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _toolbar.DesiredSize;
        // A moved bar is checked again each time: the bars differ in width.
        var (x, y) = _barPlace is { } moved
            ? SelectionGeometry.KeepInside(moved.X, moved.Y, size.Width, size.Height, _bounds, BarGap)
            : SelectionGeometry.ToolbarPosition(_selection, size.Width, size.Height, _bounds, BarGap);
        Canvas.SetLeft(_toolbar, x);
        Canvas.SetTop(_toolbar, y);
    }

    private void OnGripPressed(object sender, PointerRoutedEventArgs e)
    {
        e.Handled = true;
        _session.CancelColorPick();
        var point = e.GetCurrentPoint(_chrome);
        if (_busy || !point.Properties.IsLeftButtonPressed) return;
        HideColorCard();
        _movingBar = _grip.CapturePointer(e.Pointer);
        _gripStart = point.Position;
        _barStart = new Point(Canvas.GetLeft(_toolbar), Canvas.GetTop(_toolbar));
    }

    private void OnGripMoved(object sender, PointerRoutedEventArgs e)
    {
        e.Handled = true;
        _root.SetCursor(InputSystemCursorShape.SizeAll);
        if (!_movingBar) return;
        var p = e.GetCurrentPoint(_chrome).Position;
        _barPlace = new Point(_barStart.X + p.X - _gripStart.X, _barStart.Y + p.Y - _gripStart.Y);
        PlaceToolbar();
    }

    private void OnGripReleased(object sender, PointerRoutedEventArgs e)
    {
        e.Handled = true;
        if (!_movingBar) return;
        _movingBar = false;
        _grip.ReleasePointerCapture(e.Pointer);
        FocusAfterToolbar();
    }
}
