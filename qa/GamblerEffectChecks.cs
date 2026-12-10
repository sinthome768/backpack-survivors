using System;
using System.Linq;
using Godot;

public partial class GamblerEffectTrial
{
    private sealed class FixedRolls(params int[] values) : Random
    {
        private int _index;
        public override int Next(int minValue, int maxValue) => values[_index++];
        public override double NextDouble() => 0;
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
    }

    private async void Verify()
    {
        try
        {
            Check(DisplayServer.GetName() == "headless", "Run gambler verification in headless mode.");
            VerifyRatesAndLinks();
            VerifyEffects();
            VerifySynergies();
            VerifyReload();
            VerifyBoardControls();
            if (OS.GetCmdlineUserArgs().Contains("--gambler-art-check"))
            {
                VerifyFlightLayers();
                Check(_art.Scenes.Count == Kinds.Length && _icons.Count == Kinds.Length, "All effect resources are present");
                foreach (var effect in Kinds)
                {
                    var visual = _art.Scenes[effect].Instantiate<Node2D>();
                    _worldEffects.AddChild(visual);
                    var sprite = visual.GetNode<AnimatedSprite2D>("Sprite");
                    Check(sprite.SpriteFrames.GetFrameCount(sprite.Animation) > 1 && sprite.IsPlaying(), $"Animation: {effect}");
                    visual.QueueFree();
                }
            }

            GetNode<Button>("Start").EmitSignal(BaseButton.SignalName.Pressed);
            for (int frame = 0; frame < 2400 && _fighting; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Check(!_fighting && _spawned > 0 && _activations.Sum() > 0, "Independent battle and proc feedback");
            GD.Print("GAMBLER EFFECT TRIAL PASSED (10 effects, four luck values, loadout links, D6 reload and battle)");
            ClearBattle();
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private void VerifyBoardControls()
    {
        var shared = new Vector2I(1, 2);
        var revolverOnly = new Vector2I(4, 3);
        _options.Select((int)GamblerEffect.Bounty);
        _cells[shared].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_cardsLinks.Any(module => module.Effect == GamblerEffect.Bounty) &&
            _revolverLinks.Any(module => module.Effect == GamblerEffect.Bounty), "Placed module links to both weapons");
        _cells[revolverOnly].EmitSignal(BaseButton.SignalName.Pressed);
        Check(!_modules.ContainsKey(shared) && !_cardsLinks.Any(module => module.Effect == GamblerEffect.Bounty) &&
            _revolverLinks.Any(module => module.Effect == GamblerEffect.Bounty),
            "Clicking another cell moves the module");
        _cells[revolverOnly].EmitSignal(BaseButton.SignalName.Pressed);
        Check(!_modules.Values.Any(module => module.Effect == GamblerEffect.Bounty), "Clicking the occupied cell removes the module");
    }

    private static void VerifyRatesAndLinks()
    {
        int[] luck = { 2, 6, 10, 12 };
        double[,] expected =
        {
            { .1111, .20, .30, .30 }, { .0909, .1429, .3333, .45 }, { .0714, .10, .1667, .25 },
            { .10, .1667, .45, .45 }, { .125, .25, .35, .35 }, { .0833, .125, .25, .35 },
            { .0769, .1111, .20, .30 }, { .1667, .25, .50, .55 }, { .20, .3333, .60, .60 },
            { .0714, .10, .1667, .25 }
        };
        foreach (var effect in Kinds)
        for (int i = 0; i < luck.Length; i++)
            Check(Math.Abs(GamblerEffects.Rule(effect).Chance(luck[i]) - expected[(int)effect, i]) < 0.0001, $"{effect} at luck {luck[i]}");
        var shared = new GamblerModule(GamblerEffect.GhostFlame, new(1, 0));
        var diagonal = new GamblerModule(GamblerEffect.Impact, new(2, 0));
        var reload = new GamblerModule(GamblerEffect.QuickReload, new(0, 0));
        var modules = new[] { shared, diagonal, reload };
        var cards = new Vector2I[] { new(0, 1), new(1, 1) };
        var revolver = new Vector2I[] { new(0, -1), new(1, -1) };
        Check(GamblerEffects.Links(cards, modules, false).SequenceEqual(new[] { shared }), "Card links and quick-reload compatibility");
        Check(GamblerEffects.Links(revolver, modules, true).SequenceEqual(new[] { shared, reload }), "Revolver links and shared module");
        var doubled = GamblerEffects.Roll(false, 4, new[] { shared, shared with { Cell = new Vector2I(0, 0) } }, 0, new FixedRolls());
        Check(doubled.Triggered.Length == 1 && doubled.Has(GamblerEffect.GhostFlame), "One roll per linked effect type");
    }

    private void VerifyEffects()
    {
        Enemy Make(float x, float y = 245, int health = 100, EnemyKind kind = EnemyKind.Crawler, bool rewards = true) =>
            Spawn(kind, new Vector2(x, y), health, rewards);
        void Hit(Enemy target, decimal damage, bool revolver, params GamblerEffect[] effects) =>
            _effects.Hit(new GamblerShot(revolver, damage, effects.Select(effect => new GamblerModule(effect, default)).ToArray()),
                target, target.Position, Vector2.Right);

        var primary = Make(255);
        var collision = Make(282);
        Hit(primary, 20, false, GamblerEffect.Impact);
        primary.ResolveKnockback();
        primary.Advance(Enemy.KnockbackSlideSeconds);
        Check(primary.Position.IsEqualApprox(new Vector2(287, 245)) && collision.CurrentHealth == 80, "Impact displacement and collision");
        var armor = Make(255, 320, kind: EnemyKind.Armored);
        Hit(armor, 20, false, GamblerEffect.Impact);
        armor.ResolveKnockback();
        armor.Advance(Enemy.KnockbackSlideSeconds);
        Check(armor.Position.IsEqualApprox(new Vector2(271, 320)), "Armored impact resistance");
        ClearBattle();

        primary = Make(275);
        Hit(primary, 10, false, GamblerEffect.GhostFlame);
        Hit(primary, 20, true, GamblerEffect.GhostFlame);
        _effects.Advance(0.49);
        Check(primary.CurrentHealth == 70, "Ghost flame cadence before first tick");
        _effects.Advance(0.01);
        Check(primary.CurrentHealth == 62, "Only strongest overlapping ghost flame");
        _effects.Advance(1.5);
        _effects.Advance(0.5);
        Check(primary.CurrentHealth == 38, "Four ghost-flame ticks total");
        ClearBattle();

        primary = Make(275);
        primary.Hit(70, Vector2.Right);
        Hit(primary, 5, false, GamblerEffect.Execution, GamblerEffect.Bounty);
        Check(!primary.IsAlive && _effects.BountyOre == 1, "Execution threshold and execution bounty");
        var special = GD.Load<PackedScene>("res://scenes/enemies/SpecialEnemy.tscn").Instantiate<Enemy>();
        _actors.AddChild(special);
        var entry = new Vector2(300, 245);
        special.ConfigureSpecial(new SpecialEnemyEncounter(SpecialEnemyKind.BroodQueen, 100, 3), entry,
            new SpecialEnemyArena(BasePosition, new[] { entry }, _ => BasePosition));
        _enemies.Add(special);
        special.Hit(70, Vector2.Right);
        Hit(special, 5, true, GamblerEffect.Execution);
        Check(special.IsAlive && special.CurrentHealth == 22, "Boss execution bonus without instant kill");
        ClearBattle();

        primary = Make(255);
        var second = Make(285);
        var third = Make(308);
        var fourth = Make(330);
        Hit(primary, 20, true, GamblerEffect.Piercing);
        Check(primary.CurrentHealth == 80 && second.CurrentHealth == 87 && third.CurrentHealth == 87 &&
            fourth.CurrentHealth == 100, "Piercing chooses next two targets");
        ClearBattle();

        primary = Make(255);
        Hit(primary, 10, false, GamblerEffect.Mark);
        Hit(primary, 10, false);
        Check(_effects.HasMark(primary) && primary.CurrentHealth == 80, "Originating weapon cannot consume mark");
        Hit(primary, 10, true);
        Check(!_effects.HasMark(primary) && primary.CurrentHealth == 64, "Other weapon consumes mark for 60% damage");
        Hit(primary, 10, false, GamblerEffect.Mark);
        _effects.Advance(2);
        Check(!_effects.HasMark(primary), "Mark duration");
        ClearBattle();

        primary = Make(260, 245);
        second = Make(290, 245);
        third = Make(260, 277);
        fourth = Make(224, 245);
        var fifth = Make(260, 286);
        Hit(primary, 4, false, GamblerEffect.Gather);
        foreach (var enemy in new[] { second, third, fourth, fifth })
        {
            enemy.ResolveKnockback();
            if (enemy != fifth) enemy.Advance(Enemy.KnockbackSlideSeconds);
        }
        Check(second.Position.IsEqualApprox(new Vector2(272, 245)) && third.Position.IsEqualApprox(new Vector2(260, 259)) &&
            fourth.Position.IsEqualApprox(new Vector2(242, 245)) && fifth.Position.IsEqualApprox(new Vector2(260, 286)),
            "Gather draws exactly the three closest enemies");
        ClearBattle();

        primary = Make(255);
        for (int i = 0; i < 4; i++) Hit(primary, 4, false, GamblerEffect.Shield);
        Check(_effects.Shield == 3 && _effects.Absorb(2) == 0 && _effects.Shield == 1, "Shield cap and absorption");
        _effects.Advance(3);
        Check(_effects.Shield == 0 && _effects.Absorb(4) == 4, "Shield expiration");
        ClearBattle();

        var caster = Make(255, kind: EnemyKind.Summoner);
        bool released = false;
        Check(caster.AdvanceAbility(3), "Summoner enters windup");
        caster.PlayAbility(() => released = true);
        Check(caster.CastingSupport, "Summoner casting animation");
        Hit(caster, 4, false, GamblerEffect.Interrupt);
        Check(!released && !caster.CastingSupport && !caster.AdvanceAbility(2.9f) && caster.AdvanceAbility(0.1f),
            "Interrupt cancels release and restarts full cooldown");
        ClearBattle();

        for (int i = 0; i < 4; i++)
            Hit(Make(240 + i * 25, health: 10), 28, true, GamblerEffect.Bounty);
        Check(_effects.BountyOre == 4, "No bounty cap per wave");
        var otherBounty = new GamblerModule(GamblerEffect.Bounty, Vector2I.Right);
        var generated = Make(240, health: 10, rewards: false);
        _effects.Hit(new GamblerShot(true, 28, new[] { otherBounty }), generated, generated.Position, Vector2.Right);
        Check(_effects.BountyOre == 4, "Generated enemies do not pay a bounty");
        var eligible = Make(270, health: 10);
        var shot = new GamblerShot(true, 28, new[] { otherBounty });
        _effects.Hit(shot, eligible, eligible.Position, Vector2.Right);
        var another = Make(300, health: 10);
        _effects.Hit(shot, another, another.Position, Vector2.Right);
        Check(_effects.BountyOre == 5 && another.IsAlive, "A shot resolves only once");
        ClearBattle();
    }

    private static GamblerShot TestShot(params GamblerEffect[] effects) =>
        new(true, 20, effects.Select(e => new GamblerModule(e, default)).ToArray());

    private void VerifySynergies()
    {
        Enemy Make(float x, float y = 245, EnemyKind kind = EnemyKind.Crawler, bool rewards = true) =>
            Spawn(kind, new Vector2(x, y), 100, rewards);
        void Hit(Enemy first, params GamblerEffect[] effects) =>
            _effects.Hit(TestShot(effects), first, first.Position, Vector2.Right);
        void Slide(params Enemy[] targets)
        {
            foreach (var enemy in targets)
            {
                enemy.ResolveKnockback();
                enemy.Advance(Enemy.KnockbackSlideSeconds);
            }
        }
        var links = Kinds.Select(e => new GamblerModule(e, default)).ToArray();
        for (int seed = 1; seed <= 32; seed++)
        {
            var a = GamblerEffects.Roll(true, 20, links, 10, new Random(seed));
            var b = GamblerEffects.Roll(true, 20, links.Reverse(), 10, new Random(seed));
            Check(a.Triggered.SequenceEqual(b.Triggered), "Roll order depends on module type only");
        }

        foreach (bool reverse in new[] { false, true })
        {
            var effects = new[] { GamblerEffect.Execution, GamblerEffect.Bounty, GamblerEffect.Piercing, GamblerEffect.Shield };
            if (reverse) Array.Reverse(effects);
            for (int i = 0; i < 2; i++)
            {
                var victims = new[] { Make(250), Make(320), Make(390), Make(460) };
                foreach (var victim in victims) victim.Hit(65, Vector2.Right);
                Hit(victims[0], effects);
                Check(victims.Take(3).All(e => !e.IsAlive) && victims[3].CurrentHealth == 35,
                    "Execution follows only the two piercing contacts");
                Check(_effects.BountyOre == 3 * (i + 1) && _effects.Shield == i + 1,
                    "One bounty per execution, one shield per shot, unlimited wave payout");
                foreach (var victim in victims) { _enemies.Remove(victim); victim.QueueFree(); }
            }
            ClearBattle();

            var first = Make(250);
            var offAxis = Make(270, 285);
            var combo = new[] { GamblerEffect.Gather, GamblerEffect.Impact, GamblerEffect.GhostFlame };
            if (reverse) Array.Reverse(combo);
            Hit(first, combo);
            Slide(first, offAxis);
            Check(offAxis.CurrentHealth == 80 && offAxis.Position.DistanceTo(new Vector2(250, 245)) < 30,
                "Gather pulls a previously out-of-line enemy into collision and fire");
            Check(first.Position.X == 282, "Primary knockback stays full strength");
            _effects.Advance(0.5);
            Check(first.CurrentHealth == 72 && offAxis.CurrentHealth == 72,
                "Knockback leaves a trail beyond the main radius, overlapping fire cannot stack");
            ClearBattle();

            first = Make(250);
            first.Hit(55, Vector2.Right);
            var other = Make(290);
            Hit(first, reverse ? new[] { GamblerEffect.Impact, GamblerEffect.Execution }
                               : new[] { GamblerEffect.Execution, GamblerEffect.Impact });
            Check(!first.IsAlive && other.CurrentHealth == 80, "Collision precedes execution regardless of link order");
            ClearBattle();
        }

        var primary = Make(240);
        var second = Make(320);
        var third = Make(410, kind: EnemyKind.Armored);
        var fourth = Make(500);
        Hit(primary, GamblerEffect.Piercing, GamblerEffect.GhostFlame, GamblerEffect.Mark, GamblerEffect.Impact);
        Check(new[] { primary, second, third }.All(_effects.HasMark) && !_effects.HasMark(fourth),
            "Mark follows every piercing contact exactly once");
        Check(_activations[(int)GamblerEffect.Mark] == 1 && _activations[(int)GamblerEffect.GhostFlame] == 1,
            "Multiple contact visuals are one activation");
        Slide(primary, second, third);
        Check(primary.Position.X == 272 && second.Position.X == 336 && third.Position.X == 418,
            "Half knockback on secondary hits, including armored resistance");
        var edge = Make(320, 260);
        var outside = Make(320, 261);
        _effects.Advance(0.5);
        Check(edge.CurrentHealth == 92 && outside.CurrentHealth == 100 && second.CurrentHealth == 79 &&
            third.CurrentHealth == 79 && fourth.CurrentHealth == 100, "Secondary radius 15 and full single flame tick");
        ClearBattle();

        primary = Make(240);
        var casters = new[] { Make(250, 245, EnemyKind.Summoner), Make(252, 246, EnemyKind.Buffer),
            Make(256, 245, EnemyKind.Summoner), Make(288, 245, EnemyKind.Buffer), Make(289, 245, EnemyKind.Summoner) };
        foreach (var caster in casters)
        {
            Check(caster.AdvanceAbility(3), "Begin support windup");
            caster.PlayAbility(() => throw new InvalidOperationException("Unexpected instant cast"));
        }
        Hit(primary, GamblerEffect.Gather, GamblerEffect.Interrupt);
        Check(casters.Take(4).All(e => !e.CastingSupport) && casters[4].CastingSupport,
            "Area interrupt includes casters beyond the three pull slots and stops at radius 48");
        ClearBattle();

        primary = Make(250);
        var summoned = Make(330, rewards: false);
        primary.Hit(65, Vector2.Right);
        summoned.Hit(65, Vector2.Right);
        Hit(primary, GamblerEffect.Piercing, GamblerEffect.Execution, GamblerEffect.Bounty);
        Check(!summoned.IsAlive && _effects.BountyOre == 1, "No execution bounty for unrewarded summons");
        ClearBattle();

        primary = Make(250);
        var pierced = Make(330);
        pierced.Hit(90, Vector2.Right);
        Hit(primary, GamblerEffect.Piercing, GamblerEffect.GhostFlame, GamblerEffect.Bounty);
        var near = Make(330, 260);
        var far = Make(330, 261);
        _effects.Advance(0.5);
        Check(!pierced.IsAlive && _effects.BountyOre == 0 && near.CurrentHealth == 92 && far.CurrentHealth == 100,
            "Piercing kills leave a small fire but do not count as executions");
        ClearBattle();

        primary = Make(250);
        primary.Hit(75, Vector2.Right);
        var bystander = Make(275);
        bystander.Hit(90, Vector2.Right);
        Hit(primary, GamblerEffect.GhostFlame, GamblerEffect.Bounty, GamblerEffect.Impact);
        _effects.Advance(0.5);
        Check(!primary.IsAlive && !bystander.IsAlive && _effects.BountyOre == 0, "No fire or collision bounties");
        ClearBattle();
        GD.Print("PASS nine synergies, deterministic rolls, overlap, execution payouts and inheritance limits");
    }

    private void VerifyFlightLayers()
    {
        for (int mask = 0; mask < 1 << Kinds.Length; mask++)
        {
            var shot = TestShot(Kinds.Where(e => (mask & (1 << (int)e)) != 0).Reverse().ToArray());
            var body = new Node2D();
            _art.AddFlightEffects(body, shot);
            int expected = GamblerVisuals.FlightLayers.Count(layer => layer.Any(shot.Has));
            Check(body.GetChildCount() == expected && expected <= 4, $"Flight layers {mask}");
            if (shot.Has(GamblerEffect.GhostFlame)) Check(body.HasNode("GhostFlame"), "Flame wrapper priority");
            if (shot.Has(GamblerEffect.Execution)) Check(body.HasNode("Execution"), "Needle tip priority");
            if (shot.Has(GamblerEffect.Gather)) Check(body.HasNode("Gather"), "Gather trail priority");
            if (shot.Has(GamblerEffect.Mark)) Check(body.HasNode("Mark"), "Mark priority");
            Check(!body.HasNode("QuickReload"), "Reload is shown at the weapon");
            body.Free();
        }
        GD.Print("PASS 1024 flight combinations and layer priorities");
    }

    private static void VerifyReload()
    {
        var pistol = new GamblerRevolver();
        var dice = new FixedRolls(1, 6, 2);
        pistol.BeginLoad(dice);
        pistol.BeginLoad(dice);
        Check(pistol.Dice == 1 && !pistol.Fire(true), "Opening D6 is rolled once before loading");
        pistol.Advance(1.8);
        Check(pistol.Rounds == 1 && pistol.Fire(true), "One round can activate Quick Reload");
        pistol.BeginLoad(dice);
        Check(pistol.Dice == 6 && Math.Abs(pistol.ReloadRemaining - 1.45) < 0.000001, "Quick Reload preserves the next D6 result");
        pistol.Advance(1.45);
        Check(pistol.Rounds == 6, "Six rounds from D6");
        for (int i = 0; i < 6; i++) Check(pistol.Fire(i < 2) == (i == 0), "Quick Reload activates once per cylinder");
        pistol.BeginLoad(dice);
        Check(pistol.Dice == 2 && Math.Abs(pistol.ReloadRemaining - 1.45) < 0.000001, "Effect clears at each reload");
    }
}
