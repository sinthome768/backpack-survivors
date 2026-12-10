using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class EnemyTrial : Node
{
    public override async void _Ready()
    {
        var tree = GetTree();
        try
        {
            if (DisplayServer.GetName() != "headless") throw new InvalidOperationException("Run headless.");
            var game = GetNode<Main>("Game");
            game.GetNode<AudioStreamPlayer>("Feedback/Music").Stop();
            game.SetPhysicsProcess(false);
            await game.VerifyEnemyBehaviors();
            GD.Print("ENEMY TRIAL PASSED");
            foreach (var player in game.FindChildren("*", "AudioStreamPlayer").OfType<AudioStreamPlayer>())
                player.Stop();
            game.QueueFree();
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            // Accelerated frames do not advance the dummy audio mixer's real-time clock.
            await Task.Delay(250);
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
    internal async Task VerifyEnemyBehaviors()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        StartRun();
        while (_changingPage) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(EnemyRoster.Stats(EnemyKind.Crawler, 0, RunDifficulty.Levels[5]).Health == 8 &&
            EnemyRoster.Stats(EnemyKind.Crawler, 1, RunDifficulty.Levels[5]).Health == 15 &&
            EnemyRoster.Stats(EnemyKind.Armored, 1, RunDifficulty.Levels[5]).Health == 30, "Opening health");
        Check(EnemyRoster.Stats(EnemyKind.Crawler, 4).Health == 47 &&
            EnemyRoster.Stats(EnemyKind.Crawler, 5).Health == 55 &&
            EnemyRoster.Stats(EnemyKind.Splitter, 8).Health == 73 &&
            EnemyRoster.Stats(EnemyKind.Splitter, 9).Health == 83 &&
            EnemyRoster.Stats(EnemyKind.Crawler, 14).Health == 128 &&
            EnemyRoster.Stats(EnemyKind.BroodLarva, 14).Health == 48 &&
            EnemyRoster.Stats(EnemyKind.Crawler, 15).Health == 123, "Campaign health ramp and endless reset");
        _wave = 6;
        _random.Seed = 43102;
        _weapons.Clear();
        var runner = SpawnEnemy(EnemyKind.Runner, SpawnPoints[5]);
        var tank = SpawnEnemy(EnemyKind.Tank, SpawnPoints[5]);
        var crawler = SpawnEnemy(EnemyKind.Crawler, SpawnPoints[5]);
        var armored = SpawnEnemy(EnemyKind.Armored, SpawnPoints[5]);
        var summoner = SpawnEnemy(EnemyKind.Summoner, SpawnPoints[2]);
        var buffer = SpawnEnemy(EnemyKind.Buffer, SpawnPoints[8]);
        Check(tank.IsArmored && runner.HitRadius < crawler.HitRadius, "Armor or runner hit radius");
        Check(Mathf.IsEqualApprox(runner.Position.DistanceTo(runner.PredictPosition(1)), 150) &&
            Mathf.IsEqualApprox(tank.Position.DistanceTo(tank.PredictPosition(1)), 32), "Runner or tank speed");
        tank.Hit(244, Vector2.Zero);
        Check(tank.CurrentHealth == 1, "Wave 7 tank health");

        var predicted = summoner.PredictPosition(2.9f);
        summoner.Advance(2.9f);
        Check(summoner.IsPatrolling && summoner.Position.IsEqualApprox(predicted) &&
            !summoner.Position.IsEqualApprox(SpawnPoints[2]), "Patrol movement or prediction");
        AdvanceEnemyAbilities(1.99f);
        Check(_enemies.Count == 6 && !_enemies.Any(e => e.IsEmpowered), "Early support cast");
        AdvanceEnemyAbilities(0.01f);
        Check(_enemies.Count(e => e.IsEmpowered) == 3 && !summoner.IsEmpowered && !buffer.IsEmpowered,
            "Buff must target exactly three distinct combat enemies");
        AdvanceEnemyAbilities(1);
        Check(_enemies.Count == 7 && !_enemies.Last().GrantsRewards && _spawned == 0, "First summon or scheduled quota");
        AdvanceEnemyAbilities(3);
        AdvanceEnemyAbilities(3);
        AdvanceEnemyAbilities(3);
        Check(_enemies.Count == 9 && _enemies.Skip(6).All(e => e.Kind is EnemyKind.Crawler or EnemyKind.Armored),
            "Summon limit or summon roster");

        runner.ApplyEmpowerment();
        Check(Mathf.IsEqualApprox(runner.Position.DistanceTo(runner.PredictPosition(1)), 180), "Empowered speed");
        runner.ApplyStasis(0.5f);
        Check(Mathf.IsEqualApprox(runner.Position.DistanceTo(runner.PredictPosition(1)), 148.5f), "Overlapping speed effects");
        runner.Advance(1.25f);
        runner.ApplyEmpowerment();
        runner.Advance(1);
        Check(runner.IsEmpowered, "Empowerment refresh");
        var sprite = runner.GetNodeOrNull<AnimatedSprite2D>("Runner") ?? runner.GetNode<AnimatedSprite2D>("Crawler");
        Check(sprite.Animation == "attack", "Runner must attack after reaching the equipment");
        sprite.Frame = 3;
        Check(runner.Advance(0) == 5, "Empowered damage rounding on the contact frame");
        runner.Advance(1.1f);
        Check(!runner.IsEmpowered, "Empowerment expiration");

        foreach (var enemy in _enemies.Where(e => e != summoner)) enemy.Hit(1000, Vector2.Zero);
        RemoveDefeated();
        Check(_waveExperience == 9 && _actors.GetChildren().OfType<Enemy>().Count(e => !e.IsAlive && e.GrantsRewards) == 5, "Generated summons awarded experience or wrecks");
        _time = 0.01f;
        _PhysicsProcess(0.02);
        Check(!summoner.IsPatrolling && _phase == Phase.Fighting, "Patrol should end during cleanup");
        var before = summoner.Position;
        summoner.Advance(10);
        Check(summoner.Position.DistanceTo(EnemyContact(summoner.Position)) < 27 && summoner.Position != before,
            "The support enemy must come within close-range fire during cleanup");

        summoner.Hit(1000, Vector2.Zero);
        RemoveDefeated();
        var origin = SpawnPoints[2];
        var splitter = SpawnEnemy(EnemyKind.Splitter, origin);
        int beforeSplit = _waveExperience;
        splitter.Hit(54, Vector2.Zero);
        Check(splitter.IsAlive, "Wave 7 splitter health");
        splitter.Hit(1, Vector2.Zero);
        _PhysicsProcess(1.0 / 60);
        Check(_phase == Phase.Fighting && _enemies.Count == 3 &&
            _enemies.All(e => e.Kind == EnemyKind.Larva && e.Position.DistanceTo(origin) <= 12.01f),
            "Last enemy must split in place and postpone settlement");
        foreach (var larva in _enemies)
        {
            larva.Hit(14, Vector2.Zero);
            Check(larva.IsAlive, "Wave 7 larva health");
            larva.Hit(1, Vector2.Zero);
        }
        _PhysicsProcess(1.0 / 60);
        Check(_phase == Phase.Cleared && _waveExperience == beforeSplit + 1 && _actors.GetChildren().OfType<Enemy>().Count(e => !e.IsAlive && e.GrantsRewards) == 7 && _spawned == 0,
            "Larval cleanup must allow settlement without extra rewards or scheduled spawns");
        while (_phase == Phase.Cleared || _changingPage)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(_phase == Phase.Settlement, "Settlement did not finish after the last larva died");

        var scatter = Module.Expansion.Single(module => module.DeviceScene == "ScatterGun");
        _backpack.Add(new PlacedModule(scatter, new Vector2I(0, 0)));
        _phase = Phase.Preparing;
        StartWave();
        while (_changingPage) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var pulseWeapon = _weapons.Single(weapon => weapon.Module.FiresPulseBolt);
        var scatterWeapon = _weapons.Single(weapon => weapon.Module == scatter);
        var pulsePivot = _actors.ToLocal(pulseWeapon.Aim.GlobalPosition);
        var scatterPivot = _actors.ToLocal(scatterWeapon.Aim.GlobalPosition);

        void CheckShot(Weapon weapon, Enemy enemy, int expectedHits, float expectedDistance, float recovery = 0)
        {
            var origin = enemy.Position;
            var pivot = _actors.ToLocal(weapon.Aim.GlobalPosition);
            weapon.Aim.LookAt(enemy.GlobalPosition);
            int hits = 0;
            enemy.Damaged += (_, _) => hits++;
            Fire(weapon, enemy, pivot);
            var targets = new[] { enemy };
            for (int i = _pulseBolts.Count - 1; i >= 0; i--)
            {
                var bolt = _pulseBolts[i];
                Check(bolt.Advance(0.1f, targets, out var hit) && hit == enemy, "Fixture projectile must hit");
                bolt.QueueFree();
            }
            _pulseBolts.Clear();
            enemy.ResolveKnockback();
            if (expectedDistance > 0)
            {
                float halfSlide = Enemy.KnockbackSlideSeconds / 2;
                var midpoint = enemy.PredictPosition(halfSlide);
                enemy.Advance(halfSlide);
                Check(enemy.Position.IsEqualApprox(midpoint) &&
                    Mathf.Abs(enemy.Position.DistanceTo(origin) - expectedDistance / 2) < 0.001f,
                    "Knockback must move through the predicted midpoint");
                enemy.Advance(halfSlide);
                var landing = enemy.Position;
                Check(enemy.PredictPosition(recovery - 0.001f).IsEqualApprox(landing),
                    "Prediction must include the recovery pause");
                enemy.Advance(recovery - 0.001f);
                Check(enemy.Position == landing, "Enemy moved before recovery ended");
            }
            float distance = enemy.Position.DistanceTo(origin);
            Check(hits == expectedHits && Mathf.Abs(distance - expectedDistance) < 0.001f,
                $"{weapon.Module.DeviceScene} vs {enemy.Kind}: {hits} hits and {distance:0.####} px, " +
                $"expected {expectedHits} hits and {expectedDistance} px");
        }

        CheckShot(pulseWeapon, SpawnEnemy(EnemyKind.Crawler, pulsePivot + Vector2.Right * 8), 1, 6, 0.10f);
        CheckShot(pulseWeapon, SpawnEnemy(EnemyKind.Armored, pulsePivot + Vector2.Right * 8), 1, 3, 0.05f);
        CheckShot(scatterWeapon, SpawnEnemy(EnemyKind.Crawler, scatterPivot + Vector2.Right * 8), 3, 24, 0.22f);
        CheckShot(scatterWeapon, SpawnEnemy(EnemyKind.Armored, scatterPivot + Vector2.Right * 8), 3, 12, 0.11f);
        foreach (var kind in new[] { SpecialEnemyKind.Charger, SpecialEnemyKind.FaultDrill })
        {
            var actor = SpawnEncounter(new SpecialEnemyEncounter(kind, 100, 1), scatterPivot + Vector2.Right * 8);
            CheckShot(scatterWeapon, actor, 3, 0);
        }

        var attacker = SpawnEnemy(EnemyKind.Crawler, SpawnPoints[5]);
        attacker.Advance(10);
        var body = attacker.GetNode<AnimatedSprite2D>("Crawler");
        Check(body.Animation == "attack", "Fixture must reach its attack position");
        var contact = attacker.Position;
        attacker.Hit(1, Vector2.Right, StartingWeapon.Knockback);
        attacker.ResolveKnockback();
        float recoilThenPause = Enemy.KnockbackSlideSeconds + StartingWeapon.Knockback.RecoverySeconds;
        Check(attacker.Advance(recoilThenPause - 0.01f) == 0 &&
            body.Animation == "walk" && !body.IsPlaying() &&
            attacker.Position.IsEqualApprox(contact + Vector2.Right * 6),
            "Knocked-back attacker must pause at the landing position");
        attacker.Advance(0.02f);
        Check(body.IsPlaying() && attacker.Position.X < contact.X + 6 && attacker.Position.X > contact.X,
            "Knocked-back attacker must walk back after recovery");
        attacker.Advance(1);
        Check(body.Animation == "attack" && attacker.Position.IsEqualApprox(contact),
            "Knocked-back attacker must resume attacking when it reaches the base");
    }
}
