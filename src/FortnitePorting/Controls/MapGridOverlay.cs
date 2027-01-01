using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FortnitePorting.Models.Map;
using FortnitePorting.Services;
using Lucdem.Avalonia.SourceGenerators.Attributes;
using ReactiveUI;

namespace FortnitePorting.Controls;

public partial class MapGridOverlay : Control
{
    private const double SelectedBorderWidth = 6.0;
    private const double HighlightBorderWidth = 4.0;
    private const double HoverBorderWidth = 5.0;
    private const double MinDotSize = 3.0;
    private const double DotSizeRatio = 0.055;
    private const double DotOpacity = 0.28;
    private const double SelectedFillOpacity = 0.40;

    private static readonly SolidColorBrush HoverFillBrush = SolidColorBrush.Parse("#66FFFFFF");
    private static readonly SolidColorBrush HighlightFillBrush = SolidColorBrush.Parse("#44FFD166");
    private static readonly SolidColorBrush HighlightBorderBrush = SolidColorBrush.Parse("#FFFFD166");
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);

    [AvaStyledProperty] private WorldPartitionMap? _map;

    private WorldPartitionGrid? _hoveredGrid;
    private Point _lastPaintPoint;
    private bool _isPainting;
    private bool _paintSelectionState;
    private IDisposable? _mapSubscription;
    private IDisposable? _gridsSubscription;

    static MapGridOverlay()
    {
        AffectsRender<MapGridOverlay>(MapProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == MapProperty)
        {
            _hoveredGrid = null;
            _isPainting = false;
            Cursor = null;
            SubscribeToMap();
            InvalidateVisual();
        }
        else if (change.Property == BoundsProperty)
        {
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SubscribeToMap();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DisposeSubscriptions();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        var position = e.GetPosition(this);
        var hit = HitTestGrid(position);
        if (_isPainting)
        {
            _hoveredGrid = hit;
            if (PaintGridsAlongSegment(_lastPaintPoint, position))
                InvalidateVisual();

            _lastPaintPoint = position;
            return;
        }

        if (ReferenceEquals(hit, _hoveredGrid)) return;

        _hoveredGrid = hit;
        Cursor = hit is not null ? HandCursor : null;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        if (_isPainting || _hoveredGrid is null) return;

        _hoveredGrid = null;
        Cursor = null;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (Map is null) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        var position = e.GetPosition(this);
        var hit = HitTestGrid(position);
        _paintSelectionState = hit is null || !hit.IsSelected;
        _isPainting = true;
        _lastPaintPoint = position;

        if (hit is not null)
        {
            Map.SetGridSelection(hit, _paintSelectionState);
            InvalidateVisual();
        }

        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (!_isPainting) return;

        _isPainting = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);

        _isPainting = false;
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        var grids = Map?.Grids;
        if (grids is null || grids.Count == 0) return;

        DrawCornerDots(context, grids);
        DrawHoverOverlay(context);
        DrawSelectedCells(context, grids);
        DrawHighlightedCells(context, grids);
    }

    private WorldPartitionGrid? HitTestGrid(Point point)
    {
        var grids = Map?.Grids;
        if (grids is null) return null;

        for (var i = grids.Count - 1; i >= 0; i--)
        {
            if (grids[i].CanvasRect.Contains(point))
                return grids[i];
        }

        return null;
    }

    private bool PaintGridsAlongSegment(Point start, Point end)
    {
        var changed = false;
        foreach (var grid in Map!.Grids)
        {
            if (grid.IsSelected == _paintSelectionState) continue;
            if (!SegmentIntersectsRect(start, end, grid.CanvasRect)) continue;

            Map.SetGridSelection(grid, _paintSelectionState);
            changed = true;
        }

        return changed;
    }

    private static bool SegmentIntersectsRect(Point a, Point b, Rect rect)
    {
        if (rect.Contains(a) || rect.Contains(b)) return true;

        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var tMin = 0.0;
        var tMax = 1.0;

        if (!ClipAxis(dx, a.X, rect.Left, rect.Right, ref tMin, ref tMax)) return false;
        if (!ClipAxis(dy, a.Y, rect.Top, rect.Bottom, ref tMin, ref tMax)) return false;

        return tMin <= tMax;
    }

    private static bool ClipAxis(double delta, double origin, double min, double max, ref double tMin, ref double tMax)
    {
        if (Math.Abs(delta) < 1e-9)
            return origin >= min && origin <= max;

        var inv = 1.0 / delta;
        var t1 = (min - origin) * inv;
        var t2 = (max - origin) * inv;
        if (t1 > t2) (t1, t2) = (t2, t1);

        tMin = Math.Max(tMin, t1);
        tMax = Math.Min(tMax, t2);
        return tMin <= tMax;
    }

    private static void DrawCornerDots(DrawingContext context, IReadOnlyList<WorldPartitionGrid> grids)
    {
        var seen = new HashSet<PixelPoint>();
        using (context.PushOpacity(DotOpacity))
        {
            foreach (var grid in grids)
            {
                var rect = grid.CanvasRect;
                var radius = Math.Max(MinDotSize, Math.Min(rect.Width, rect.Height) * DotSizeRatio) / 2.0;

                Point[] corners = [rect.TopLeft, rect.TopRight, rect.BottomLeft, rect.BottomRight];
                foreach (var corner in corners)
                {
                    var key = new PixelPoint((int) Math.Round(corner.X), (int) Math.Round(corner.Y));
                    if (!seen.Add(key)) continue;

                    context.DrawEllipse(Brushes.White, null, corner, radius, radius);
                }
            }
        }
    }

    private void DrawHoverOverlay(DrawingContext context)
    {
        if (_hoveredGrid is not { IsSelected: false } hovered) return;

        var rect = hovered.CanvasRect;
        context.FillRectangle(HoverFillBrush, rect);
        DrawInnerBorder(context, rect, Brushes.White, HoverBorderWidth, true, true, true, true, false, false, false, false);
    }

    private static void DrawSelectedCells(DrawingContext context, IReadOnlyList<WorldPartitionGrid> grids)
    {
        var selected = grids.Where(g => g.IsSelected).ToList();
        if (selected.Count == 0) return;

        using (context.PushOpacity(SelectedFillOpacity))
        {
            foreach (var grid in selected)
                context.FillRectangle(grid.GridBrush, grid.CanvasRect);
        }

        DrawMergedRegionBorders(
            context,
            selected,
            (a, b) => a.Status == b.Status,
            grid => grid.GridBrush,
            SelectedBorderWidth);
    }

    private static void DrawHighlightedCells(DrawingContext context, IReadOnlyList<WorldPartitionGrid> grids)
    {
        var highlighted = grids.Where(g => g.IsHighlighted).ToList();
        if (highlighted.Count == 0) return;

        foreach (var grid in highlighted)
            context.FillRectangle(HighlightFillBrush, grid.CanvasRect);

        DrawMergedRegionBorders(
            context,
            highlighted,
            (_, _) => true,
            _ => HighlightBorderBrush,
            HighlightBorderWidth);
    }

    private static void DrawMergedRegionBorders(
        DrawingContext context,
        List<WorldPartitionGrid> active,
        Func<WorldPartitionGrid, WorldPartitionGrid, bool> sameGroup,
        Func<WorldPartitionGrid, IBrush> getBrush,
        double thickness)
    {
        var cellWidth = active.Min(g => g.CanvasRect.Width);
        var cellHeight = active.Min(g => g.CanvasRect.Height);
        if (cellWidth <= 0 || cellHeight <= 0) return;

        var originX = active.Min(g => g.CanvasRect.Left);
        var originY = active.Min(g => g.CanvasRect.Top);

        var coords = new Dictionary<WorldPartitionGrid, PixelPoint>(active.Count);
        var lookup = new Dictionary<PixelPoint, WorldPartitionGrid>(active.Count);
        foreach (var grid in active)
        {
            var coord = new PixelPoint(
                (int) Math.Round((grid.CanvasRect.Left - originX) / cellWidth),
                (int) Math.Round((grid.CanvasRect.Top - originY) / cellHeight));
            coords[grid] = coord;
            lookup[coord] = grid;
        }

        foreach (var grid in active)
        {
            var coord = coords[grid];

            bool HasNeighbor(int col, int row) =>
                lookup.TryGetValue(new PixelPoint(coord.X + col, coord.Y + row), out var neighbor) && sameGroup(grid, neighbor);

            var hasLeft = HasNeighbor(-1, 0);
            var hasRight = HasNeighbor(1, 0);
            var hasTop = HasNeighbor(0, -1);
            var hasBottom = HasNeighbor(0, 1);

            var hasTopLeft = HasNeighbor(-1, -1);
            var hasTopRight = HasNeighbor(1, -1);
            var hasBottomLeft = HasNeighbor(-1, 1);
            var hasBottomRight = HasNeighbor(1, 1);

            DrawInnerBorder(
                context,
                grid.CanvasRect,
                getBrush(grid),
                thickness,
                !hasLeft,
                !hasTop,
                !hasRight,
                !hasBottom,
                hasTop && hasLeft && !hasTopLeft,
                hasTop && hasRight && !hasTopRight,
                hasBottom && hasLeft && !hasBottomLeft,
                hasBottom && hasRight && !hasBottomRight);
        }
    }

    private static void DrawInnerBorder(
        DrawingContext context,
        Rect rect,
        IBrush brush,
        double thickness,
        bool left,
        bool top,
        bool right,
        bool bottom,
        bool innerTopLeft,
        bool innerTopRight,
        bool innerBottomLeft,
        bool innerBottomRight)
    {
        if (left) context.FillRectangle(brush, new Rect(rect.Left, rect.Top, thickness, rect.Height));
        if (right) context.FillRectangle(brush, new Rect(rect.Right - thickness, rect.Top, thickness, rect.Height));
        if (top) context.FillRectangle(brush, new Rect(rect.Left, rect.Top, rect.Width, thickness));
        if (bottom) context.FillRectangle(brush, new Rect(rect.Left, rect.Bottom - thickness, rect.Width, thickness));

        if (innerTopLeft) context.FillRectangle(brush, new Rect(rect.Left, rect.Top, thickness, thickness));
        if (innerTopRight) context.FillRectangle(brush, new Rect(rect.Right - thickness, rect.Top, thickness, thickness));
        if (innerBottomLeft) context.FillRectangle(brush, new Rect(rect.Left, rect.Bottom - thickness, thickness, thickness));
        if (innerBottomRight) context.FillRectangle(brush, new Rect(rect.Right - thickness, rect.Bottom - thickness, thickness, thickness));
    }

    private void SubscribeToMap()
    {
        DisposeSubscriptions();
        if (Map is null) return;

        _mapSubscription = Map.WhenAnyValue(m => m.Grids)
            .Subscribe(_ =>
            {
                SubscribeToGrids();
                TaskService.PostDispatcher(InvalidateVisual);
            });
    }

    private void SubscribeToGrids()
    {
        _gridsSubscription?.Dispose();
        _gridsSubscription = null;

        var grids = Map?.Grids;
        if (grids is null || grids.Count == 0) return;

        _gridsSubscription = grids.Select(grid => grid.WhenAnyValue(g => g.GridBrush, g => g.IsHighlighted))
            .Merge()
            .Skip(grids.Count)
            .Throttle(TimeSpan.FromMilliseconds(1))
            .Subscribe(_ => TaskService.PostDispatcher(InvalidateVisual));
    }

    private void DisposeSubscriptions()
    {
        _gridsSubscription?.Dispose();
        _gridsSubscription = null;
        _mapSubscription?.Dispose();
        _mapSubscription = null;
    }
}
