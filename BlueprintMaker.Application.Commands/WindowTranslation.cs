using BlueprintMaker.Core.Geometry;
using BlueprintMaker.Domain.Models;
using BlueprintMaker.Domain.Models.Elements;

namespace BlueprintMaker.Application.Commands;

/// <summary>
/// Перемещение окна целиком.
/// </summary>
public static class WindowTranslation
{
    public static void MoveTree(Frame root, double dx, double dy)
    {
        if (Math.Abs(dx) < 1e-12 && Math.Abs(dy) < 1e-12) return;

        // Сама рама (если материализована, её доски пересобираются внутри MoveBy)
        root.MoveBy(dx, dy);

        var physical = Descendants(root).OfType<PhysicalElement>().ToList();

        // Элементы с абсолютным контуром сдвигаем на тот же вектор вместе с рамой
        foreach (var element in physical)
            if (element.Rule == null)
                Translate(element, dx, dy);

        // Доски материализованных потомков пересобираем по новому контуру
        foreach (var element in physical)
            if (element.Width > 0)
                element.Materialize(element.Width);
    }

    private static void Translate(PhysicalElement element, double dx, double dy)
    {
        int count = element.GetContour().Vertices.Count;
        for (int i = 0; i < count; i++)
        {
            var p = element.GetContour().Vertices[i].Position;
            element.MoveNode(i, new Point(p.X + dx, p.Y + dy), validate: false);   // параллельный перенос форму не портит
        }
    }

    private static IEnumerable<WindowNodeBase> Descendants(WindowNodeBase node)
    {
        foreach (var child in node.Children)
        {
            if (child is not WindowNodeBase c) continue;
            yield return c;
            foreach (var d in Descendants(c))
                yield return d;
        }
    }
}