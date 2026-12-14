namespace BlueprintMaker.Presentation.Avalonia.Viewport;

public static class WorldLayer
{
    /// <summary>Куда ставится левый верхний угол нового окна, мм. Запас до нуля слева и сверху: 20 м.</summary>
    public static readonly double Origin = 20000;

    /// <summary>Наименьшая допустимая координата при перетаскивании, мм.</summary>
    public static readonly double MinCoordinate = 0;

    /// <summary>Размер слоя модели по каждой оси, мм: от нуля вправо и вниз.</summary>
    public static readonly double Size = 100000;
}