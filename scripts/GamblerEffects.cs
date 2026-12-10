using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum GamblerEffect
{
    Impact, GhostFlame, Execution, Piercing, Mark, Gather, Shield, QuickReload, Interrupt, Bounty
}

internal readonly record struct GamblerEffectRule(
    string ResourceName, int Numerator, int Denominator, double Cap, bool RevolverOnly = false)
{
    internal double TriggerChance(int luck, bool favor)
    {
        double chance = Chance(luck);
        return favor ? chance + (1 - chance) * GamblerEffects.RetryChance * chance : chance;
    }

    internal double Chance(int luck) => Math.Min(Cap, Numerator / (double)Math.Max(1L, (long)Denominator - luck));
}

internal sealed record GamblerModule(GamblerEffect Effect, Vector2I Cell);

internal sealed class GamblerRevolver
{
    internal int Rounds { get; private set; }
    internal int Dice { get; private set; }
    internal double ReloadRemaining { get; private set; }
    internal bool IsLoading { get; private set; }
    private bool _quick;

    internal void BeginLoad(Random random)
    {
        if (Rounds > 0 || IsLoading) return;
        Dice = random.Next(1, 7);
        ReloadRemaining = _quick ? 1.45 : 1.8;
        IsLoading = true;
        _quick = false;
    }

    internal void Advance(double delta)
    {
        if (!IsLoading) return;
        ReloadRemaining = Math.Max(0, ReloadRemaining - delta);
        if (ReloadRemaining > 0.000001) return;
        Rounds = Dice;
        IsLoading = false;
    }

    internal bool Fire(bool quick)
    {
        if (Rounds <= 0 || IsLoading) return false;
        Rounds--;
        bool activated = quick && !_quick;
        _quick |= quick;
        return activated;
    }
}

internal sealed class GamblerShot(bool isRevolver, decimal damage, GamblerModule[] triggered, ulong? source = null)
{
    // The trial uses one device of each type. Campaign shots carry their actual device ID.
    internal ulong Source { get; } = source ?? (isRevolver ? 1UL : 0UL);
    internal decimal Damage { get; } = damage;
    internal GamblerModule[] Triggered { get; } = triggered;
    internal bool Resolved { get; set; }
    internal bool Has(GamblerEffect effect) => Triggered.Any(link => link.Effect == effect);
}

internal readonly record struct GamblerCue(GamblerEffect Effect, Vector2 Position, Vector2 Direction,
    Enemy? Follow = null, float Scale = 1, bool Repeat = false);

internal sealed class GamblerEffects(IReadOnlyList<Enemy> enemies)
{
    private const float FireRadius = 30;
    private const double FireCadence = 0.5;
    private sealed record Mark(ulong Source, double Expires);
    private sealed record Fire(Vector2 Position, float Radius, decimal Damage, double Starts)
    {
        internal int Pulses { get; set; }
        internal double Next => Starts + (Pulses + 1) * FireCadence;
    }

    private double _time, _shieldExpires;
    internal double Time => _time;
    internal const double RetryChance = 0.25;
    private readonly Dictionary<Enemy, Mark> _marks = new();
    private readonly Dictionary<Enemy, double> _burnReady = new();
    private readonly List<Fire> _fires = new();
    internal int Shield { get; private set; }
    internal int BountyOre { get; private set; }
    internal event Action<GamblerCue>? Played;

    internal static GamblerEffectRule Rule(GamblerEffect effect) => effect switch
    {
        GamblerEffect.Impact => new("impact", 1, 11, 0.30),
        GamblerEffect.GhostFlame => new("ghost_flame", 1, 13, 0.45),
        GamblerEffect.Execution => new("execution", 1, 16, 0.25),
        GamblerEffect.Piercing => new("piercing", 1, 12, 0.45),
        GamblerEffect.Mark => new("mark", 1, 10, 0.35),
        GamblerEffect.Gather => new("gather", 1, 14, 0.35),
        GamblerEffect.Shield => new("shield", 1, 15, 0.30),
        GamblerEffect.QuickReload => new("quick_reload", 2, 14, 0.55, true),
        GamblerEffect.Interrupt => new("interrupt", 2, 12, 0.60),
        GamblerEffect.Bounty => new("bounty", 1, 16, 0.25),
        _ => throw new ArgumentOutOfRangeException(nameof(effect))
    };

    internal static IEnumerable<GamblerModule> Links(IEnumerable<Vector2I> weapon, IEnumerable<GamblerModule> modules,
        bool revolver) => modules.Where(module =>
        (!Rule(module.Effect).RevolverOnly || revolver) && weapon.Any(cell =>
            Math.Abs(cell.X - module.Cell.X) + Math.Abs(cell.Y - module.Cell.Y) == 1));

