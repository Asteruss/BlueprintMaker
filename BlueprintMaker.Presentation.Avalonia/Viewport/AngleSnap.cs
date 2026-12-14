using BlueprintMaker.Core.Geometry;
using System;
using System.Collections.Generic;

namespace BlueprintMaker.Presentation.Avalonia.Viewport;

/// <summary>
/// Привязка по направлению: «параллельно или перпендикулярно уже существующим линиям».
/// Срабатывает только когда курсор близко (радиус в мм уже пересчитан из пикселей вызывающим кодом),
/// поэтому свободное движение не мешает.
/// Направления — углы прямых в радианах (по модулю π; 0 — горизонталь, π/2 — вертикаль).
/// </summary>
public static class AngleSnap
{
    /// <summary>Результат привязки по направлению. Для скольжения вдоль линии есть её начало и единичное направление.</summary>
    public readonly record struct AngleHit(Point Position, bool IsFixedPoint, Point Origin, double Ux, double Uy);

    private readonly record struct Candidate(Point Origin, double Ux, double Uy, Point Projected, double Distance);

    /// <summary>
    /// Двигаемая вершина свободна. Для каждого соседа (anchor) ищем направление из directions,
    /// по которому линия anchor → курсор отклоняется не больше чем на radius.
    /// Если подошли оба соседа, берётся пересечение двух линий (например, прямой угол).
    /// </summary>
    public static Point? SnapFree(Point raw, IReadOnlyList<Point> anchors, IReadOnlyList<double> directions, double radius) =>
        SnapFreeLine(raw, anchors, directions, radius)?.Position;

    /// <summary>То же, что SnapFree, но возвращает и линию, вдоль которой точка может скользить (для привязки к сетке по линии).</summary>
    public static AngleHit? SnapFreeLine(Point raw, IReadOnlyList<Point> anchors, IReadOnlyList<double> directions, double radius)
    {
        if (anchors.Count == 0 || directions.Count == 0 || !(radius > 0)) return null;

        var found = new List<Candidate>(2);
        foreach (var a in anchors)
        {
            double dx = raw.X - a.X, dy = raw.Y - a.Y;
            // слишком близко к соседу — направление неустойчиво
            if (Math.Sqrt(dx * dx + dy * dy) < radius * 1.5) continue;

            Candidate? best = null;
            foreach (double theta in directions)
            {
                double ux = Math.Cos(theta), uy = Math.Sin(theta);
                double t = dx * ux + dy * uy;
                var p = new Point(a.X + ux * t, a.Y + uy * t);
                double d = Math.Sqrt((raw.X - p.X) * (raw.X - p.X) + (raw.Y - p.Y) * (raw.Y - p.Y));
                if (d <= radius && (best == null || d < best.Value.Distance))
                    best = new Candidate(a, ux, uy, p, d);
            }
            if (best != null) found.Add(best.Value);
        }

        if (found.Count == 0) return null;

        if (found.Count == 2)
        {
            var c1 = found[0]; var c2 = found[1];
            double cross = c1.Ux * c2.Uy - c1.Uy * c2.Ux;
            if (Math.Abs(cross) > 1e-6)
            {
                double ex = c2.Origin.X - c1.Origin.X, ey = c2.Origin.Y - c1.Origin.Y;
                double t1 = (ex * c2.Uy - ey * c2.Ux) / cross;
                var p = new Point(c1.Origin.X + c1.Ux * t1, c1.Origin.Y + c1.Uy * t1);
                double d = Math.Sqrt((raw.X - p.X) * (raw.X - p.X) + (raw.Y - p.Y) * (raw.Y - p.Y));
                if (d <= radius * 1.5) return new AngleHit(p, true, default, 0, 0);
            }
        }

        var single = found[0];
        for (int i = 1; i < found.Count; i++)
            if (found[i].Distance < single.Distance) single = found[i];
        return new AngleHit(single.Projected, false, single.Origin, single.Ux, single.Uy);
    }

    /// <summary>
    /// Вершина обязана лежать на прямом отрезке (конец импоста на раме). Для каждого направления
    /// строим прямую через соседа и ищем её пересечение с отрезком; берём ближайшее к курсору в пределах radius.
    /// </summary>
    public static Point? SnapToSegment(Point raw, Point segFrom, Point segTo,
        IReadOnlyList<Point> anchors, IReadOnlyList<double> directions, double radius)
    {
        if (anchors.Count == 0 || directions.Count == 0 || !(radius > 0)) return null;

        double vx = segTo.X - segFrom.X, vy = segTo.Y - segFrom.Y;
        double vLen = Math.Sqrt(vx * vx + vy * vy);
        if (vLen < 1e-9) return null;

        Point? best = null;
        double bestDist = radius;
        foreach (var a in anchors)
        {
            foreach (double theta in directions)
            {
                double ux = Math.Cos(theta), uy = Math.Sin(theta);
                double denom = vx * uy - vy * ux;                 // v × u
                if (Math.Abs(denom) < 1e-9 * vLen) continue;      // прямая параллельна отрезку

                double tau = ((a.X - segFrom.X) * uy - (a.Y - segFrom.Y) * ux) / denom;
                if (tau < -1e-9 || tau > 1 + 1e-9) continue;

                var q = new Point(segFrom.X + vx * tau, segFrom.Y + vy * tau);
                double d = Math.Sqrt((raw.X - q.X) * (raw.X - q.X) + (raw.Y - q.Y) * (raw.Y - q.Y));
                if (d <= bestDist) { bestDist = d; best = q; }
            }
        }
        return best;
    }

    /// <summary>Угол прямой в диапазоне [0, π). Для отрезков из двух точек; null, если отрезок вырожден.</summary>
    public static double? DirectionOf(Point from, Point to)
    {
        double dx = to.X - from.X, dy = to.Y - from.Y;
        if (dx * dx + dy * dy < 1e-12) return null;
        double a = Math.Atan2(dy, dx);
        if (a < 0) a += Math.PI;
        if (a >= Math.PI - 1e-12) a -= Math.PI;
        return a;
    }
}