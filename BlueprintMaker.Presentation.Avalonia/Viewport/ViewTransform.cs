using BlueprintMaker.Presentation.Avalonia.Viewport;
using BlueprintMaker.Core.Geometry;
using System;

/// <summary>
/// Состояние вида: единственное место, где живёт формула  экран = мир · Zoom + Pan.
/// Не зависит от Avalonia, поэтому покрывается обычными тестами.
/// Pan — положение мирового начала координат на экране (в пикселях).
/// </summary>
public sealed class ViewTransform
{
    public const double MinZoomLimit = 0.05;
    public const double MaxZoomLimit = 20.0;

    public double Zoom { get; private set; } = 1.0;
    public double PanX { get; private set; }
    public double PanY { get; private set; }
    public double ViewportWidth { get; private set; }
    public double ViewportHeight { get; private set; }

    /// <summary>Вызывается после любого реального изменения Zoom, Pan или размера.</summary>
    public event Action? Changed;

    public static double ClampZoom(double zoom) =>
        Math.Min(MaxZoomLimit, Math.Max(MinZoomLimit, zoom));

    public void Set(double zoom, double panX, double panY)
    {
        if (!IsFinite(zoom) || !IsFinite(panX) || !IsFinite(panY)) return;
        zoom = ClampZoom(zoom);
        if (zoom == Zoom && panX == PanX && panY == PanY) return;
        Zoom = zoom; PanX = panX; PanY = panY;
        Changed?.Invoke();
    }

    public void SetViewportSize(double width, double height)
    {
        if (!IsFinite(width) || !IsFinite(height)) return;
        if (width == ViewportWidth && height == ViewportHeight) return;
        ViewportWidth = width; ViewportHeight = height;
        Changed?.Invoke();
    }

    public Point WorldToScreen(Point w) => new(w.X * Zoom + PanX, w.Y * Zoom + PanY);

    public Point ScreenToWorld(Point s) => new((s.X - PanX) / Zoom, (s.Y - PanY) / Zoom);

    /// <summary>Видимая область в мировых координатах для заданного размера окна просмотра.</summary>
    public WorldRect GetWorldRect(double width, double height)
    {
        var a = ScreenToWorld(new Point(0, 0));
        var b = ScreenToWorld(new Point(width, height));
        return new WorldRect(a.X, a.Y, b.X, b.Y);
    }

    public WorldRect VisibleWorldRect => GetWorldRect(ViewportWidth, ViewportHeight);

    /// <summary>Масштаб вокруг экранной точки: мировая точка под курсором остаётся на месте.</summary>
    public void ZoomAt(Point screenPoint, double factor)
    {
        if (!IsFinite(factor) || factor <= 0) return;
        double nz = ClampZoom(Zoom * factor);
        if (nz == Zoom) return;
        var world = ScreenToWorld(screenPoint);
        Set(nz, screenPoint.X - world.X * nz, screenPoint.Y - world.Y * nz);
    }

    public void PanBy(double dxPx, double dyPx) => Set(Zoom, PanX + dxPx, PanY + dyPx);

    /// <summary>Вписывает прямоугольник в окно просмотра с отступом в пикселях.</summary>
    public void FitTo(WorldRect rect, double marginPx = 40)
    {
        if (ViewportWidth <= 0 || ViewportHeight <= 0) return;

        double availW = Math.Max(1, ViewportWidth - 2 * marginPx);
        double availH = Math.Max(1, ViewportHeight - 2 * marginPx);
        double zx = rect.Width > 1e-9 ? availW / rect.Width : double.PositiveInfinity;
        double zy = rect.Height > 1e-9 ? availH / rect.Height : double.PositiveInfinity;
        double z = Math.Min(zx, zy);
        if (double.IsInfinity(z)) z = 1.0;
        z = ClampZoom(z);

        double cx = (rect.MinX + rect.MaxX) / 2, cy = (rect.MinY + rect.MaxY) / 2;
        Set(z, ViewportWidth / 2 - cx * z, ViewportHeight / 2 - cy * z);
    }

    private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
}
