using BlueprintMaker.Core.Geometry;

namespace BlueprintMaker.Presentation.Avalonia.Viewport;

/// <summary>
/// Привязка точки, которая обязана лежать на сегменте (прямом или дуговом):
/// конец импоста на раме, точка разбиения «в месте клика».
/// Сначала проекция на сегмент, затем, если включена сетка, смещение вдоль сегмента
/// к ближайшему узлу сетки (в пределах радиуса в пикселях).
/// </summary>
public static class SegmentSnap
{
    public static Point Snap(Point from, Point to, double bulge, Point raw, SnapContext ctx)
    {
        var onSegment = SegmentProjection.Project(from, to, bulge, raw).ClosestPoint;
        if (!ctx.Enabled || ctx.GridStep <= 0) return onSegment;

        var gridNode = new Point(
            GridMath.RoundToStep(onSegment.X, ctx.GridStep),
            GridMath.RoundToStep(onSegment.Y, ctx.GridStep));

        // проекция узла сетки обратно на сегмент: для горизонтальной/вертикальной стороны
        // координата вдоль неё получается ровно на сетке
        var snapped = SegmentProjection.Project(from, to, bulge, gridNode).ClosestPoint;

        double zoom = ctx.Zoom > 0 ? ctx.Zoom : 1.0;
        return snapped.DistanceTo(onSegment) * zoom <= ctx.RadiusPx ? snapped : onSegment;
    }
}