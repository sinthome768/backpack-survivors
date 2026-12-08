using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class DruidTrial : Node
{
    public override async void _Ready()
    {
        try
        {
            if (OS.GetCmdlineUserArgs().Contains("duels"))
                await GetNode<Main>("Game").MeasureDruidDuels();
            else if (OS.GetCmdlineUserArgs().Contains("film-cat") || OS.GetCmdlineUserArgs().Contains("film-raven"))
                await GetNode<Main>("Game").RecordAnimalCloseup(OS.GetCmdlineUserArgs().Contains("film-cat") ? AnimalKind.Cat : AnimalKind.Raven);
            else if (OS.GetCmdlineUserArgs().Contains("grove"))
                await GetNode<Main>("Game").VerifyGroveBranches();
            else
                await GetNode<Main>("Game").RunDruidDemo();
            GD.Print("DRUID TRIAL PASSED");
            var tree = GetTree();
            var game = GetNode<Main>("Game");
            await game.StopMusicForExit();
            game.QueueFree();
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await ToSignal(tree.CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout);
            tree.Quit();
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            GetTree().Quit(1);
        }
    }
}

public partial class Main
{
    internal async Task VerifyGroveBranches()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
        }
        async Task WaitForUi()
        {
            for (int i = 0; i < 300 && InputLocked; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check(!InputLocked, "screen transition");
        }
        void BuyStudy(Tech tech)
        {
            int before = _research.Points;
            _studies[tech].EmitSignal(BaseButton.SignalName.Pressed);
            Check(_research.Has(tech) && _research.Points == before - _research.Catalog[tech].Cost, tech.ToString());
        }
        await WaitForUi();
        SetPhysicsProcess(false);
        TranslationServer.SetLocale("zh_CN");
        Check(UiText.Translate("Totem resonance") == "共鸣图腾" && UiText.Translate("Wolf vanguard") == "头狼先遣" &&
            UiText.Translate("Soul gathering") == "聚魂", "localized research labels");
        _druid = _stock.Druid = true;
        _research.Reset(true);
        _backpack.Clear();
        _phase = Phase.Preparing;
        _baseStats = StartingStats;
        var wolf = new PlacedModule(DruidTotems.Modules[0], Vector2I.Zero);
        var secondWolf = new PlacedModule(DruidTotems.Modules[0], new Vector2I(0, 3));
        var collector = new PlacedModule(DruidTotems.SoulCollector, new Vector2I(2, 0));
        var other = new PlacedModule(DruidTotems.SoulCollector, new Vector2I(1, 1));
        var cat = new PlacedModule(DruidTotems.Modules.Single(m => m.Animal == AnimalKind.Cat), new Vector2I(4, 0));
        foreach (var item in new[] { cat, wolf, secondWolf, collector, other }) _backpack.Add(item);
        _stock.Refresh(_research, 1);
        ShowScreen("Shop");
        await WaitForUi();
        _researchPanel.GetNode<Control>("Studies").Hide();
        _researchPanel.GetNode<Control>("DruidStudies").Show();
        OpenResearch();
        await WaitForUi();
        Check(_studies.Count == 19 && !_research.CanBuy(Tech.TotemResonance), "19 bound nodes and RP gate");
        _research.Add(100);
        Check(!_research.CanBuy(Tech.BaseIII) && !_research.CanBuy(Tech.TrailSense), "tier gate");
        Check(!EquippedBoostLinks().Any(), "no collector bonus before research");
        foreach (var tech in new[] { Tech.TotemResonance, Tech.Vouchers, Tech.WolfVanguard,
            Tech.BaseII, Tech.TrailSense, Tech.ThickHide, Tech.BaseIII, Tech.Locks, Tech.PackBond,
            Tech.KeenEyes, Tech.BaseIV, Tech.Renewal, Tech.QuickCall, Tech.RazorClaws })
            BuyStudy(tech);
        Check(new[] { Tech.SoulGathering, Tech.FangTraining, Tech.Menagerie, Tech.FinishingInstinct }
            .All(t => !_research.CanBuy(t)), "four exclusive choices");
        var links = EquippedBoostLinks();
        var stats = LinkedStats(wolf, links);
        Check(links.Count(l => l.Weapon == wolf) == 2 &&
            stats.AttackSpeedPercent == _baseStats.AttackSpeedPercent + 30, "two collectors give one bonus plus primal call");
        Check(stats.SummonHealth == _baseStats.SummonHealth + 14 && stats.BonusRange == _baseStats.BonusRange + 40 &&
            stats.CritChancePercent == _baseStats.CritChancePercent + 8 && stats.CritDamagePercent == _baseStats.CritDamagePercent + 30 &&
            stats.HealOnKill == 3 && stats.DamagePercent == _baseStats.DamagePercent + 15, "tier II-IV bonuses");
        Check(LinkedStats(cat, links).DamagePercent == _baseStats.DamagePercent, "pack bond only boosts its species");
        _backpack.Remove(other);
        collector.Origin = new Vector2I(2, 1);
        Check(!EquippedBoostLinks().Any(), "diagonal and unequipped collectors give no bonus");
        collector.Origin = new Vector2I(2, 0);
        CloseResearch();
        await WaitForUi();
        var card = _shelves[0].GetChild<ShopCard>(0);
        card.LockButton.EmitSignal(BaseButton.SignalName.Pressed);
        var locked = _stock[0];
        for (int wave = 0; wave < 2; wave++)
        {
            StartWave();
            await WaitForUi();
            // Advance production and animation to each actual birth marker, with the cat processed first.
            for (int cycle = 0; cycle < 2; cycle++)
            {
                foreach (var t in _totems) t.Remaining = 0;
                TickSummons(0);
                foreach (var t in _totems) t.Motion.Advance(0.5);
                TickSummons(0);
                Check(_animals.Count == 1 + 3 * (cycle + 1), "one extra wolf each wave, across multiple totems and cycles");
            }
            Check(_totems.Single(t => t.Kind == AnimalKind.Cat).Count == 2, "only wolves receive the extra birth");
            FinishWave(true);
            await WaitForUi();
            Check(_freeRefreshes == 2, "two free rolls after settlement");
            ContinueSummary();
            await WaitForUi();
            int gold = _gold;
            RefreshShop();
            RefreshShop();
            Check(_freeRefreshes == 0 && gold == _gold && _stock[0] == locked && _stock.Locked(0), "locks and free rolls survive wave change");
        }
        _research.Reset(true);
        _research.Add(100);
        OpenResearch();
        await WaitForUi();
        _souls = 19;
        _studies[Tech.SoulGathering].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_research.Points == 99 && _souls == 1 && SoulsPerPoint == 18 && !_research.CanBuy(Tech.WolfVanguard),
            "19 carried souls redeem immediately on purchase");
        Check(EffectiveDevice(DruidTotems.SoulCollector).Description.Contains("18"), "collector shows current threshold");
        foreach (var tech in new[] { Tech.BaseII, Tech.FangTraining, Tech.BaseIII, Tech.Menagerie, Tech.BaseIV, Tech.FinishingInstinct })
            BuyStudy(tech);
        Check(LinkedStats(wolf, EquippedBoostLinks()).AttackSpeedPercent == _baseStats.AttackSpeedPercent, "two species do not trigger chorus");
        _backpack.Add(new PlacedModule(DruidTotems.Modules.Single(m => m.Animal == AnimalKind.Bear), new Vector2I(3, 2)));
        stats = LinkedStats(wolf, EquippedBoostLinks());
        Check(stats.AttackSpeedPercent == _baseStats.AttackSpeedPercent + 15 && stats.BonusDamage == _baseStats.BonusDamage + 3 &&
            stats.FinisherDamage == 8, "three species, fangs, finishing instinct");
        CloseResearch();
        await WaitForUi();
        StartWave();
        await WaitForUi();
        var intake = _collectors.Single();
        for (int i = 0; i < 17; i++) ReleaseSoul(_actors.ToLocal(intake.GlobalPosition));
        for (int i = 0; i < 180 && _soulFlights.Count > 0; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(_souls == 0 && _waveSoulResearch == 1, "18 souls yield exactly one RP including carry");
        FinishWave(true);
        await WaitForUi();
        Check(_summary.GetNode<Label>("SoulProgress/Souls").Text == "0/18", "settlement uses the 18-soul threshold");
        _research.Reset(false);
        Check(_research.Catalog.ContainsKey(Tech.Salvage) && _research.Catalog.ContainsKey(Tech.Mining) &&
            _research.Catalog.ContainsKey(Tech.Grant) && !_research.Catalog.ContainsKey(Tech.TotemResonance) &&
            SoulsPerPoint == 20, "engineer tree and reset");
        _confirmSound.Stop();
        // Fixed-fps test scenes can finish before the background audio mixer has released its last sample.
        await Task.Delay(160);
    }

    internal async Task RecordAnimalCloseup(AnimalKind kind)
    {
        await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
        TranslationServer.SetLocale("zh_CN");
        _druid = _stock.Druid = true;
        _research.Reset(true);
        _backpack.Clear();
        _phase = Phase.Preparing;
        _baseStats = StartingStats with { SpeedAffectsSummonsOnly = true };
        _health = MaxHealth;
        _random.Seed = 1430;
        _backpack.Add(new PlacedModule(DruidTotems.Modules.Single(m => m.Animal == kind), new Vector2I(2, 2)));
        var hitScene = kind == AnimalKind.Cat ? "ScratchEffect" : "DiveEffect";
        int hits = 0;
        _actors.ChildEnteredTree += node =>
        {
            if (node.SceneFilePath.GetFile().GetBaseName() != hitScene) return;
            hits++;
            Callable.From(() => GD.Print($"CLOSEUP {Engine.GetProcessFrames()} {kind} {((Node2D)node).GetGlobalTransformWithCanvas().Origin}")).CallDeferred();
        };
        StartWave();
        await ToSignal(GetTree().CreateTimer(9), SceneTreeTimer.SignalName.Timeout);
        if (hits == 0) throw new InvalidOperationException("No visible attack by " + kind);
    }

    internal async Task MeasureDruidDuels()
    {
        const float dt = 1f / 60;
        var home = new Vector2(500, 300);
        foreach (var (wave, enemyKind, difficulty) in new[] {
            (1, EnemyKind.Crawler, 0), (1, EnemyKind.Crawler, 3), (2, EnemyKind.Armored, 3),
            (7, EnemyKind.Crawler, 3), (7, EnemyKind.Armored, 3) })
        foreach (AnimalKind kind in Enum.GetValues<AnimalKind>())
        {
            var arena = new Node2D();
            AddChild(arena);
            var enemy = EnemyScene.Instantiate<Enemy>();
            arena.AddChild(enemy);
            var opponent = EnemyRoster.Stats(enemyKind, wave - 1, RunDifficulty.Levels[difficulty]);
            enemy.Configure(enemyKind, opponent, home + Vector2.Right * 64, home, home);
            var animal = new AnimalGuard(kind, StartingStats with { CritChancePercent = 0 }, 0, home, home, arena, _random);
            int hp = animal.Health, hits = 0;
            enemy.Damaged += (_, _) => hits++;
            var targets = new[] { enemy };
            int frame = 0;
            while (enemy.IsAlive && animal.Health > 0 && frame++ < 3600)
            {
                animal.Advance(dt, targets);
                enemy.ChoosePrey(animal.CanTakeHit && animal.Position.DistanceTo(enemy.Position) <= 100 ? animal : null, _ => home);
                enemy.Advance(dt);
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            if (enemy.IsAlive && animal.Health > 0) throw new InvalidOperationException("Duel timed out");
            GD.Print($"DUEL,{wave},{difficulty},{enemyKind},{opponent.Health},{opponent.ContactDamage},{kind},{hits},{hp-animal.Health},{Math.Max(0,enemy.CurrentHealth)},{frame*dt:F2}");
            arena.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    internal async Task RunDruidDemo()
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        async Task Pause(float seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
        void Press(string path) => GetNode<Button>(path).EmitSignal(BaseButton.SignalName.Pressed);
        void Mark(string text) => GD.Print($"DEMO {Engine.GetProcessFrames()} {text}");
        async Task Until(Func<bool> condition, string stage, int limit = 6000)
        {
            for (int i = 0; i < limit; i++)
            {
                if (condition()) return;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            throw new InvalidOperationException(stage);
        }
        await Pause(0.2f);
        _random.Seed = 1430;
        _stock.RandomSource = new Random(510);
        TranslationServer.SetLocale("zh_CN");
        Press("MainMenu/Play");
        await Until(() => !_changingPage, "character transition");
        GetNode<Button>("CharacterSelect/Roster/Choices/Druid").ButtonPressed = true;
        Check(_druid && !_stock.Druid && StartingEquipment.Animal == AnimalKind.Wolf, "Druid selection");
        Mark("character");
        await Pause(2.8f);
        Press("CharacterSelect/StatsPanel/Confirm");
        await Until(() => !_changingPage, "difficulty transition");
        Check(LabelAt("DifficultySelect/Profile/Character").Text == "Druid", "difficulty profile");
        await Pause(1.2f);
        Press("DifficultySelect/Rules/Start");
        await Until(() => !_changingPage, "start transition");
        Check(_totems.Count == 2 && _totems.All(t => t.Kind == AnimalKind.Wolf) && _weapons.Count == 0, "two starting wolves");
        var wolfSlot = _battleSlots.First(slot => slot.DisplayedItem?.Module.Animal == AnimalKind.Wolf);
        HoverSlot(wolfSlot, true);
        Check(_previewTotem == _totems[0] && _summonProgress.Visible &&
            _totems[0].Device.Material == _formation.OutlineMaterial, "hover identifies and outlines the wolf totem");
        await Pause(0.25f);
        Check(_summonProgress.Value > 0 && _summonProgress.Value < 1, "summon gauge advances");
        await Until(() => _totems[0].Count == 1, "first summon");
        Check(_summonProgress.Value < 0.05, "gauge resets on birth");
        HoverSlot(wolfSlot, false);
        Check(!_summonProgress.Visible && _totems[0].Device.Material == null, "hover exits cleanly");
        Mark("wave1");
        await Until(() => _animals.Count >= 2, "multiple living wolves");
        await Until(() => _phase == Phase.Settlement && !_changingPage, "wave one clear");
        Mark("cleared");
        await Pause(1);
        Press("WaveRewards/Summary/Continue");
        Check(_choices.Visible && _picks.Select((button, i) => button.Text == DruidUpgradeNames[(int)_offers[i]]).All(ok => ok),
            "experience rewards use druid upgrade choices");
        Mark("choices");
        await Pause(2.5f);
        while (_pendingRewards > 0)
        {
            int pick = Array.FindIndex(_offers, u => u != Upgrade.Cell);
            ChooseUpgrade(pick);
        }
        await Until(() => !_changingPage && _screen.Name == "Shop", "shop");
        Check(_research.Points == 0 && _souls == 0 && _waveSoulResearch == 0, "no collector, no research income");
        Check(_research.Catalog == ResearchProgress.DruidTree && !_research.CanBuy(Tech.Workshop),
            "druid research tree");
        Mark("shop");
        bool fullDemo = OS.GetCmdlineUserArgs().Contains("full-demo");
        bool minePreview = fullDemo || OS.GetCmdlineUserArgs().Contains("mine-preview");
        if (DisplayServer.GetName() == "headless" || minePreview)
        {
            var mine = _backpack.Items.Single(it => it.Module.DeviceScene == "MiningCore");
            ModuleSlot MineSlot() => _slots.Single(slot => GetItem(slot) == mine);
            var corner = new Vector2I(4, 4);
            int gold = _gold;
            double miningTime = mine.MiningSeconds;
            if (fullDemo) await Pause(1.5f);
            MoveModule(MineSlot().Index, _slots.Single(s => s.InBackpack && s.Cell == corner));
            Check(mine.Origin == corner && mine.MiningSeconds == miningTime, "starting mine can be repositioned");
            if (minePreview) { Mark("mine-moved"); await Pause(1.3f); }
            if (!fullDemo)
            {
                Check(QuickTransferModule(MineSlot()) && _storage.Items.Contains(mine) && !_backpack.Items.Contains(mine),
                    "stored mine stops producing");
                Check(QuickTransferModule(MineSlot()) && _backpack.Items.Contains(mine) && mine.MiningSeconds == miningTime && DeviceIncome(mine) == 5,
                    "re-equipped mine produces again");
            }
            Check(OpenModuleMenu(MineSlot()) && !_sell.Disabled && SalePrice(mine) == 4, "mine resale offer");
            if (minePreview) { Mark("mine-offer"); await Pause(2); }
            _sell.EmitSignal(BaseButton.SignalName.Pressed);
            if (fullDemo) { Mark("sold"); await Pause(1); }
            Check(!_backpack.Items.Contains(mine) && _gold == gold + 4,
                "selling the starting mine pays four ore and ends its income");
        }
        int FirstOffer(Func<Module, bool> match) => Enumerable.Range(0, ShopStock.SlotCount)
            .FirstOrDefault(i => _stock[i]?.Module is { } module && match(module), -1);
        async Task EquipPurchase(Module module, Vector2I cell)
        {
            int index = FirstOffer(m => m == module);
            Check(index >= 0, "in stock: " + module.BaseName);
            if (fullDemo) { Mark("buy-" + module.DeviceScene); await Pause(0.7f); }
            Buy(index);
            if (fullDemo) await Pause(0.65f);
            var purchased = _storage.Items.Single(it => it.Module == module);
            MoveModule(_slots.Single(slot => !slot.InBackpack && slot.Cell == purchased.Origin).Index,
                _slots.Single(slot => slot.InBackpack && slot.Cell == cell));
            Check(_backpack.Items.Contains(purchased), "equipped: " + module.BaseName);
            await Pause(0.32f);
        }
        for (int i = 0; i < ShopStock.SlotCount; i++)
            Check(_stock[i]?.Module is { Science: 0, UpgradeLevel: 0 } m &&
                (!m.Animal.HasValue || m.Animal == AnimalKind.Wolf), "tier I shop");
        await Pause(1);
        await EquipPurchase(DruidTotems.SoulCollector, new Vector2I(4, 3));
        await EquipPurchase(DruidTotems.Modules[0], new Vector2I(0, 0));
        StartWave();
        await Until(() => _soulFlights.Count > 0, "corpse releases a soul");
        Mark("orb");
        bool HasLongTrail(Node2D orb) => orb is SoulOrb soul &&
            soul.Position.DistanceTo(soul.OldestParticlePosition) >= 100;
        await Until(() => _soulFlights.Keys.Any(HasLongTrail), "visible soul trail follows a real flight");
        if (minePreview)
        {
            Mark("long-trail");
            var orb = _soulFlights.Keys.First(HasLongTrail);
            GD.Print($"TRAIL {orb.GetGlobalTransformWithCanvas().Origin} -> {_soulFlights[orb].GetGlobalTransformWithCanvas().Origin}");
            await Pause(3);
            if (!fullDemo) return;
        }
        await Until(() => _research.Points > 0, "twentieth soul redeemed in combat");
        Mark("redeemed");
        await Until(() => _phase == Phase.Settlement && !_changingPage, "collector wave settlement");
        if (DisplayServer.GetName() == "headless")
            Check(RecordedWave?.DeviceOre == 0, "sold mine produces no ore in the following wave");
        int carry = _souls;
        Check(_research.Points == _waveKills / SoulsPerPoint && carry == _waveKills % SoulsPerPoint &&
            RecordedWave?.ResearchEarned == _research.Points, "one soul per regular enemy and no wave stipend");
        Mark("soulsummary");
        await Pause(1);
        Press("WaveRewards/Summary/Continue");
        while (_pendingRewards > 0) ChooseUpgrade(Array.FindIndex(_offers, u => u != Upgrade.Cell));
        await Until(() => !_changingPage && _screen.Name == "Shop", "second shop");

        // The showcase buys successive headquarters and uses late-wave shop weights to present all four species.
        _research.Add(18);
        _gold += DruidTotems.Modules.Sum(m => _difficulty.ShelfPrice(m.Cost));
        RefreshLoadout();
        OpenResearch();
        await Pause(0.55f);
        Check(_researchPanel.GetNode<Control>("DruidStudies").IsVisibleInTree() &&
            !_researchPanel.GetNode<Control>("Studies").Visible, "dedicated native research layout");
        if (fullDemo)
        {
            Mark("grove");
            InspectStudy(Tech.SoulGathering);
            await Pause(2.4f);
        }
        foreach (var tech in new[] { Tech.BaseII, Tech.BaseIII, Tech.BaseIV })
        {
            InspectStudy(tech);
            if (fullDemo) Mark(tech.ToString());
            await Pause(fullDemo ? 1.4f : 0.8f);
            Study(tech);
            Check(_research.Has(tech), "grove tier: " + tech);
            await Pause(0.45f);
        }
        Mark("research");
        CloseResearch();
        await Pause(0.55f);
        foreach (var (kind, cell) in new[] { (AnimalKind.Bear,new Vector2I(0,1)),
            (AnimalKind.Raven,new Vector2I(4,1)), (AnimalKind.Cat,new Vector2I(3,3)) })
        {
            int offer = FirstOffer(m => m.Animal == kind);
            for (int roll = 0; offer < 0 && roll < 1000; roll++)
            {
                _stock.Refresh(_research, 9);
                offer = FirstOffer(m => m.Animal == kind);
            }
            Check(offer >= 0, "tiered totem available: " + kind);
            RefreshLoadout();
            if (fullDemo) { Mark("buy-" + kind); await Pause(0.75f); }
            Buy(offer);
            if (fullDemo) await Pause(0.6f);
            var bought = _storage.Items.Single(item => item.Module.Animal == kind);
            var from = _slots.Single(s => !s.InBackpack && s.Cell == bought.Origin);
            var to = _slots.Single(s => s.InBackpack && s.Cell == cell);
            MoveModule(from.Index, to);
            Check(GetItem(to)?.Module.Animal == kind, "equipping " + kind);
            await Pause(0.65f);
        }
        var sigil = DruidTotems.Supports.Single(m => m.BaseName == "Blood Sigil");
        for (int roll = 0; FirstOffer(m => m == sigil) < 0 && roll < 1000; roll++)
            _stock.Refresh(_research, 9);
        RefreshLoadout();
        await EquipPurchase(sigil, new Vector2I(0, 4));
        if (fullDemo) { Mark("loadout"); await Pause(1.75f); }
        int flies = 0;
        _actors.ChildEnteredTree += node => { if (node.SceneFilePath == "res://scenes/SoulOrb.tscn") flies++; };
        int pointsBefore = _research.Points;
        _wave = 6;
        RefreshLoadout();
        StartWave();
        await Until(() => !_changingPage, "wave seven");
        Mark("wave7");
        var shown = new System.Collections.Generic.HashSet<string>();
        _actors.ChildEnteredTree += node =>
        {
            var name = node.SceneFilePath.GetFile().GetBaseName();
            if (!name.EndsWith("Effect") || !shown.Add(name)) return;
            Callable.From(() => GD.Print($"CONTACT {Engine.GetProcessFrames()} {name} {((Node2D)node).GetGlobalTransformWithCanvas().Origin}")).CallDeferred();
        };
        await Until(() => _totems.All(t => t.Count > 0), "all summons");
        // Stage a durable contact next to the bear so the movie captures its fourth attack.
        var bearCenter = _actors.ToLocal(_totems.Single(t => t.Kind == AnimalKind.Bear).Device.GlobalPosition);
        var armored = EnemyScene.Instantiate<Enemy>();
        _actors.AddChild(armored);
        armored.Configure(bearCenter + Vector2.Down * 16, bearCenter, 550, 0, 3, true);
        AddEnemy(armored);
        await Until(() => _phase == Phase.Settlement && !_changingPage, "four-totem wave clear", 10000);
        Check(_souls == (carry + flies) % SoulsPerPoint &&
            _research.Points - pointsBefore == (carry + flies) / SoulsPerPoint, "cross-wave soul remainder");
        Mark("end");
        await Pause(1);
        if (DisplayServer.GetName() == "headless")
        {
            VerifyAnimalHits();
            VerifyDruidResearch();
        }

        void VerifyDruidResearch()
        {
            var research = new ResearchProgress();
            research.Reset(true);
            research.Add(100);
            var stock = new ShopStock { Druid = true, RandomSource = new Random(81) };
            for (int tier = 1; tier <= 4; tier++)
            {
                var species = new System.Collections.Generic.HashSet<AnimalKind>();
                for (int roll = 0; roll < 250; roll++)
                {
                    stock.Refresh(research, 9);
                    for (int i = 0; i < ShopStock.SlotCount; i++)
                    {
                        var m = stock[i]!.Module;
                        Check(m.Science == 0 && m.UpgradeLevel == 0, "no traditional research or upgraded stock");
                        if (m.Animal is not { } kind) continue;
                        Check((int)m.Tier < tier, "premature totem unlock");
                        species.Add(kind);
                    }
                }
                Check(species.Count == tier, "one additional species per tier");
                if (tier < 4) Check(research.TryResearch(new[] { Tech.BaseII, Tech.BaseIII, Tech.BaseIV }[tier-1]), "tier advancement");
            }
            _research.Add(40);
            Check(_research.TryResearch(Tech.FangTraining) && !_research.TryResearch(Tech.ThickHide) &&
                _research.TryResearch(Tech.Menagerie) && _research.TryResearch(Tech.KeenEyes), "druid specializations");
            var wolf = _backpack.Items.First(it => it.Module.Animal == AnimalKind.Wolf);
            var enhanced = LinkedStats(wolf, Array.Empty<BoostLink>());
            Check(enhanced.BonusDamage == _loadoutStats.BonusDamage + 3 &&
                enhanced.AttackSpeedPercent == _loadoutStats.AttackSpeedPercent + 15 &&
                enhanced.CritChancePercent == _loadoutStats.CritChancePercent + 8, "specializations affect animal stats");
            int souls = _souls;
            var child = SpawnEnemy(EnemyKind.Crawler, Vector2.Zero, generated: true);
            child.Hit(9999, Vector2.Zero);
            RemoveDefeated();
            Check(_souls == souls && _soulFlights.Count == 0, "offspring do not release souls");

            var second = _formation.Place(new PlacedModule(DruidTotems.SoulCollector, new Vector2I(0, 1)));
            var secondIntake = second.GetNode<Marker2D>("Intake");
            _collectors.Add(secondIntake);
            var adult = SpawnEnemy(EnemyKind.Armored, _actors.ToLocal(secondIntake.GlobalPosition));
            adult.Hit(9999, Vector2.Zero);
            RemoveDefeated();
            var flight = _soulFlights.Single();
            Check(flight.Value == secondIntake, "one orb flies to nearest collector");
            CollectSoul(flight.Key);
            CollectSoul(flight.Key);
            Check(_souls == (souls + 1) % SoulsPerPoint && _soulFlights.Count == 0, "a soul is credited exactly once");
        }

        void VerifyAnimalHits()
        {
            var wolfModule = new PlacedModule(DruidTotems.Modules[0], Vector2I.Zero);
            var neighbors = DruidTotems.Supports.Select(m => new PlacedModule(m, Vector2I.Down)).ToArray();
            var links = neighbors.Select(m => new BoostLink(m, wolfModule, ModuleGrid.ContactsBetween(m, wolfModule).ToArray())).ToArray();
            Check(links.All(l => l.Contacts.Length >= 1), "every support links by a shared edge");
            var gun = new PlacedModule(StartingWeapon, Vector2I.Zero);
            Check(neighbors.All(m => !ModuleGrid.ContactsBetween(m, gun).Any()), "summon supports exclude guns");
            var enhanced = LinkedStats(wolfModule, links);
            Check(enhanced.SummonHealth == _loadoutStats.SummonHealth + 12 && enhanced.BonusDamage == _loadoutStats.BonusDamage + 3 &&
                enhanced.AttackSpeedPercent == _loadoutStats.AttackSpeedPercent + 25 && enhanced.HealOnKill == 5 &&
                enhanced.FinisherDamage == 6, "five linked support effects");
            var stocks = new ShopStock { RandomSource = new Random(12) };
            foreach (bool druid in new[] { false, true })
            {
                stocks.Druid = druid;
                stocks.Reset();
                var seen = new System.Collections.Generic.HashSet<Module>();
                for (int i = 0; i < 160; i++)
                {
                    stocks.Refresh(_research, 8);
                    for (int j = 0; j < ShopStock.SlotCount; j++)
                        if (stocks[j]?.Module is { } offer)
                        {
                            Check(!druid || offer.Science == 0 && offer.UpgradeLevel == 0, "no engineer research or upgrades");
                            Check(druid || offer != DruidTotems.SoulCollector, "collector exclusivity");
                            if (offer.TotemSupport) seen.Add(offer);
                        }
                }
                Check(seen.Count == (druid ? 5 : 0), "exclusive support pool");
            }
            var origin = new Vector2(520, 290);
            var stats = StartingStats with { CritChancePercent = 0 };
            var stasis = Module.Expansion.Single(m => m.DeviceScene == "StasisLauncher");
            Check((_baseStats with { AttackSpeedPercent = 100 }).ShotInterval(stasis) == stasis.BaseInterval,
                "Druid attack speed only accelerates summons");
            var first = EnemyScene.Instantiate<Enemy>();
            var second = EnemyScene.Instantiate<Enemy>();
            _actors.AddChild(first);
            _actors.AddChild(second);
            first.Configure(origin + new Vector2(18, 0), origin, 300, 0, 4, false);
            second.Configure(origin + new Vector2(38, 10), origin, 260, 0, 4, false);
            var targets = new[] { first, second };
            var bear = new AnimalGuard(AnimalKind.Bear, stats, 0, origin, origin, _actors, _random);
            for (int i = 0; i < 400 && first.CurrentHealth > 249; i++)
                bear.Advance(1f / 60, targets);
            Check(first.CurrentHealth == 249 && second.CurrentHealth == 260, "first three single-target attacks");
            for (int i = 0; i < 120 && first.CurrentHealth == 249; i++)
                bear.Advance(1f / 60, targets);
            Check(first.CurrentHealth == 232 && second.CurrentHealth == 243, "fourth attack hits both enemies");
            var cat = new AnimalGuard(AnimalKind.Cat, stats, 0, origin, origin, _actors, _random);
            var raven = new AnimalGuard(AnimalKind.Raven, stats, 0, origin, origin, _actors, _random);
            cat.TakeHit(8);
            raven.TakeHit(100);
            Check(cat.Health == 16 && raven.Health == 18, "crouch and flight immunity");
            for (int i = 0; i < 120 && !cat.CanTakeHit; i++) cat.Advance(1f / 60, targets);
            Check(cat.CanTakeHit, "cat appearance opens hit window");
            cat.TakeHit(4);
            Check(cat.Health == 12, "cat can be injured during appearance");
            for (int i = 0; i < 150 && cat.CanTakeHit; i++) cat.Advance(1f / 60, targets);
            Check(!cat.CanTakeHit && first.CurrentHealth == 219 && second.CurrentHealth == 243, "cat attacks lowest HP then vanishes");
            var wounded = EnemyScene.Instantiate<Enemy>();
            _actors.AddChild(wounded);
            wounded.Configure(origin + new Vector2(20, 0), origin, 16, 0, 0, false);
            var hunter = new AnimalGuard(AnimalKind.Wolf, stats with { HealOnKill = 5, FinisherDamage = 6 },
                0, origin, origin, _actors, _random);
            hunter.TakeHit(7);
            int strikes = 0;
            wounded.Damaged += (_, _) => strikes++;
            var prey = new[] { wounded };
            for (int i = 0; i < 180 && wounded.IsAlive; i++) hunter.Advance(1f / 60, prey);
            Check(!wounded.IsAlive && strikes == 1 && hunter.Health == 30, "finishing bonus and on-kill heal");
            var sigilLink = links.Single(link => link.Booster.Module.BaseName == "Blood Sigil");
            Check(sigilLink.Booster.Module.Name == "吸血印记", "localized blood sigil name");
            var sigilStats = stats with { HealOnKill = LinkedStats(wolfModule, new[] { sigilLink }).HealOnKill };
            var sigilBear = new AnimalGuard(AnimalKind.Bear, sigilStats, 0, origin, origin, _actors, _random);
            int full = sigilBear.Health;
            sigilBear.TakeHit(7);
            var primary = MakePrey(18, 52);
            var flank = MakePrey(38, 1);
            var pair = new[] { primary, flank };
            for (int i = 0; i < 400 && primary.CurrentHealth > 1; i++) sigilBear.Advance(1f / 60, pair);
            Check(primary.CurrentHealth == 1 && flank.IsAlive && sigilBear.Health == full - 7, "ordinary hits do not heal");
            for (int i = 0; i < 120 && primary.IsAlive; i++) sigilBear.Advance(1f / 60, pair);
            Check(!primary.IsAlive && !flank.IsAlive && sigilBear.Health == full - 2, "one heal for a double kill");
            var last = new[] { MakePrey(18, 1) };
            for (int i = 0; i < 120 && last[0].IsAlive; i++) sigilBear.Advance(1f / 60, last);
            Check(!last[0].IsAlive && sigilBear.Health == full, "blood sigil healing capped at maximum health");

            Enemy MakePrey(int distance, int hp)
            {
                var bug = EnemyScene.Instantiate<Enemy>();
                _actors.AddChild(bug);
                bug.Configure(origin + Vector2.Right * distance, origin, hp, 0, 0, false);
                return bug;
            }

            var eligible = new[] { bear, cat, raven };
            _animals.Clear();
            _animals.AddRange(eligible);
            Check(NearestGuard(origin) == bear, "only the ground defender is eligible");
            bear.TakeHit(1000);
            Check(NearestGuard(origin) == null, "buildings regain priority after last defender dies");
        }
    }
}
