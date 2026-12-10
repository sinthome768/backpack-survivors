using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Contact, movement and damage share the animation clock.
internal sealed class AnimalGuard
{
    private static readonly Dictionary<string, PackedScene> Artwork = new();
    private static readonly int[] LevelExperience = { 0, 6, 16, 40, 72 };
    private static readonly decimal[] LevelDamage = { 1m, 1.10m, 1.20m, 1.25m, 1.30m };

    private static PackedScene Scene(string name, int level = 1)
    {
        string key = level > 1 ? $"evolution/{name}{level}" : name;
        if (Artwork.TryGetValue(key, out var scene)) return scene;
        string path = $"res://scenes/summons/{key}.tscn";
        return Artwork[key] = GD.Load<PackedScene>(path);
    }

    private readonly AnimalStats _species;
    private readonly Vector2 _home;
    private readonly Node2D _actors;
    private Node2D _view = null!;
    private AnimationPlayer _motion = null!;
    private readonly RandomNumberGenerator _random;
    private readonly HashSet<Enemy>? _creditedEnemies;
    private readonly string _idle, _move, _attack, _contact;
    private readonly int _maxHealth;
    private readonly float _size;
    private Enemy? _victim;
    private float _cooldown;
    private int _swings, _catFollowups;
    private bool _committed, _catVisible, _charge, _outerWave, _healedThisAttack, _landedHit;
    private Vector2 _chargeStart, _chargeEnd;
    private double _elapsed;
    private float _age;
    private string _pose = "";

    internal AnimalKind Kind { get; }
    internal BaseCombatStats Stats { get; }
    internal int LinkedDamage { get; }
    internal PlacedModule? Source { get; }
    internal bool IsOffspring { get; }
    internal int Experience { get; private set; }
    internal int Level { get; private set; }
    internal int Health { get; private set; }
    internal Vector2 Position { get; private set; }
    internal Vector2 SearchCenter => _home;
    internal float SearchRange => _species.Reach + Stats.BonusRange;
    internal Enemy? Target { get; private set; }
    internal bool CanTakeHit => Health > 0 && Kind switch
    {
        AnimalKind.Raven => Stats.DruidPath == DruidPath.Swarm && _pose == _attack,
        AnimalKind.Cat => _catVisible,
        _ => true
    };
    internal float ExperienceFraction => Level == 5 ? 1 :
        (Experience - LevelExperience[Level - 1]) / (float)(LevelExperience[Level] - LevelExperience[Level - 1]);
    private float AttackIntervalMultiplier => 1 - (Level - 1) * 0.025f;
    private float AttackInterval => _species.AttackInterval * AttackIntervalMultiplier;
    internal float AttackReadyFraction => 1 - Mathf.Clamp(_cooldown / AttackInterval, 0, 1);
    internal decimal AttackDamage => DruidTotems.Damage(_species, Stats, LinkedDamage) *
        LevelDamage[Level - 1] * (IsOffspring ? Stats.OffspringDamageFraction : 1m) *
        (Level >= 4 && Stats.DruidSupport.HasFlag(DruidSupport.Crown) ? 1.10m : 1m);

    internal AnimalGuard(AnimalKind kind, BaseCombatStats stats, int linkedDamage, Vector2 origin, Vector2 home,
        Node2D actors, RandomNumberGenerator random, PlacedModule? source = null, int experience = 0, bool offspring = false)
    {
        Kind = kind;
        _species = DruidTotems.Stats(kind);
        Stats = stats;
        if (stats.DruidPath == DruidPath.Evolution) _creditedEnemies = new();
        LinkedDamage = linkedDamage;
        Source = source;
        IsOffspring = offspring;
        Experience = experience;
        Level = LevelFor(experience);
        _size = offspring ? 0.60f : 1;
        _home = home;
        _actors = actors;
        _random = random;
        int health = DruidTotems.Health(_species, stats);
        Health = _maxHealth = offspring ? Math.Max(1, BaseCombatStats.HealthLoss(health * stats.OffspringHealthFraction)) : health;
        (_idle, _move, _attack, _contact) = kind switch
        {
            AnimalKind.Wolf => ("idle", "run", "bite", "BiteContact"),
            AnimalKind.Bear => ("idle", "walk", "swipe", "PawContact"),
            AnimalKind.Raven => ("idle", "fly", "dive", "BeakContact"),
            _ => ("crouch", "crouch", "scratch", "ClawContact")
        };
        Position = kind == AnimalKind.Cat ? home : origin;
        ShowForm();
        Play("spawn");
    }

