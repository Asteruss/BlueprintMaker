using BlueprintMaker.Core.Geometry;
using System;
using System.Collections.Generic;

namespace BlueprintMaker.Presentation.Avalonia.Viewport;

public enum SnapKind { None, Point, Boundary, Grid }

public readonly record struct SnapResult(Point Position, SnapKind Kind);

/// <summary>Всё, что нужно привязке. Собирается вызывающим кодом на каждое движение.</summary>
public sealed record SnapContext
{
    /// <summary>Текущий масштаб вида (нужен для перевода радиуса из пикселей в мм).</summary>
    public double Zoom { get; init; } = 1.0;

    /// <summary>Радиус притяжения к точкам и границе, в пикселях экрана.</summary>
    public double RadiusPx { get; init; } = 10.0;

    /// <summary>Шаг привязки к сетке, мм. 0 — к сетке не привязывать.</summary>
    public double GridStep { get; init; }

    /// <summary>false (Alt) — без притяжения; координата только округляется до FreeStep.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Округление при свободном перемещении, мм. 0 — не округлять.</summary>
    public double FreeStep { get; init; } = 0.1;

    /// <summary>Существующие точки (углы рамы, концы импостов). Перетаскиваемую точку исключить.</summary>
    public IReadOnlyList<Point>? Points { get; init; }

    /// <summary>Ближайшая точка на границе родителя или null. Расстояние проверяет сервис.</summary>
    public Func<Point, Point?>? Boundary { get; init; }
}

/// <summary>
/// Привязка. Приоритет: существующие точки, затем граница, затем узлы сетки.
/// Радиус задан в пикселях, поэтому одинаково ощущается при любом масштабе.
/// </summary>
public static class SnapService
{
    public static SnapResult Snap(Point world, SnapContext ctx)
    {
        if (!ctx.Enabled)
            return new SnapResult(Round(world, ctx.FreeStep), SnapKind.None);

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

        if (ctx.GridStep > 0)
            return new SnapResult(Round(world, ctx.GridStep), SnapKind.Grid);

        return new SnapResult(Round(world, ctx.FreeStep), SnapKind.None);
    }

    private static Point Round(Point p, double step) =>
        new(GridMath.RoundToStep(p.X, step), GridMath.RoundToStep(p.Y, step));
}