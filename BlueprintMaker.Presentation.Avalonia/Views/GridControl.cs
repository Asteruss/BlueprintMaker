using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BlueprintMaker.Presentation.Avalonia.Viewport;
using System;
using AvaloniaPoint = global::Avalonia.Point;

namespace BlueprintMaker.Presentation.Avalonia.Views;

/// <summary>
/// Бесконечная сетка. Ничего не хранит: на каждый кадр берёт видимую область
/// из ViewTransform и рисует линии в экранных координатах, толщиной 1 px.
/// </summary>
public sealed class GridControl : Control
{
    public static readonly StyledProperty<ViewTransform?> ViewProperty =
        AvaloniaProperty.Register<GridControl, ViewTransform?>(nameof(View));

    public static readonly StyledProperty<double> GridSizeProperty =
        AvaloniaProperty.Register<GridControl, double>(nameof(GridSize), 50.0);

    public static readonly StyledProperty<IBrush> MinorBrushProperty =
        AvaloniaProperty.Register<GridControl, IBrush>(nameof(MinorBrush), new SolidColorBrush(Color.Parse("#E3E3E3")));

    public static readonly StyledProperty<IBrush> MajorBrushProperty =
        AvaloniaProperty.Register<GridControl, IBrush>(nameof(MajorBrush), new SolidColorBrush(Color.Parse("#C4C4C4")));

    public ViewTransform? View { get => GetValue(ViewProperty); set => SetValue(ViewProperty, value); }
    public double GridSize { get => GetValue(GridSizeProperty); set => SetValue(GridSizeProperty, value); }
    public IBrush MinorBrush { get => GetValue(MinorBrushProperty); set => SetValue(MinorBrushProperty, value); }
    public IBrush MajorBrush { get => GetValue(MajorBrushProperty); set => SetValue(MajorBrushProperty, value); }

    static GridControl()
    {
        AffectsRender<GridControl>(ViewProperty, GridSizeProperty, MinorBrushProperty, MajorBrushProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<GridControl>(false);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ViewProperty) return;

        if (change.OldValue is ViewTransform old) old.Changed -= OnViewChanged;
        if (change.NewValue is ViewTransform @new) @new.Changed += OnViewChanged;
    }

    private void OnViewChanged() => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        var view = View;
        double w = Bounds.Width, h = Bounds.Height;
        if (view == null || w <= 0 || h <= 0) return;

        var steps = GridMath.Choose(view.Zoom, GridSize);
        var rect = view.GetWorldRect(w, h);
        int majorEvery = Math.Max(1, steps.MajorEvery);

        var minorPen = new Pen(MinorBrush, 1);
        var majorPen = new Pen(MajorBrush, 1);

        var (x0, x1) = GridMath.LineIndices(rect.MinX, rect.MaxX, steps.Minor);
        var (y0, y1) = GridMath.LineIndices(rect.MinY, rect.MaxY, steps.Minor);
        if (x1 - x0 > 5000 || y1 - y0 > 5000) return;   // защита; при minPx=10 не должно срабатывать

        for (long i = x0; i <= x1; i++)
        {
            // +0.5 и округление: линия ровно в один физический пиксель
            double sx = Math.Floor(i * steps.Minor * view.Zoom + view.PanX) + 0.5;
            context.DrawLine(i % majorEvery == 0 ? majorPen : minorPen,
                new AvaloniaPoint(sx, 0), new AvaloniaPoint(sx, h));
        }
        for (long j = y0; j <= y1; j++)
        {
            double sy = Math.Floor(j * steps.Minor * view.Zoom + view.PanY) + 0.5;
            context.DrawLine(j % majorEvery == 0 ? majorPen : minorPen,
                new AvaloniaPoint(0, sy), new AvaloniaPoint(w, sy));
        }
    }
}