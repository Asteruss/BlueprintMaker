using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace BlueprintMaker.Presentation.Avalonia;

/// <summary>
/// Глобальные настройки приложения. Singleton — доступ через AppSettings.Instance
/// </summary>
public partial class AppSettings : ReactiveObject
{
    public static AppSettings Instance { get; } = new();

    private AppSettings() { }

    [Reactive] private bool _isNodeVisible = true;
    [Reactive] private bool _isGridVisible = false;
    [Reactive] private decimal _gridSize = 50;
    [Reactive] private bool _isDimensionsVisible = false;
}
