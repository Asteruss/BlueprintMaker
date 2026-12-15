using Avalonia.Media;
using BlueprintMaker.Application;
using BlueprintMaker.Application.Commands;
using BlueprintMaker.Core.Geometry;
using BlueprintMaker.Domain.Models;
using BlueprintMaker.Presentation.Avalonia.Viewport;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using System;
using System.Collections.Generic;
using System.Reactive;

namespace BlueprintMaker.Presentation.Avalonia.ViewModels;

public partial class NodeViewModel : SelectableElement
{
    public PhysicalElement Element { get; }
    public int Index { get; }
    /// <summary>Для ArcControl — индекс сегмента, к которому относится контрольная точка дуги.</summary>
    public int SegmentIndex { get; }
    public NodeType NodeType { get; }

    [Reactive] private double _x;
    [Reactive] private double _y;

    // Запоминается в BeginDrag — старая позиция/кривизна для Undo-команды в EndDrag
    private Point _dragStartPos;
    private double _dragStartBulge;
    private bool _isDragging;
    private IDerivationRule? _dragStartRule;

    public NodeViewModel(PhysicalElement element, int index, Point pos, ReactiveCommand<SelectableElement, Unit> selectCmd, NodeType type) : base(selectCmd)
    {
        Element = element;
        Index = index;
        SegmentIndex = index;
        NodeType = type;
        _x = pos.X;
        _y = pos.Y;
        DisplayName = $"Узел ({type})";
    }

    public IBrush FillColor => IsSelected ? Brushes.Blue :
        NodeType == NodeType.FrameCorner ? Brushes.Yellow :
        NodeType == NodeType.ImpostEnd ? Brushes.Orange :
        NodeType == NodeType.ArcControl ? Brushes.Green :
        Brushes.Red; // ImpostSplit

    /// <summary>
    /// Вызывается в начале drag (PointerPressed). Запоминает начальную позицию узла
    /// и (для ArcControl) начальный Bulge сегмента — для создания Undo-команды в EndDrag.
    /// </summary>

    public void BeginDrag()
    {
        _isDragging = true;
        _dragStartPos = new Point(X, Y);

        // Сохранить Rule ДО DragTo — DragTo вызывает MoveNode → FreezeGeometry → Rule = null
        _dragStartRule = Element.Rule;

        if (NodeType == NodeType.ArcControl)
        {
            var contour = Element.GetContour();
            _dragStartBulge = (SegmentIndex >= 0 && SegmentIndex < contour.Vertices.Count)
                ? contour.Vertices[SegmentIndex].Bulge : 0;
        }
    }

    /// <summary>Допуск (px) на расстояние от курсора до границы родителя для ImpostEnd.</summary>
    private const double BoundaryGatePx = 20.0;

    /// <summary>
    /// Соседние вершины контура: от них строятся направления для привязки «параллельно/перпендикулярно».
    /// У замкнутого контура два соседа, у открытого на конце один.
    /// </summary>
    public IReadOnlyList<Point> GetNeighborAnchors()
    {
        var c = Element.GetContour();
        var v = c.Vertices;
        int n = v.Count;
        var list = new List<Point>(2);
        if (Index < 0 || Index >= n) return list;

        if (c.IsClosed)
        {
            if (n >= 3)
            {
                list.Add(v[(Index - 1 + n) % n].Position);
                list.Add(v[(Index + 1) % n].Position);
            }
        }
        else
        {
            if (Index > 0) list.Add(v[Index - 1].Position);
            if (Index < n - 1) list.Add(v[Index + 1].Position);
        }
        return list;
    }

    /// <summary>Индексы сегментов, примыкающих к вершине: их направление при перетаскивании не учитывается.</summary>
    public HashSet<int> GetAdjacentSegmentIndices()
    {
        var c = Element.GetContour();
        int n = c.Vertices.Count;
        var set = new HashSet<int>();
        if (n == 0) return set;

        if (c.IsClosed)
        {
            set.Add(Index);
            set.Add((Index - 1 + n) % n);
        }
        else
        {
            if (Index < n - 1) set.Add(Index);
            if (Index > 0) set.Add(Index - 1);
        }
        return set;
    }