    private static int LevelFor(int experience) => Array.FindLastIndex(LevelExperience, value => value <= experience) + 1;

    private void ShowForm()
    {
        float facing = _view == null ? 1 : Mathf.Sign(_view.Scale.X);
        if (_view != null)
        {
            _view.Hide();
            _view.QueueFree();
        }
        _view = Scene(Kind.ToString(), Level).Instantiate<Node2D>();
        _view.Scale = new Vector2(facing, 1) * _size;
        _actors.AddChild(_view);
        _motion = _view.GetNode<AnimationPlayer>("AnimationPlayer");
        _motion.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        _pose = "";
        MoveTo(Position);
    }

    private void Evolve()
    {
        if (Level == 5 || Experience < LevelExperience[Level]) return;
        int level = LevelFor(Experience);
        if (Stats.DruidSupport.HasFlag(DruidSupport.Charm))
            Health = Math.Min(_maxHealth, Health + BaseCombatStats.HealthLoss(_maxHealth * 0.15m) * (level - Level));
        Level = level;
        ShowForm();
        Play(_idle);
    }

    private void MoveTo(Vector2 point)
    {
        Position = point;
        _view.Position = point.Round();
    }

    private void Play(string pose)
    {
        if (pose == _pose) return;
        _pose = pose;
        _elapsed = 0;
        _committed = false;
        _motion.Play(pose);
        _motion.Advance(0);
    }

    internal void TakeHit(int damage)
    {
        if (!CanTakeHit) return;
        Health = Mathf.Max(0, Health - damage);
        if (Health != 0) return;
        _catVisible = false;
        _motion.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Physics;
        _motion.AnimationFinished += _ => _view.QueueFree();
        Play("death");
    }

    private static double EventTime(Animation clip, string key) =>
        clip.TrackGetKeyTime(0, clip.GetMeta(key).AsInt32());

    internal void Advance(float dt, IReadOnlyList<Enemy> enemies)
    {
        _cooldown -= dt;
        _age += dt;
        bool attack = _pose == _attack || _pose is "slam" or "charge";
        float animationStep = attack || _pose is "appear" or "vanish" ? dt / AttackIntervalMultiplier : dt;
        _elapsed += animationStep;
        _motion.Advance(animationStep);
        if (attack || _pose is "spawn" or "appear" or "vanish")
        {
            var clip = _motion.GetAnimation(_pose);
            if (_pose == "appear" && _elapsed >= EventTime(clip, "visible_body_frame")) _catVisible = true;
            if (_pose == "vanish" && _elapsed >= EventTime(clip, "fully_hidden_frame")) _catVisible = false;
            if (attack)
            {
                double contact = EventTime(clip, _pose == "slam" ? "area_hit_frame" : "contact_frame");
                if (_charge && !_committed)
                    MoveTo(_chargeStart.Lerp(_chargeEnd, Mathf.Clamp((float)(_elapsed / contact), 0, 1)));
                if (!_committed && _elapsed >= contact)
                {
                    _committed = true;
                    Strike(enemies);
                }
                if (_pose == "slam" && Level == 5 && !_outerWave && _elapsed >= contact + 0.15)
                {
                    _outerWave = true;
                    Impact("Quake", "SlamCenter", 1.6f);
                    HitArea(enemies, Position, 86, AttackDamage * 0.65m, minimumRadius: 49);
                }
            }
            if (_elapsed < clip.Length) return;
            if (_pose == "appear") { Play(_attack); return; }
            if (_pose == "scratch") { Play("vanish"); return; }
            if (_pose == "vanish")
            {
                _catVisible = false;
                if (_victim is { IsAlive: false } && _catFollowups > 0 && FindTarget(enemies) is { } next)
                {
                    _catFollowups--;
                    BeginCatAttack(next);
                    return;
                }
                MoveTo(_home);
            }
            Play(_idle);
        }
        Evolve();

        var target = Target = FindTarget(enemies);
        if (target == null)
        {
            Travel(_home, dt);
            return;
        }
        if (Kind == AnimalKind.Cat)
        {
            if (_cooldown > 0) return;
            _catFollowups = Math.Max(0, Level - 3);
            _cooldown = AttackInterval;
            BeginCatAttack(target);
            return;
        }
        Face(target.Position);
        bool chargeReady = Kind == AnimalKind.Wolf && Level == 5 && (_swings + 1) % 3 == 0;
        float reach = target.HitRadius + (Kind == AnimalKind.Raven ? 16 : 13);
        float attackReach = Kind == AnimalKind.Wolf && Level >= 2 ? reach + 18 : reach;
        if (chargeReady) attackReach = Math.Max(attackReach, 110);
        if (Position.DistanceTo(target.Position) > attackReach + 4)
        {
            Travel(target.Position.MoveToward(Position, reach), dt);
            return;
        }
        if (_cooldown > 0) { Play(_idle); return; }
        _victim = target;
        _cooldown = AttackInterval;
        _swings++;
        _charge = chargeReady;
        _outerWave = _healedThisAttack = false;
        if (_charge)
        {
            _chargeStart = Position;
            Vector2 direction = Position.DirectionTo(target.Position);
            _chargeEnd = target.Position + direction * 32;
        }
        Play(Kind == AnimalKind.Bear && _swings % (Level >= 3 ? 3 : 4) == 0 ? "slam" :
            _charge && _motion.HasAnimation("charge") ? "charge" : _attack);
    }

