using BlueprintMaker.Core.Geometry;
using System;
using System.Collections.Generic;

namespace BlueprintMaker.Presentation.Avalonia.Viewport;

public enum SnapKind { None, Point, Boundary, Angle, Grid }

public readonly record struct SnapResult(Point Position, SnapKind Kind);

/// <summary>Всё, что нужно привязке. Собирается вызывающим кодом на каждое движение.</summary>
public sealed record SnapContext
{
    /// <summary>Текущий масштаб вида (нужен для перевода радиусов из пикселей в мм).</summary>
    public double Zoom { get; init; } = 1.0;

    /// <summary>Радиус притяжения к существующим точкам и границе, px экрана.</summary>
    public double RadiusPx { get; init; } = 10.0;

    /// <summary>Радиус притяжения к линии сетки, px. Маленький: движение остаётся свободным.</summary>
    public double GridRadiusPx { get; init; } = 4.0;

    /// <summary>Радиус притяжения к направлению (параллельно/перпендикулярно), px.</summary>
    public double AngleRadiusPx { get; init; } = 6.0;

    /// <summary>Шаг сетки, мм. 0 — к сетке не притягивать.</summary>
    public double GridStep { get; init; }

    /// <summary>false (Alt) — без притяжения; координата только округляется до FreeStep.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Округление при свободном движении, мм. 0 — не округлять.</summary>
    public double FreeStep { get; init; } = 0.1;

    /// <summary>Существующие точки (углы рамы, концы импостов). Перетаскиваемую исключить.</summary>
    public IReadOnlyList<Point>? Points { get; init; }

    /// <summary>Ближайшая точка на границе родителя или null. Расстояние проверяет сервис.</summary>
    public Func<Point, Point?>? Boundary { get; init; }

    /// <summary>Соседи двигаемой вершины, от которых откладываются направления.</summary>
    public IReadOnlyList<Point>? Anchors { get; init; }

    /// <summary>Углы прямых (по модулю π), с которыми можно выровняться.</summary>
    public IReadOnlyList<double>? Directions { get; init; }
}

/// <summary>
/// Привязка «при близком контакте». Приоритет: существующие точки, граница, направление, линии сетки.
/// Вдали от всего этого движение свободное, координата округляется только до FreeStep.
/// К линиям сетки притягиваются независимо по каждой оси.
/// </summary>
public static class SnapService
{
    public static SnapResult Snap(Point world, SnapContext ctx)
    {
        if (!ctx.Enabled)
            return new SnapResult(RoundFree(world, ctx), SnapKind.None);

        double zoom = ctx.Zoom > 0 ? ctx.Zoom : 1.0;
        double radius = ctx.RadiusPx / zoom;

        if (ctx.Points != null)
        {
            Point? best = null;
            double bestDist = radius;
            foreach (var p in ctx.Points)
            {
                double d = p.DistanceTo(world);
                if (d <= bestDist) { bestDist = d; best = p; }
            }
            if (best != null) return new SnapResult(best.Value, SnapKind.Point);
        }

        if (ctx.Boundary != null)
        {
            var b = ctx.Boundary(world);
            if (b != null && b.Value.DistanceTo(world) <= radius)
                return new SnapResult(b.Value, SnapKind.Boundary);
        }

        if (ctx.Anchors != null && ctx.Directions != null)
        {
            var a = AngleSnap.SnapFree(world, ctx.Anchors, ctx.Directions, ctx.AngleRadiusPx / zoom);
            if (a != null) return new SnapResult(a.Value, SnapKind.Angle);
        }

        if (ctx.GridStep > 0)
        {
            var x = SnapAxis(world.X, ctx.GridStep, zoom, ctx.GridRadiusPx);
            var y = SnapAxis(world.Y, ctx.GridStep, zoom, ctx.GridRadiusPx);
            if (x.Snapped || y.Snapped)
            {
                return new SnapResult(new Point(
                    x.Snapped ? x.Value : GridMath.RoundToStep(world.X, ctx.FreeStep),
                    y.Snapped ? y.Value : GridMath.RoundToStep(world.Y, ctx.FreeStep)),
                    SnapKind.Grid);
            }
        }

        return new SnapResult(RoundFree(world, ctx), SnapKind.None);
    }

    /// <summary>Притяжение одной координаты к линии сетки, если она ближе radiusPx пикселей.</summary>
    public static (double Value, bool Snapped) SnapAxis(double value, double step, double zoom, double radiusPx)
    {
        if (!(step > 0) || !(zoom > 0)) return (value, false);
        double g = GridMath.RoundToStep(value, step);
        return Math.Abs(value - g) * zoom <= radiusPx ? (g, true) : (value, false);
    }

    /// <summary>
    /// Перемещение прямоугольника (габарит окна): по каждой оси к линии сетки притягивается
    /// либо левый/верхний край, либо правый/нижний; иначе свободное движение.
    /// Возвращает новый левый верхний угол.
    /// </summary>
    public static Point SnapRect(Point wantedMin, double width, double height, SnapContext ctx)
    {
        if (!ctx.Enabled || ctx.GridStep <= 0)
            return RoundFree(wantedMin, ctx);

        double zoom = ctx.Zoom > 0 ? ctx.Zoom : 1.0;

        double Edge(double min, double size)
        {
            var a = SnapAxis(min, ctx.GridStep, zoom, ctx.GridRadiusPx);
            if (a.Snapped) return a.Value;
            var b = SnapAxis(min + size, ctx.GridStep, zoom, ctx.GridRadiusPx);
            if (b.Snapped) return b.Value - size;
            return GridMath.RoundToStep(min, ctx.FreeStep);
        }

        return new Point(Edge(wantedMin.X, width), Edge(wantedMin.Y, height));
    }

    private static Point RoundFree(Point p, SnapContext ctx) =>
        new(GridMath.RoundToStep(p.X, ctx.FreeStep), GridMath.RoundToStep(p.Y, ctx.FreeStep));
}