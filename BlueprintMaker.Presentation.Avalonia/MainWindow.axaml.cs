using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using BlueprintMaker.Application.Commands;
using BlueprintMaker.Core.Geometry;
using BlueprintMaker.Domain.Models.Elements;
using BlueprintMaker.Domain.Models.Rules;
using BlueprintMaker.Presentation.Avalonia.Helpers;
using BlueprintMaker.Presentation.Avalonia.ViewModels;
using BlueprintMaker.Presentation.Avalonia.Viewport;
using BlueprintMaker.Presentation.Avalonia.Views;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using AvaloniaPoint = global::Avalonia.Point;
using CorePoint = BlueprintMaker.Core.Geometry.Point;


namespace BlueprintMaker.Presentation.Avalonia;

public partial class MainWindow : Window
{
    private const double ZoomStepPerNotch = 1.1;

    private Impost? _draggingImpost;
    private NodeViewModel? _draggingNode;
    private double _dragStartRelativePos;
    private Frame? _draggingFrame;           // перетаскиваемое окно (Ctrl + перетаскивание по окну)
    private FrameViewModel? _draggingFrameVm;
    private CorePoint _frameGrabOffset;      // смещение курсора от левого верхнего угла габарита при захвате
    private CorePoint _dragStartFrameMin;
    private bool _panning;
    private AvaloniaPoint _panStartPos;      // экранные координаты (px) относительно CanvasHost

    private readonly ViewTransform _view;
    private readonly MatrixTransform _worldMatrix = new();

    private bool _closeConfirmed;

    private MainViewModel? Vm => DataContext as MainViewModel;

    public MainWindow()
    {
        InitializeComponent();
        var mvm = new MainViewModel();
        DataContext = mvm;
        _view = mvm.View;
        RegisterDialogs();

        // Весь слой модели получает одну матрицу вида: экран = мир · Zoom + Pan
        DrawingCanvas.RenderTransformOrigin = RelativePoint.TopLeft;
        DrawingCanvas.RenderTransform = _worldMatrix;
        _view.Changed += ApplyViewMatrix;
        ApplyViewMatrix();

        this.PointerMoved += MainWindow_PointerMoved;
        this.PointerReleased += MainWindow_PointerReleased;

        CanvasHost.SizeChanged += (_, e) => mvm.UpdateViewportSize(e.NewSize.Width, e.NewSize.Height);
        CanvasHost.PointerWheelChanged += Canvas_PointerWheelChanged;
        CanvasHost.PointerPressed += Canvas_PointerPressed;
        // Ctrl+нажатие на окно перехватываем раньше элементов (туннелирование), чтобы тащить окно целиком
        CanvasHost.AddHandler(PointerPressedEvent, CanvasHost_PreviewPointerPressed, RoutingStrategies.Tunnel);

        Closing += OnWindowClosing;
        Opened += async (_, _) =>
        {
            if (DataContext is MainViewModel vm) await vm.TryRecoverAutosaveAsync();
        };
    }

