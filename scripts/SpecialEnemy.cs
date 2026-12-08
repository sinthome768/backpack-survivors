using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum SpecialEnemyKind { Charger, Plateback, Resonator, FaultDrill, BroodQueen }
internal enum SpecialEnemyState
{
    Approaching, ChargeWindup, Charging, MeleeWindup, MeleeRecovery,
    Burrowing, SpitWindup, SpitRecovery, Hatching, Dead
}

internal readonly record struct SpecialEnemyArena(
    Vector2 BaseCenter, IReadOnlyList<Vector2> Entrances, Func<Vector2, Vector2> NearestContact);

internal readonly record struct EnemyStrike(int Damage, Vector2 Target, bool IsContact);

internal readonly record struct BroodSpawn(Vector2 Left, Vector2 Right)
{
    internal const int LarvaePerSide = 3;
    internal const int LarvaHealth = 44;
    internal const int LarvaSpeed = 105;
    internal const int LarvaImpact = 4;
}

// Run the simulation at the battle physics rate. Sprites read states and events.
internal sealed class SpecialEnemy
{
    private const float ContactStandOff = 16f;
    private const float SpitStandOff = 95f;
    private readonly SpecialEnemyArena _arena;
    private readonly Vector2 _entrance;
    private readonly float _speed;
    private readonly int _meleeDamage;
    private readonly double _damageMultiplier;
    private readonly float _meleeInterval;
    private Vector2 _contact;
    private Vector2 _chargeEnd;
    private float _remaining;
    private float _stasisRemaining;
    private bool _usedCharge;
    private bool _usedBurrow;
    private int _broodsHatched;

