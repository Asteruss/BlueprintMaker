using BlueprintMaker.Core.Geometry;
using BlueprintMaker.Presentation.Avalonia.Viewport;
using System;
using Xunit;

namespace BlueprintMaker.Tests;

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
        var near1 = SnapService.Snap(new Point(8, 0), new SnapContext { Zoom = 1, Points = pts });
        var near05 = SnapService.Snap(new Point(16, 0), new SnapContext { Zoom = 0.5, Points = pts });
        Assert.Equal(SnapKind.Point, near1.Kind);
        Assert.Equal(SnapKind.Point, near05.Kind);
        var far = SnapService.Snap(new Point(16, 0), new SnapContext { Zoom = 1, Points = pts });
        Assert.NotEqual(SnapKind.Point, far.Kind);
    }

    [Fact]
    public void Grid_StickyOnlyNearLine_FreeOtherwise()
    {
        var ctx = new SnapContext { Zoom = 1, GridStep = 50 };

        // далеко от линий сетки: свободное движение, только округление до 0.1
        var free = SnapService.Snap(new Point(124.96, -26.04), ctx);
        Assert.Equal(SnapKind.None, free.Kind);
        Assert.Equal(125.0, free.Position.X, 6);
        Assert.Equal(-26.0, free.Position.Y, 6);

        // рядом с обеими линиями (в пределах 4 px)
        var both = SnapService.Snap(new Point(102, -48), ctx);
        Assert.Equal(SnapKind.Grid, both.Kind);
        Assert.Equal(100, both.Position.X);
        Assert.Equal(-50, both.Position.Y);
    }

    [Fact]
    public void Grid_SnapsEachAxisIndependently()
    {
        var r = SnapService.Snap(new Point(102, -26.04), new SnapContext { Zoom = 1, GridStep = 50 });
        Assert.Equal(SnapKind.Grid, r.Kind);
        Assert.Equal(100, r.Position.X);
        Assert.Equal(-26.0, r.Position.Y, 6);
    }

    [Fact]
    public void Grid_RadiusInPixels_ZoomedOutSnapsFromFarther()
    {
        // 20 мм до линии при Zoom 0.1 — это 2 px: притягивается; при Zoom 1 — 20 px: нет
        var near = SnapService.Snap(new Point(130, 0), new SnapContext { Zoom = 0.1, GridStep = 50 });
        var far = SnapService.Snap(new Point(130, 0), new SnapContext { Zoom = 1, GridStep = 50 });
        Assert.Equal(150, near.Position.X);
        Assert.Equal(130, far.Position.X);
    }

    [Fact]
    public void Angle_SnapsOnlyNearDirection()
    {
        var ctx = new SnapContext
        {
            Zoom = 1,
            Anchors = new[] { new Point(0, 0) },
            Directions = new[] { 0.0, Math.PI / 2 }
        };
        var near = SnapService.Snap(new Point(100, 3), ctx);
        Assert.Equal(SnapKind.Angle, near.Kind);
        Assert.Equal(100, near.Position.X, 6);
        Assert.Equal(0, near.Position.Y, 6);

        var far = SnapService.Snap(new Point(100, 30), ctx);
        Assert.NotEqual(SnapKind.Angle, far.Kind);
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

    [Fact]
    public void SnapRect_StickyByEitherEdge_PerAxis()
    {
        var ctx = new SnapContext { Zoom = 1, GridStep = 50 };
        // левый край у 200 (в пределах 4 px) — берём его; верх свободен
        var a = SnapService.SnapRect(new Point(202, 33.04), 120, 80, ctx);
        Assert.Equal(200, a.X);
        Assert.Equal(33.0, a.Y, 6);

        // левый край далеко, зато правый (x + 120) близко к 350
        var b = SnapService.SnapRect(new Point(231, 0), 120, 80, ctx);
        Assert.Equal(230, b.X, 6);
    }
}

public class AngleSnapTests
{
    [Fact]
    public void SnapFree_Horizontal_WithinRadius()
    {
        var p = AngleSnap.SnapFree(new Point(100, 3), new[] { new Point(0, 0) }, new[] { 0.0, Math.PI / 2 }, 5);
        Assert.NotNull(p);
        Assert.Equal(100, p!.Value.X, 6);
        Assert.Equal(0, p.Value.Y, 6);
    }

    [Fact]
    public void SnapFree_OutsideRadius_ReturnsNull()
    {
        var p = AngleSnap.SnapFree(new Point(100, 8), new[] { new Point(0, 0) }, new[] { 0.0, Math.PI / 2 }, 5);
        Assert.Null(p);
    }

    [Fact]
    public void SnapFree_TwoNeighbours_GivesIntersection()
    {
        var p = AngleSnap.SnapFree(new Point(101, 2),
            new[] { new Point(0, 0), new Point(100, 100) }, new[] { 0.0, Math.PI / 2 }, 5);
        Assert.NotNull(p);
        Assert.Equal(100, p!.Value.X, 6);
        Assert.Equal(0, p.Value.Y, 6);
    }

    [Fact]
    public void SnapFree_NeighbourTooClose_IsIgnored()
    {
        var p = AngleSnap.SnapFree(new Point(3, 1), new[] { new Point(0, 0) }, new[] { 0.0 }, 5);
        Assert.Null(p);
    }

