using System;

namespace BlueprintMaker.Presentation.Avalonia.Viewport;

public readonly record struct GridSteps(double Minor, double Major)
{
    /// <summary>Сколько мелких ячеек в основной.</summary>
    public int MajorEvery => Minor > 0 ? (int)Math.Round(Major / Minor) : 1;
}