using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class SpecialEnemyTrial : Node
{
    private const float Step = 1f / 60f;
    private static readonly Vector2 West = new(-290, 0), East = new(290, 0);
    private static readonly Vector2 North = new(0, -220), South = new(0, 220);
    private static readonly SpecialEnemyArena Arena = new(Vector2.Zero, new[] { West, East, North, South },
        point => point.Clamp(new Vector2(-72, -72), new Vector2(72, 72)));

    public override async void _Ready()
    {
        try
        {
            Check(DisplayServer.GetName() == "headless", "Run headless.");
            VerifyCharger();
            VerifyPlateback();
            VerifyResonator();
            VerifyFaultDrill();
            VerifyBroodQueen();
            VerifyEncounterWaves();
            var game = GetNode<Main>("Game");
            await game.VerifyEndlessFlow();
            await game.StopMusicForExit();
            game.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print("SPECIAL ENEMY TRIAL PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private static void VerifyEncounterWaves()
    {
        var rng = new RandomNumberGenerator { Seed = 43101 };
        var first = new HashSet<SpecialEnemyKind>();
        var second = new HashSet<SpecialEnemyKind>();
        var bosses = new HashSet<SpecialEnemyKind>();
        for (int draw = 0; draw < 64; draw++)
        {
            var firstElite = SpecialEnemyWaves.PickElite(8, rng, null)!.Value;
            var secondElite = SpecialEnemyWaves.PickElite(10, rng, firstElite.Kind)!.Value;
            Check(firstElite.Kind != secondElite.Kind, "An elite repeated in the same run.");
            first.Add(firstElite.Kind);
            second.Add(secondElite.Kind);
            bosses.Add(SpecialEnemyWaves.PickBoss(14, rng)!.Value.Kind);
        }
        Check(first.Count == 3 && first.SetEquals(second) && bosses.Count == 2 && !first.Overlaps(bosses),
            "Unexpected encounter pool.");

        var crawler = EnemyRoster.Stats(EnemyKind.Crawler, 24);
        Check(crawler.Health == 208 && crawler.ContactDamage == 5, "Endless 10 crawler growth");
        var larvae = EnemyRoster.Stats(EnemyKind.BroodLarva, 24);
        Check(larvae.Health == 79 && larvae.ContactDamage == 5, "Endless 10 brood growth");
        var encounter = SpecialEnemyWaves.PickBoss(24, rng)!.Value;
        var bossModel = new SpecialEnemy(encounter.Kind, West, Arena, encounter.Health, encounter.DamageMultiplier);
        bool drill = encounter.Kind == SpecialEnemyKind.FaultDrill;
        Check(bossModel.MaxHealth == (drill ? 10476 : 8865) && RunToStrike(bossModel).Strike.Damage == (drill ? 30 : 20),
            "Endless 10 boss growth");

        var horde = Balance.ForWave(12);
        Check(horde.DensityBasis == 132, "Campaign horde density");
        for (int index = 0; index < Balance.Waves.Length + 140; index++)
        {
            var wave = Balance.ForWave(index);
            int n = Balance.EndlessNumber(index);
            bool elite = SpecialEnemyWaves.PickElite(index, rng, null).HasValue;
            bool boss = SpecialEnemyWaves.PickBoss(index, rng).HasValue;
            Check(elite == (n > 0 ? n % 5 == 0 : index is 8 or 10), "Elite cadence");
            Check(boss == (n > 0 ? n % 10 == 0 : index == 14), "Boss cadence");
            int quota = n > 0 ? (int)Math.Round(120 * (1 + 0.04 * n)) : wave.DensityBasis;
            if (n > 0 && n % 7 == 0) quota = n < 21 ? 2 * quota : (3 * quota + 1) / 2;
            Check(wave.DensityBasis == quota, "Wave density basis");
            if (n > 0) Check(wave.Seconds == 60, "Endless wave duration");
            var slots = Enumerable.Range(1, wave.DensityBasis).Select(slot => EnemyRoster.KindAt(index, slot)).ToArray();
            foreach (var kind in slots.Distinct()) Check(EnemyRoster.Stats(kind, index).Health > 0, "Invalid health");

        }
    }

    private static void VerifyCharger()
    {
        var plain = Make(SpecialEnemyKind.Charger);
        var slowed = Make(SpecialEnemyKind.Charger);
        RunUntil(plain, SpecialEnemyState.ChargeWindup);
        RunUntil(slowed, SpecialEnemyState.ChargeWindup);
        Advance(plain, 47);
        Check(plain.State == SpecialEnemyState.ChargeWindup, "Charge windup ended prematurely.");
        RunUntil(plain, SpecialEnemyState.Charging);
        RunUntil(slowed, SpecialEnemyState.Charging);
        slowed.ApplyStasis(1.5f);
        var first = RunToStrike(plain);
        var second = RunToStrike(slowed);
        Check(first.Strike is { Damage: 12, IsContact: true } && second.Frames > first.Frames &&
            first.Strike.Target == Arena.NearestContact(West), "Charge damage, aim or stasis is wrong.");
        Check(RunToStrike(slowed).Strike.Damage == 4 && Advance(slowed, 300).All(hit => hit.Damage == 4),
            "Charger must switch to ordinary bites.");
    }

    private static void VerifyPlateback()
    {
        var enemy = Make(SpecialEnemyKind.Plateback);
        Check(enemy.Plates == 6 && enemy.Hit(8) == 4 && enemy.Hit(26) == 20, "Plate absorption is wrong.");
        for (int i = 0; i < 4; i++)
            Check(enemy.Hit(4) == 2, "One pellet should break one plate.");
        Check(enemy.Plates == 0 && enemy.Hit(26) == 26, "Bare abdomen still absorbs damage.");
    }

    private static void VerifyResonator()
    {
        var enemy = Make(SpecialEnemyKind.Resonator);
        var crawlers = Enumerable.Range(1, 6).Select(id => (id, West + new Vector2(id * 20, 0))).ToArray();
        Check(enemy.ResonatingCrawlers(crawlers).SequenceEqual(new[] { 1, 2, 3, 4 }) &&
            SpecialEnemy.ResonanceSpeedMultiplier == 1.35f, "Resonance must select four nearby crawlers.");
        crawlers[0] = (1, East);
        Check(enemy.ResonatingCrawlers(crawlers).SequenceEqual(new[] { 2, 3, 4, 5 }),
            "A crawler that leaves the radius must lose resonance.");
        enemy.Hit(150);
        Check(!enemy.ResonatingCrawlers(crawlers).Any(), "Dead resonator still grants its aura.");
    }

    private static void VerifyFaultDrill()
    {
        var enemy = Make(SpecialEnemyKind.FaultDrill);
        Check(RunToStrike(enemy).Strike is { Damage: 24, IsContact: true }, "First drilling hit is wrong.");
        Check(enemy.Hit(188) == 188 && enemy.IsTargetable, "Burrow began above 55%.");
        enemy.Hit(1);
        Check(enemy is { State: SpecialEnemyState.Burrowing, IsTargetable: false, IsAlive: true } &&
            enemy.ActionTarget == East && enemy.Hit(100) == 0, "Burrowing needs a warning and no hitbox.");
        Check(Advance(enemy, 70).Count == 0 && enemy.State == SpecialEnemyState.Burrowing,
            "Burrow ended too early or produced damage.");
        RunUntil(enemy, SpecialEnemyState.Approaching);
        Check(enemy.Position == East && enemy.IsTargetable, "Boss did not surface on the opposite side.");
        enemy.Hit(200);
        Check(RunToStrike(enemy).Strike.Target == Arena.NearestContact(East), "Exit must retarget equipment.");
    }

    private static void VerifyBroodQueen()
    {
        var enemy = Make(SpecialEnemyKind.BroodQueen);
        RunUntil(enemy, SpecialEnemyState.SpitWindup);
        Check(Mathf.IsEqualApprox(enemy.Position.DistanceTo(Arena.NearestContact(West)), 95f),
            "Queen should stop within short-range weapon reach.");
        Check(Advance(enemy, 59).Count == 0 &&
            RunToStrike(enemy).Strike is { Damage: 16, IsContact: false }, "Spit hit or telegraph is wrong.");
        var broods = new List<BroodSpawn>();
        enemy.BroodHatched += broods.Add;
        enemy.Hit(194);
        Check(enemy.State != SpecialEnemyState.Hatching, "First brood triggered above 70%.");
        enemy.Hit(1);
        Check(enemy.State == SpecialEnemyState.Hatching && enemy.PendingBrood != null,
            "First brood did not start at 70%.");
        enemy.Hit(228);
        Check(broods.Count == 0 && Advance(enemy, 47).Count == 0 && broods.Count == 0,
            "Brood should warn before spawning.");
        Advance(enemy, 120);
        Check(enemy.BroodsHatched == 2 && broods.Count == 2 &&
            broods.All(brood => brood.Left != brood.Right &&
                new[] { brood.Left, brood.Right }.ToHashSet().SetEquals(new[] { North, South })) &&
            BroodSpawn.LarvaePerSide * broods.Count * 2 == 12 && BroodSpawn.LarvaHealth == 44,
            "A threshold skip must still hatch two broods on distinct flanks.");
        Advance(enemy, 300);
        Check(broods.Count == 2, "Queen hatched a third brood.");

        var killed = Make(SpecialEnemyKind.BroodQueen);
        killed.BroodHatched += broods.Add;
        killed.Hit(195);
        killed.Hit(650);
        Check(Advance(killed, 120).Count == 0 && broods.Count == 2 && killed.PendingBrood == null,
            "Queen death must cancel a pending hatch and all attacks.");
    }

    private static SpecialEnemy Make(SpecialEnemyKind kind) => new(kind, West, Arena);

    private static void RunUntil(SpecialEnemy enemy, SpecialEnemyState state)
    {
        for (int i = 0; i < 600 && enemy.State != state; i++) enemy.Advance(Step);
        Check(enemy.State == state, $"Enemy failed to enter {state}.");
    }

    private static (EnemyStrike Strike, int Frames) RunToStrike(SpecialEnemy enemy)
    {
        for (int frame = 1; frame <= 600; frame++)
            if (enemy.Advance(Step) is { } hit) return (hit, frame);
        throw new InvalidOperationException("Enemy failed to strike.");
    }

    private static List<EnemyStrike> Advance(SpecialEnemy enemy, int frames)
    {
        var hits = new List<EnemyStrike>();
        for (int i = 0; i < frames; i++)
            if (enemy.Advance(Step) is { } hit) hits.Add(hit);
        return hits;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}


public partial class Main
{
    internal async Task VerifyEndlessFlow()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        async Task WaitForPage()
        {
            while (_changingPage) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        async Task Press(Button button)
        {
            Check(button.IsVisibleInTree() && !button.Disabled, "Inaccessible button " + button.Name);
            button.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForPage();
        }
        async Task ClearFinalWave()
        {
            StartRun();
            await WaitForPage();
            _wave = Balance.Waves.Length - 1;
            GainExperience(6);
            FinishWave(true);
            await WaitForPage();
            await Press(_continue);
            Check(_screen.Name == "Results", "Campaign victory did not open results");
        }

        SetPhysicsProcess(false);
        await ClearFinalWave();
        await Press(GetNode<Button>("Results/Menu"));
        Check(_phase == Phase.Menu, "Ending the campaign did not return to the menu");
        await ClearFinalWave();
        var kit = _backpack.Items.ToArray();
        var gold = _gold;
        await Press(GetNode<Button>("Results/Endless"));
        Check(_screen.Name == "WaveRewards" && _pendingRewards == 1, "Lost the final wave reward");
        await Press(_picks[Array.FindIndex(_offers, offer => offer != Upgrade.Cell)]);
        Check(_screen.Name == "Shop" && _wave == 15 && _gold == gold && _backpack.Items.SequenceEqual(kit),
            "Entering endless lost the shop, wave number, ore or loadout");

        var openingTotals = new HashSet<int>();
        var openingPacks = new HashSet<int>();
        var indices = new[] { 0, 0, 0, 0, 8, 10, 12, 15, 19, 21, 24, 49, 84 };
        for (int trial = 0; trial < indices.Length; trial++)
        {
            _wave = indices[trial];
            _random.Seed = (ulong)(43121 + trial);
            int n = Balance.EndlessNumber(_wave);
            await Press(_action);
            var wave = _activeWave;
            int specialsAtStart = _enemies.Count(e => e.Special != null);
            Check(specialsAtStart == (n > 0 && n % 10 == 0 ? 2 : 0), "Opening boss/elite overlap");
            float lastArrival = 0;
            for (int frame = 0; frame < wave.Seconds * 60; frame++)
            {
                float elapsed = frame / 60f;
                _time = wave.Seconds - elapsed;
                int before = _spawned;
                UpdateSpawner();
                if (_spawned > before)
                {
                    lastArrival = elapsed;
                    if (_wave == 0)
                    {
                        openingPacks.Add(_spawned - before);
                        var pack = _enemies.TakeLast(_spawned - before).ToArray();
                        Check(pack.All(enemy => enemy.Position.DistanceTo(pack[0].Position) < 53),
                            "An opening pack was split between entrances");
                    }
                }
                if (wave.TimedElite && (frame == 1199 || frame == 1200))
                    Check((_eliteActor != null) == (frame == 1200), "Elite missed its 20-second arrival");
            }
            if (_wave == 0) openingTotals.Add(_spawned);
            int expected = (Balance.HasElite(_wave) ? 1 : 0) + (Balance.HasBoss(_wave) ? 1 : 0);
            Check(_enemies.Count(e => e.Special != null) == expected && _spawned > 0 &&
                _enemies.Count == expected + _spawned && wave.Seconds - lastArrival < 4,
                $"Wrong timed spawns on wave {_wave + 1}");
            GD.Print($"TIMED_SPAWNS,{_wave + 1},{_spawned},{lastArrival:F2},{expected}");
            if (n == 70) break;
            FinishWave(true);
            await WaitForPage();
            await Press(_continue);
            Check(_phase == Phase.Preparing && _screen.Name == "Shop", "Endless clear did not advance");
        }
        Check(openingTotals.Count > 1 && openingPacks.Contains(1) && openingPacks.Contains(3),
            "Opening wave did not vary totals, solo enemies and three-enemy packs across seeds");
        _health = 0;
        FinishWave(false);
        await WaitForPage();
        Check(_screen.Name == "Results" && !GetNode<Button>("Results/Endless").Visible, "Loss offered endless");
    }
}