    private void BeginCatAttack(Enemy target)
    {
        Face(target.Position);
        MoveTo(target.Position - new Vector2(Mathf.Sign(_view.Scale.X) * (target.HitRadius + 7), -6));
        Target = _victim = target;
        _healedThisAttack = false;
        Play("appear");
    }

    private Enemy? FindTarget(IReadOnlyList<Enemy> enemies, float radius = float.PositiveInfinity)
    {
        Enemy? best = null;
        int rank = int.MaxValue;
        float nearest = float.PositiveInfinity;
        float reach = SearchRange;
        foreach (var enemy in enemies)
        {
            if (!enemy.IsTargetable || enemy.Position.DistanceSquaredTo(_home) > reach * reach) continue;
            int priority = Kind switch
            {
                AnimalKind.Cat => enemy.CurrentHealth,
                AnimalKind.Raven => enemy.CastingSupport ? 0 : enemy.IsSupport ? 1 : 2,
                AnimalKind.Wolf => enemy.AttackingBuilding ? 0 : 1,
                _ => 0
            };
            float distance = Position.DistanceSquaredTo(enemy.Position);
            if (distance > radius * radius) continue;
            if (priority > rank || (priority == rank && distance >= nearest)) continue;
            best = enemy;
            rank = priority;
            nearest = distance;
        }
        return best;
    }

    private void Face(Vector2 point)
    {
        if (Mathf.Abs(point.X - Position.X) > 1)
            _view.Scale = new Vector2(point.X < Position.X ? -_size : _size, _size);
    }

    private void Travel(Vector2 destination, float dt)
    {
        if (Position.DistanceSquaredTo(destination) < 1) { Play(_idle); return; }
        Face(destination);
        float speed = _species.Speed * (Stats.SwiftDeploy && _age < 3 ? 1.20f : 1f);
        MoveTo(Position.MoveToward(destination, speed * dt));
        Play(_move);
    }

    private void Impact(string effect, string contact, float scale = 1)
    {
        var fx = Scene(effect + "Effect").Instantiate<Node2D>();
        _actors.AddChild(fx);
        fx.GlobalPosition = _view.GetNode<Marker2D>(contact).GlobalPosition;
        fx.Scale = _view.Scale * scale;
        var motion = fx.GetNode<AnimationPlayer>("AnimationPlayer");
        motion.AnimationFinished += _ => fx.QueueFree();
        motion.Play("impact");
    }

    private bool Hit(Enemy enemy, decimal damage)
    {
        if (!enemy.IsTargetable) return false;
        int before = enemy.CurrentHealth;
        decimal bonus = enemy.CurrentHealth <= 20 ? Stats.FinisherDamage : 0;
        if (Stats.FirstStrike && !_landedHit) damage *= 1.20m;
        enemy.Hit(damage + bonus, Position.DirectionTo(enemy.Position));
        bool damaged = enemy.CurrentHealth < before;
        _landedHit |= damaged;
        bool killed = !enemy.IsAlive;
        if (_creditedEnemies != null && Level < 5 && enemy.GrantsRewards && damaged)
        {
            if (_creditedEnemies.Add(enemy))
                Experience += 1 + (enemy.Special != null ? Stats.FirstEliteHitXp : 0);
            if (killed) Experience += Stats.DruidSupport.HasFlag(DruidSupport.Crest) ? 3 : 2;
            Experience = Math.Min(Experience, LevelExperience[^1]);
        }
        if (killed && !_healedThisAttack && Stats.HealOnKill > 0)
        {
            _healedThisAttack = true;
            Health = Math.Min(_maxHealth, Health + Stats.HealOnKill);
        }
        return killed;
    }

