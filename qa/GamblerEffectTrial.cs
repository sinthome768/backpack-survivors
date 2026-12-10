using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class GamblerEffectTrial : Control
{
    private const float CardsRange = 390;
    private const float RevolverRange = 460;
    private static readonly Vector2I[] CardsCells = { new(1, 1), new(2, 1) };
    private static readonly Vector2I[] RevolverCells = { new(2, 2), new(3, 2), new(3, 3) };
    private static readonly Vector2 CardsPosition = new(168, 199);
    private static readonly Vector2 RevolverPosition = new(168, 291);
    private static readonly Vector2 BasePosition = new(102, 245);
    private static readonly string[] ChineseNames =
        { "撞击弹", "幽焰", "收尾针", "穿射", "弱点签", "聚拢弹", "护身筹码", "快装", "断拍", "赏金签" };
    private static readonly (EnemyKind Kind, Vector2 Position, double Time)[] Spawns =
    {
        (EnemyKind.Crawler, new(547, 204), 0),
        (EnemyKind.Crawler, new(588, 199), 0),
        (EnemyKind.Armored, new(498, 290), 0.5),
        (EnemyKind.Runner, new(605, 320), 1),
        (EnemyKind.Summoner, new(506, 195), 1.7),
        (EnemyKind.Armored, new(555, 280), 2.4),
        (EnemyKind.Buffer, new(566, 266), 3.0),
        (EnemyKind.Crawler, new(527, 245), 4.0),
        (EnemyKind.Crawler, new(565, 228), 4.0),
        (EnemyKind.Runner, new(613, 286), 5),
        (EnemyKind.Tank, new(540, 292), 6),
        (EnemyKind.Buffer, new(575, 261), 7),
        (EnemyKind.Crawler, new(620, 230), 8),
        (EnemyKind.Crawler, new(610, 258), 8),
        (EnemyKind.Armored, new(572, 272), 8.9),
        (EnemyKind.Runner, new(624, 204), 10)
    };

    private sealed record Projectile(Node2D Sprite, GamblerShot Shot, Vector2 Direction, float Range)
    {
        internal float Remaining { get; set; } = Range;
    }

    private static readonly GamblerEffect[] Kinds = Enum.GetValues<GamblerEffect>();
    private readonly Random _roundRandom = new();
    private readonly Random _effectRandom = new();
    private readonly List<Enemy> _enemies = new();
    private readonly List<Projectile> _projectiles = new();
    private readonly Dictionary<Vector2I, GamblerModule> _modules = new();
    private readonly Dictionary<Vector2I, Button> _cells = new();
    private readonly Dictionary<GamblerEffect, Texture2D> _icons = new();
    private readonly int[] _activations = new int[Kinds.Length];
    private readonly Dictionary<EnemyKind, PackedScene> _enemyScenes = new();
    private GamblerVisuals _art = null!;
    private GamblerEffects _effects = null!;
    private GamblerRevolver _revolver = new();
    private GamblerModule[] _cardsLinks = Array.Empty<GamblerModule>(), _revolverLinks = Array.Empty<GamblerModule>();
    private Node2D _actors = null!, _worldEffects = null!, _floorEffects = null!, _cardTemplate = null!, _roundTemplate = null!;
    private ItemList _options = null!;
    private SpinBox _luck = null!;
    private Label _life = null!, _ammo = null!, _feedback = null!;
    private int _spawned, _health;
    private double _time, _cardCooldown, _revolverCooldown;
    private bool _fighting;

    public override void _Ready()
    {
        _actors = GetNode<Node2D>("Field/Actors");
        _worldEffects = GetNode<Node2D>("Field/Effects");
        _floorEffects = GetNode<Node2D>("Field/FloorEffects");
        _cardTemplate = GetNode<Node2D>("Field/CardProjectile");
        _roundTemplate = GetNode<Node2D>("Field/RoundProjectile");
        _options = GetNode<ItemList>("Modules");
        _luck = GetNode<SpinBox>("Luck");
        _life = GetNode<Label>("Life");
        _ammo = GetNode<Label>("Ammo");
        _feedback = GetNode<Label>("Feedback");
        _art = new GamblerVisuals(_floorEffects, _worldEffects, BasePosition);
        foreach (var effect in Kinds)
        {
            var name = GamblerEffects.Rule(effect).ResourceName;
            string icon = $"res://assets/ui/pixel-svg/gambler/{name}.svg";
            if (ResourceLoader.Exists(icon) && GD.Load<Texture2D>(icon) is { } moduleIcon)
                _icons[effect] = moduleIcon;
        }
        foreach (Button button in GetNode<GridContainer>("Board").GetChildren())
        {
            var name = button.Name.ToString();
            var cell = new Vector2I(name[^2] - '0', name[^1] - '0');
            _cells.Add(cell, button);
            button.Pressed += () => ToggleCell(cell);
        }
        Put(GamblerEffect.Impact, new(1, 0));
        Put(GamblerEffect.Mark, new(2, 0));
        Put(GamblerEffect.QuickReload, new(4, 2));
        GetNode<Button>("Start").Pressed += StartBattle;
        GetNode<Button>("Stop").Pressed += ClearBattle;
        _luck.ValueChanged += _ => RefreshOptions();
        RefreshOptions();
        _options.Select(0);
        ClearBattle();
        if (OS.GetCmdlineUserArgs().Contains("--gambler-check")) Callable.From(Verify).CallDeferred();
    }

    private void RefreshOptions()
    {
        var selected = _options.GetSelectedItems();
        _options.Clear();
        foreach (var effect in Kinds)
        {
            int idx = _options.AddItem($"{ChineseNames[(int)effect]}  {GamblerEffects.Rule(effect).Chance((int)_luck.Value):0.#%}",
                _icons.GetValueOrDefault(effect));
            _options.SetItemTooltip(idx, Description(effect));
        }
        if (selected.Length > 0) _options.Select(selected[0]);
    }

    private static string Description(GamblerEffect effect) => effect switch
    {
        GamblerEffect.Impact => "击退普通敌人 32 像素，首次碰撞造成 100% 伤害。",
        GamblerEffect.GhostFlame => "在命中点留下 2 秒火区，每 0.5 秒造成 40% 伤害。",
        GamblerEffect.Execution => "处决受击后生命 ≤25% 的普通敌人。精英和 Boss 改为额外 50% 伤害。",
        GamblerEffect.Piercing => "继续穿过两只敌人，各造成 65% 伤害。",
        GamblerEffect.Mark => "标记 2 秒，另一把武器命中时消耗标记并额外造成 60% 伤害。",
        GamblerEffect.Gather => "最多将附近三只其他普通敌人拉近 18 像素。",
        GamblerEffect.Shield => "获得 1 点护盾，持续 3 秒，最多累积 3 点。",
        GamblerEffect.QuickReload => "只连接左轮。同一弹仓首次触发时，下次换弹缩短 0.35 秒。",
        GamblerEffect.Interrupt => "命中负巢虫或振翅虫的蓄力时，取消本次技能。",
        GamblerEffect.Bounty => "直接击杀首个目标或每处决一个目标，获得 1 矿石。无经验目标除外。",
        _ => ""
    };

    private void ToggleCell(Vector2I cell)
    {
        if (_fighting || CardsCells.Contains(cell) || RevolverCells.Contains(cell)) return;
        int[] selected = _options.GetSelectedItems();
        if (selected.Length == 0) return;
        var selectedEffect = Kinds[selected[0]];
        if (_modules.TryGetValue(cell, out var existing) && existing.Effect == selectedEffect)
            _modules.Remove(cell);
        else
        {
            var previous = _modules.Values.FirstOrDefault(module => module.Effect == selectedEffect);
            if (previous != null) _modules.Remove(previous.Cell);
            Put(selectedEffect, cell);
        }
        RefreshBoard();
    }

    private void Put(GamblerEffect effect, Vector2I cell) => _modules[cell] = new GamblerModule(effect, cell);

    private void RefreshBoard()
    {
        _cardsLinks = GamblerEffects.Links(CardsCells, _modules.Values, false).ToArray();
        _revolverLinks = GamblerEffects.Links(RevolverCells, _modules.Values, true).ToArray();
        foreach (var (cell, button) in _cells)
        {
            bool cards = CardsCells.Contains(cell);
            bool revolver = RevolverCells.Contains(cell);
            button.Disabled = _fighting || cards || revolver;
            button.Icon = null;
            button.Text = cell == CardsCells[0] ? "飞牌器" : cell == RevolverCells[0] ? "左轮" : "";
            button.Modulate = cards ? new Color("#c2e3e8") : revolver ? new Color("#ffcf92") : Colors.White;
            button.TooltipText = "";
            if (!_modules.TryGetValue(cell, out var module)) continue;
            bool linksCards = _cardsLinks.Contains(module);
            bool linksRevolver = _revolverLinks.Contains(module);
            button.Icon = _icons.GetValueOrDefault(module.Effect);
            if (button.Icon == null) button.Text = ChineseNames[(int)module.Effect];
            button.Modulate = linksCards && linksRevolver ? new Color("#bbdfb0") : linksCards ? new Color("#c2e3e8")
                : linksRevolver ? new Color("#ffcf92") : new Color("#a4a4ae");
            button.TooltipText = $"{ChineseNames[(int)module.Effect]}\n{Description(module.Effect)}";
        }
    }

    private void ClearBattle()
    {
        _fighting = false;
        foreach (var layer in new[] { _actors, _worldEffects, _floorEffects })
        foreach (var child in layer.GetChildren())
        {
            layer.RemoveChild(child);
            child.QueueFree();
        }
        _enemies.Clear();
        _projectiles.Clear();
        _art.Clear();
        Array.Clear(_activations);
        _revolver = new GamblerRevolver();
        _effects = new GamblerEffects(_enemies);
        _effects.Played += PlayEffect;
        _time = _cardCooldown = _revolverCooldown = 0;
        _spawned = 0;
        _health = 50;
        _feedback.Text = "";
        _luck.Editable = true;
        RefreshBoard();
        RefreshCounters();
    }

    private void StartBattle()
    {
        ClearBattle();
        _fighting = true;
        _luck.Editable = false;
        _revolver.BeginLoad(_roundRandom);
        RefreshBoard();
        RefreshCounters();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_fighting) return;
        _time += delta;
        double dt = delta;
        while (_spawned < Spawns.Length && Spawns[_spawned].Time <= _time)
        {
            var entry = Spawns[_spawned++];
            Spawn(entry.Kind, entry.Position);
        }

        _effects.Advance(dt);
        foreach (var enemy in _enemies.ToArray())
        {
            if (!enemy.IsAlive) continue;
            if (_time >= 14 && enemy.IsPatrolling)
                enemy.EndPatrol(new Vector2(BasePosition.X + 38, Mathf.Clamp(enemy.Position.Y, 193, 291)));
            _health = Math.Max(0, _health - _effects.Absorb(enemy.Advance((float)dt)));
            if (!enemy.AdvanceAbility((float)dt)) continue;
            if (enemy.Kind == EnemyKind.Summoner)
                enemy.PlayAbility(() => Spawn(EnemyKind.Crawler, enemy.Position + Vector2.Down * 18, rewards: false));
            else
                enemy.PlayAbility(() =>
                {
                    foreach (var ally in _enemies.Where(ally => ally.IsAlive && !ally.IsSupport).Take(3))
                        ally.ApplyEmpowerment();
                });
        }

        for (int i = _projectiles.Count - 1; i >= 0; i--)
        {
            var projectile = _projectiles[i];
            float step = Math.Min(projectile.Remaining, 520 * (float)dt);
            var contact = _effects.Ray(null, projectile.Sprite.Position, projectile.Direction, step).FirstOrDefault();
            if (contact.Enemy != null)
            {
                var position = projectile.Sprite.Position + projectile.Direction * contact.Distance;
                _effects.Hit(projectile.Shot, contact.Enemy, position, projectile.Direction);
            }
            projectile.Sprite.Position += projectile.Direction * step;
            projectile.Remaining -= step;
            if (contact.Enemy == null && projectile.Remaining > 0) continue;
            projectile.Sprite.QueueFree();
            _projectiles.RemoveAt(i);
        }
        foreach (var enemy in _enemies) enemy.ResolveKnockback();
        for (int i = _enemies.Count - 1; i >= 0; i--)
        {
            var enemy = _enemies[i];
            if (!enemy.CanResolveDefeat) continue;
            _enemies.RemoveAt(i);
            enemy.CreateTween().TweenCallback(Callable.From(enemy.QueueFree)).SetDelay(0.45);
        }

        _revolver.Advance(dt);
        _cardCooldown -= dt;
        _revolverCooldown -= dt;
        if (_cardCooldown <= 0)
        {
            var target = _enemies.Where(e => e.IsTargetable && e.Position.DistanceTo(CardsPosition) <= CardsRange)
                .OrderBy(e => e.Position.DistanceSquaredTo(CardsPosition)).FirstOrDefault();
            if (target != null)
            {
                Shoot(false, target, CardsPosition, CardsRange);
                _cardCooldown = 0.25;
            }
        }
        if (_revolverCooldown <= 0 && _revolver.Rounds > 0)
        {
            var target = _enemies.Where(e => e.IsTargetable && e.Position.DistanceTo(RevolverPosition) <= RevolverRange)
                .OrderByDescending(e => e.CurrentHealth).ThenBy(e => e.Position.DistanceSquaredTo(RevolverPosition)).FirstOrDefault();
            if (target != null)
            {
                Shoot(true, target, RevolverPosition, RevolverRange);
                _revolverCooldown = 0.55;
            }
        }
        _art.Update(_effects);
        if (_health == 0 || (_spawned == Spawns.Length && _enemies.Count == 0))
        {
            _fighting = false;
            foreach (var projectile in _projectiles) projectile.Sprite.QueueFree();
            _projectiles.Clear();
            _art.Clear();
            _feedback.Text = _health == 0 ? "失守" : "清场";
            _luck.Editable = true;
            RefreshBoard();
        }
        RefreshCounters();
    }

    private void Shoot(bool revolver, Enemy target, Vector2 position, float range)
    {
        var direction = position.DirectionTo(target.Position);
        var shot = GamblerEffects.Roll(revolver, revolver ? 28 : 4, revolver ? _revolverLinks : _cardsLinks,
            (int)_luck.Value, _effectRandom);
        if (revolver)
        {
            if (_revolver.Fire(shot.Has(GamblerEffect.QuickReload)))
                PlayEffect(new GamblerCue(GamblerEffect.QuickReload, position, direction));
            if (_revolver.Rounds == 0) _revolver.BeginLoad(_roundRandom);
        }
        var sprite = (Node2D)(revolver ? _roundTemplate : _cardTemplate).Duplicate();
        _art.AddFlightEffects(sprite, shot);
        _worldEffects.AddChild(sprite);
        sprite.Position = position;
        sprite.Rotation = direction.Angle();
        sprite.Show();
        _projectiles.Add(new Projectile(sprite, shot, direction, range));
    }

    private Enemy Spawn(EnemyKind kind, Vector2 position, int? health = null, bool rewards = true)
    {
        if (!_enemyScenes.TryGetValue(kind, out var scene))
        {
            string path = $"res://scenes/enemies/{kind}.tscn";
            scene = GD.Load<PackedScene>(ResourceLoader.Exists(path) ? path : "res://scenes/Enemy.tscn");
            _enemyScenes[kind] = scene;
        }
        var enemy = scene.Instantiate<Enemy>();
        _actors.AddChild(enemy);
        var stats = EnemyRoster.Stats(kind, 8);
        if (health is { } hp) stats = stats with { Health = hp };
        var contact = new Vector2(BasePosition.X + 38, Mathf.Clamp(position.Y, 193, 291));
        var patrol = new Vector2(480, 245);
        enemy.Configure(kind, stats, position, contact, patrol, grantsRewards: rewards);
        _enemies.Add(enemy);
        return enemy;
    }

    private void PlayEffect(GamblerCue cue)
    {
        var effect = cue.Effect;
        if (!cue.Repeat)
        {
            _activations[(int)effect]++;
            _feedback.Text = $"{ChineseNames[(int)effect]} ×{_activations[(int)effect]}";
        }
        _art.Play(cue, _effects);
    }

    private void RefreshCounters()
    {
        _life.Text = $"生命 {_health}　护盾 {_effects.Shield}　矿石 {_effects.BountyOre}";
        _ammo.Text = _revolver.IsLoading
            ? $"左轮　D6：{_revolver.Dice}　装弹 {_revolver.ReloadRemaining:0.0}s"
            : $"左轮　{new string('●', _revolver.Rounds)}{new string('○', 6 - _revolver.Rounds)}";
    }
}