    [Fact]
    public void SnapToSegment_VerticalLineThroughNeighbour()
    {
        // конец импоста на горизонтальной стороне: вертикаль через x = 50
        var p = AngleSnap.SnapToSegment(new Point(53, 0), new Point(0, 0), new Point(200, 0),
            new[] { new Point(50, 80) }, new[] { 0.0, Math.PI / 2 }, 5);
        Assert.NotNull(p);
        Assert.Equal(50, p!.Value.X, 6);
        Assert.Equal(0, p.Value.Y, 6);
    }

    [Fact]
    public void SnapToSegment_OutsideSegmentOrRadius_ReturnsNull()
    {
        var outside = AngleSnap.SnapToSegment(new Point(300, 0), new Point(0, 0), new Point(200, 0),
            new[] { new Point(250, 80) }, new[] { Math.PI / 2 }, 5);
        Assert.Null(outside);

        var far = AngleSnap.SnapToSegment(new Point(80, 0), new Point(0, 0), new Point(200, 0),
            new[] { new Point(50, 80) }, new[] { Math.PI / 2 }, 5);
        Assert.Null(far);
    }

    [Fact]
    public void DirectionOf_IsNormalizedToHalfTurn()
    {
        Assert.Equal(0, AngleSnap.DirectionOf(new Point(0, 0), new Point(10, 0))!.Value, 9);
        Assert.Equal(0, AngleSnap.DirectionOf(new Point(10, 0), new Point(0, 0))!.Value, 9);
        Assert.Equal(Math.PI / 2, AngleSnap.DirectionOf(new Point(0, 0), new Point(0, -5))!.Value, 9);
        Assert.Null(AngleSnap.DirectionOf(new Point(1, 1), new Point(1, 1)));
    }
}

public class GridIntersectionTests
{
    [Fact]
    public void Node_AttractsStrongerThanSingleLine()
    {
        var ctx = new SnapContext { Zoom = 1, GridStep = 50 };

        // 5.5 px от каждой линии: одиночные линии не держат (радиус 4), а узел (радиус 8, расстояние 7.8) держит
        var near = SnapService.Snap(new Point(105.5, 105.5), ctx);
        Assert.Equal(SnapKind.Grid, near.Kind);
        Assert.Equal(100, near.Position.X);
        Assert.Equal(100, near.Position.Y);

        // 9.9 px от узла: свободное движение
        var far = SnapService.Snap(new Point(107, 107), ctx);
        Assert.Equal(SnapKind.None, far.Kind);
        Assert.Equal(107, far.Position.X, 6);
    }

    [Fact]
    public void SnapAlongLine_HorizontalLineThroughNode_UsesStrongRadius()
    {
        // линия y = 100 проходит через узлы сетки; курсор в 7 px от узла (100, 100)
        var q = GridMath.SnapAlongLine(new Point(107, 100), new Point(0, 100), 1, 0, 50, 1, 4, 8);
        Assert.NotNull(q);
        Assert.Equal(100, q!.Value.X, 6);
        Assert.Equal(100, q.Value.Y, 6);
    }

    [Fact]
    public void SnapAlongLine_LineOffGrid_UsesWeakRadius()
    {
        // линия y = 120 не через узлы: пересечение с вертикалью x = 100 — слабое (4 px)
        var weakNear = GridMath.SnapAlongLine(new Point(103, 120), new Point(0, 120), 1, 0, 50, 1, 4, 8);
        Assert.NotNull(weakNear);
        Assert.Equal(100, weakNear!.Value.X, 6);
        Assert.Equal(120, weakNear.Value.Y, 6);

        var weakFar = GridMath.SnapAlongLine(new Point(106, 120), new Point(0, 120), 1, 0, 50, 1, 4, 8);
        Assert.Null(weakFar);
    }

    [Fact]
    public void SnapAlongLine_Diagonal_FindsNodeAndHorizontalCrossings()
    {
        double c = Math.Sqrt(0.5);
        // диагональ y = x проходит через узел (100, 100)
        var q = GridMath.SnapAlongLine(new Point(105, 105), new Point(0, 0), c, c, 50, 1, 4, 8);
        Assert.NotNull(q);
        Assert.Equal(100, q!.Value.X, 6);
        Assert.Equal(100, q.Value.Y, 6);
    }

    [Fact]
    public void SnapAlongLine_ZoomedOut_RadiusFollowsPixels()
    {
        // при Zoom 0.1 расстояние в 60 мм — это 6 px: узел держит (8 px)
        var q = GridMath.SnapAlongLine(new Point(160, 100), new Point(0, 100), 1, 0, 50, 0.1, 4, 8);
        Assert.NotNull(q);
        Assert.Equal(150, q!.Value.X, 6);
    }

    [Fact]
    public void AngleGuide_SlidingAlongHorizontal_SticksToGridCrossing()
    {
        var ctx = new SnapContext
        {
            Zoom = 1,
            GridStep = 50,
            Anchors = new[] { new Point(0, 100) },
            Directions = new[] { 0.0 }
        };
        // курсор рядом с горизонталью y = 100 и в 6 px от узла (150, 100)
        var r = SnapService.Snap(new Point(156, 102), ctx);
        Assert.Equal(SnapKind.Angle, r.Kind);
        Assert.Equal(150, r.Position.X, 6);
        Assert.Equal(100, r.Position.Y, 6);
    }

    [Fact]
    public void SnapRect_CornerNode_BeatsEdges()
    {
        var ctx = new SnapContext { Zoom = 1, GridStep = 50 };
        var r = SnapService.SnapRect(new Point(105.5, 105.5), 120, 80, ctx);
        Assert.Equal(100, r.X);
        Assert.Equal(100, r.Y);
    }
}