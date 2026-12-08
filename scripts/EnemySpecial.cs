using System.Linq;
using Godot;

public partial class Enemy
{
    private Sprite2D _specialBody = null!, _tellA = null!, _tellB = null!;
    private Node2D _hatchWarnings = null!;
    private Sprite2D _hatchLeft = null!, _hatchRight = null!;
    private Sprite2D[] _specialLayers = null!;
    private Texture2D? _openRear, _openFront;
    private SpecialEnemyState _visualState;
    private float _stateAge;
    private bool _surfacing, _recoveringFromCharge, _resonating;
    private int _specialExperience;
    internal SpecialEnemy? Special { get; private set; }

    internal bool Resonating
    {
        get => _resonating;
        set
        {
            if (_resonating == value) return;
            _resonating = value;
            if (Special == null) _hitMaterial.SetShaderParameter("resonating", value);
        }
    }

    internal void ConfigureSpecial(SpecialEnemyEncounter encounter, Vector2 entrance, SpecialEnemyArena arena)
    {
        var (folder, rows, radius) = encounter.Kind switch
        {
            SpecialEnemyKind.Charger => ("charger", 6, 24),
            SpecialEnemyKind.Plateback => ("plateback", 4, 23),
            SpecialEnemyKind.Resonator => ("resonator", 4, 23),
            SpecialEnemyKind.FaultDrill => ("fault_drill", 6, 36),
            _ => ("brood_queen", 6, 38),
        };
        Texture2D Art(string asset) => GD.Load<Texture2D>($"res://assets/battle/special_enemies/{folder}/{asset}.png");

        Special = new SpecialEnemy(encounter.Kind, entrance, arena, encounter.Health, encounter.DamageMultiplier);
        Position = entrance;
        IsArmored = encounter.Kind is SpecialEnemyKind.Plateback or SpecialEnemyKind.FaultDrill;
        HitRadius = radius;
        _specialExperience = encounter.Experience;
        GrantsRewards = true;
        _specialBody = GetNode<Sprite2D>("Body");
        _specialLayers = _specialBody.GetChildren().OfType<Sprite2D>().ToArray();
        _hitMaterial = (ShaderMaterial)_specialBody.Material;
        if (IsArmored) _hitMaterial.SetShaderParameter("hit_color", new Color("#ffc773"));
        _specialBody.Texture = Art("body");
        _specialBody.Vframes = rows;
        _tellA = GetNode<Sprite2D>("TellA");
        _tellB = GetNode<Sprite2D>("TellB");
        _hatchWarnings = GetNode<Node2D>("HatchWarnings");
        _hatchLeft = _hatchWarnings.GetNode<Sprite2D>("Left");
        _hatchRight = _hatchWarnings.GetNode<Sprite2D>("Right");
        switch (encounter.Kind)
        {
            case SpecialEnemyKind.Charger:
                _tellA.Texture = Art("direction");
                _tellA.Hframes = 4;
                break;
            case SpecialEnemyKind.Plateback:
                for (int i = 0; i < _specialLayers.Length; i++) _specialLayers[i].Texture = Art($"plate_{i + 1}");
                break;
            case SpecialEnemyKind.Resonator:
                _tellA.Texture = Art("pulse");
                _tellA.Hframes = 6;
                break;
            case SpecialEnemyKind.FaultDrill:
                _tellA.Texture = _tellB.Texture = Art("ground_crack");
                _tellA.Hframes = _tellB.Hframes = 6;
                _tellA.Vframes = _tellB.Vframes = 2;
                break;
            case SpecialEnemyKind.BroodQueen:
                _specialLayers[0].Texture = Art("eggs_rear");
                _specialLayers[1].Texture = Art("eggs_front");
                _openRear = Art("eggs_rear_open");
                _openFront = Art("eggs_front_open");
                _tellA.Texture = Art("crystal_spike");
                _tellA.Hframes = 3;
                break;
        }
        foreach (var layer in _specialLayers) layer.Vframes = rows;
        UpdateSpecialAnimation(0);
    }

    internal EnemyStrike? AdvanceSpecial(float dt)
    {
        var strike = Special!.Advance(dt);
        Position = Special.Position;
        return strike;
    }

    public override void _Process(double delta)
    {
        if (Special != null) UpdateSpecialAnimation((float)delta);
    }

