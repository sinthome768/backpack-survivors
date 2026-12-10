using System;
using Godot;

public partial class Enemy : Node2D
{
    [Signal] public delegate void EmpowermentChangedEventHandler(bool active);
    [Signal] public delegate void AllyEmpoweredEventHandler(Enemy ally);

    private static readonly Vector2[] PatrolOffsets =
    {
        new(0, -174), new(144, -134), new(205, 0), new(144, 134),
        new(0, 174), new(-144, 134), new(-205, 0), new(-144, -134),
    };
    private const float EmpowermentDuration = 2f;
    internal const float KnockbackSlideSeconds = 0.075f;
    private int _health;
    private float _speed;
    private int _impact;
    private float _contactOffset;
    private const int ActionFrame = 3;
    private Vector2 _attackPosition;
    private int _pendingDamage;
    private Vector2? _patrolCenter;
    private int _patrolWaypoint;
    private float _abilityCooldown;
    private int _summonsRemaining = 3;
    private float _empoweredRemaining;
    private AnimatedSprite2D _body = null!;
    private bool _hasVariantArt;
    private Func<Vector2, Vector2?>? _findTankContact;
    private Vector2 _headContact;
    private Action? _releaseAbility;
    private ShaderMaterial _hitMaterial = null!;
    private float _hitAge = 1;
    private Vector2 _kick;
    private Vector2 _pendingKnockback;
    private float _pendingKnockbackRecovery;
    private Vector2 _remainingKnockback;
    private float _knockbackSlideRemaining;
    private float _knockbackRecoveryRemaining;
    private float KnockbackTime => _knockbackSlideRemaining + _knockbackRecoveryRemaining;
    internal bool IsArmored { get; private set; }
    internal EnemyKind Kind { get; private set; }
    internal bool IsSupport => Kind is EnemyKind.Summoner or EnemyKind.Buffer;
    internal bool IsPatrolling => _patrolCenter.HasValue;
    internal bool IsEmpowered => _empoweredRemaining > 0;
    internal bool GrantsRewards { get; private set; }
    internal bool IsAlive => Special?.IsAlive ?? _health > 0;
    internal bool IsTargetable => Special?.IsTargetable ?? IsAlive;
    internal int Experience => Special != null ? _specialExperience : IsArmored ? 3 : 1;
    internal bool CanResolveDefeat => !IsAlive &&
        (Kind != EnemyKind.Splitter || !_hasVariantArt || _body.Frame >= ActionFrame);
    internal float HitRadius { get; private set; }
    internal event Action<Enemy, int>? Damaged;

    internal void Configure(Vector2 position, Vector2 contact, int health, float speed, int impact, bool armored) =>
        Configure(armored ? EnemyKind.Armored : EnemyKind.Crawler,
            new EnemyStats(health, speed, impact, armored ? 26 : 22, Armored: armored), position, contact, contact);

    internal void Configure(EnemyKind kind, EnemyStats stats, Vector2 position, Vector2 contact,
        Vector2 patrolCenter, bool grantsRewards = true)
    {
        SetProcess(false);
        Kind = kind;
        GrantsRewards = grantsRewards;
        IsArmored = stats.Armored;
        Position = position;
        _health = _maximumHealth = stats.Health;
        _speed = stats.Speed;
        _impact = stats.ContactDamage;
        _contactOffset = stats.ContactOffset;
        var crawler = GetNode<AnimatedSprite2D>("Crawler");
        var armoredCrawler = GetNode<AnimatedSprite2D>("Armored");
        var fallback = IsArmored ? armoredCrawler : crawler;
        _body = kind is EnemyKind.Crawler or EnemyKind.Armored
            ? fallback : GetNodeOrNull<AnimatedSprite2D>(kind.ToString()) ?? fallback;
        _hasVariantArt = _body != fallback;
        foreach (var child in GetChildren())
            if (child is AnimatedSprite2D sprite)
                sprite.Visible = sprite == _body;
        _hitMaterial = _body.Material as ShaderMaterial ?? (ShaderMaterial)fallback.Material;
        _body.Material = _hitMaterial;
        EndPatrol(contact);
        if (IsSupport)
        {
            _patrolCenter = patrolCenter;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < PatrolOffsets.Length; i++)
            {
                float distance = position.DistanceSquaredTo(patrolCenter + PatrolOffsets[i]);
                if (distance >= nearest) continue;
                nearest = distance;
                _patrolWaypoint = i;
            }
            _abilityCooldown = AbilityInterval;
        }
        _body.FrameChanged += OnFrameChanged;
        _body.AnimationFinished += FinishAnimation;
        _body.Play(kind == EnemyKind.BroodLarva ? "hatch" : "walk");

