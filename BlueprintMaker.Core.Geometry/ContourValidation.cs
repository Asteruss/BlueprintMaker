using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BlueprintMaker.Core.Geometry;

/// <summary>
/// Проверка инвариантов контура. ContourRules.IsValidClosed смотрит только на число вершин и дуг,
/// а здесь проверяется ещё и форма: нет нулевых сегментов, дуги не больше полуокружности
/// (ArcLimits.MaxBulge) и контур не пересекает сам себя (с учётом дуг).
/// </summary>
public static class ContourValidation
{
    private const double ArcStepRadians = Math.PI / 18;   // 10° на отрезок при разбиении дуги
    private const int MinArcSamples = 6;
    private const double TouchEps = 1e-7;

    /// <summary>Контур допустим: достаточно вершин, нет нулевых сегментов, |Bulge| в пределах, нет самопересечений.</summary>
    public static bool IsValid(IReadOnlyList<ContourVertex> vertices, bool closed)
    {
        int n = vertices.Count;
        if (closed)
        {
            if (!ContourRules.IsValidClosed(vertices)) return false;
        }
        else if (n < 2)
        {
            return false;
        }

        int segments = closed ? n : n - 1;
        for (int i = 0; i < segments; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % n];
            if (a.Position.DistanceTo(b.Position) < GeometryConstants.Tolerance) return false;
            if (double.IsNaN(a.Bulge) || double.IsInfinity(a.Bulge) || Math.Abs(a.Bulge) > ArcLimits.MaxBulge + 1e-9) return false;
        }

        return IsSimple(vertices, closed);
    }

    /// <summary>
    /// Контур не пересекает сам себя и не касается себя в несоседних местах.
    /// Дуги заменяются ломаной с шагом 10°, поэтому проверка приближённая, но для интерактива достаточная.
    /// </summary>
    public static bool IsSimple(IReadOnlyList<ContourVertex> vertices, bool closed)
    {
        var pts = Flatten(vertices, closed);
        int m = pts.Count;
        int edges = closed ? m : m - 1;
        if (edges < 2) return true;

        for (int i = 0; i < edges; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % m];

            for (int j = i + 2; j < edges; j++)
            {
                if (closed && i == 0 && j == edges - 1) continue;   // замыкающее ребро соседствует с первым

                var c = pts[j];
                var d = pts[(j + 1) % m];
                if (SegmentsTouch(a, b, c, d)) return false;
            }
        }
        return true;
    }

    /// <summary>Контур как ломаная: дуги разбиты на отрезки. Для замкнутого контура первая точка в конце не повторяется.</summary>
    public static List<Point> Flatten(IReadOnlyList<ContourVertex> vertices, bool closed)
    {
        var pts = new List<Point>();
        int n = vertices.Count;
        int segments = closed ? n : n - 1;

        for (int i = 0; i < segments; i++)
        {
            var from = vertices[i];
            var to = vertices[(i + 1) % n];
            pts.Add(from.Position);
            if (Math.Abs(from.Bulge) > 1e-9)
                AddArcSamples(pts, from.Position, to.Position, from.Bulge);
        }
        if (!closed && n > 0) pts.Add(vertices[n - 1].Position);
        return pts;
    }

    // Промежуточные точки дуги (без концов). Bulge > 0: угол атан2 растёт (по часовой стрелке на экране при оси Y вниз).
    private static void AddArcSamples(List<Point> pts, Point p1, Point p2, double bulge)
    {
        double dx = p2.X - p1.X, dy = p2.Y - p1.Y;
        double chord = Math.Sqrt(dx * dx + dy * dy);
        if (chord < 1e-12) return;

        double theta = 4 * Math.Atan(bulge);                 // знаковый угол дуги
        double h = (chord / 2) * (1 - bulge * bulge) / (2 * bulge);   // расстояние от середины хорды до центра
        double nx = -dy / chord, ny = dx / chord;            // левая нормаль к хорде
        double cx = (p1.X + p2.X) / 2 + nx * h;
        double cy = (p1.Y + p2.Y) / 2 + ny * h;
        double r = Math.Abs(chord / (2 * Math.Sin(theta / 2)));
        double a0 = Math.Atan2(p1.Y - cy, p1.X - cx);

        int steps = Math.Max(MinArcSamples, (int)Math.Ceiling(Math.Abs(theta) / ArcStepRadians));
        for (int k = 1; k < steps; k++)
        {
            double ang = a0 + theta * k / steps;
            pts.Add(new Point(cx + r * Math.Cos(ang), cy + r * Math.Sin(ang)));
        }
    }

    private static bool SegmentsTouch(Point a, Point b, Point c, Point d)
    {
        if (Math.Max(a.X, b.X) + TouchEps < Math.Min(c.X, d.X) || Math.Max(c.X, d.X) + TouchEps < Math.Min(a.X, b.X)) return false;
        if (Math.Max(a.Y, b.Y) + TouchEps < Math.Min(c.Y, d.Y) || Math.Max(c.Y, d.Y) + TouchEps < Math.Min(a.Y, b.Y)) return false;

        double o1 = Cross(a, b, c), o2 = Cross(a, b, d), o3 = Cross(c, d, a), o4 = Cross(c, d, b);
        if (((o1 > 0 && o2 < 0) || (o1 < 0 && o2 > 0)) && ((o3 > 0 && o4 < 0) || (o3 < 0 && o4 > 0)))
            return true;                                      // настоящее пересечение

        return PointSegmentDistance(a, c, d) <= TouchEps || PointSegmentDistance(b, c, d) <= TouchEps
            || PointSegmentDistance(c, a, b) <= TouchEps || PointSegmentDistance(d, a, b) <= TouchEps;
    }

    // встроенного Clamp нет на всех целевых платформах проекта
    private static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);

    private static double Cross(Point o, Point p, Point q) =>
        (p.X - o.X) * (q.Y - o.Y) - (p.Y - o.Y) * (q.X - o.X);

    private static double PointSegmentDistance(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double len2 = dx * dx + dy * dy;
        double t = len2 < 1e-24 ? 0 : Clamp01(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2);
        double qx = a.X + dx * t, qy = a.Y + dy * t;
        return Math.Sqrt((p.X - qx) * (p.X - qx) + (p.Y - qy) * (p.Y - qy));
    }
}