    private void HitArea(IReadOnlyList<Enemy> enemies, Vector2 center, float radius, decimal damage,
        Enemy? excluded = null, float minimumRadius = 0, float slow = 0)
    {
        foreach (var enemy in enemies)
        {
            if (!enemy.IsTargetable || enemy == excluded) continue;
            float distance = center.DistanceTo(enemy.Position);
            if (distance <= radius + enemy.HitRadius && (minimumRadius == 0 || distance > minimumRadius + enemy.HitRadius))
            {
                Hit(enemy, damage);
                if (slow > 0 && enemy.IsAlive) enemy.ApplyStasis(slow);
            }
        }
    }

    private void Strike(IReadOnlyList<Enemy> enemies)
    {
        decimal damage = AttackDamage;
        if (_random.RandiRange(1, 100) <= Stats.CritChancePercent) damage *= Stats.CritDamagePercent / 100m;
        if (_pose == "slam")
        {
            Impact("Quake", "SlamCenter");
            HitArea(enemies, Position, 49, damage, slow: Level >= 4 ? 1.2f : 0);
            return;
        }
        string effect = Kind switch
        {
            AnimalKind.Wolf => Level == 5 ? "Swipe" : "Bite",
            AnimalKind.Bear => "Swipe",
            AnimalKind.Raven => "Dive",
            _ => "Scratch"
        };
        Impact(effect, _contact);
        if (_charge)
        {
            foreach (var enemy in enemies)
                if (enemy.IsTargetable && Geometry2D.GetClosestPointToSegment(enemy.Position, _chargeStart, _chargeEnd)
                        .DistanceTo(enemy.Position) <= enemy.HitRadius + 18)
                    Hit(enemy, damage);
            return;
        }
        if (_victim is not { IsTargetable: true } target) return;
        float reach = Kind == AnimalKind.Wolf && Level >= 2 ? 51 : 33;
        if (Position.DistanceTo(target.Position) > target.HitRadius + reach) return;
        bool killed = Hit(target, damage);
        if (Level == 1) return;
        switch (Kind)
        {
            case AnimalKind.Wolf:
                if (Level >= 3) HitArea(enemies, target.Position, 27, damage * 0.65m, excluded: target);
                if (Level >= 4 && killed && FindTarget(enemies, radius: 80) is { } pursuit)
                {
                    Face(pursuit.Position);
                    MoveTo(pursuit.Position.MoveToward(Position, pursuit.HitRadius + 12));
                    Impact(effect, _contact);
                    Hit(pursuit, damage * 0.75m);
                }
                break;
            case AnimalKind.Bear:
                var adjacent = enemies.Where(enemy => enemy != target && enemy.IsTargetable &&
                    enemy.Position.DistanceTo(Position) <= enemy.HitRadius + 34)
                    .OrderBy(enemy => enemy.Position.DistanceSquaredTo(Position)).FirstOrDefault();
                if (adjacent != null) Hit(adjacent, damage * 0.65m);
                break;
            case AnimalKind.Raven:
                target.InterruptSupport();
                if (Level == 3 || Level == 4)
                {
                    var pass = enemies.Where(enemy => enemy != target && enemy.IsTargetable &&
                        Geometry2D.GetClosestPointToSegment(enemy.Position, Position, target.Position)
                            .DistanceTo(enemy.Position) <= enemy.HitRadius + 13)
                        .OrderBy(enemy => Position.DistanceSquaredTo(enemy.Position)).FirstOrDefault();
                    if (pass != null) Hit(pass, damage * 0.65m);
                }
                if (Level == 4 && !killed) Hit(target, damage * 0.55m);
                if (Level == 5)
                    foreach (var next in enemies.Where(enemy => enemy != target && enemy.IsTargetable &&
                        enemy.Position.DistanceTo(target.Position) <= 80).OrderBy(enemy =>
                            enemy.Position.DistanceSquaredTo(target.Position)).Take(2))
                    {
                        next.InterruptSupport();
                        Hit(next, damage * 0.75m);
                    }
                break;
            case AnimalKind.Cat:
                if (Level >= 3 && !killed) killed = Hit(target, damage * 0.65m);
                if (killed) _cooldown = Math.Min(_cooldown, 0.35f);
                break;
        }
    }
}
