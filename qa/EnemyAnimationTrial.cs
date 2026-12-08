using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class EnemyAnimationTrial : Node
{
    public override async void _Ready()
    {
        var tree = GetTree();
        try
        {
            var game = GetNode<Main>("Game");
            var feedback = game.GetNode("Feedback");
            feedback.GetNode<AudioStreamPlayer>("Music").Stop();
            if (DisplayServer.GetName() == "headless")
                foreach (var sound in feedback.GetChildren().OfType<AudioStreamPlayer>())
                    sound.Stream = null;
            game.SetPhysicsProcess(false);
            await game.VerifyEnemyAnimations();
            GD.Print("ENEMY ANIMATION TRIAL PASSED");
            game.QueueFree();
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await ToSignal(tree.CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout);
            tree.Quit();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            tree.Quit(1);
        }
    }
}

public partial class Main
{
    internal async Task VerifyEnemyAnimations()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static AnimatedSprite2D Body(Enemy enemy) => enemy.GetNode<AnimatedSprite2D>(enemy.Kind.ToString());

        StartRun();
        while (_changingPage) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _random.Seed = 43102;
        _wave = 6;
        _time = 13f;
        _activeWave = Balance.ForWave(_wave);
        _nextWarningAt = float.PositiveInfinity;
        _baseStats = _baseStats with { BonusHealth = 300 };
        RefreshEquipmentStats();
        _health = MaxHealth;
        RefreshHeader();
        RefreshBattleStatus();
        var pulse = _weapons.Single();
        _weapons.Clear();
        var mounts = _devices.Values.Select(node => node.GetNodeOrNull<PulseMount>("Mount"))
            .OfType<PulseMount>().ToArray();
        var drill = _devices.Values.Select(node => node.GetNodeOrNull<AnimatedSprite2D>("Drill"))
            .OfType<AnimatedSprite2D>().Single();

        bool TouchesStartingDevice(Vector2 point)
        {
            if (mounts.Any(mount => mount.IsPixelOpaque(mount.ToLocal(point)) && !mount.HasBarrelClearanceAt(point)))
                return true;
            var frame = drill.SpriteFrames.GetFrameTexture(drill.Animation, drill.Frame);
            using var image = frame.GetImage();
            var pixel = (Vector2I)(drill.ToLocal(point) + frame.GetSize() * 0.5f).Floor();
            return new Rect2I(Vector2I.Zero, image.GetSize()).HasPoint(pixel) && image.GetPixelv(pixel).A > 0.5f;
        }

        var known = new HashSet<Enemy>();
        var contactKinds = new HashSet<EnemyKind>();
        var deaths = new HashSet<EnemyKind>();
        var summons = new List<int>();
        var targetsByCast = new Dictionary<int, HashSet<Enemy>>();
        int tick = 0, splitTick = -1, larvaeCount = 0, pendingDamage = 0;
        int lastBuffStop = -1, firstBuffStart = -1, firstSummonStart = -1;
        bool summonMoved = false, buffResumed = false, auraExpired = false;
        Vector2 buffPosition = default, summonStart = default;

