using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private sealed class ProcSequence(params double[] samples) : Random
    {
        internal int Count { get; private set; }
        public override double NextDouble() => samples.Length == 0 ? 0 : samples[Count++];
    }

    // Both routes keep the free starter and can buy at most one extra off-route weapon.
    private async Task<int> ShopGamblerCampaign(Func<Task> open, Func<Task> close, bool revolver)
    {
        await open();
        foreach (var tech in new[] { Tech.Clover, Tech.HuntersTag, Tech.Evergreen, Tech.LastChance, Tech.FortunesFavor })
            if (_research.CanBuy(tech)) Study(tech);
        while (_research.CanUpgrade(_research.OreDice)) UpgradeDie(_research.OreDice);
        while (_research.CanUpgrade(_research.ResearchDice)) UpgradeDie(_research.ResearchDice);
        await close();
        int refreshes = 0;
        int Rank(Module m) => m.DeviceScene switch
        {
            "DiceRevolver" when revolver => 1,
            "CardShooter" when !revolver => 1,
            "CardShooter" when EquippedCount("CardShooter") == 1 => 2,
            "DiceRevolver" when EquippedCount("DiceRevolver") == 0 => 2,
            "GamblerPiercing" or "GamblerGhostFlame" or "GamblerBounty" => 3,
            "AmplifierCoil" or "PressureCapacitor" or "CoolingFan" => 4,
            "GamblerShield" or "GamblerMark" or "HuntersTag" or "Evergreen" => 5,
            _ => 0
        };
        for (int attempt = 0; attempt < 15; attempt++)
        {
            var options = Enumerable.Range(0, ShopStock.SlotCount)
                .Where(i => _stock[i]?.Module is { } m && Rank(m) > 0 && CanBuy(m) &&
                    _backpack.FindSpace(m.Cells) != null).OrderBy(i => Rank(_stock[i]!.Module));
            int slot = options.FirstOrDefault(-1);
            if (slot < 0)
            {
                if (!CanRefreshShop || _gold < 16 || _backpack.Cells.All(c => _backpack.At(c) != null)) break;
                RefreshShop();
                refreshes++;
                continue;
            }
            Buy(slot);
            var item = _storage.Items.Single();
            var cell = _backpack.Cells.Where(c => _backpack.CanPlace(item.Shape, c))
                .OrderByDescending(c =>
                {
                    var candidate = new PlacedModule(item.Module, c);
                    return _backpack.Items.Sum(i => ModuleGrid.ContactsBetween(candidate, i).Count() +
                        ModuleGrid.ContactsBetween(i, candidate).Count());
                }).First();
            Relocate(item, false, true, cell);
        }
        return refreshes;
    }

    // Play through the regular shops with earned currency. No forced damage, resources or dice.
    private async Task PlayGamblerCampaign(Func<Task> open, Func<Task> close, Func<string, Task> page,
        Func<Func<bool>, string, Task> until)
    {
        int procs = 0;
        while (true)
        {
            await ShopGamblerCampaign(open, close, false);
            int balance = _gold;
            StartWave();
            await page("Battle");
            _gamblerEffects!.Played += _ => procs++;
            await until(() => !InputLocked && (_screen.Name == "WaveRewards" || _screen.Name == "Results"), "live wave");
            var record = RecordedWave!;
            if (_gold != balance + record.OreEarned) throw new InvalidOperationException("natural income mismatch");
            GD.Print($"Campaign W{_wave + 1}: {record.Result}, HP {_health}, luck {Luck}, ore {_gold}, effects {procs}");
            if (_health == 0) throw new InvalidOperationException($"Campaign ended at wave {_wave + 1}");
            if (_wave >= Balance.Waves.Length)
            {
                if (procs == 0 || _history!.Waves.Any(w => w.Dice?.Length != 5 || w.ResearchDice?.Length != 2))
                    throw new InvalidOperationException("Missing effects or dice");
                GD.Print("GAMBLER CAMPAIGN AND FIRST ENDLESS WAVE PASSED");
                return;
            }
            ContinueSummary();
            if (_wave == Balance.Waves.Length - 1 && _phase == Phase.Ended)
            {
                await page("Results");
                EnterEndless();
            }
            while (_pendingRewards > 0)
            {
                await page("WaveRewards");
                ChooseUpgrade(Enumerable.Range(0, _offers.Length).OrderBy(i => (int)_offers[i]).First());
            }
            await page("Shop");
        }
    }

    // Run from the real first shop. Supply the test layout and force effect rolls, not weapon damage.
    private async Task CheckGamblerCombat(Func<string, Task> capture, Func<string, Task> page,
        Func<Func<bool>, string, Task> until)
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
        }

        var impact = new GamblerModule(GamblerEffect.Impact, default);
        bool Trigger(params double[] rolls)
        {
            var source = new ProcSequence(rolls);
            var shot = GamblerEffects.Roll(false, 1, [impact, impact], 2, source, true);
            Check(source.Count == rolls.Length, "one roll per type and at most one retry");
            return shot.Has(impact.Effect);
        }
        Check(Trigger(0) && !Trigger(0.9, 0.25) && Trigger(0.9, 0.24, 0) &&
              !Trigger(0.9, 0.24, 0.9), "fortune reroll");
        var rule = GamblerEffects.Rule(impact.Effect);
        double chance = rule.Chance(2);
        Check(Math.Abs(rule.TriggerChance(2, true) - (chance + (1 - chance) * 0.25 * chance)) < 1e-9,
            "effective tooltip probability");

        _research.Add(33);
        foreach (var tech in new[] { Tech.Clover, Tech.Evergreen, Tech.HuntersTag, Tech.LastChance, Tech.FortunesFavor })
            Check(_research.TryResearch(tech), $"research {tech}");
        var rollSlots = Enumerable.Range(0, ShopStock.SlotCount).ToArray();
        _gold = 300;
        void BuyAt(Module module, int x, int y)
        {
            int slot = -1;
            for (int i = 0; i < 500 && slot < 0; i++)
            {
                _stock.Refresh(_research, 8);
                slot = Array.FindIndex(rollSlots, j => _stock[j]!.Module == module);
            }
            Check(slot >= 0, $"stock {module.Name}");
            Buy(slot);
            var item = _storage.Items.Single();
            Check(item.Module == module && _backpack.CanPlace(item.Shape, new(x,y)), $"purchase {module.Name}");
            _storage.Remove(item);
            item.Origin = new(x,y);
            _backpack.Add(item);
        }
        void Link(GamblerEffect kind, int x, int y) =>
            BuyAt(GamblerKit.Modules.Single(m => m.Effect == kind), x, y);
        // Free the starter coil's cell for the fixed ten-effect layout.
        _backpack.Remove(_backpack.Items.Single(i => i.Module == GamblerKit.StartingCoil));
        BuyAt(GamblerKit.Revolver, 1, 2);
        BuyAt(GamblerKit.Cards, 0, 4);
        BuyAt(GamblerKit.Clover, 0, 0);
        BuyAt(GamblerKit.Evergreen, 4, 0);
        BuyAt(GamblerKit.HuntersTag, 4, 2);
        Link(GamblerEffect.Piercing, 1, 1);
        Link(GamblerEffect.Bounty, 2, 0);
        Link(GamblerEffect.GhostFlame, 3, 0);
        Link(GamblerEffect.Mark, 4, 1);
        Link(GamblerEffect.Shield, 3, 2);
        Link(GamblerEffect.Execution, 0, 2);
        Link(GamblerEffect.QuickReload, 1, 3);
        Link(GamblerEffect.Gather, 3, 3);
        Link(GamblerEffect.Impact, 2, 4);
        Link(GamblerEffect.Interrupt, 0, 3);
        RefreshLoadout();
        var links = EquippedBoostLinks();
        Check(links.Select(l => l.Booster.Module.Effect).Distinct().Count() == 10 &&
            links.Count(l => l.Booster.Module.Effect == GamblerEffect.QuickReload) == 1, "all ten linked");
        var quick = _backpack.At(new(1, 3))!;
        var burn = _backpack.At(new(3, 0))!;
        Check(!ModuleGrid.ContactsBetween(burn, new PlacedModule(Module.Catalog[0], new(3, 1))).Any() &&
            !ModuleGrid.ContactsBetween(quick, _backpack.At(new(0, 4))!).Any(), "incompatible links");
        Check(_slots.First(s => s.DisplayedItem == burn).TooltipText.Contains('%'), "live rate in equipment");
        for (int i = 0; i < 500; i++)
        {
            _stock.Refresh(_research, 8);
            if (rollSlots.Count(j => _stock[j]!.Module.Effect != null) >= 4) break;
        }
        RefreshLoadout();
        await ToSignal(GetTree().CreateTimer(1.25), SceneTreeTimer.SignalName.Timeout);
        await capture("combat-shop");
        int before = _gold;
        _procRandom = new ProcSequence();
        StartWave();
        await page("Battle");
        Check(GetNode<Control>("Battle/Columns/Loadout/GamblerBackdrop").IsVisibleInTree() &&
            !GetNode<Control>("Battle/Columns/Loadout/EngineerBackdrop").Visible, "class backdrop");
        Check(_devices.Where(pair => pair.Key.Module.Effect != null).Count(pair =>
            pair.Value.GetNode<AnimationPlayer>("AnimationPlayer").CurrentAnimation == "work") == 10, "devices");
        var cards = _weapons.Where(w => w.Cylinder == null).ToArray();
        var revolver = _weapons.Single(w => w.Cylinder != null);
        var effects = _gamblerEffects!;
        var cues = new HashSet<GamblerEffect>();
        effects.Played += c => cues.Add(c.Effect);
        var victim = SpawnEnemy(EnemyKind.Armored, SpawnCenter + Vector2.Right * 156);
        var shot = RollShot(cards[0], 1);
        effects.Hit(shot, victim, victim.Position, Vector2.Right);
        Check(effects.HasMark(victim) && effects.Shield == 1, "mark and shield on first hit");
        var other = RollShot(cards[1], 1);
        Check(other.Source != shot.Source, "two card shooters have distinct identities");
        effects.Hit(other, victim, victim.Position, Vector2.Right);
        Check(!effects.HasMark(victim), "second card shooter consumes mark");
        int hp = _health;
        TakeContactDamage(1);
        Check(_health == hp && TotalShield == 0, "temporary shield absorbs attack");
        // A support enemy normally enters later than wave two.
        var caster = EnemyVariantScenes[EnemyKind.Summoner.ToString()].Instantiate<Enemy>();
        _actors.AddChild(caster);
        var position = SpawnCenter + Vector2.Left * 155;
        caster.Configure(EnemyKind.Summoner, EnemyRoster.Stats(EnemyKind.Summoner, 8),
            position, EnemyContact(position), SpawnCenter, grantsRewards: false);
        AddEnemy(caster);
        Check(caster.AdvanceAbility(3), "windup");
        caster.PlayAbility(() => throw new InvalidOperationException("interrupted cast released"));
        effects.Hit(RollShot(cards[1], 1), caster, caster.Position, Vector2.Left);
        Check(!caster.CastingSupport, "interrupt in battle");
        var finisher = SpawnEnemy(EnemyKind.Armored, SpawnCenter + Vector2.Down * 157);
        finisher.Hit(finisher.CurrentHealth - 2, Vector2.Down);
        effects.Hit(RollShot(revolver, 1), finisher, finisher.Position, Vector2.Down);
        Check(!finisher.IsAlive, "execution");
        var cylinder = revolver.Cylinder!;
        cylinder.Advance(1.8);
        while (cylinder.Rounds > 1) cylinder.Fire(false);
        Fire(revolver, victim, _actors.ToLocal(revolver.Aim.GlobalPosition));
        Check(cylinder.IsLoading && Math.Abs(cylinder.ReloadRemaining - 1.45) < 1e-6, "quick reload");
        var payout = SpawnEnemy(EnemyKind.Crawler, SpawnCenter + Vector2.Up * 145);
        payout.Hit(payout.CurrentHealth - 1, Vector2.Up);
        Fire(cards[0], payout, _actors.ToLocal(cards[0].Aim.GlobalPosition));
        Check(_pulseBolts.Any(b => b.CardShot?.Has(GamblerEffect.Bounty) == true && b.HasNode("GhostFlame")),
            "flight layers on a real card");
        await until(() => WaveBounty > 0, "direct card bounty");
        Check(_gold == before + WaveBounty, "immediate bounty");
        await until(() => _time < _activeWave.Seconds - 5 && _pulseBolts.Any(b => b.CardShot != null), "live card");
        await capture("combat-live");
        await page("WaveRewards");
        var wave = RecordedWave!;
        Check(cues.Count == 9 && wave.BountyOre > 0 && wave.DeviceOre == 0 &&
            wave.OreEarned == wave.BountyOre + wave.Dice!.Sum() && _gold == before + wave.OreEarned &&
            _summary.GetNode<Label>("Gold").Text == $"+{wave.OreEarned}" &&
            _summary.GetNode<Label>("Dice/Ore").Text.Contains("赏金") &&
            _gamblerEffects == null && TotalShield == 0, "payout, cues and reset: " + string.Join(",", cues));
        Check(RunHistory.LoadAll().Single(r => r.RunId == _history!.RunId).Waves.Last().BountyOre == wave.BountyOre,
            "saved bounty");
        await capture("combat-bounty");
        GD.Print($"GAMBLER COMBAT PASSED: 10 devices, 9 hit cues, {wave.BountyOre} bounty, {wave.OreEarned} total.");
    }
}
