using BlueprintMaker.Core.Geometry;
using BlueprintMaker.Domain.Models.Materialisation;

namespace BlueprintMaker.Domain.Models.Elements;

public class Frame : PhysicalElement
{
    public LightSpace InnerSpace { get; }
    public FrameAssembly Assembly { get; }

    internal Frame(Guid id, Contour contour)
        : base(id, localContour: contour, rule: null)
    {
        Assembly = new FrameAssembly();
        InnerSpace = new LightSpace(Guid.NewGuid(), this);
        AddChildInternal(InnerSpace);
    }

    protected Frame(Guid id, IDerivationRule rule)
        : base(id, localContour: null, rule: rule)
    {
        Assembly = new FrameAssembly();
        InnerSpace = new LightSpace(Guid.NewGuid(), this);
        AddChildInternal(InnerSpace);
    }

    protected override void OnMaterialized()
    {
        // При изменении ширины пересобираем доски
        Assembly.Rebuild(GetContour(), InnerSpace.GetContour(), Width);
    }

    public override IReadOnlyList<Contour> GetPhysicalGeometry()
    {
        if (Width > 0)
            return Assembly.Boards.Select(b => b.PhysicalContour).ToList();
        return base.GetPhysicalGeometry();
    }

    public void UpdateContour(Contour newContour)
    {
        UpdateLocalContour(newContour);
        Assembly.Rebuild(GetContour(), InnerSpace.GetContour(), Width);
    }



    public static Frame Create(Contour contour) => new Frame(Guid.NewGuid(), contour);

    /// <summary>
    /// Строит замкнутый контур из вершин. Контур приводится к положительной площади через
    /// EnsureClockwise, который при развороте порядка вершин правильно переносит Bulge
    /// (раньше здесь был голый Reverse(): кривизна оставалась у старых вершин, и дуги ломались).
    /// Контур здесь не записывается: это делает PhysicalElement.CommitVertices.
    /// </summary>
    protected override Contour RebuildContour(List<ContourVertex> vertices)
    {
        var ordered = ContourMath.CalculateSignedArea(vertices) < 0 ? EnsureClockwise(vertices) : vertices;
        return Contour.CreateClosed(ordered);
    }

    protected override void OnContourChanged()
    {
        if (Width > 0) Assembly.Rebuild(GetContour(), InnerSpace.GetContour(), Width);
    }

    /// <summary>
    /// Сдвигает все вершины контура на (dx, dy). Используется для перемещения рамы
    /// </summary>
    public void MoveBy(double dx, double dy)
    {
        var vertices = GetContour().Vertices.ToList();
        for (int i = 0; i < vertices.Count; i++)
        {
            var v = vertices[i];
            vertices[i] = new ContourVertex(
                new Point(v.Position.X + dx, v.Position.Y + dy),
                v.Bulge);
        }
        CommitVertices(vertices);
    }
}