    internal SpecialEnemy(SpecialEnemyKind kind, Vector2 entrance, SpecialEnemyArena arena, int? health = null, double damageMultiplier = 1)
    {
        Kind = kind;
        _damageMultiplier = damageMultiplier;
        Position = _entrance = entrance;
        _arena = arena;
        _contact = arena.NearestContact(entrance);
        ActionTarget = _contact;
        (MaxHealth, _speed, _meleeDamage, _meleeInterval) = kind switch
        {
            SpecialEnemyKind.Charger => (100, 85f, 4, 1.2f),
            SpecialEnemyKind.Plateback => (120, 65f, 7, 1.5f),
            SpecialEnemyKind.Resonator => (150, 75f, 4, 1.2f),
            SpecialEnemyKind.FaultDrill => (420, 72f, 24, 2.4f),
            SpecialEnemyKind.BroodQueen => (650, 55f, 0, 0f),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        Health = MaxHealth = health ?? MaxHealth;
        Plates = kind == SpecialEnemyKind.Plateback ? 6 : 0;
    }

    internal const float ResonanceSpeedMultiplier = 1.35f;
    internal SpecialEnemyKind Kind { get; }
    internal SpecialEnemyState State { get; private set; } = SpecialEnemyState.Approaching;
    internal Vector2 Position { get; private set; }
    internal Vector2 ActionTarget { get; private set; }
    internal BroodSpawn? PendingBrood { get; private set; }
    internal int MaxHealth { get; }
    internal int Health { get; private set; }
    internal int Plates { get; private set; }
    internal int BroodsHatched => _broodsHatched;
    internal bool IsSlowed => _stasisRemaining > 0;
    internal bool IsAlive => Health > 0;
    internal bool IsTargetable => IsAlive && State != SpecialEnemyState.Burrowing;
    internal event Action<BroodSpawn>? BroodHatched;

    internal void ApplyStasis(float duration)
    {
        if (IsTargetable) _stasisRemaining = Math.Max(_stasisRemaining, duration);
    }

    internal int Hit(decimal damage)
    {
        if (!IsTargetable || damage <= 0) return 0;
        if (Plates > 0)
        {
            Plates--;
            damage -= Math.Min(6m, damage * 0.5m);
        }

        int loss = Math.Min(Health, BaseCombatStats.HealthLoss(damage));
        Health -= loss;
        if (!IsAlive)
        {
            PendingBrood = null;
            Enter(SpecialEnemyState.Dead);
        }
        else if (Kind == SpecialEnemyKind.FaultDrill && !_usedBurrow && Health * 100L <= MaxHealth * 55L)
        {
            _usedBurrow = true;
            var opposite = 2 * _arena.BaseCenter - _entrance;
            ActionTarget = _arena.Entrances.MinBy(point => point.DistanceSquaredTo(opposite));
            Enter(SpecialEnemyState.Burrowing, 1.2f);
        }
        else if (Kind == SpecialEnemyKind.BroodQueen && State != SpecialEnemyState.Hatching)
        {
            TryStartHatching();
        }
        return loss;
    }

    // Supply living ordinary crawlers only. Recompute before movement so leaving
    // the radius or killing the resonator removes the bonus on the next tick.
    internal IEnumerable<int> ResonatingCrawlers(IEnumerable<(int Id, Vector2 Position)> crawlers)
    {
        if (Kind != SpecialEnemyKind.Resonator || !IsAlive)
            return Array.Empty<int>();

        const float radius = 100f;
        return crawlers.Select(crawler => (crawler.Id, Distance: Position.DistanceSquaredTo(crawler.Position)))
            .Where(crawler => crawler.Distance <= radius * radius)
            .OrderBy(crawler => crawler.Distance)
            .ThenBy(crawler => crawler.Id)
            .Take(4)
            .Select(crawler => crawler.Id);
    }

    internal EnemyStrike? Advance(float delta)
    {
        if (!IsAlive || delta <= 0) return null;

        float movementTime = delta - 0.35f * Math.Min(delta, _stasisRemaining);
        _stasisRemaining = Math.Max(0, _stasisRemaining - delta);
        _remaining -= delta;
        switch (State)
        {
            case SpecialEnemyState.Approaching:
                Approach(movementTime);
                break;
            case SpecialEnemyState.ChargeWindup when _remaining <= 0:
                Enter(SpecialEnemyState.Charging);
                break;
            case SpecialEnemyState.Charging:
                Position = Position.MoveToward(_chargeEnd, 250f * movementTime);
                if (Position != _chargeEnd) break;
                Enter(SpecialEnemyState.MeleeRecovery, 0.35f);
                return new EnemyStrike(Balance.Scale(12, _damageMultiplier), ActionTarget, IsContact: true);
            case SpecialEnemyState.MeleeWindup when _remaining <= 0:
                Enter(SpecialEnemyState.MeleeRecovery, _meleeInterval - 0.35f);
                return new EnemyStrike(Balance.Scale(_meleeDamage, _damageMultiplier), _contact, IsContact: true);
            case SpecialEnemyState.MeleeRecovery when _remaining <= 0:
                Enter(SpecialEnemyState.MeleeWindup, 0.35f);
                break;
            case SpecialEnemyState.Burrowing when _remaining <= 0:
                Position = ActionTarget;
                _contact = _arena.NearestContact(Position);
                ActionTarget = _contact;
                Enter(SpecialEnemyState.Approaching);
                break;
            case SpecialEnemyState.SpitWindup when _remaining <= 0:
                Enter(SpecialEnemyState.SpitRecovery, 2f);
                return new EnemyStrike(Balance.Scale(16, _damageMultiplier), ActionTarget, IsContact: false);
            case SpecialEnemyState.SpitRecovery when _remaining <= 0:
                if (!TryStartHatching()) StartSpit();
                break;
            case SpecialEnemyState.Hatching when _remaining <= 0:
                var brood = PendingBrood!.Value;
                PendingBrood = null;
                _broodsHatched++;
                Enter(SpecialEnemyState.Approaching);
                BroodHatched?.Invoke(brood);
                break;
        }
        return null;
    }

    internal void UpdateContact(Vector2 point, bool changed)
    {
        if (State is SpecialEnemyState.Burrowing or SpecialEnemyState.Hatching or SpecialEnemyState.Dead
            or SpecialEnemyState.ChargeWindup or SpecialEnemyState.Charging or SpecialEnemyState.SpitWindup) return;
        _contact = point;
        if (changed || (State is SpecialEnemyState.MeleeRecovery or SpecialEnemyState.MeleeWindup &&
            Position.DistanceTo(point) > ContactStandOff + 12))
            Enter(SpecialEnemyState.Approaching);
    }

    internal Vector2 PredictPosition(float seconds)
    {
        float movementTime = seconds - 0.35f * Math.Min(seconds, _stasisRemaining);
        if (State == SpecialEnemyState.Charging) return Position.MoveToward(_chargeEnd, 250f * movementTime);
        if (State != SpecialEnemyState.Approaching) return Position;
        float standOff = Kind == SpecialEnemyKind.BroodQueen ? SpitStandOff :
            Kind == SpecialEnemyKind.Charger && !_usedCharge ? 140f : ContactStandOff;
        return Position.MoveToward(_contact.MoveToward(Position, standOff), _speed * movementTime);
    }

    private void Approach(float movementTime)
    {
        if (Kind == SpecialEnemyKind.BroodQueen)
        {
            if (!TryStartHatching() && MoveTowardContact(SpitStandOff, movementTime)) StartSpit();
        }
        else if (Kind == SpecialEnemyKind.Charger && !_usedCharge)
        {
            if (!MoveTowardContact(140f, movementTime)) return;
            _usedCharge = true;
            ActionTarget = _contact;
            _chargeEnd = _contact.MoveToward(Position, ContactStandOff);
            Enter(SpecialEnemyState.ChargeWindup, 0.8f);
        }
        else if (MoveTowardContact(ContactStandOff, movementTime))
        {
            Enter(SpecialEnemyState.MeleeWindup, 0.35f);
        }
    }

    private bool MoveTowardContact(float standOff, float movementTime)
    {
        var destination = _contact.MoveToward(Position, standOff);
        Position = Position.MoveToward(destination, _speed * movementTime);
        return Position == destination;
    }

    private void StartSpit()
    {
        ActionTarget = _contact;
        Enter(SpecialEnemyState.SpitWindup, 1f);
    }

    private bool TryStartHatching()
    {
        if (_broodsHatched == 2 || Health * 100L > (long)MaxHealth * (70 - 35 * _broodsHatched))
            return false;

        var flank = (_entrance - _arena.BaseCenter).Normalized().Orthogonal();
        var left = _arena.Entrances.MaxBy(point => (point - _arena.BaseCenter).Normalized().Dot(flank));
        var right = _arena.Entrances.MinBy(point => (point - _arena.BaseCenter).Normalized().Dot(flank));
        PendingBrood = new BroodSpawn(left, right);
        Enter(SpecialEnemyState.Hatching, 0.8f);
        return true;
    }

    private void Enter(SpecialEnemyState state, float duration = 0)
    {
        State = state;
        _remaining = duration;
    }
}
