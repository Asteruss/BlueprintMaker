namespace BlueprintMaker.Presentation.Avalonia.Viewport;

/// <summary>Прямоугольник в мировых координатах (мм).</summary>
public readonly record struct WorldRect(double MinX, double MinY, double MaxX, double MaxY)
{
    public double Width => MaxX - MinX;
    public double Height => MaxY - MinY;
}