using BlueprintMaker.Domain.Models.Elements;

namespace BlueprintMaker.Core.Geometry.Tests;

public class ContourValidationTests
{
    private static ContourVertex V(double x, double y, double bulge = 0) => new(new Point(x, y), bulge);

    private static List<ContourVertex> Rect(double w = 100, double h = 60) =>
        new() { V(0, 0), V(w, 0), V(w, h), V(0, h) };

    [Fact]
    public void Rectangle_IsValid() =>
        Assert.True(ContourValidation.IsValid(Rect(), closed: true));

    [Fact]
    public void BowTie_IsNotSimple() =>
        Assert.False(ContourValidation.IsValid(new List<ContourVertex> { V(0, 0), V(100, 100), V(100, 0), V(0, 100) }, closed: true));

    [Fact]
    public void Trapezoid_IsValid() =>
        Assert.True(ContourValidation.IsValid(new List<ContourVertex> { V(20, 0), V(80, 0), V(100, 60), V(0, 60) }, closed: true));

    [Fact]
    public void ZeroLengthSegment_IsInvalid() =>
        Assert.False(ContourValidation.IsValid(new List<ContourVertex> { V(0, 0), V(0, 0), V(100, 0), V(100, 60) }, closed: true));

    [Fact]
    public void Circle_FromTwoSemicircles_IsValid() =>
        Assert.True(ContourValidation.IsValid(new List<ContourVertex> { V(0, 0, 1), V(100, 0, 1) }, closed: true));

    [Fact]
    public void Lens_FromOppositeArcs_IsValid() =>
        Assert.True(ContourValidation.IsValid(new List<ContourVertex> { V(0, 0, 0.5), V(100, 0, 0.5) }, closed: true));

    [Fact]
    public void ArcBulgingOutward_IsValid() =>
        Assert.True(ContourValidation.IsValid(new List<ContourVertex> { V(0, 0, 0.3), V(100, 0), V(100, 60), V(0, 60) }, closed: true));

    [Fact]
    public void ArcCrossingOppositeSide_IsNotSimple()
    {
        // прямоугольник высотой 40, полуокружность вниз с радиусом 50 пересекает нижнюю сторону
        var v = new List<ContourVertex> { V(0, 0, -1), V(100, 0), V(100, 40), V(0, 40) };
        Assert.False(ContourValidation.IsValid(v, closed: true));
    }

    [Fact]
    public void BulgeAboveLimit_IsInvalid() =>
        Assert.False(ContourValidation.IsValid(new List<ContourVertex> { V(0, 0, 1.5), V(100, 0), V(100, 60), V(0, 60) }, closed: true));

    [Fact]
    public void OpenPolyline_TwoPoints_IsValid_AndSelfCrossingIsNot()
    {
        Assert.True(ContourValidation.IsValid(new List<ContourVertex> { V(0, 0), V(100, 0) }, closed: false));
        var crossing = new List<ContourVertex> { V(0, 0), V(100, 100), V(100, 0), V(0, 100) };
        Assert.False(ContourValidation.IsValid(crossing, closed: false));
    }

    [Fact]
    public void Flatten_ArcApexMatchesBulge()
    {
        // дуга от (0,0) до (100,0) с Bulge 0.5: стрелка прогиба = b·c/2 = 25, при положительном Bulge вершина дуги выше (Y меньше)
        var pts = ContourValidation.Flatten(new List<ContourVertex> { V(0, 0, 0.5), V(100, 0) }, closed: false);
        Assert.Equal(-25.0, pts.Min(p => p.Y), 0);   // дуга разбита на отрезки: вершина не обязана попасть в выборку точно
    }
}

public class FrameEditingTests
{
    private static ContourVertex V(double x, double y, double bulge = 0) => new(new Point(x, y), bulge);

    [Fact]
    public void MoveNode_ToSelfIntersection_IsRejected_AndLeavesContourUntouched()
    {
        var frame = Frame.Create(Contour.CreateClosed(new List<ContourVertex> { V(0, 0), V(100, 0), V(100, 60), V(0, 60) }));
        var before = frame.GetContour().Vertices.Select(v => (v.Position.X, v.Position.Y, v.Bulge)).ToList();

        // правый верхний угол выше правого нижнего и левее: сторона (0,0)–(100,80) пересекает нижнюю (0,60)–(100,60)
        bool applied = frame.MoveNode(1, new Point(100, 80));

        Assert.False(applied);
        var after = frame.GetContour().Vertices.Select(v => (v.Position.X, v.Position.Y, v.Bulge)).ToList();
        Assert.Equal(before, after);
    }

    [Fact]
    public void MoveNode_ToValidPosition_IsApplied()
    {
        var frame = Frame.Create(Contour.CreateClosed(new List<ContourVertex> { V(0, 0), V(100, 0), V(100, 60), V(0, 60) }));
        Assert.True(frame.MoveNode(2, new Point(120, 70)));
        Assert.Equal(120, frame.GetContour().Vertices[2].Position.X, 6);
    }

    [Fact]
    public void SetSegmentArc_ThatCrossesOppositeSide_IsRejected()
    {
        var frame = Frame.Create(Contour.CreateClosed(new List<ContourVertex> { V(0, 0), V(100, 0), V(100, 40), V(0, 40) }));
        Assert.False(frame.SetSegmentArc(0, -1.0));
        Assert.Equal(0, frame.GetContour().Vertices[0].Bulge, 9);
    }

    [Fact]
    public void RebuildContour_KeepsArcShape_WhenOrientationIsReversed()
    {
        // порядок вершин против часовой (отрицательная площадь); дуга между (100,0) и (0,0) выпуклая вверх
        var ccw = Contour.CreateClosed(new List<ContourVertex>
        {
            V(0, 0), V(0, 60), V(100, 60), V(100, 0, -0.3)
        });
        var frame = Frame.Create(ccw);

        // правка без изменения положения заставляет пересобрать контур и привести ориентацию
        Assert.True(frame.MoveNode(1, new Point(0, 60)));

        var c = frame.GetContour();
        var pts = ContourValidation.Flatten(c.Vertices, c.IsClosed);
        // вершина дуги прогиба 0.3·100/2 = 15 над верхней стороной
        Assert.Equal(-15.0, pts.Min(p => p.Y), 0);
    }
}