        void Watch(Enemy enemy)
        {
            known.Add(enemy);
            var sprite = Body(enemy);
            Check(sprite.Visible && sprite.TextureFilter == CanvasItem.TextureFilterEnum.Nearest &&
                sprite.Scale == new Vector2(2, 2), $"Missing 2× authored sprite for {enemy.Kind}");
            var stats = EnemyRoster.Stats(enemy.Kind, _wave);
            sprite.FrameChanged += () =>
            {
                if (enemy.IsAlive && sprite.Animation == "attack" && sprite.Frame == 3)
                {
                    if (enemy.Kind == EnemyKind.Tank)
                    {
                        var head = sprite.ToGlobal(new Vector2(sprite.FlipH ? -16.5f : 16.5f, 1.5f));
                        Check(TouchesStartingDevice(head), "The tank dealt damage with its head outside the visible device");
                    }
                    if (contactKinds.Add(enemy.Kind))
                        GD.Print($"CONTACT {enemy.Kind} frame=4 tick={tick}");
                    pendingDamage += enemy.IsEmpowered ? BaseCombatStats.HealthLoss(stats.ContactDamage * 1.5m) : stats.ContactDamage;
                }
                if (sprite.Animation == "death" && sprite.Frame == 1 && deaths.Add(enemy.Kind))
                    GD.Print($"DEATH {enemy.Kind} tick={tick}");
            };
            enemy.EmpowermentChanged += active =>
            {
                Check(((ShaderMaterial)sprite.Material).GetShaderParameter("empowered").AsBool() == active,
                    "The visible tint did not follow the buff state");
                if (!active && enemy.IsAlive) auraExpired = true;
            };
            enemy.AllyEmpowered += ally =>
            {
                Check(sprite.Animation == "buff" && sprite.Frame == 3 && ally.IsEmpowered,
                    "Buff applied outside the wing-release frame");
                if (!targetsByCast.TryGetValue(tick, out var targets))
                {
                    targets = new HashSet<Enemy>();
                    targetsByCast.Add(tick, targets);
                    GD.Print($"BUFF frame=4 tick={tick}");
                }
                Check(targets.Add(ally), "Duplicate buff recipient in the same cast");
                Check(ally.GetChildren().OfType<AnimatedSprite2D>()
                    .Any(effect => effect.Animation == "receive" && effect.Frame == 0 && effect.IsPlaying()),
                    "The authored receiving effect did not start with the buff");
            };
        }

        Enemy Add(EnemyKind kind, Vector2 offset)
        {
            var enemy = SpawnEnemy(kind, SpawnCenter + offset);
            Watch(enemy);
            return enemy;
        }

        void Defeat(Enemy enemy, Vector2 direction)
        {
            enemy.Damaged -= ShowDamage;
            enemy.Hit(1000, direction);
        }

        var runner = Add(EnemyKind.Runner, new(-228, -40));
        var splitter = Add(EnemyKind.Splitter, new(-160, 98));
        var args = OS.GetCmdlineUserArgs();
        bool moveTankTarget = args.Contains("tank-moving-target");
        var tank = Add(EnemyKind.Tank, new(args.Contains("tank-west") ? -230 : 230,
            args.Contains("tank-north") ? -58 : 58));
        var summoner = Add(EnemyKind.Summoner, new(248, -145));
        var buffer = Add(EnemyKind.Buffer, new(232, 152));
        var summonSprite = Body(summoner);
        var bufferSprite = Body(buffer);
        var tankSprite = Body(tank);
        bool tankTargetMoved = false, tankRetargeted = false;
        float step = 1f / 60;

