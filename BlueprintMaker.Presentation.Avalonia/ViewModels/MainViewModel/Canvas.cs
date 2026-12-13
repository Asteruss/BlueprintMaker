using Avalonia.Media;
using BlueprintMaker.Presentation.Avalonia.Viewport;
using ReactiveUI;
using System;
using System.Reactive;

namespace BlueprintMaker.Presentation.Avalonia.ViewModels;

public partial class MainViewModel
{
    /// <summary>Единственный источник правды о виде: Zoom, Pan, размер области просмотра.</summary>
    public ViewTransform View { get; } = new();

    /// <summary>Масштаб для подписи в интерфейсе (1.0 = 100%).</summary>
    public double ZoomPercent => View.Zoom;

    public ReactiveCommand<Unit, Unit> FitViewCommand { get; private set; } = null!;

    // Вписывание отложено, если размер области просмотра ещё неизвестен (до первого SizeChanged)
    private bool _pendingFit = true;

    private void InitViewport()
    {
        View.Changed += () => this.RaisePropertyChanged(nameof(ZoomPercent));
        FitViewCommand = ReactiveCommand.Create(FitView);
    }

    /// <summary>Вызывается из code-behind при изменении размера области просмотра.</summary>
    public void UpdateViewportSize(double width, double height)
    {
        View.SetViewportSize(width, height);
        if (_pendingFit) FitView();
    }

    /// <summary>
    /// Вписывает окно в видимую область. Модель не двигается: меняется только вид.
    /// Если окна нет — начало координат ставится в центр области просмотра.
    /// </summary>
    public void FitView()
    {
        if (View.ViewportWidth <= 0 || View.ViewportHeight <= 0) { _pendingFit = true; return; }
        _pendingFit = false;

        if (_document.Root == null)
        {
            View.Set(1.0, View.ViewportWidth / 2, View.ViewportHeight / 2);
            return;
        }

        var b = _document.Root.GetContour().BoundingBox;
        View.FitTo(new WorldRect(b.MinX, b.MinY, b.MaxX, b.MaxY), 60);
    }
}