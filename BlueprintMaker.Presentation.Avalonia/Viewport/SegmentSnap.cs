using BlueprintMaker.Core.Geometry;
using System;

namespace BlueprintMaker.Presentation.Avalonia.Viewport;

/// <summary>
/// Привязка точки, которая обязана лежать на сегменте (прямом или дуговом):
/// конец импоста на раме, точка разбиения «в месте клика».
/// Сначала проекция на сегмент. Затем, если включена сетка, точка скользит к ближайшему
/// пересечению сегмента с линиями сетки: пересечение в узле сетки притягивает сильнее
/// (GridNodeRadiusPx), пересечение с одной линией слабее (GridRadiusPx).
/// Вдали от них точка остаётся там, где курсор.
/// </summary>
public static class SegmentSnap
{
    public static Point Snap(Point from, Point to, double bulge, Point raw, SnapContext ctx)
    {
        var onSegment = SegmentProjection.Project(from, to, bulge, raw).ClosestPoint;
        if (!ctx.Enabled || ctx.GridStep <= 0) return onSegment;

        double zoom = ctx.Zoom > 0 ? ctx.Zoom : 1.0;

        // прямой сегмент: пересечения линии сегмента с линиями сетки
        if (Math.Abs(bulge) < GeometryConstants.Tolerance)
        {
            double dx = to.X - from.X, dy = to.Y - from.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < GeometryConstants.Tolerance) return onSegment;

            var crossing = GridMath.SnapAlongLine(onSegment, from, dx / len, dy / len,
                ctx.GridStep, zoom, ctx.GridRadiusPx, ctx.GridNodeRadiusPx);
            if (crossing == null) return onSegment;

            // пересечение должно лежать на самом сегменте
            var onSeg = SegmentProjection.Project(from, to, bulge, crossing.Value).ClosestPoint;
            return onSeg.DistanceTo(crossing.Value) < 1e-6 ? crossing.Value : onSegment;
        }

        // дуга: ближайший узел сетки, спроецированный на дугу
        var gridNode = new Point(
            GridMath.RoundToStep(onSegment.X, ctx.GridStep),
            GridMath.RoundToStep(onSegment.Y, ctx.GridStep));
        var snapped = SegmentProjection.Project(from, to, bulge, gridNode).ClosestPoint;
        return snapped.DistanceTo(onSegment) * zoom <= ctx.GridNodeRadiusPx ? snapped : onSegment;
    }
}