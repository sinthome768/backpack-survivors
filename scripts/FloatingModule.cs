using System;
using Godot;

// The grid owns the module throughout the drag. This overlay carries its real footprint.
public partial class FloatingModule : Control
{
    [Export] public PackedScene SlotScene { get; set; } = null!;
    internal event Action? Settled;
    internal PlacedModule? Item { get; private set; }
    internal Vector2 GrabFraction { get; private set; }
    internal bool Following { get; private set; }

    private Control _piece = null!, _shadows = null!;
    private ColorRect _shadowTile = null!;
    private Vector2 _cellSize, _grip, _pointer, _landing, _landingScale;
    private Tween? _motion;

    public override void _Ready()
    {
        _piece = GetNode<Control>("Piece");
        _shadows = GetNode<Control>("Shadows");
        _shadowTile = _shadows.GetNode<ColorRect>("Tile");
        SetProcessInput(false);
    }

    internal void Lift(ModuleSlot source, PlacedModule item, Vector2 position)
    {
        if (Item != null) Finish();
        Item = item;
        Following = true;
        GrabFraction = position / source.Size;
        _cellSize = source.Size;
        _grip = ((Vector2)(source.Cell - item.Origin) + GrabFraction) * _cellSize;
        _piece.PivotOffset = _grip;
        _piece.Scale = Vector2.One;
        _shadows.Modulate = Colors.White;
        foreach (var cell in item.Cells)
        {
            var offset = (Vector2)(cell - item.Origin) * _cellSize;
            var shadow = (ColorRect)_shadowTile.Duplicate();
            _shadows.AddChild(shadow);
            shadow.Position = offset;
            shadow.Size = _cellSize;
            shadow.Show();

            var tile = SlotScene.Instantiate<ModuleSlot>();
            tile.MouseFilter = MouseFilterEnum.Ignore;
            tile.Cell = cell;
            _piece.AddChild(tile);
            tile.Size = _cellSize;
            tile.Position = offset;
            tile.ShowModule(item, "", "");
            tile.ShowEquipmentHover(true);
        }
        SetLanding(source, item.Origin);
        _pointer = _landing + _grip * _landingScale;
        MatchCellSize(source);
        Show();
        SetProcessInput(true);
        _motion = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _motion.TweenProperty(_piece, "scale", Vector2.One * 1.045f, 0.08);
    }

    public override void _Input(InputEvent input)
    {
        if (!Following || input is not InputEventMouse mouse) return;
        _pointer = GetParent<Control>().GetGlobalTransformWithCanvas().AffineInverse() * mouse.Position;
        Position = _pointer - _grip * Scale;
    }

    internal Vector2 PointerIn(ModuleSlot target) =>
        target.GetGlobalTransform().AffineInverse() * (GetParent<Control>().GetGlobalTransform() * _pointer);

    private Vector2 ScaleFor(ModuleSlot target) =>
        target.GetGlobalRect().Size / GetParent<Control>().GetGlobalTransform().Scale / _cellSize;

    internal void MatchCellSize(ModuleSlot target)
    {
        Scale = ScaleFor(target);
        Position = _pointer - _grip * Scale;
    }

    internal void SetLanding(ModuleSlot target, Vector2I origin)
    {
        _landingScale = ScaleFor(target);
        var corner = target.GetGlobalTransform() * ((Vector2)(origin - target.Cell) * target.Size);
        _landing = GetParent<Control>().GetGlobalTransform().AffineInverse() * corner;
    }

    internal void Land()
    {
        Following = false;
        SetProcessInput(false);
        _motion?.Kill();
        _motion = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _motion.TweenProperty(this, "position", _landing, 0.13);
        _motion.TweenProperty(this, "scale", _landingScale, 0.13);
        _motion.TweenProperty(_piece, "scale", Vector2.One, 0.13);
        _motion.TweenProperty(_shadows, "modulate:a", 0f, 0.13);
        _motion.Chain().TweenCallback(Callable.From(Finish));
    }

    private void Finish()
    {
        _motion?.Kill();
        _motion = null;
        Hide();
        foreach (var layer in new[] { _piece, _shadows })
        foreach (var node in layer.GetChildren())
        {
            if (node == _shadowTile) continue;
            layer.RemoveChild(node);
            node.QueueFree();
        }
        Item = null;
        Settled?.Invoke();
    }
}