    internal static GamblerShot Roll(bool revolver, decimal damage, IEnumerable<GamblerModule> links, int luck,
        Random random, bool favor = false, ulong? source = null)
    {
        bool Trigger(GamblerModule link)
        {
            double chance = Rule(link.Effect).Chance(luck);
            return random.NextDouble() < chance ||
                (favor && random.NextDouble() < RetryChance && random.NextDouble() < chance);
        }
        var triggered = links.DistinctBy(module => module.Effect).OrderBy(module => module.Effect)
            .Where(Trigger).ToArray();
        return new GamblerShot(revolver, damage, triggered, source);
    }

    internal void Hit(GamblerShot shot, Enemy target, Vector2 position, Vector2 direction)
    {
        if (shot.Resolved || !target.IsTargetable) return;
        shot.Resolved = true;
        if (shot.Triggered.Length == 0 && !_marks.ContainsKey(target))
        {
            target.Hit(shot.Damage, direction);
            return;
        }

        // Freeze the ray before damage or displacement can change the set of contacts.
        var hits = new List<Enemy>(3) { target };
        if (shot.Has(GamblerEffect.Piercing))
            hits.AddRange(Ray(target, position, direction, float.PositiveInfinity).Take(2).Select(c => c.Enemy));

        int shown = 0;
        void Play(GamblerEffect effect, Vector2 at, Enemy? follow = null, float scale = 1)
        {
            int bit = 1 << (int)effect;
            Played?.Invoke(new GamblerCue(effect, at, direction, follow, scale, (shown & bit) != 0));
            shown |= bit;
        }
        void Burn(Vector2 at, float scale)
        {
            _fires.Add(new Fire(at, FireRadius * scale, shot.Damage * 0.40m, _time));
            Play(GamblerEffect.GhostFlame, at, scale: scale);
        }
        void Reward(Enemy victim)
        {
            if (!shot.Has(GamblerEffect.Bounty) || !victim.GrantsRewards) return;
            BountyOre++;
            Play(GamblerEffect.Bounty, victim.Position);
        }

        decimal directDamage = shot.Damage;
        if (_marks.TryGetValue(target, out var mark) && mark.Source != shot.Source && mark.Expires > _time)
        {
            _marks.Remove(target);
            directDamage += shot.Damage * 0.60m;
        }
        target.Hit(directDamage, direction);
        if (!target.IsAlive) Reward(target);
        if (shot.Has(GamblerEffect.Piercing))
        {
            Play(GamblerEffect.Piercing, position);
            foreach (var other in hits.Skip(1)) other.Hit(shot.Damage * 0.65m, direction);
        }

        bool flame = shot.Has(GamblerEffect.GhostFlame);
        if (flame)
        {
            Burn(position, 1);
            foreach (var other in hits.Skip(1)) Burn(other.Position, 0.5f);
        }

        bool gather = shot.Has(GamblerEffect.Gather);
        var pulled = gather ? Gather(target, position) : null;
        if (gather) Play(GamblerEffect.Gather, position);
        if (shot.Has(GamblerEffect.Interrupt))
        {
            foreach (var enemy in enemies)
                if ((enemy == target || (gather && InGatherRange(enemy, position))) && enemy.TryInterruptGamblerCast())
                    Play(GamblerEffect.Interrupt, enemy.Position);
        }

        // Resolve the first collision against the gathered positions, before executing survivors.
        if (shot.Has(GamblerEffect.Impact))
        {
            foreach (var enemy in hits)
            {
                if (!enemy.IsTargetable || enemy.Special != null) continue;
                bool primary = enemy == target;
                float distance = (enemy.IsArmored ? 16 : 32) * (primary ? 1 : 0.5f);
                var start = pulled?.GetValueOrDefault(enemy, enemy.Position) ?? enemy.Position;
                enemy.QueueGamblerDisplacement(direction * distance);
                Play(GamblerEffect.Impact, start, scale: primary ? 1 : 0.5f);
                if (primary)
                {
                    var collision = Ray(enemy, start, direction, distance, enemy.HitRadius, pulled).FirstOrDefault();
                    collision.Enemy?.Hit(shot.Damage, direction);
                }
                if (!flame) continue;
                int steps = Mathf.CeilToInt(distance / (FireRadius * 0.5f));
                for (int i = 1; i <= steps; i++)
                    Burn(start + direction * (distance * i / steps), 0.5f);
            }
        }

        foreach (var enemy in hits)
        {
            if (!enemy.IsTargetable) continue;
            if (shot.Has(GamblerEffect.Execution) && enemy.CurrentHealth * 4L <= enemy.MaximumHealth)
            {
                if (enemy.Special == null) enemy.GamblerExecute(direction);
                else enemy.Hit(shot.Damage * 0.50m, direction);
                Play(GamblerEffect.Execution, enemy.Position);
                if (!enemy.IsAlive) Reward(enemy);
            }
            if (!enemy.IsTargetable || !shot.Has(GamblerEffect.Mark)) continue;
            _marks[enemy] = new Mark(shot.Source, _time + 2);
            Play(GamblerEffect.Mark, enemy.Position, enemy);
        }

        if (shot.Has(GamblerEffect.Shield))
        {
            Shield = Math.Min(3, Shield + 1);
            _shieldExpires = _time + 3;
            Play(GamblerEffect.Shield, position);
        }
    }