    private void ApplyViewMatrix() =>
        _worldMatrix.Matrix = new Matrix(_view.Zoom, 0, 0, _view.Zoom, _view.PanX, _view.PanY);

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeConfirmed || DataContext is not MainViewModel vm) return;

        if (!vm.HasUnsavedChanges)
        {
            vm.DeleteAutosave();
            return;
        }

        e.Cancel = true;   // решение примем после ответа пользователя
        if (await vm.ConfirmCanDiscardAsync())
        {
            vm.DeleteAutosave();
            _closeConfirmed = true;
            Close();
        }
    }

    // Координаты

    /// <summary>Позиция указателя в пикселях экрана относительно области просмотра.</summary>
    private CorePoint ScreenPoint(PointerEventArgs e)
    {
        var p = e.GetPosition(CanvasHost);
        return new CorePoint(p.X, p.Y);
    }

    /// <summary>Позиция указателя в мировых координатах (мм), без округления.</summary>
    private CorePoint PointerToWorld(PointerEventArgs e) => _view.ScreenToWorld(ScreenPoint(e));

    /// <summary>
    /// Контекст привязки на текущее движение. Шаг сетки тот же, что рисует GridControl;
    /// к сетке привязываем, только пока она видна. Alt отключает притяжение.
    /// </summary>
    private SnapContext BuildSnapContext(PointerEventArgs e, IReadOnlyList<CorePoint>? points = null,
        IReadOnlyList<double>? directions = null)
    {
        var s = AppSettings.Instance;
        double step = s.IsGridVisible && s.GridSize > 0
            ? GridMath.Choose(_view.Zoom, (double)s.GridSize).Minor
            : 0;

        return new SnapContext
        {
            Zoom = _view.Zoom,
            GridStep = step,
            Enabled = !e.KeyModifiers.HasFlag(KeyModifiers.Alt),
            Points = points,
            Directions = directions
        };
    }

    /// <summary>Точки других узлов рамы, к которым можно притянуться (без перетаскиваемого и без контрольных точек дуг).</summary>
    private IReadOnlyList<CorePoint> CollectSnapPoints(NodeViewModel dragged)
    {
        var frame = Vm?.SelectedFrame;
        if (frame == null) return Array.Empty<CorePoint>();

        // после Refresh узлы пересоздаются, поэтому перетаскиваемый узел опознаём по (элемент, индекс, тип)
        return frame.Nodes
            .Where(n => n.NodeType != NodeType.ArcControl
                        && !(ReferenceEquals(n.Element, dragged.Element) && n.Index == dragged.Index && n.NodeType == dragged.NodeType))
            .Select(n => new CorePoint(n.X, n.Y))
            .ToList();
    }

    /// <summary>
    /// Направления прямых сегментов рамы и импостов (кроме примыкающих к двигаемой вершине)
    /// плюс горизонталь и вертикаль. К ним двигаемая линия притягивается вблизи.
    /// </summary>
    private IReadOnlyList<double> CollectDirections(NodeViewModel dragged)
    {
        var result = new List<double> { 0.0, Math.PI / 2 };
        var frame = Vm?.SelectedFrame;
        if (frame == null) return result;

        var adjacent = dragged.GetAdjacentSegmentIndices();
        var seen = new HashSet<long> { 0, (long)Math.Round((Math.PI / 2) * 1e6) };

        void Add(object source, int segmentIndex, ContourVertex from, ContourVertex to)
        {
            if (Math.Abs(from.Bulge) >= GeometryConstants.Tolerance) return;           // дуги не учитываем
            if (ReferenceEquals(source, dragged.Element) && adjacent.Contains(segmentIndex)) return;
            var angle = AngleSnap.DirectionOf(from.Position, to.Position);
            if (angle != null && seen.Add((long)Math.Round(angle.Value * 1e6))) result.Add(angle.Value);
        }

        foreach (var line in frame.Lines)
            Add(line.SourceElement, line.SegmentIndex, line.From, line.To);
        foreach (var imp in frame.Imposts)
            foreach (var seg in imp.Segments)
                Add(seg.SourceImpost, seg.SegmentIndex, seg.From, seg.To);

        return result;
    }

    private static bool IsMiddleButton(PointerPressedEventArgs e) =>
        e.GetCurrentPoint(null).Properties.IsMiddleButtonPressed;

    // Масштаб и сдвиг

    private void Canvas_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        _view.ZoomAt(ScreenPoint(e), Math.Pow(ZoomStepPerNotch, e.Delta.Y));
        e.Handled = true;
    }

    private void Canvas_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // сдвиг вида: средняя кнопка или Ctrl+перетаскивание
        if (IsMiddleButton(e) || e.KeyModifiers == KeyModifiers.Control)
        {
            _panning = true;
            _panStartPos = e.GetPosition(CanvasHost);
            e.Handled = true;
            return;
        }

        if (!e.Handled) Vm?.Unselect();
    }

    // Нажатия на элементы

    private void ElementPath_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsMiddleButton(e)) return;   // средняя кнопка — сдвиг вида, поднимется к CanvasHost

        if (sender is Control ctrl && ctrl.DataContext is SelectableElement el)
        {
            var mvm = Vm;
            if (mvm != null)
            {
                // точка «разбить в месте клика»: на сегменте, с привязкой вдоль него к сетке
                var world = PointerToWorld(e);
                var ctx = BuildSnapContext(e);
                if (el is WireframeLine line)
                    mvm.LastClickPoint = SegmentSnap.Snap(line.From.Position, line.To.Position, line.From.Bulge, world, ctx);
                else if (el is ImpostSegment seg)
                    mvm.LastClickPoint = SegmentSnap.Snap(seg.From.Position, seg.To.Position, seg.From.Bulge, world, ctx);
            }

            if (el is ImpostSegment impSeg)
            {
                _draggingImpost = impSeg.SourceImpost as Impost;
                if (_draggingImpost?.Rule is ImpostPlacementRule r)
                    _dragStartRelativePos = r.RelativePosition;
            }

            el.SelectCommand?.Execute(el).Subscribe(_ => { }, ex => Console.WriteLine(ex.Message));

            e.Handled = true;
        }
    }

    private void Node_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsMiddleButton(e)) return;

        if (sender is Control ctrl && ctrl.DataContext is NodeViewModel nodeVM)
        {
            _draggingNode = nodeVM;
            nodeVM.BeginDrag();

            nodeVM.SelectCommand?.Execute(nodeVM).Subscribe(_ => { });

            e.Handled = true;
        }
    }

    /// <summary>
    /// Ctrl + левая кнопка по любому элементу окна (скелет, доски, свет, импосты, створки, доборы)
    /// начинает перемещение всего окна, материализовано оно или нет.
    /// Ctrl по пустому месту сюда не попадает и сдвигает вид (см. Canvas_PointerPressed).
    /// </summary>
    private void CanvasHost_PreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Control) return;
        if (!e.GetCurrentPoint(CanvasHost).Properties.IsLeftButtonPressed) return;
        if (e.Source is not Visual source) return;

        FrameViewModel? frameVm = null;
        foreach (var v in source.GetSelfAndVisualAncestors())
        {
            if (v is StyledElement se && se.DataContext is FrameViewModel f) { frameVm = f; break; }
        }
        if (frameVm == null) return;

        _draggingFrameVm = frameVm;
        _draggingFrame = frameVm.Frame;

        var bounds = _draggingFrame.GetContour().BoundingBox;
        _dragStartFrameMin = new CorePoint(bounds.MinX, bounds.MinY);

        var world = PointerToWorld(e);
        _frameGrabOffset = new CorePoint(world.X - bounds.MinX, world.Y - bounds.MinY);

        CanvasHost.Cursor = new Cursor(StandardCursorType.SizeAll);
        e.Handled = true;
    }

    // Перетаскивание

    private void MainWindow_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_panning)
        {
            var pos = e.GetPosition(CanvasHost);
            _view.PanBy(pos.X - _panStartPos.X, pos.Y - _panStartPos.Y);
            _panStartPos = pos;
            return;
        }

        var mvm = Vm;

        if (_draggingFrame != null)
        {
            var frame = _draggingFrame;
            var world = PointerToWorld(e);
            var wanted = new CorePoint(world.X - _frameGrabOffset.X, world.Y - _frameGrabOffset.Y);

            var b = frame.GetContour().BoundingBox;
            var target = SnapService.SnapRect(wanted, b.Width, b.Height, BuildSnapContext(e));

            double dx = target.X - b.MinX, dy = target.Y - b.MinY;
            if (Math.Abs(dx) > 1e-9 || Math.Abs(dy) > 1e-9)
            {
                frame.MoveBy(dx, dy);
                _draggingFrameVm?.Refresh();
            }
            return;
        }

        if (_draggingImpost != null)
        {
            var impost = _draggingImpost;
            var parent = impost.Parent;

            if (parent != null && impost.Rule is ImpostPlacementRule r)
            {
                // привязка по абсолютной координате, затем пересчёт в относительную позицию
                var world = SnapService.Snap(PointerToWorld(e), BuildSnapContext(e)).Position;
                var bounds = parent.GetContour().BoundingBox;

                double relativePos = r.Orientation == AxisOrientation.Vertical
                    ? (bounds.Width > 0 ? (world.X - bounds.MinX) / bounds.Width : 0.5)
                    : (bounds.Height > 0 ? (world.Y - bounds.MinY) / bounds.Height : 0.5);

                impost.UpdatePosition(relativePos);
                mvm?.SelectedFrame?.Refresh();
            }
        }

        if (_draggingNode != null)
        {
            var dragged = _draggingNode;
            dragged.DragTo(PointerToWorld(e), BuildSnapContext(e, CollectSnapPoints(dragged), CollectDirections(dragged)));
            mvm?.SelectedFrame?.Refresh();
        }
    }

    private void MainWindow_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _panning = false;

        if (_draggingFrame != null)
        {
            var finalBounds = _draggingFrame.GetContour().BoundingBox;
            var totalDx = finalBounds.MinX - _dragStartFrameMin.X;
            var totalDy = finalBounds.MinY - _dragStartFrameMin.Y;

            if (Math.Abs(totalDx) > 1e-9 || Math.Abs(totalDy) > 1e-9)
            {
                var cmd = new MoveFrameCommand(_draggingFrame, totalDx, totalDy);
                Vm?.RecordCommand(cmd);   // окно уже перемещено интерактивно
            }
            _draggingFrameVm?.Refresh();

            _draggingFrame = null;
            _draggingFrameVm = null;
            CanvasHost.ClearValue(CursorProperty);
        }

        if (_draggingImpost != null)
        {
            if (_draggingImpost.Rule is ImpostPlacementRule r)
            {
                var cmd = new UpdateImpostPositionCommand(
                    _draggingImpost, _dragStartRelativePos, r.RelativePosition);
                if (DataContext is MainViewModel mvm)
                {
                    mvm.ExecuteCommand(cmd);
                    mvm.SelectedFrame?.Refresh();
                }
            }
            _draggingImpost = null;
        }

        if (_draggingNode != null)
        {
            var cmd = _draggingNode.EndDrag();
            _draggingNode = null;

            if (cmd != null && DataContext is MainViewModel mvm2)
            {
                mvm2.ExecuteCommand(cmd);
                mvm2.SelectedFrame?.Refresh();
            }
        }
    }

    /// <summary>Масштаб 100% вокруг центра области просмотра.</summary>
    private void ResetZoom_Click(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        var center = new CorePoint(_view.ViewportWidth / 2, _view.ViewportHeight / 2);
        _view.ZoomAt(center, 1.0 / _view.Zoom);
    }

    private void RegisterDialogs()
    {
        if (DataContext is not MainViewModel vm) return;

        vm.AskJambWidth.RegisterHandler(async ctx =>
        {
            var dialog = new JambWidthDialog(ctx.Input);
            var result = await dialog.ShowDialog<double?>(this);
            ctx.SetOutput(result);
        });

        vm.AskNewWindow.RegisterHandler(async ctx =>
        {
            var dialog = new NewWindowDialog();
            var result = await dialog.ShowDialog<Contour?>(this);
            ctx.SetOutput(result);
        });

        var fileType = new FilePickerFileType("Окно BlueprintMaker") { Patterns = new[] { "*.bpmaker" } };

        vm.AskUnsaved.RegisterHandler(async ctx =>
        {
            var d = new ChoiceDialog(ctx.Input, "Сохранить", "Не сохранять", "Отмена");
            ctx.SetOutput(await d.ShowDialog<ChoiceResult>(this));
        });

        vm.AskRecover.RegisterHandler(async ctx =>
        {
            var d = new ChoiceDialog(ctx.Input, "Восстановить", "Удалить", "Позже");
            ctx.SetOutput(await d.ShowDialog<ChoiceResult>(this));
        });

        vm.AskOpenPath.RegisterHandler(async ctx =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Открыть окно",
                AllowMultiple = false,
                FileTypeFilter = new[] { fileType }
            });
            ctx.SetOutput(files.Count > 0 ? files[0].TryGetLocalPath() : null);
        });

        vm.AskSavePath.RegisterHandler(async ctx =>
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить окно",
                SuggestedFileName = ctx.Input,
                DefaultExtension = "bpmaker",
                FileTypeChoices = new[] { fileType },
                ShowOverwritePrompt = true
            });
            ctx.SetOutput(file?.TryGetLocalPath());
        });

        vm.AskMaterialize.RegisterHandler(async ctx =>
        {
            var dialog = new MaterializeDialog(ctx.Input);
            ctx.SetOutput(await dialog.ShowDialog<MaterializeOptions?>(this));
        });

        vm.ShowMessage.RegisterHandler(async ctx =>
        {
            var d = new ChoiceDialog(ctx.Input, "OK", "", "");
            await d.ShowDialog<ChoiceResult>(this);
            ctx.SetOutput(Unit.Default);
        });
    }
}