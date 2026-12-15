using System;
using System.Collections.Generic;
using BlueprintMaker.Core.Geometry;
namespace BlueprintMaker.Presentation.Avalonia.Viewport;

/// <summary>Расчёт шага сетки и округления. Чистые функции, без Avalonia.</summary>
public static class GridMath
{
    /// <summary>
    /// Выбирает шаг так, чтобы мелкие линии были не реже minPx на экране.
    /// Шаг = baseStep · {1,2,5}·10^k (k ≥ 0), то есть никогда не мельче baseStep
    /// и всегда кратен ему. Основной шаг — ближайший из той же последовательности,
    /// кратный мелкому и не меньше чем в 4 раза крупнее.
    /// </summary>
    public static GridSteps Choose(double zoom, double baseStep, double minPx = 10)
    {
        if (!(baseStep > 0)) baseStep = 1;
        if (!(zoom > 0)) zoom = 1;

        long minor = 1;
        foreach (long m in Multipliers())
        {
            minor = m;
            if (baseStep * m * zoom >= minPx) break;
        }

        long major = minor * 5;
        foreach (long m in Multipliers())
        {
            if (m >= minor * 4 && m % minor == 0) { major = m; break; }
        }

        return new GridSteps(baseStep * minor, baseStep * major);
    }

    // 1, 2, 5, 10, 20, 50, 100 ... (до 5·10^9)
    private static IEnumerable<long> Multipliers()
    {
        for (long decade = 1; decade <= 1_000_000_000L; decade *= 10)
        {
            yield return decade;
            yield return decade * 2;
            yield return decade * 5;
        }
    }

    /// <summary>Индексы линий сетки, попадающих в [min, max]: x = i · step.</summary>
    public static (long First, long Last) LineIndices(double min, double max, double step)
    {
        if (!(step > 0) || max < min) return (0, -1);
        return ((long)Math.Ceiling(min / step - 1e-9), (long)Math.Floor(max / step + 1e-9));
    }

    /// <summary>Ближайший узел сетки. Убирает -0 и накопленный шум double.</summary>
    public static double RoundToStep(double value, double step)
    {
        if (!(step > 0)) return value;
        double r = Math.Round(value / step, MidpointRounding.AwayFromZero) * step;
        return Math.Round(r, 6) + 0.0;
    }

    /// <summary>
    /// Скольжение вдоль линии (направляющая, сторона рамы): ищет пересечения этой линии с линиями сетки
    /// рядом с точкой p. Пересечение, в котором линия проходит через узел сетки, притягивает сильнее
    /// (nodeRadiusPx), обычное пересечение с одной линией сетки — слабее (lineRadiusPx).
    /// Радиусы в пикселях. Если ничего не подошло, возвращает null.
    /// </summary>
    public static Point? SnapAlongLine(Point p, Point origin, double ux, double uy,
        double step, double zoom, double lineRadiusPx, double nodeRadiusPx)
    {
        if (!(step > 0) || !(zoom > 0)) return null;

        Point? best = null;
        double bestDist = double.MaxValue;
        bool bestIsNode = false;

        bool IsNode(Point q) =>
            Math.Abs(q.X - Math.Round(q.X / step) * step) * zoom <= 0.5 &&
            Math.Abs(q.Y - Math.Round(q.Y / step) * step) * zoom <= 0.5;

        void Try(Point q)
        {
            double d = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y)) * zoom;
            bool node = IsNode(q);
            if (d > (node ? nodeRadiusPx : lineRadiusPx)) return;
            if (best == null || (node && !bestIsNode) || (node == bestIsNode && d < bestDist))
            {
                best = q; bestDist = d; bestIsNode = node;
            }
        }

        if (Math.Abs(ux) > 1e-9)
        {
            double k0 = Math.Floor(p.X / step);
            for (double k = k0; k <= k0 + 1; k++)
            {
                double x = k * step;
                double t = (x - origin.X) / ux;
                Try(new Point(x, origin.Y + uy * t));
            }
        }

        if (Math.Abs(uy) > 1e-9)
        {
            double k0 = Math.Floor(p.Y / step);
            for (double k = k0; k <= k0 + 1; k++)
            {
                double y = k * step;
                double t = (y - origin.Y) / uy;
                Try(new Point(origin.X + ux * t, y));
            }
        }

        return best;
    }
}