    private static bool InGatherRange(Enemy enemy, Vector2 center) =>
        enemy.IsTargetable && enemy.Position.DistanceSquaredTo(center) <= 48 * 48;

    private Dictionary<Enemy, Vector2> Gather(Enemy target, Vector2 center)
    {
        // Movement is animated later by Enemy.ResolveKnockback. Keep the endpoints for this shot.
        var pulled = new Dictionary<Enemy, Vector2>(3);
        foreach (var other in enemies.Where(e => e != target && e.Special == null && InGatherRange(e, center))
                     .OrderBy(e => e.Position.DistanceSquaredTo(center)).Take(3))
        {
            var destination = other.Position.MoveToward(center, 18);
            other.QueueGamblerDisplacement(destination - other.Position);
            pulled[other] = destination;
        }
        return pulled;
    }

    internal void Advance(double delta)
    {
        _time += delta;
        if (_time >= _shieldExpires) Shield = 0;
        foreach (var enemy in _marks.Where(mark => !mark.Key.IsAlive || mark.Value.Expires <= _time)
                     .Select(mark => mark.Key).ToArray())
            _marks.Remove(enemy);
        foreach (var enemy in _burnReady.Where(entry => !entry.Key.IsAlive || entry.Value <= _time - FireCadence)
                     .Select(entry => entry.Key).ToArray())
            _burnReady.Remove(enemy);

        while (_fires.Count > 0)
        {
            double pulse = _fires.Min(fire => fire.Next);
            if (pulse > _time + 0.000001) break;
            var active = _fires.Where(fire => fire.Starts + FireCadence <= pulse &&
                pulse <= fire.Starts + 2).ToArray();
            foreach (var enemy in enemies)
            {
                if (!enemy.IsTargetable || _burnReady.GetValueOrDefault(enemy) > pulse) continue;
                decimal damage = active.Where(fire => fire.Position.DistanceSquaredTo(enemy.Position) <= fire.Radius * fire.Radius)
                    .Select(fire => fire.Damage).DefaultIfEmpty().Max();
                if (damage <= 0) continue;
                enemy.Hit(damage, Vector2.Zero);
                _burnReady[enemy] = pulse + FireCadence;
            }
            foreach (var fire in _fires.Where(fire => fire.Next == pulse)) fire.Pulses++;
            _fires.RemoveAll(fire => fire.Pulses == 4);
        }
    }

    internal int Absorb(int damage)
    {
        int absorbed = Math.Min(damage, Shield);
        Shield -= absorbed;
        return damage - absorbed;
    }

    internal bool HasMark(Enemy enemy) => _marks.TryGetValue(enemy, out var mark) && mark.Expires > _time;

    internal IEnumerable<(Enemy Enemy, float Distance)> Ray(Enemy? ignored, Vector2 origin,
        Vector2 direction, float range, float extraRadius = 0, IReadOnlyDictionary<Enemy, Vector2>? pulled = null)
    {
        var contacts = new List<(Enemy Enemy, float Distance)>();
        if (direction == Vector2.Zero) return contacts;
        foreach (var enemy in enemies)
        {
            if (enemy == ignored || !enemy.IsTargetable) continue;
            var center = pulled != null && pulled.TryGetValue(enemy, out var destination) ? destination : enemy.Position;
            var offset = center - origin;
            var radius = enemy.HitRadius + extraRadius;
            float along = offset.Dot(direction);
            float across = offset.Cross(direction);
            float chord = radius * radius - across * across;
            if (chord < 0) continue;
            float half = Mathf.Sqrt(chord);
            float entry = Mathf.Max(0, along - half);
            if (along >= 0 && along + half >= 0 && entry <= range)
                contacts.Add((enemy, entry));
        }
        return contacts.OrderBy(hit => hit.Distance);
    }
}
