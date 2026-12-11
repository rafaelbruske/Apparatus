using Apparatus.Core.Capture;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Apparatus.App;

/// <summary>
/// The things already drawn: the frame that shows they can be taken, dragging them somewhere else, deleting and undoing.
/// The frames are part of the chrome, so they never appear in the copied or saved picture.
/// </summary>
public sealed partial class CaptureOverlayWindow
{
    /// <summary>Room between an item and its frame, and how close to the frame the mouse catches it.</summary>
    private const double FramePad = 4, FrameGrab = 5;

    /// <summary>What was put on screen for one item of the board.</summary>
    private sealed class Drawn
    {
        public required FrameworkElement Element { get; init; }

        /// <summary>Where it was drawn; moving it shifts the element from there.</summary>
        public required RectD Home { get; init; }

        /// <summary>Set for a blurred area, which is not shifted: it is made again from what is under its new place.</summary>
        public BlurLook? Blur { get; set; }
    }

    private readonly AnnotationBoard _board = new();
    private readonly Rectangle[] _selectedFrame = NewItemFrame(), _hoverFrame = NewItemFrame();
    private Annotation? _hovered, _grabbed;
    private RectD _grabbedFrom;

    /// <summary>The same look as the border of the chosen area: a light line with a dark dashed one over it.</summary>
    private static Rectangle[] NewItemFrame() => new[]
    {
        new Rectangle { Stroke = new SolidColorBrush(Colors.White), StrokeThickness = 1, IsHitTestVisible = false, Visibility = Visibility.Collapsed },
        new Rectangle
        {
            Stroke = new SolidColorBrush(Colors.Black), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 },
            IsHitTestVisible = false, Visibility = Visibility.Collapsed,
        },
    };

    private static Drawn DrawnOf(Annotation item) => (Drawn)item.Content;

    private void Keep(FrameworkElement element, RectD bounds, BlurLook? blur = null)
    {
        _board.Add(new Drawn { Element = element, Home = bounds, Blur = blur }, bounds);
        UpdateItemFrames();
    }

    /// <summary>Puts the element where the board says the item is.</summary>
    private void Place(Annotation item)
    {
        var drawn = DrawnOf(item);
        if (drawn.Blur is { } look) PaintBlur((Image)drawn.Element, item.Bounds, look);
        else drawn.Element.RenderTransform = new TranslateTransform { X = item.Bounds.X - drawn.Home.X, Y = item.Bounds.Y - drawn.Home.Y };
    }

    /// <summary>The item that a press at this point would take. Resizing the area comes first, so only its inside counts.</summary>
    private Annotation? ItemUnder(Point p, SelectionHandle handle) =>
        handle == SelectionHandle.Inside ? _board.FrameAt(p.X, p.Y, FramePad, FrameGrab) : null;

    /// <summary>The item whose frame shows with the mouse here: anywhere over it, not only on the border it is dragged by.</summary>
    private Annotation? ItemHoveredAt(Point p) =>
        HitSelection(p) == SelectionHandle.Inside ? _board.HoverAt(p.X, p.Y, FramePad, FrameGrab) : null;

    private void Hover(Annotation? item)
    {
        if (ReferenceEquals(item, _hovered)) return;
        _hovered = item;
        UpdateItemFrames();
    }

    private void BeginItemDrag(Annotation item)
    {
        _grabbed = item;
        _grabbedFrom = item.Bounds;
        _board.Select(item);
        UpdateItemFrames();
    }

    private void ContinueItemDrag(Point p)
    {
        if (_grabbed is not { } item) return;
        _board.Drag(item, AnnotationBoard.Moved(_grabbedFrom, p.X - _dragStart.X, p.Y - _dragStart.Y, _selection));
        Place(item);
        UpdateItemFrames();
    }

    private void EndItemDrag()
    {
        if (_grabbed is not { } item) return;
        _grabbed = null;
        _board.EndDrag(item, _grabbedFrom);
    }

    private void UpdateItemFrames()
    {
        bool shown = !_selection.IsEmpty && !_selecting && !_session.IsPickingColor;
        ShowFrame(_selectedFrame, shown ? _board.Selected?.Bounds : null);
        bool hovering = shown && _hovered is not null && !ReferenceEquals(_hovered, _board.Selected) && _board.Items.Contains(_hovered);
        ShowFrame(_hoverFrame, hovering ? _hovered!.Bounds : null);
    }

    private static void ShowFrame(Rectangle[] frame, RectD? around)
    {
        foreach (var line in frame)
        {
            line.Visibility = around is null ? Visibility.Collapsed : Visibility.Visible;
            if (around is not { } bounds) continue;
            var outer = AnnotationBoard.Frame(bounds, FramePad);
            Canvas.SetLeft(line, outer.X);
            Canvas.SetTop(line, outer.Y);
            line.Width = outer.Width;
            line.Height = outer.Height;
        }
    }

    private void DeleteSelected()
    {
        if (_grabbed is not null || _board.Selected is not { } item || !_board.Remove(item)) return;
        _ink.Children.Remove(DrawnOf(item).Element);
        _hovered = null;
        UpdateItemFrames();
    }

    /// <summary>Takes back the last thing: the text still being typed, or else the last drawing, move or deletion.</summary>
    private void Undo()
    {
        if (_textBox is not null)
        {
            CancelText();
            return;
        }
        if (_grabbed is not null || _board.Undo() is not { } undo) return;

        var element = DrawnOf(undo.Item).Element;
        switch (undo.Undone)
        {
            case AnnotationChange.Added: _ink.Children.Remove(element); break;
            case AnnotationChange.Moved: Place(undo.Item); break;
            case AnnotationChange.Removed: _ink.Children.Insert(Math.Min(undo.Index, _ink.Children.Count), element); break;
        }
        _hovered = null;
        UpdateItemFrames();
    }
}
