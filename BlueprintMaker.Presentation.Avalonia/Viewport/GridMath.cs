using System;
using System.Collections.Generic;
namespace BlueprintMaker.Presentation.Avalonia.Viewport;

/// <summary>Расчёт шага сетки и округления. Чистые функции, без Avalonia.</summary>
public static class GridMath
{
    /// <summary>
    /// Выбирает шаг так, чтобы мелкие линии были не реже minPx на экране.
    /// Шаг = baseStep · {1,2,5}·10^k (k ≥ 0), то есть никогда не мельче baseStep
    /// и всегда кратен ему. Основной шаг — ближайший из той же последовательности,
    /// кратный мелкому и не меньше чем в 4 раза крупнее.
    /// </summary>
    public static GridSteps Choose(double zoom, double baseStep, double minPx = 10)
    {
        if (!(baseStep > 0)) baseStep = 1;
        if (!(zoom > 0)) zoom = 1;

        long minor = 1;
        foreach (long m in Multipliers())
        {
            minor = m;
            if (baseStep * m * zoom >= minPx) break;
        }

        long major = minor * 5;
        foreach (long m in Multipliers())
        {
            if (m >= minor * 4 && m % minor == 0) { major = m; break; }
        }

        return new GridSteps(baseStep * minor, baseStep * major);
    }

    // 1, 2, 5, 10, 20, 50, 100 ... (до 5·10^9)
    private static IEnumerable<long> Multipliers()
    {
        for (long decade = 1; decade <= 1_000_000_000L; decade *= 10)
        {
            yield return decade;
            yield return decade * 2;
            yield return decade * 5;
        }
    }

    /// <summary>Индексы линий сетки, попадающих в [min, max]: x = i · step.</summary>
    public static (long First, long Last) LineIndices(double min, double max, double step)
    {
        if (!(step > 0) || max < min) return (0, -1);
        return ((long)Math.Ceiling(min / step - 1e-9), (long)Math.Floor(max / step + 1e-9));
    }

    /// <summary>Ближайший узел сетки. Убирает -0 и накопленный шум double.</summary>
    public static double RoundToStep(double value, double step)
    {
        if (!(step > 0)) return value;
        double r = Math.Round(value / step, MidpointRounding.AwayFromZero) * step;
        return Math.Round(r, 6) + 0.0;
    }
}
