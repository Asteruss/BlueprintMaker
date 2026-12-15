using BlueprintMaker.Domain.Models.Elements;

namespace BlueprintMaker.Application.Commands;

/// <summary>
/// Перемещение окна целиком (рама и всё дерево элементов). Записывается в историю уже после
/// интерактивного перетаскивания, поэтому Execute вызывается только при Redo
/// </summary>
public sealed class MoveWindowCommand : IUndoableCommand
{
    private readonly Frame _root;
    private readonly double _dx;
    private readonly double _dy;

    public MoveWindowCommand(Frame root, double dx, double dy)
    {
        _root = root;
        _dx = dx;
        _dy = dy;
    }

    public void Execute() => WindowTranslation.MoveTree(_root, _dx, _dy);

    public void Undo() => WindowTranslation.MoveTree(_root, -_dx, -_dy);
}