    /// <summary>
    /// Двигает узел и обновляет элемент напрямую (без истории — для интерактива во время drag).
    /// rawPos — точка курсора в мире без округления. Движение свободное; притяжение (к соседним
    /// точкам, к направлениям параллельных/перпендикулярных линий, к линиям сетки) срабатывает
    /// только вблизи, радиусы заданы в пикселях экрана и берутся из ctx.
    /// </summary>
    public void DragTo(Point rawPos, SnapContext ctx)
    {
        switch (NodeType)
        {
            case NodeType.FrameCorner:
            case NodeType.ImpostSplit:
                {
                    var p = ClampToSheet(SnapService.Snap(rawPos, ctx with { Anchors = GetNeighborAnchors() }).Position);
                    if (!Element.MoveNode(Index, p)) return;     // недопустимая форма: узел остаётся на последнем допустимом месте
                    X = p.X; Y = p.Y;
                    break;
                }

            case NodeType.ArcControl:
                {
                    // контрольная точка дуги — только к сетке
                    var p = ClampToSheet(SnapService.Snap(rawPos, ctx with { Points = null, Anchors = null }).Position);
                    if (!Element.SetSegmentArcByControlPoint(SegmentIndex, p)) return;
                    X = p.X; Y = p.Y;
                    break;
                }

            case NodeType.ImpostEnd:
                {
                    var p = SnapToParentBoundary(rawPos, ctx);
                    if (p == null) return;          // далеко от границы: ни модель, ни узел не двигаем
                    if (!Element.MoveNode(Index, p.Value)) return;
                    X = p.Value.X; Y = p.Value.Y;
                    break;
                }
        }
    }

    /// <summary>Не пускает точку за левый и верхний край листа (там слой модели не рисуется).</summary>
    private static Point ClampToSheet(Point p) =>
        new(Math.Max(p.X, WorldLayer.MinCoordinate), Math.Max(p.Y, WorldLayer.MinCoordinate));

    /// <summary>Точка на границе родителя: ближайшая к курсору, с прилипанием к направлениям и к сетке вдоль границы.</summary>
    private Point? SnapToParentBoundary(Point raw, SnapContext ctx)
    {
        var parent = Element.Parent;
        if (parent == null) return null;

        var boundary = parent.GetContour();
        int n = boundary.Vertices.Count;
        if (n < 2) return null;

        int best = -1;
        double bestDist = double.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var from = boundary.Vertices[i];
            var to = boundary.Vertices[(i + 1) % n];
            var proj = SegmentProjection.Project(from.Position, to.Position, from.Bulge, raw);
            if (proj.Distance < bestDist) { bestDist = proj.Distance; best = i; }
        }

        double zoom = ctx.Zoom > 0 ? ctx.Zoom : 1.0;
        if (best < 0 || bestDist * zoom > BoundaryGatePx) return null;

        var f = boundary.Vertices[best];
        var t = boundary.Vertices[(best + 1) % n];

        // направление: импост параллелен/перпендикулярен другим линиям (только для прямых сторон)
        if (ctx.Enabled && ctx.Directions is { Count: > 0 } && Math.Abs(f.Bulge) < GeometryConstants.Tolerance)
        {
            var onSegment = SegmentProjection.Project(f.Position, t.Position, f.Bulge, raw).ClosestPoint;
            var aligned = AngleSnap.SnapToSegment(onSegment, f.Position, t.Position,
                GetNeighborAnchors(), ctx.Directions, ctx.AngleRadiusPx / zoom);
            if (aligned != null) return aligned;
        }

        return SegmentSnap.Snap(f.Position, t.Position, f.Bulge, raw, ctx);
    }

    /// <summary>
    /// Вызывается в конце drag (PointerReleased). Создаёт Undo-команду с
    /// начальной позицией/кривизной (от BeginDrag) и финальной позицией.
    /// Возвращает null, если drag не был начат
    /// </summary>
    public IUndoableCommand? EndDrag()
    {
        if (!_isDragging) return null;
        _isDragging = false;

        var finalPos = new Point(X, Y);

        switch (NodeType)
        {
            case NodeType.FrameCorner:
            case NodeType.ImpostEnd:
            case NodeType.ImpostSplit:
                return new MoveNodeCommand(Element, Index, _dragStartPos, finalPos, _dragStartRule);

            case NodeType.ArcControl:
                return new MoveArcControlPointCommand(Element, SegmentIndex, _dragStartBulge, finalPos);

            default:
                return null;
        }
    }

    protected override void OnSelectedChanged()
    {
        base.OnSelectedChanged();
        this.RaisePropertyChanged(nameof(FillColor));
    }
}