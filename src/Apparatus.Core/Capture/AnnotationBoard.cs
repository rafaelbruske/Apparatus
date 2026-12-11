namespace Apparatus.Core.Capture;

/// <summary>One thing put on the picture: a drawing, a text or a blurred area.</summary>
public sealed class Annotation
{
    internal Annotation(object content, RectD bounds)
    {
        Content = content;
        Bounds = bounds;
    }

    /// <summary>What the window drew for it; the board never looks inside.</summary>
    public object Content { get; }

    /// <summary>The rectangle it takes up now, in the same unit as the selection.</summary>
    public RectD Bounds { get; internal set; }
}

public enum AnnotationChange { Added, Moved, Removed }

/// <summary>What an undo took back, so the window can do the same. <paramref name="Index"/> is the item's place in the drawing order.</summary>
public sealed record AnnotationUndo(AnnotationChange Undone, Annotation Item, int Index);

/// <summary>
/// The things drawn on a capture, in drawing order, with the one that is selected and the history that "undo" walks back:
/// adding, moving and deleting each count as one step.
/// </summary>
public sealed class AnnotationBoard
{
    /// <summary>The smallest side of the frame around an item, so a dot or a flat line can still be caught.</summary>
    private const double MinFrame = 12;

    private readonly List<Annotation> _items = new();
    private readonly Stack<(AnnotationChange Change, Annotation Item, int Index, RectD Before)> _history = new();

    public IReadOnlyList<Annotation> Items => _items;

    /// <summary>The item that shows its frame and that Delete removes: the newest one, or the last one touched.</summary>
    public Annotation? Selected { get; private set; }

    public Annotation Add(object content, RectD bounds)
    {
        var item = new Annotation(content, bounds);
        _items.Add(item);
        _history.Push((AnnotationChange.Added, item, _items.Count - 1, bounds));
        return Selected = item;
    }

    public void Select(Annotation item)
    {
        if (_items.Contains(item)) Selected = item;
    }

    /// <summary>Where the item is while it is being dragged; nothing goes to the history until <see cref="EndDrag"/>.</summary>
    public void Drag(Annotation item, RectD bounds)
    {
        item.Bounds = bounds;
        Selected = item;
    }

    /// <summary>The drag is over: if the item ended up somewhere else than <paramref name="from"/>, that is one step to undo.</summary>
    public void EndDrag(Annotation item, RectD from)
    {
        if (item.Bounds != from) _history.Push((AnnotationChange.Moved, item, _items.IndexOf(item), from));
    }

    public bool Remove(Annotation item)
    {
        int index = _items.IndexOf(item);
        if (index < 0) return false;
        _items.RemoveAt(index);
        _history.Push((AnnotationChange.Removed, item, index, item.Bounds));
        Selected = _items.LastOrDefault();
        return true;
    }

    /// <summary>Takes back the last step; null when there is none.</summary>
    public AnnotationUndo? Undo()
    {
        if (_history.Count == 0) return null;
        var (change, item, index, before) = _history.Pop();
        switch (change)
        {
            case AnnotationChange.Added:
                index = _items.IndexOf(item);
                _items.Remove(item);
                Selected = _items.LastOrDefault();
                break;
            case AnnotationChange.Moved:
                item.Bounds = before;
                Selected = item;
                break;
            case AnnotationChange.Removed:
                index = Math.Min(index, _items.Count);
                _items.Insert(index, item);
                Selected = item;
                break;
        }
        return new AnnotationUndo(change, item, index);
    }

    /// <summary>
    /// The item whose frame is under the point, to be dragged: only the border counts (within <paramref name="grab"/> of it), so one
    /// can still draw inside a rectangle already there. The selected item wins; then the one drawn last.
    /// </summary>
    public Annotation? FrameAt(double x, double y, double pad, double grab)
    {
        if (Selected is { } selected && OnBorder(Frame(selected.Bounds, pad), x, y, grab)) return selected;
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (OnBorder(Frame(_items[i].Bounds, pad), x, y, grab)) return _items[i];
        }
        return null;
    }

    /// <summary>
    /// The item whose frame is shown with the mouse at this point: the one that can be dragged from here or, away from any border,
    /// the one the point is inside of. Where several are, the smallest, so something drawn within a large rectangle is still found.
    /// </summary>
    public Annotation? HoverAt(double x, double y, double pad, double grab) =>
        FrameAt(x, y, pad, grab) ?? _items.Select(item => (Item: item, Frame: Frame(item.Bounds, pad)))
            .Where(f => f.Frame.Contains(x, y))
            .OrderBy(f => f.Frame.Width * f.Frame.Height)
            .Select(f => f.Item)
            .FirstOrDefault();

    /// <summary>The frame drawn around an item: its bounds with <paramref name="pad"/> of room on each side.</summary>
    public static RectD Frame(RectD bounds, double pad)
    {
        double width = Math.Max(bounds.Width + 2 * pad, MinFrame), height = Math.Max(bounds.Height + 2 * pad, MinFrame);
        return new RectD(bounds.X + bounds.Width / 2 - width / 2, bounds.Y + bounds.Height / 2 - height / 2, width, height);
    }

    /// <summary>
    /// The bounds after being dragged by (dx, dy). The middle of the item stays inside <paramref name="area"/>: what leaves it is not
    /// shown, and an item gone altogether could not be dragged back.
    /// </summary>
    public static RectD Moved(RectD bounds, double dx, double dy, RectD area)
    {
        double cx = Math.Clamp(bounds.X + bounds.Width / 2 + dx, area.X, area.Right);
        double cy = Math.Clamp(bounds.Y + bounds.Height / 2 + dy, area.Y, area.Bottom);
        return bounds with { X = cx - bounds.Width / 2, Y = cy - bounds.Height / 2 };
    }

    /// <summary>The bounds of a drawing that goes through the points with a stroke of <paramref name="thickness"/>.</summary>
    public static RectD StrokeBounds(IEnumerable<(double X, double Y)> points, double thickness)
    {
        double half = thickness / 2;
        return RectD.Union(points.Select(p => new RectD(p.X - half, p.Y - half, thickness, thickness)));
    }

    private static bool OnBorder(RectD frame, double x, double y, double grab)
    {
        bool near = x >= frame.X - grab && x <= frame.Right + grab && y >= frame.Y - grab && y <= frame.Bottom + grab;
        bool deepInside = x > frame.X + grab && x < frame.Right - grab && y > frame.Y + grab && y < frame.Bottom - grab;
        return near && !deepInside;
    }
}
