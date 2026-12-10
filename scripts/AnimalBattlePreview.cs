using Godot;

public partial class AnimalBattlePreview : Control
{
    private Control _status = null!;
    private Label _level = null!;
    private ProgressBar _experience = null!, _cooldown = null!;
    private PixelGuide _rangeRing = null!, _aimLine = null!;
    private Vector2 _statusOffset;
    private float _range;
    private Vector2 _perimeterSize;

    public override void _Ready()
    {
        _status = GetNode<Control>("Status");
        _statusOffset = _status.Position;
        _level = _status.GetNode<Label>("Level");
        _experience = _status.GetNode<ProgressBar>("Experience");
        _cooldown = _status.GetNode<ProgressBar>("Cooldown");
        _rangeRing = GetNode<PixelGuide>("RangeRing");
        _aimLine = GetNode<PixelGuide>("AimLine");
    }

    internal Rect2 StatusRect => new(Position + _status.Position, _status.Size);

    internal void RaiseStatus() => _status.Position -= new Vector2(0, _status.Size.Y + 2);

    internal void ShowAnimal(AnimalGuard animal, Rect2? arena = null)
    {
        Position = animal.Position.Round();
        _status.Position = _statusOffset;
        _level.Text = UiText.Format("Lv. {0}", animal.Level);
        _experience.Value = Mathf.Clamp(animal.ExperienceFraction, 0, 1);
        _cooldown.Visible = _rangeRing.Visible = arena.HasValue;
        var target = animal.Target;
        _aimLine.Visible = arena.HasValue && target is { IsTargetable: true };
        if (arena is { } bounds)
        {
            _cooldown.Value = animal.AttackReadyFraction;
            UpdateRange(animal.SearchCenter, animal.SearchRange, bounds);
            if (target is { IsTargetable: true })
                _aimLine.SetAim(animal.Position - Position, target.Position - Position, null);
        }
        Show();
    }

    private void UpdateRange(Vector2 center, float radius, Rect2 arena)
    {
        Vector2 farthest = (center - arena.Position).Abs().Max((center - arena.End).Abs());
        Vector2 perimeter = farthest.LengthSquared() <= radius * radius ? arena.Size : Vector2.Zero;
        _rangeRing.Position = (perimeter == Vector2.Zero ? center : arena.Position) - Position;
        if (_range == radius && _perimeterSize == perimeter) return;
        _range = radius;
        _perimeterSize = perimeter;
        if (perimeter == Vector2.Zero) _rangeRing.SetCircle(radius);
        else _rangeRing.SetPerimeter(perimeter);
    }
}