        var keyPose = _body.SpriteFrames.GetFrameTexture("walk", 0);
        HitRadius = stats.HitRadius > 0 ? stats.HitRadius : keyPose.GetHeight() * _body.Scale.Y * 0.5f;
    }

    internal void EndPatrol(Vector2 contact)
    {
        _patrolCenter = null;
        // Leave room for the extended attack pose to overlap the edge of the machine.
        float side = Position.X < contact.X ? -1 : 1;
        _attackPosition = contact + new Vector2(side * _contactOffset, Mathf.Sign(Position.Y - contact.Y) * 5);
        _body.FlipH = side > 0;
    }

    internal void TargetVisibleDevice(Func<Vector2, Vector2?> findContact)
    {
        if (!_body.HasMeta("head_contact")) return;
        _headContact = _body.GetMeta("head_contact").AsVector2();
        _findTankContact = findContact;
        RetargetVisibleDevice();
    }

    private Vector2 FacingHeadContact => new(_body.FlipH ? -_headContact.X : _headContact.X, _headContact.Y);

    private void RetargetVisibleDevice()
    {
        if (_prey != null || _findTankContact?.Invoke(GlobalPosition) is not { } target) return;
        var local = GetParent<Node2D>().ToLocal(target);
        if (!Mathf.IsEqualApprox(local.X, Position.X)) _body.FlipH = local.X < Position.X;
        _attackPosition = local - _body.Transform.BasisXform(FacingHeadContact);
        if (_body.Animation == "attack") _body.Play("walk");
    }

    private bool HeadTouchesDevice()
    {
        if (_findTankContact == null) return true;
        var head = _body.ToGlobal(FacingHeadContact);
        return _findTankContact(head) is { } nearest && head.DistanceSquaredTo(nearest) <= 0.0625f;
    }

    private void OnFrameChanged()
    {
        if (!IsAlive || _body.Frame != ActionFrame) return;
        if (_body.Animation == "attack")
        {
            if (_prey is { } prey)
            {
                if (prey.CanTakeHit && prey.Position.DistanceTo(Position) <= _contactOffset + 14)
                    prey.TakeHit(IsEmpowered ? BaseCombatStats.HealthLoss(_impact * 1.5m) : _impact);
                return;
            }
            if (!HeadTouchesDevice())
            {
                RetargetVisibleDevice();
                return;
            }
            _pendingDamage += IsEmpowered ? BaseCombatStats.HealthLoss(_impact * 1.5m) : _impact;
        }
        var release = _releaseAbility;
        _releaseAbility = null;
        release?.Invoke();
    }

    private AnimalGuard? _prey;
    private int _maximumHealth;
    internal AnimalGuard? TargetGuard => _prey;
    internal int CurrentHealth => Special?.Health ?? _health;
    internal int MaximumHealth => Special?.MaxHealth ?? _maximumHealth;
    internal bool AttackingBuilding => Special != null ? Special.State == SpecialEnemyState.MeleeWindup && _prey == null
        : _body.Animation == "attack" && _prey == null;
    internal bool CastingSupport => IsSupport && (_body.Animation == "buff" || _body.Animation == "summon");

    internal void InterruptSupport()
    {
        if (!CastingSupport || _releaseAbility == null) return;
        _releaseAbility = null;
        _body.Play("walk");
    }

    internal bool TryInterruptGamblerCast()
    {
        if (!IsAlive || !CastingSupport || _releaseAbility == null) return false;
        InterruptSupport();
        _abilityCooldown = AbilityInterval;
        if (Kind == EnemyKind.Summoner) _summonsRemaining++;
        return true;
    }

    internal void ChoosePrey(AnimalGuard? animal, Func<Vector2, Vector2> building)
    {
        if (!IsTargetable || IsSupport || (_prey == null && animal == null)) return;
        if (Special?.State is SpecialEnemyState.ChargeWindup or SpecialEnemyState.Charging
            or SpecialEnemyState.SpitWindup) return;
        bool changed = _prey != animal;
        _prey = animal;
        if (Special is { } special)
        {
            special.UpdateContact(animal?.Position ?? building(Position), changed);
            return;
        }
        if (animal == null)
        {
            EndPatrol(building(Position));
            RetargetVisibleDevice();
        }
        else
        {
            var point = animal.Position;
            if (!Mathf.IsEqualApprox(point.X, Position.X)) _body.FlipH = point.X < Position.X;
            _attackPosition = point + new Vector2(_body.FlipH ? _contactOffset : -_contactOffset, 0);
            if (!changed && _body.Animation == "attack" && Position.DistanceTo(point) <= _contactOffset + 14) return;
        }
        if (_body.Animation == "attack" || !_body.IsPlaying()) _body.Play("walk");
    }

    internal bool IsWreck { get; private set; }

    private void FinishAnimation()
    {
        if (IsAlive)
        {
            if (_body.Animation == "summon" || _body.Animation == "buff" || _body.Animation == "hatch")
                _body.Play("walk");
            return;
        }
        if (_body.Animation != "death") return;
        if (!GrantsRewards)
        {
            QueueFree();
            return;
        }
        IsWreck = true;
        _body.Material = null;
        _body.Modulate = new Color("#928a80");
        GetParent().MoveChild(this, 0);
    }

    private float _slowRemaining;
    internal void ApplyStasis(float duration)
    {
        if (Special is { } special)
        {
            special.ApplyStasis(duration);
            return;
        }
        _slowRemaining = Mathf.Max(_slowRemaining, duration);
        _hitMaterial.SetShaderParameter("stasis", true);
    }
    internal void ApplyEmpowerment()
    {
        if (!IsAlive || IsSupport) return;
        bool alreadyEmpowered = IsEmpowered;
        _empoweredRemaining = EmpowermentDuration;
        if (!alreadyEmpowered) ShowEmpowerment(true);
    }

    private void ShowEmpowerment(bool active)
    {
        _hitMaterial.SetShaderParameter("empowered", active);
        EmitSignal(SignalName.EmpowermentChanged, active);
    }

    private float AbilityInterval => Kind == EnemyKind.Summoner ? 3f : 2f;

    internal bool AdvanceAbility(float dt)
    {
        if (!IsAlive || !IsSupport || KnockbackTime > 0 ||
            (Kind == EnemyKind.Summoner && _summonsRemaining == 0)) return false;
        _abilityCooldown -= dt;
        if (_abilityCooldown > 0.00001f) return false;
        _abilityCooldown += AbilityInterval;
        if (Kind == EnemyKind.Summoner) _summonsRemaining--;
        return true;
    }

    internal void PlayAbility(Action release)
    {
        StringName animation = Kind == EnemyKind.Summoner ? "summon" : "buff";
        if (!_body.SpriteFrames.HasAnimation(animation))
        {
            release();
            return;
        }
        _releaseAbility = release;
        _body.Play(animation);
    }

    internal Vector2? ActionOrigin
    {
        get
        {
            if (!_body.HasMeta("action_offset")) return null;
            var offset = _body.GetMeta("action_offset").AsVector2();
            if (_body.FlipH) offset.X = -offset.X;
            return Position + offset;
        }
    }

    internal void EmpowerAlly(Enemy ally, PackedScene? receiveScene)
    {
        ally.ApplyEmpowerment();
        if (receiveScene != null) ally.PlayReceiveEffect(receiveScene);
        EmitSignal(SignalName.AllyEmpowered, ally);
    }

    private void PlayReceiveEffect(PackedScene scene)
    {
        var frame = _body.SpriteFrames.GetFrameTexture(_body.Animation, _body.Frame);
        var effect = scene.Instantiate<AnimatedSprite2D>();
        effect.Position = new Vector2(0, -frame.GetHeight() * _body.Scale.Y * 0.5f - 8);
        effect.AnimationFinished += effect.QueueFree;
        AddChild(effect);
        effect.Play("receive");
    }

    private float TravelDistance(float seconds)
    {
        float slowed = Mathf.Min(seconds, _slowRemaining);
        float empowered = Mathf.Min(seconds, _empoweredRemaining);
        // Slow and empowerment multiply over the time that both effects are active.
        return _speed * (Resonating ? SpecialEnemy.ResonanceSpeedMultiplier : 1) *
            (seconds - 0.35f * slowed + 0.20f * (empowered - 0.35f * Mathf.Min(slowed, empowered)));
    }

    private Vector2 Move(Vector2 position, float distance, ref int waypoint)
    {
        if (_patrolCenter is not { } center) return position.MoveToward(_attackPosition, distance);
        while (distance > 0)
        {
            var target = center + PatrolOffsets[waypoint];
            float remaining = position.DistanceTo(target);
            if (distance < remaining) return position.MoveToward(target, distance);
            position = target;
            distance -= remaining;
            waypoint = (waypoint + 1) % PatrolOffsets.Length;
        }
        return position;
    }

    internal Vector2 PredictPosition(float seconds)
    {
        if (Special is { } special) return special.PredictPosition(seconds);
        int waypoint = _patrolWaypoint;
        float movementDelay = KnockbackTime;
        if (_body.Animation == "buff")
        {
            var frames = _body.SpriteFrames;
            float framesLeft = frames.GetFrameCount("buff") - _body.Frame - _body.FrameProgress;
            movementDelay += framesLeft / (float)frames.GetAnimationSpeed("buff");
        }
        var position = Position + KnockbackOffset(Mathf.Min(seconds, _knockbackSlideRemaining));
        return Move(position, TravelDistance(seconds) - TravelDistance(Mathf.Min(seconds, movementDelay)), ref waypoint);
    }

    internal int Advance(float delta)
    {
        if (!IsAlive) return 0;
        if (_hitAge < 0.12f)
        {
            _hitAge += delta;
            float light = _hitAge < 0.025f ? Mathf.Lerp(0.48f, 1f, _hitAge / 0.025f)
                : Mathf.Clamp(1f - (_hitAge - 0.025f) / 0.065f, 0, 1);
            _hitMaterial.SetShaderParameter("strength", light);
            _body.Position = (_kick * Mathf.Clamp(1f - _hitAge / 0.09f, 0, 1)).Round();
        }
        float staggered = AdvanceKnockback(delta);
        if (KnockbackTime == 0 && _body.Animation != "attack" && _body.Animation != "buff" && _body.Animation != "hatch")
        {
            var previous = Position;
            Position = Move(Position, TravelDistance(delta) - TravelDistance(staggered), ref _patrolWaypoint);
            if (IsSupport && !Mathf.IsEqualApprox(Position.X, previous.X)) _body.FlipH = Position.X < previous.X;
            if (!IsPatrolling && Position == _attackPosition && !IsSupport)
                _body.Play("attack");
            else if (!IsPatrolling && Position == _attackPosition && _body.Animation == "walk")
                _body.Pause();
        }

        if (_slowRemaining > 0)
        {
            _slowRemaining = Mathf.Max(0, _slowRemaining - delta);
            if (_slowRemaining == 0)
                _hitMaterial.SetShaderParameter("stasis", false);
        }
        int damage = _pendingDamage;
        _pendingDamage = 0;
        if (IsEmpowered)
        {
            _empoweredRemaining = Mathf.Max(0, _empoweredRemaining - delta);
            if (!IsEmpowered) ShowEmpowerment(false);
        }
        return damage;
    }

    internal decimal IncomingMultiplier { get; set; } = 1m;

    internal void Hit(decimal damage, Vector2 direction, Knockback knockback = default)
    {
        if (Special is { } special)
        {
            int specialLoss = special.Hit(damage * IncomingMultiplier);
            if (specialLoss <= 0) return;
            _hitAge = 0;
            Damaged?.Invoke(this, specialLoss);
            return;
        }
        if (!IsAlive) return;
        ApplyNormalHit(BaseCombatStats.HealthLoss(damage * IncomingMultiplier), direction, knockback);
    }

    internal void GamblerExecute(Vector2 direction)
    {
        if (Special == null && IsAlive) ApplyNormalHit(_health, direction, default);
    }

    internal void QueueGamblerDisplacement(Vector2 offset) => _pendingKnockback += offset;

    private void ApplyNormalHit(int loss, Vector2 direction, Knockback knockback)
    {
        _health -= loss;
        if (loss > 0) Damaged?.Invoke(this, loss);
        if (!IsAlive)
        {
            _pendingKnockback = Vector2.Zero;
            _pendingKnockbackRecovery = 0;
            _pendingDamage = 0;
            _releaseAbility = null;
            if (IsEmpowered)
            {
                _empoweredRemaining = 0;
                ShowEmpowerment(false);
            }
            _body.Position = Vector2.Zero;
            _hitMaterial.SetShaderParameter("strength", 0f);
            _hitMaterial.SetShaderParameter("stasis", false);
            _body.Play("death");
            return;
        }
        if (loss > 0 && knockback.Distance > 0)
        {
            float resistance = IsArmored ? 0.5f : 1f;
            _pendingKnockback += direction * (knockback.Distance * resistance);
            _pendingKnockbackRecovery = Mathf.Max(_pendingKnockbackRecovery, knockback.RecoverySeconds * resistance);
        }
        if (_hitAge < 0.12f) return;
        _hitAge = 0;
        _kick = direction * (IsArmored ? 1f : 2f);
        _body.Position = _kick.Round();
        _hitMaterial.SetShaderParameter("strength", 0.48f);
    }

    internal void ResolveKnockback()
    {
        if (_pendingKnockback == Vector2.Zero && _pendingKnockbackRecovery == 0) return;
        _remainingKnockback += _pendingKnockback;
        _knockbackSlideRemaining = _remainingKnockback != Vector2.Zero ? KnockbackSlideSeconds : 0;
        _knockbackRecoveryRemaining = Mathf.Max(_knockbackRecoveryRemaining, _pendingKnockbackRecovery);
        _pendingKnockback = Vector2.Zero;
        _pendingKnockbackRecovery = 0;
        if (_body.Animation == "attack") _body.Play("walk");
        _body.Pause();
    }

    private Vector2 KnockbackOffset(float seconds) => _knockbackSlideRemaining > 0
        ? _remainingKnockback * (seconds / _knockbackSlideRemaining) : Vector2.Zero;

    private float AdvanceKnockback(float delta)
    {
        if (KnockbackTime == 0) return 0;
        float slide = Mathf.Min(delta, _knockbackSlideRemaining);
        var offset = KnockbackOffset(slide);
        Position += offset;
        _remainingKnockback -= offset;
        _knockbackSlideRemaining -= slide;

        float recovery = Mathf.Min(delta - slide, _knockbackRecoveryRemaining);
        _knockbackRecoveryRemaining -= recovery;
        if (KnockbackTime == 0)
        {
            RetargetVisibleDevice();
            _body.Play();
        }
        return slide + recovery;
    }
}