        // Allow the payout and wave-finish flash after the final scripted kill.
        for (tick = 1; tick <= 1020; tick++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (_phase == Phase.Settlement) break;
            if (moveTankTarget && !tankTargetMoved && tankSprite.Animation == "attack" && tankSprite.Frame == 2)
            {
                foreach (var device in _devices.Values) device.Position += Vector2.Up * 70;
                var head = tankSprite.ToGlobal(new Vector2(tankSprite.FlipH ? -16.5f : 16.5f, 1.5f));
                Check(!TouchesStartingDevice(head), "The moving-target trial did not open a gap");
                tankTargetMoved = true;
            }
            if (tankTargetMoved && tankSprite.Animation == "walk" && !contactKinds.Contains(EnemyKind.Tank))
                tankRetargeted = true;
            if (bufferSprite.Animation == "buff")
            {
                if (lastBuffStop != tick - 1)
                {
                    buffPosition = buffer.Position;
                    if (firstBuffStart < 0) firstBuffStart = tick;
                }
                Check(buffer.Position.IsEqualApprox(buffPosition), "Wing caster moved during the cast");
                lastBuffStop = tick;
            }
            else if (lastBuffStop > 0 && buffer.Position.DistanceTo(buffPosition) > 4)
                buffResumed = true;

            if (summonSprite.Animation == "summon")
            {
                if (firstSummonStart < 0)
                {
                    firstSummonStart = tick;
                    summonStart = summoner.Position;
                }
                if (summoner.Position.DistanceTo(summonStart) > 5) summonMoved = true;
            }

            int previousHealth = _health, previousLevel = _level;
            int expected = pendingDamage;
            pendingDamage = 0;
            _PhysicsProcess(step);
            Check(previousHealth - _health + (_level - previousLevel) * 5 == expected,
                $"Damage did not match the contact frame at tick {tick}");

            var arrivals = _enemies.Where(enemy => !known.Contains(enemy)).ToArray();
            foreach (var enemy in arrivals) Watch(enemy);
            int hatched = arrivals.Count(enemy => enemy.Kind == EnemyKind.Larva);
            if (hatched > 0)
            {
                Check(Body(splitter).Animation == "death" && Body(splitter).Frame == 3 && hatched == 3 && larvaeCount == 0,
                    "Larvae did not emerge together on the rupture frame");
                Check(splitter.ActionOrigin is { } rupture && arrivals.All(enemy =>
                    Mathf.IsEqualApprox(enemy.Position.DistanceTo(rupture - new Vector2(0, 6)), 12)),
                    "Larvae did not emerge around the authored ground anchor");
                larvaeCount = hatched;
                GD.Print($"SPLIT frame=4 larvae={hatched} tick={tick} elapsed={tick - splitTick}");
            }
            foreach (var troop in arrivals.Where(enemy => enemy.Kind is EnemyKind.Crawler or EnemyKind.Armored))
            {
                Check(summonSprite.Animation == "summon" && summonSprite.Frame == 3 && !troop.GrantsRewards,
                    "Reinforcement did not emerge on the open-sack frame");
                Check(summoner.ActionOrigin is { } hatch &&
                    (troop.Position + new Vector2(0, troop.IsArmored ? 16 : 10)).DistanceTo(hatch) < 3,
                    "Reinforcement did not emerge at the sack's ground anchor");
                summons.Add(tick);
                GD.Print($"SUMMON frame=4 kind={troop.Kind} tick={tick}");
            }

            switch (tick)
            {
                case 210:
                    splitTick = tick;
                    Defeat(splitter, Vector2.Right);
                    break;
                case 325:
                    Defeat(runner, Vector2.Right);
                    break;
                case 420:
                    var pivot = _actors.ToLocal(pulse.Aim.GlobalPosition);
                    pulse.Aim.LookAt(tank.GlobalPosition);
                    Fire(pulse, tank, pivot);
                    break;
                case 625:
                    Defeat(tank, Vector2.Left);
                    break;
                case 710:
                    foreach (var enemy in _enemies.Where(enemy => !enemy.IsSupport))
                        Defeat(enemy, Vector2.Up);
                    break;
                case 884:
                    Check(!summoner.IsPatrolling && !buffer.IsPatrolling && _phase == Phase.Fighting,
                        "Both support enemies should close in once the clock reaches zero");
                    Defeat(summoner, Vector2.Up);
                    Defeat(buffer, Vector2.Up);
                    break;
            }
        }

        Check(firstBuffStart >= 0 && targetsByCast.First().Key - firstBuffStart is >= 16 and <= 19 &&
            targetsByCast.First().Value.Count == 3 && targetsByCast.Values.All(targets => targets.Count <= 3) &&
            buffResumed && auraExpired,
            "Buff windup, recipients, resume, or expiry did not match the animation");
        Check(firstSummonStart >= 0 && summons.Count == 3 && summons[0] - firstSummonStart is >= 22 and <= 25 && summonMoved &&
            summons[1] - summons[0] is >= 179 and <= 181 && summons[2] - summons[1] is >= 179 and <= 181,
            "Summoning cadence, initial windup, or walking summon was incorrect");
        Check(larvaeCount == 3 && new[] { EnemyKind.Runner, EnemyKind.Splitter, EnemyKind.Larva, EnemyKind.Tank }
            .All(contactKinds.Contains) && new[] { EnemyKind.Runner, EnemyKind.Splitter, EnemyKind.Larva, EnemyKind.Tank,
            EnemyKind.Summoner, EnemyKind.Buffer }.All(deaths.Contains), "The run missed an attack or death animation");
        if (moveTankTarget)
        {
            Check(tankTargetMoved && tankRetargeted, "The tank did not cancel its strike and close the gap again");
            GD.Print("TANK MOVING TARGET PASSED");
        }
        Check(_phase == Phase.Settlement && _spawned == 0, "The independent scene did not finish without scheduled enemies");
        while (_changingPage) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print("Checked 2× native frames, timed effects, both patrols, attack damage, and settlement.");
    }
}
