using BlueprintMaker.Core.Geometry;
using BlueprintMaker.Presentation.Avalonia.Viewport;

namespace BlueprintMaker.Presentation.Avalonia.Tests;
public class ViewTransformTests
{
    [Fact]
    public void WorldScreen_RoundTrip()
    {
        var v = new ViewTransform();
        v.Set(2.5, 120, -40);
        var w = new Point(-10000, 7777.5);
        var back = v.ScreenToWorld(v.WorldToScreen(w));
        Assert.Equal(w.X, back.X, 6);
        Assert.Equal(w.Y, back.Y, 6);
    }

    [Theory]
    [InlineData(1.1)]
    [InlineData(0.5)]
    [InlineData(3.0)]
    public void ZoomAt_KeepsWorldPointUnderCursor(double factor)
    {
        var v = new ViewTransform();
        v.Set(1.3, 50, 80);
        var cursor = new Point(400, 300);
        var before = v.ScreenToWorld(cursor);
        v.ZoomAt(cursor, factor);
        var after = v.ScreenToWorld(cursor);
        Assert.Equal(before.X, after.X, 6);
        Assert.Equal(before.Y, after.Y, 6);
    }

    [Fact]
    public void Zoom_IsClamped()
    {
        var v = new ViewTransform();
        v.ZoomAt(new Point(0, 0), 1e9);
        Assert.Equal(ViewTransform.MaxZoomLimit, v.Zoom);
        v.ZoomAt(new Point(0, 0), 1e-9);
        Assert.Equal(ViewTransform.MinZoomLimit, v.Zoom);
    }

    [Fact]
    public void FitTo_CentersRect()
    {
        var v = new ViewTransform();
        v.SetViewportSize(1000, 600);
        v.FitTo(new WorldRect(0, 0, 2000, 1000), 0);
        var c = v.WorldToScreen(new Point(1000, 500));
        Assert.Equal(500, c.X, 6);
        Assert.Equal(300, c.Y, 6);
        Assert.Equal(0.5, v.Zoom, 6);
    }

    [Fact]
    public void VisibleRect_CoversNegativeAndFarAreas()
    {
        var v = new ViewTransform();
        v.SetViewportSize(800, 600);
        v.Set(0.05, 10000 * 0.05, 0);        // мировая X=-10000 у левого края
        var r = v.VisibleWorldRect;
        Assert.Equal(-10000, r.MinX, 6);
        Assert.True(r.Width > 0 && r.Height > 0);
    }
}

public class GridMathTests
{
    [Theory]
    [InlineData(1.0, 50, 50, 250)]      // 50 px ≥ 10 → шаг 50, основной 250 (5 ячеек)
    [InlineData(0.05, 50, 250, 1000)]   // 2.5 px/ячейка → ×5 = 250 (12.5 px), основной ×20
    [InlineData(1.0, 5, 10, 50)]        // 5 px < 10 → ×2
    [InlineData(20.0, 5, 5, 25)]        // не мельче baseStep
    public void Choose_Steps(double zoom, double baseStep, double minor, double major)
    {
        var s = GridMath.Choose(zoom, baseStep);
        Assert.Equal(minor, s.Minor, 6);
        Assert.Equal(major, s.Major, 6);
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(0.05)]
    [InlineData(0.3)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(20)]
    public void Choose_MinorNeverDenserThanMinPx_AndMajorIsMultiple(double zoom)
    {
        var s = GridMath.Choose(zoom, 50, 10);
        Assert.True(s.Minor * zoom >= 10 - 1e-9);
        Assert.True(Math.Abs(s.Major / s.Minor - Math.Round(s.Major / s.Minor)) < 1e-9);
        Assert.True(s.MajorEvery >= 4);
    }

    [Fact]
    public void LineIndices_AreInsideRange_AlsoNegative()
    {
        var (a, b) = GridMath.LineIndices(-10025, -9950, 50);
        Assert.Equal(-200, a);
        Assert.Equal(-199, b);
    }

    [Fact]
    public void RoundToStep_NoNegativeZero_NoNoise()
    {
        Assert.Equal(0.0, GridMath.RoundToStep(-0.2, 50));
        Assert.False(double.IsNegative(GridMath.RoundToStep(-0.2, 50)));
        Assert.Equal(0.3, GridMath.RoundToStep(0.30000000004, 0.1), 12);
        Assert.Equal(100, GridMath.RoundToStep(124.9, 50));
        Assert.Equal(-100, GridMath.RoundToStep(-124.9, 50));
    }
}

public class SnapServiceTests
{
    [Fact]
    public void PointBeatsBoundaryBeatsGrid()
    {
        var ctx = new SnapContext
        {
            Zoom = 1,
            RadiusPx = 10,
            GridStep = 50,
            Points = new[] { new Point(103, 100) },
            Boundary = p => new Point(p.X, 100)
        };
        var r = SnapService.Snap(new Point(100, 102), ctx);
        Assert.Equal(SnapKind.Point, r.Kind);
        Assert.Equal(103, r.Position.X);
    }

    [Fact]
    public void RadiusIsInPixels_NotMillimeters()
    {
        var pts = new[] { new Point(0, 0) };
        // 8 px от точки: при zoom 1 это 8 мм (притягивает), при zoom 0.5 — 16 мм (тоже 8 px, притягивает)
        var near1 = SnapService.Snap(new Point(8, 0), new SnapContext { Zoom = 1, Points = pts });
        var near05 = SnapService.Snap(new Point(16, 0), new SnapContext { Zoom = 0.5, Points = pts });
        Assert.Equal(SnapKind.Point, near1.Kind);
        Assert.Equal(SnapKind.Point, near05.Kind);
        // 16 мм при zoom 1 = 16 px — не притягивает
        var far = SnapService.Snap(new Point(16, 0), new SnapContext { Zoom = 1, Points = pts });
        Assert.NotEqual(SnapKind.Point, far.Kind);
    }

    [Fact]
    public void Grid_RoundsToNearestNode()
    {
        var r = SnapService.Snap(new Point(124.9, -26), new SnapContext { GridStep = 50 });
        Assert.Equal(SnapKind.Grid, r.Kind);
        Assert.Equal(100, r.Position.X);
        Assert.Equal(-50, r.Position.Y);
    }

    [Fact]
    public void Disabled_OnlyRoundsToFreeStep()
    {
        var r = SnapService.Snap(new Point(12.3456, 7.891),
            new SnapContext { Enabled = false, GridStep = 50, Points = new[] { new Point(12, 8) } });
        Assert.Equal(SnapKind.None, r.Kind);
        Assert.Equal(12.3, r.Position.X, 6);
        Assert.Equal(7.9, r.Position.Y, 6);
    }
}