    private void UpdateSpecialAnimation(float dt)
    {
        var special = Special!;
        var state = special.State;
        if (_visualState != state)
        {
            _surfacing = _visualState == SpecialEnemyState.Burrowing;
            _recoveringFromCharge = _visualState == SpecialEnemyState.Charging;
            _visualState = state;
            _stateAge = 0;
        }
        else _stateAge += dt;

        bool boss = special.Kind is SpecialEnemyKind.FaultDrill or SpecialEnemyKind.BroodQueen;
        int deathFrames = boss ? 6 : 5;
        int Frames(float duration, int count) => Mathf.Min(count - 1, (int)(_stateAge / duration * count));
        (int row, int column) = state switch
        {
            SpecialEnemyState.Dead => (_specialBody.Vframes - 1, Frames(0.5f, deathFrames)),
            SpecialEnemyState.ChargeWindup => (1, Frames(0.8f, 5)),
            SpecialEnemyState.Charging => (2, (int)(_stateAge * 14) % 3),
            SpecialEnemyState.MeleeRecovery when _recoveringFromCharge => (3, Frames(0.35f, 4)),
            SpecialEnemyState.MeleeWindup when special.Kind == SpecialEnemyKind.FaultDrill => (1, Frames(0.35f, 4)),
            SpecialEnemyState.MeleeRecovery when special.Kind == SpecialEnemyKind.FaultDrill => (2, Frames(0.5f, 5)),
            SpecialEnemyState.MeleeWindup => (special.Kind == SpecialEnemyKind.Charger ? 4 : 1, Frames(0.35f, 3)),
            SpecialEnemyState.MeleeRecovery => (special.Kind == SpecialEnemyKind.Charger ? 4 : 1, 3 + Frames(0.35f, 3)),
            SpecialEnemyState.Burrowing => (3, Frames(0.30f, 5)),
            SpecialEnemyState.Approaching when _surfacing && _stateAge < 0.45f => (4, Frames(0.45f, 6)),
            SpecialEnemyState.SpitWindup => (1, Frames(1f, 5)),
            SpecialEnemyState.SpitRecovery => (2, Frames(0.5f, 5)),
            SpecialEnemyState.Hatching => (3 + special.BroodsHatched, Frames(0.8f, 6)),
            _ when special.Kind == SpecialEnemyKind.Resonator && Resonating && _stateAge % 1.8f < 0.45f
                => (2, (int)(_stateAge % 1.8f * 10)),
            _ => (0, (int)(_stateAge * 9) % (boss ? 6 : 4)),
        };
        if (special.IsTargetable && !Mathf.IsEqualApprox(special.ActionTarget.X, Position.X))
            _specialBody.FlipH = special.ActionTarget.X < Position.X;
        _specialBody.FrameCoords = new Vector2I(column, row);
        if (special.Kind == SpecialEnemyKind.BroodQueen)
        {
            if (special.BroodsHatched > 0) _specialLayers[0].Texture = _openRear;
            if (special.BroodsHatched > 1) _specialLayers[1].Texture = _openFront;
        }
        for (int i = 0; i < _specialLayers.Length; i++)
        {
            var layer = _specialLayers[i];
            layer.Visible = special.Kind switch
            {
                SpecialEnemyKind.Plateback => i < special.Plates,
                SpecialEnemyKind.BroodQueen => i < 2,
                _ => false,
            };
            if (!layer.Visible) continue;
            layer.FlipH = _specialBody.FlipH;
            layer.FrameCoords = _specialBody.FrameCoords;
        }
        UpdateSpecialTelegraphs(special);
        _hitAge += dt;
        _hitMaterial.SetShaderParameter("strength", Mathf.Max(0, 0.85f - _hitAge * 8));
        _hitMaterial.SetShaderParameter("stasis", special.IsSlowed && special.IsAlive);
        if (state != SpecialEnemyState.Dead || _stateAge < 0.5f) return;
        IsWreck = true;
        _specialBody.Material = null;
        Modulate = new Color("#928a80");
        GetParent().MoveChild(this, 0);
        SetProcess(false);
    }

    private void UpdateSpecialTelegraphs(SpecialEnemy special)
    {
        _tellA.Hide();
        _tellB.Hide();
        switch (special.State)
        {
            case SpecialEnemyState.ChargeWindup:
                var direction = Position.DirectionTo(special.ActionTarget);
                PlaceTell(_tellA, direction * 42, (int)(_stateAge * 10) % 4, direction.Angle());
                break;
            case SpecialEnemyState.Burrowing:
                PlaceTell(_tellA, new Vector2(0, 14), Mathf.Min(5, (int)(_stateAge * 10)));
                PlaceTell(_tellB, special.ActionTarget - Position + new Vector2(0, 14), 6 + (int)(_stateAge * 10) % 2);
                break;
            case SpecialEnemyState.Hatching:
                var brood = special.PendingBrood!.Value;
                _hatchLeft.Position = brood.Left - Position;
                _hatchRight.Position = brood.Right - Position;
                break;
            case SpecialEnemyState.SpitWindup when _stateAge >= 0.82f:
                var offset = special.ActionTarget - Position;
                var mouth = offset.Normalized() * 35 + Vector2.Up * 14;
                float flight = Mathf.Clamp((_stateAge - 0.82f) / 0.18f, 0, 1);
                PlaceTell(_tellA, mouth.Lerp(offset, flight), Mathf.Min(2, (int)(flight * 3)), offset.Angle());
                break;
            case SpecialEnemyState.Approaching when special.Kind == SpecialEnemyKind.Resonator && Resonating:
                PlaceTell(_tellA, new Vector2(_specialBody.FlipH ? 9 : -9, -12), (int)(_stateAge * 8) % 6);
                break;
        }
        _hatchWarnings.Visible = special.State == SpecialEnemyState.Hatching && (int)(_stateAge * 12) % 2 == 0;
    }

    private static void PlaceTell(Sprite2D sprite, Vector2 position, int frame, float angle = 0)
    {
        sprite.Position = position.Round();
        sprite.Frame = frame;
        sprite.Rotation = angle;
        sprite.Show();
    }
}
