using System.Collections.Generic;
using Godot;

// Combat advances the same animation clock that drives the visible poses.
internal sealed class AnimalGuard
{
    private static readonly Dictionary<string, PackedScene> Artwork = new();
    private static PackedScene Scene(string name)
    {
        if (!Artwork.TryGetValue(name, out var scene))
            Artwork[name] = scene = GD.Load<PackedScene>($"res://scenes/summons/{name}.tscn");
        return scene;
    }

    private readonly AnimalKind _kind;
    private readonly AnimalStats _species;
    private readonly BaseCombatStats _stats;
    private readonly int _linkedDamage;
    private readonly Vector2 _home;
    private readonly Node2D _actors, _view;
    private readonly AnimationPlayer _motion;
    private readonly RandomNumberGenerator _random;
    private Enemy? _victim;
    private float _cooldown;
    private int _swings;
    private string _pose = "";
    private bool _committed, _catVisible;
    private double _elapsed;
    private readonly string _idle, _move, _attack, _contact;
    private readonly int _maxHealth;
    internal int Health { get; private set; }
    internal Vector2 Position { get; private set; }
    internal bool CanTakeHit => Health > 0 && _kind != AnimalKind.Raven && (_kind != AnimalKind.Cat || _catVisible);

    internal AnimalGuard(AnimalKind kind, BaseCombatStats stats, int linkedDamage, Vector2 origin, Vector2 home,
        Node2D actors, RandomNumberGenerator random)
    {
        _kind = kind;
        _species = DruidTotems.Stats(kind);
        _stats = stats;
        _linkedDamage = linkedDamage;
        _home = home;
        _actors = actors;
        _random = random;
        Health = _maxHealth = _species.Health + stats.SummonHealth + stats.BonusHealth;
        _view = Scene(kind.ToString()).Instantiate<Node2D>();
        actors.AddChild(_view);
        _motion = _view.GetNode<AnimationPlayer>("AnimationPlayer");
        _motion.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        (_idle, _move, _attack, _contact) = kind switch
        {
            AnimalKind.Wolf => ("idle", "run", "bite", "BiteContact"),
            AnimalKind.Bear => ("idle", "walk", "swipe", "PawContact"),
            AnimalKind.Raven => ("idle", "fly", "dive", "BeakContact"),
            _ => ("crouch", "crouch", "scratch", "ClawContact")
        };
        MoveTo(kind == AnimalKind.Cat ? home : origin);
        Play("spawn");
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

    private double EventTime(Animation clip, string key) =>
        clip.TrackGetKeyTime(0, clip.GetMeta(key).AsInt32());

    internal void Advance(float dt, IReadOnlyList<Enemy> enemies)
    {
        _cooldown -= dt;
        _elapsed += dt;
        _motion.Advance(dt);
        if (_pose == "spawn" || _pose == "appear" || _pose == "vanish" || _pose == _attack || _pose == "slam")
        {
            var clip = _motion.GetAnimation(_pose);
            if (_pose == "appear" && _elapsed >= EventTime(clip, "visible_body_frame")) _catVisible = true;
            if (_pose == "vanish" && _elapsed >= EventTime(clip, "fully_hidden_frame")) _catVisible = false;
            if ((_pose == _attack || _pose == "slam") && !_committed &&
                _elapsed >= EventTime(clip, _pose == "slam" ? "area_hit_frame" : "contact_frame"))
            {
                _committed = true;
                Strike(enemies);
            }
            if (_elapsed < clip.Length) return;
            if (_pose == "appear") { Play(_attack); return; }
            if (_pose == "scratch") { Play("vanish"); return; }
            if (_pose == "vanish") { _catVisible = false; MoveTo(_home); }
            Play(_idle);
        }

        var target = FindTarget(enemies);
        if (target == null)
        {
            Travel(_home, dt);
            return;
        }
        if (_kind == AnimalKind.Cat)
        {
            if (_cooldown > 0) return;
            Face(target.Position);
            MoveTo(target.Position - new Vector2(_view.Scale.X * (target.HitRadius + 7), -6));
            _victim = target;
            _cooldown = _species.AttackInterval;
            Play("appear");
            return;
        }
        Face(target.Position);
        float reach = target.HitRadius + (_kind == AnimalKind.Raven ? 16 : 13);
        if (Position.DistanceTo(target.Position) > reach + 4)
        {
            Travel(target.Position.MoveToward(Position, reach), dt);
            return;
        }
        if (_cooldown > 0) { Play(_idle); return; }
        _victim = target;
        _cooldown = _species.AttackInterval;
        _swings++;
        Play(_kind == AnimalKind.Bear && _swings % 4 == 0 ? "slam" : _attack);
    }

    private Enemy? FindTarget(IReadOnlyList<Enemy> enemies)
    {
        Enemy? best = null;
        int rank = int.MaxValue;
        float nearest = float.PositiveInfinity;
        float reach = _species.Reach + _stats.BonusRange;
        foreach (var enemy in enemies)
        {
            if (!enemy.IsTargetable || enemy.Position.DistanceSquaredTo(_home) > reach * reach) continue;
            int priority = _kind switch
            {
                AnimalKind.Cat => enemy.CurrentHealth,
                AnimalKind.Raven => enemy.CastingSupport ? 0 : enemy.IsSupport ? 1 : 2,
                AnimalKind.Wolf => enemy.AttackingBuilding ? 0 : 1,
                _ => 0
            };
            float distance = Position.DistanceSquaredTo(enemy.Position);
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
            _view.Scale = new Vector2(point.X < Position.X ? -1 : 1, 1);
    }

    private void Travel(Vector2 destination, float dt)
    {
        if (Position.DistanceSquaredTo(destination) < 1) { Play(_idle); return; }
        Face(destination);
        MoveTo(Position.MoveToward(destination, _species.Speed * dt));
        Play(_move);
    }

    private void Strike(IReadOnlyList<Enemy> enemies)
    {
        bool area = _pose == "slam";
        var marker = _view.GetNode<Marker2D>(area ? "SlamCenter" : _contact);
        string effect = area ? "Quake" : _kind switch
        {
            AnimalKind.Wolf => "Bite", AnimalKind.Bear => "Swipe", AnimalKind.Raven => "Dive", _ => "Scratch"
        };
        var fx = Scene(effect + "Effect").Instantiate<Node2D>();
        _actors.AddChild(fx);
        fx.GlobalPosition = marker.GlobalPosition;
        fx.Scale = _view.Scale;
        var motion = fx.GetNode<AnimationPlayer>("AnimationPlayer");
        motion.AnimationFinished += _ => fx.QueueFree();
        motion.Play("impact");
        decimal damage = DruidTotems.Damage(_species, _stats, _linkedDamage);
        if (_random.RandiRange(1, 100) <= _stats.CritChancePercent) damage *= _stats.CritDamagePercent / 100m;
        bool killed = false;
        foreach (var enemy in enemies)
        {
            if (!enemy.IsTargetable || (!area && enemy != _victim)) continue;
            if (Position.DistanceTo(enemy.Position) <= enemy.HitRadius + (area ? 49 : 33))
            {
                decimal bonus = enemy.CurrentHealth <= 20 ? _stats.FinisherDamage : 0;
                enemy.Hit(damage + bonus, Position.DirectionTo(enemy.Position));
                killed |= !enemy.IsAlive;
            }
        }
        if (killed) Health = Mathf.Min(_maxHealth, Health + _stats.HealOnKill);
    }
}
