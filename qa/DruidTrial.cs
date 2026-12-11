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
            else if (OS.GetCmdlineUserArgs().Contains("totem-hover"))
                await GetNode<Main>("Game").VerifyTotemHover(OS.GetCmdlineUserArgs().Contains("swarm"));
            else if (OS.GetCmdlineUserArgs().Any(arg => arg is "grove" or "focus" or "evolution"))
                await GetNode<Main>("Game").VerifyEvolutionRoutes();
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
    internal async Task VerifyTotemHover(bool swarm)
    {
        static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
        }

        SetPhysicsProcess(false);
        _druid = _stock.Druid = true;
        _research.Reset(true);
        _research.Add(4);
        Check(_research.TryResearch(swarm ? Tech.SwarmPath : Tech.EvolutionPath), "open druid route");
        Check(_research.TryResearch(Tech.WolfVanguard), "summon two wolves from the first totem");
        if (!swarm) Check(_research.TryResearch(Tech.TrailSense), "increase actual search range");

        var wolf = new PlacedModule(DruidTotems.Modules.Single(m => m.Animal == AnimalKind.Wolf), Vector2I.Zero);
        var secondWolf = new PlacedModule(wolf.Module, Vector2I.Down);
        _backpack.Add(wolf);
        _backpack.Add(secondWolf);
        _backpack.Add(new PlacedModule(DruidTotems.Modules.Single(m => m.Animal == AnimalKind.Bear), new Vector2I(2, 0)));
        _backpack.Add(new PlacedModule(DruidTotems.Modules.Single(m => m.Animal == AnimalKind.Cat), new Vector2I(4, 0)));
        _backpack.Add(new PlacedModule(DruidTotems.Modules.Single(m => m.Animal == AnimalKind.Raven), new Vector2I(4, 2)));
        _phase = Phase.Preparing;
        StartWave();
        for (int frame = 0; frame < 300 && InputLocked; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(!InputLocked && _phase == Phase.Fighting, "enter battle");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        foreach (var group in _battleSlots.Where(s => s.DisplayedItem != null).GroupBy(s => s.DisplayedItem))
        {
            var icons = group.Select(s => s.GetNode<TextureRect>("Content/Artwork/Icon")).ToArray();
            var restingPositions = icons.Select(icon => icon.GlobalPosition).ToArray();
            var hovered = group.Last();
            hovered.EmitSignal(Control.SignalName.MouseEntered);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check(group.All(s => !s.GetNode<Label>("Content/Artwork/Detail").Visible)
                && icons.Select(icon => icon.GlobalPosition).SequenceEqual(restingPositions),
                $"Hovering {group.Key!.Module.BaseName} introduced an empty row or moved its icon");
            hovered.EmitSignal(Control.SignalName.MouseExited);
        }

        var slot = _battleSlots.Single(s => s.Cell == Vector2I.Right);
        int Shown() => _eliteAnimalPreviews.Count(preview => preview.IsVisibleInTree());
        slot.EmitSignal(Control.SignalName.MouseEntered);
        Check(_summonProgress.IsVisibleInTree() && Shown() == 0, "hover a non-origin cell before the first summon");
        foreach (var totem in _totems)
        {
            totem.Motion.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            totem.Remaining = 0;
        }
        TickSummons(0);
        foreach (var totem in _totems) totem.Motion.Advance(0.5);
        TickSummons(0);
        UpdateEliteAnimalPreviews();
        Check(Shown() == (swarm ? 0 : 2) && _animals.Count(a => a.Source == secondWolf) == 1,
            "show only living elite animals belonging to the hovered totem");
        slot.EmitSignal(Control.SignalName.MouseExited);
        Check(!_summonProgress.IsVisibleInTree() && Shown() == 0, "hide all previews on exit");
        if (swarm) return;

        slot.EmitSignal(Control.SignalName.MouseEntered);
        var animal = _animals.First(a => a.Source == wolf);
        var preview = _eliteAnimalPreviews[0];
        var ring = preview.GetNode<PixelGuide>("RangeRing");
        var aim = preview.GetNode<PixelGuide>("AimLine");
        var cooldown = preview.GetNode<ProgressBar>("Status/Cooldown");
        var experience = preview.GetNode<ProgressBar>("Status/Experience");
        Check(ring.IsVisibleInTree() && ring.Position + preview.Position == animal.SearchCenter &&
            animal.SearchRange == DruidTotems.Stats(AnimalKind.Wolf).Reach + 40 &&
            !aim.IsVisibleInTree() && cooldown.IsVisibleInTree() && cooldown.Value == 1 &&
            experience.IsVisibleInTree() && experience.Value == 0 &&
            !preview.StatusRect.Intersects(_eliteAnimalPreviews[1].StatusRect), "range, ready cooldown and both status rows");

        var enemy = EnemyScene.Instantiate<Enemy>();
        _actors.AddChild(enemy);
        enemy.Configure(animal.Position + Vector2.Right * 17, animal.Position, 1000, 0, 0, false);
        for (int tick = 0; tick < 120 && animal.Experience == 0; tick++)
            animal.Advance(1f / 60, new[] { enemy });
        UpdateEliteAnimalPreviews();
        Check(aim.IsVisibleInTree() && animal.Target == enemy &&
            cooldown.Value is > 0 and < 1 && experience.Value > 0, "live target, cooldown and experience update");
        enemy.Hit(1000, Vector2.Zero);
        UpdateEliteAnimalPreviews();
        Check(!aim.IsVisibleInTree(), "defeated target no longer has an aim line");
        animal.TakeHit(999);
        UpdateEliteAnimalPreviews();
        Check(Shown() == 1, "defeated animal loses its preview");

        foreach (var cell in new[] { new Vector2I(3, 1), new Vector2I(4, 0) })
        {
            var otherSlot = _battleSlots.Single(s => s.Cell == cell);
            otherSlot.EmitSignal(Control.SignalName.MouseEntered);
            var otherAnimal = _animals.Single(a => a.Source == otherSlot.DisplayedItem);
            Check(Shown() == 1 && preview.Position == otherAnimal.Position.Round() &&
                ring.Position + preview.Position == otherAnimal.SearchCenter, "bear and cat show their own range and status");
        }
        var ravenSlot = _battleSlots.Single(s => s.Cell == new Vector2I(4, 2));
        ravenSlot.EmitSignal(Control.SignalName.MouseEntered);
        var field = _elitePreviewsLayer.GetParent<Control>();
        Check(Shown() == 1 && ring.Position + preview.Position == -field.Position + new Vector2(4, 4),
            "raven shows the boundary when its range covers the arena");
        SelectBattlePreview(null);
        Check(Shown() == 0, "wave cleanup hides preview without requiring pointer movement");
    }

    internal async Task VerifyEvolutionRoutes()
    {
        static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
        }
        async Task WaitForUi()
        {
            for (int i = 0; i < 300 && InputLocked; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check(!InputLocked, "screen transition");
        }
        await WaitForUi();
        SetPhysicsProcess(false);
        TranslationServer.SetLocale("zh_CN");
        _druid = _stock.Druid = true;
        _research.Reset(true);
        Check(PercentUpgrade == 7 && SoulsPerPoint == 25, "Druid upgrades and initial soul cost");
        _research.Add(20);
        _baseStats = StartingStats with { SpeedAffectsSummonsOnly = true, CritChancePercent = 0 };
        _phase = Phase.Preparing;
        _gold = 500;
        ShowScreen("Shop");
        await WaitForUi();
        OpenResearch();
        await WaitForUi();
        Check(_studies.Count == 29 && _research.Has(Tech.BaseI) && !_research.Catalog.ContainsKey(Tech.BaseII) &&
            _studies.Values.All(button => string.IsNullOrEmpty(button.Text)) &&
            _studies.Values.Select(button => button.Icon?.ResourcePath).OfType<string>().Distinct().Count() == 29,
            "all 29 studies have different icons in the native druid tree");
        var groups = _studies.Values.GroupBy(button => button.GetRect().GetCenter().Y).OrderBy(row => row.Key).ToArray();
        Check(groups.Select(row => row.Count()).SequenceEqual(new[] { 5, 6, 6, 6, 6 }),
            "each main rank is flanked by two options on both routes");
        Check(UiText.Translate("Evolution I") == "精英 I" && _research.CanBuy(Tech.EvolutionPath) &&
            _research.CanBuy(Tech.SwarmPath) && !_research.CanBuy(Tech.BeastCrest), "localization and entry requirements");
        _studies[Tech.EvolutionPath].EmitSignal(Control.SignalName.MouseEntered);
        Check(_studyTip.Visible && _studyTip.GetNode<Label>("Content/Name").Text == "Evolution I" &&
            _studyTip.GetNode<Label>("Content/Effect").Text.Contains("育兽台"), "main-rank hover shows the name and localized effect");
        _studies[Tech.EvolutionPath].EmitSignal(Control.SignalName.MouseExited);
        _studies[Tech.EvolutionPath].EmitSignal(BaseButton.SignalName.Pressed);
        var swarmRanks = new[] { Tech.SwarmPath, Tech.PackWhistle, Tech.SplitNest, Tech.BurstSeed };
        var swarmOptions = new[] { (Tech.QuickCall, Tech.SwiftDeploy), (Tech.PackBond, Tech.Menagerie),
            (Tech.SturdyOffspring, Tech.SharpToothCub), (Tech.WideBurst, Tech.BlastLag) };
        var eliteRanks = new[] { Tech.EvolutionPath, Tech.BeastCrest, Tech.GuardianCharm, Tech.BeastCrown };
        var eliteOptions = new[] { (Tech.TrailSense, Tech.ThickHide), (Tech.Drill, Tech.FirstStrike),
            (Tech.Renewal, Tech.Backfill), (Tech.KeenEyes, Tech.RazorClaws) };
        Check(_research.DruidPath == DruidPath.Evolution && _research.Points == 20 &&
            swarmRanks.Concat(swarmOptions.SelectMany(pair => new[] { pair.Item1, pair.Item2 })).All(tech =>
                _studies[tech].Disabled && _research.ExcludedBy(tech) == Tech.EvolutionPath && !_research.TryResearch(tech)),
            "choosing evolution disables every swarm main and side node");
        _studies[Tech.BlastLag].EmitSignal(Control.SignalName.MouseEntered);
        Check(_studyTip.GetNode<Label>("Content/State").Text.Contains("精英 I"),
            "a locked descendant names the opposing route as the reason");
        _studies[Tech.BlastLag].EmitSignal(Control.SignalName.MouseExited);
        Check(!_research.CanBuy(Tech.GuardianCharm) && !_research.CanBuy(Tech.BeastCrown) &&
            !_research.CanBuy(Tech.Drill) && _research.CanBuy(Tech.ThickHide) && _research.CanBuy(Tech.TrailSense) &&
            DruidTotems.Supports.Single(module => module.DeviceScene == "BeastCrest").RequiredStudy == Tech.EvolutionPath,
            "rank I opens both optional nodes and the Training Stand without skipping the chain");
        foreach (var tech in new[] { Tech.BeastCrest, Tech.GuardianCharm, Tech.BeastCrown, Tech.WolfVanguard, Tech.SoulGathering })
            _studies[tech].EmitSignal(BaseButton.SignalName.Pressed);
        Check(_research.Has(Tech.BeastCrown) && _research.Has(Tech.WolfVanguard) && SoulsPerPoint == 22,
            "left modules and both public studies are purchasable");
        _research.Add(18);
        foreach (var (chosen, other) in new[] { eliteOptions[0], eliteOptions[1], (Tech.Backfill, Tech.Renewal), eliteOptions[3] })
        {
            Check(!_studies[chosen].Disabled && !_studies[other].Disabled, "both options start available");
            _studies[chosen].EmitSignal(BaseButton.SignalName.Pressed);
            int pointsAfterPurchase = _research.Points;
            _studies[other].EmitSignal(BaseButton.SignalName.Pressed);
            Check(_research.Has(chosen) && !_research.Has(other) && _studies[other].Disabled &&
                _research.Points == pointsAfterPurchase, "purchasing one option locks its sibling with no extra cost");
        }
        var linked = LinkedStats(new PlacedModule(DruidTotems.Modules[0], default), Array.Empty<BoostLink>());
        Check(linked.BonusRange == 40 && linked.SummonHealth == 0 && linked.HealOnKill == 0 &&
            linked.FirstEliteHitXp == 2 && !linked.FirstStrike && linked.Backfill && linked.CritChancePercent == 5 &&
            linked.CritDamagePercent == 150 && linked.SummonDamageMultiplier == 1.05m && linked.SummonHealthMultiplier == 1.05m,
            "only the four purchased elite side studies apply");
        CloseResearch();
        await WaitForUi();

        var stock = new ShopStock { Druid = true, RandomSource = new Random(721) };
        var seen = new System.Collections.Generic.HashSet<Module>();
        for (int roll = 0; roll < 500; roll++)
        {
            stock.Refresh(_research, 1);
            for (int slot = 0; slot < ShopStock.SlotCount; slot++) seen.Add(stock[slot]!.Module);
        }
        Check(DruidTotems.Modules.All(seen.Contains) && seen.Any(m => m.RequiredStudy == Tech.EvolutionPath) &&
            !seen.Any(m => m.RequiredStudy == Tech.SwarmPath), "all species enter first-shop stock and upgrades respect route");

        var positions = new[] { new Vector2I(0, 0), new Vector2I(0, 2), new Vector2I(4, 0), new Vector2I(4, 2) };
        for (int i = 0; i < positions.Length; i++) _backpack.Add(new PlacedModule(DruidTotems.Modules[i], positions[i]));
        StartWave();
        await WaitForUi();
        foreach (var totem in _totems) totem.Motion.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        for (int cycle = 0; cycle < 5; cycle++)
        {
            foreach (var totem in _totems) totem.Remaining = 0;
            TickSummons(0);
            foreach (var totem in _totems) totem.Motion.Advance(0.5);
            TickSummons(0);
        }
        Check(_totems.Select(totem => totem.Live).SequenceEqual(new[] { 2, 1, 3, 3 }), "each totem enforces its own capacity");

        Vector2 home = new(400, 240);
        Enemy Prey(Vector2 position)
        {
            var enemy = EnemyScene.Instantiate<Enemy>();
            _actors.AddChild(enemy);
            enemy.Configure(EnemyKind.Crawler, EnemyRoster.Stats(EnemyKind.Crawler, 0, RunDifficulty.Levels[0]),
                position, position, position);
            return enemy;
        }
        var totemItem = _totems[0].Item;
        var trainer = _animals.First(animal => animal.Source == totemItem);
        for (int trial = 0; trial < 2; trial++)
        {
            var target = Prey(trainer.Position + Vector2.Right * 18);
            for (int i = 0; i < 150 && target.IsAlive; i++) trainer.Advance(1f / 60, new[] { target });
            Check(!target.IsAlive, "training animal landed killing hit");
        }
        for (int i = 0; i < 90; i++) trainer.Advance(1f / 60, Array.Empty<Enemy>());
        Check(trainer.Experience == 6 && trainer.Level == 2, "two rewarded kills trigger natural evolution");
        StoreSurvivingAnimals();
        Check(totemItem.AnimalExperience.Peek() == 6, "survivor experience stored on the originating equipped totem");
        double remaining = _totems[0].Remaining = 8;
        trainer.TakeHit(999);
        ResolveAnimalDeaths();
        Check(_totems[0].Live == 1 && Math.Abs(remaining * 0.85 - _totems[0].Remaining) < 0.001,
            "left vacancy appears upon death and backfill shortens the next summon");
        _totems[0].Remaining = 0;
        TickSummons(0);
        _totems[0].Motion.Advance(0.5);
        TickSummons(0);
        Check(_totems[0].Live == 2 && _animals.Any(animal => animal.Source == totemItem && animal.Level == 2),
            "returning survivor enters through normal summoning at its level");

        var werewolf = new AnimalGuard(AnimalKind.Wolf, _baseStats with { DruidPath = DruidPath.Evolution }, 0,
            home, home, _actors, _random, experience: 72);
        Check(werewolf.Level == 5 && werewolf.AttackDamage == 18.2m && _actors.GetChildren().Any(node => node.SceneFilePath.EndsWith("/Wolf5.tscn")),
            "level-five wolf loads werewolf scene");
        var frontline = EnemyScene.Instantiate<Enemy>();
        var behind = EnemyScene.Instantiate<Enemy>();
        foreach (var target in new[] { frontline, behind }) _actors.AddChild(target);
        frontline.Configure(home + Vector2.Right * 28, home, 200, 0, 0, false);
        behind.Configure(home + Vector2.Right * 85, home, 200, 0, 0, false);
        for (int i = 0; i < 100; i++) werewolf.Advance(1f / 60, new[] { frontline, behind });
        Check(behind.CurrentHealth == 200, "werewolf normal strikes do not reach the far target");
        for (int i = 0; i < 240 && behind.CurrentHealth == 200; i++) werewolf.Advance(1f / 60, new[] { frontline, behind });
        Check(behind.CurrentHealth < 200, "werewolf third attack hits along the charge line");

        Enemy Stationary(Vector2 offset, int hp = 200)
        {
            var target = EnemyScene.Instantiate<Enemy>();
            _actors.AddChild(target);
            target.Configure(home + offset, home, hp, 0, 0, false);
            return target;
        }
        var drillTarget = SpecialEnemyScene.Instantiate<Enemy>();
        _actors.AddChild(drillTarget);
        drillTarget.ConfigureSpecial(SpecialEnemyWaves.BossEncounter(SpecialEnemyKind.BroodQueen, 14, RunDifficulty.Levels[0]),
            home + Vector2.Right * 24, new SpecialEnemyArena(SpawnCenter, SpawnPoints, EnemyContact));
        var recruit = new AnimalGuard(AnimalKind.Wolf, linked with { CritChancePercent = 0 }, 0, home, home, _actors, _random);
        var trainingTargets = new[] { drillTarget };
        int full = drillTarget.CurrentHealth;
        for (int i = 0; i < 120 && drillTarget.CurrentHealth == full; i++) recruit.Advance(1f / 60, trainingTargets);
        Check(full - drillTarget.CurrentHealth == 15 && recruit.Experience == 3,
            "drill awards extra XP without first-strike damage");
        int afterFirst = drillTarget.CurrentHealth;
        for (int i = 0; i < 120 && drillTarget.CurrentHealth == afterFirst; i++) recruit.Advance(1f / 60, trainingTargets);
        Check(afterFirst - drillTarget.CurrentHealth == 15 && recruit.Experience == 3,
            "the second blow does not grant drill XP again");

        var veteran = _baseStats with { DruidPath = DruidPath.Evolution };
        var crowned = new AnimalGuard(AnimalKind.Wolf,
            veteran with { DruidSupport = DruidSupport.Charm | DruidSupport.Crown }, 0,
            home, home, _actors, _random, experience: 39);
        crowned.TakeHit(12);
        Check(crowned.Health == 18 && crowned.AttackDamage == 14m * 1.20m, "Crown is inactive at level three");
        var prey = Prey(home + Vector2.Right * 18);
        for (int i = 0; i < 240 && crowned.Level < 4; i++)
            crowned.Advance(1f / 60, prey.IsAlive ? new[] { prey } : Array.Empty<Enemy>());
        Check(crowned.Level == 4 && crowned.Health == 23 && crowned.AttackDamage == 14m * 1.25m * 1.10m,
            "Evolution heals 15% and level four activates the 10% crown bonus");
        var bear = new AnimalGuard(AnimalKind.Bear, veteran, 0, home, home, _actors, _random, experience: 72);
        var outer = Stationary(Vector2.Down * 75);
        var bearTargets = new[] { Stationary(Vector2.Right * 18), outer };
        for (int i = 0; i < 300 && outer.CurrentHealth == 200; i++) bear.Advance(1f / 60, bearTargets);
        Check(outer.CurrentHealth < 200, "bear second shock ring reaches a target outside the inner ring");

        var raven = new AnimalGuard(AnimalKind.Raven, veteran, 0, home, home, _actors, _random, experience: 72);
        var ravenTargets = new[] { Stationary(new Vector2(18, 0)), Stationary(new Vector2(39, 45)), Stationary(new Vector2(45, -43)) };
        for (int i = 0; i < 120 && ravenTargets[0].CurrentHealth == 200; i++) raven.Advance(1f / 60, ravenTargets);
        Check(ravenTargets.All(target => target.CurrentHealth < 200), "raven level five pierces three targets in one action");

        var cat = new AnimalGuard(AnimalKind.Cat, veteran, 0, home, home, _actors, _random, experience: 72);
        var catTargets = new[] { Stationary(new Vector2(18, 0), 1), Stationary(new Vector2(70, 45), 1), Stationary(new Vector2(90, -60), 1) };
        for (int i = 0; i < 240 && catTargets.Any(target => target.IsAlive); i++) cat.Advance(1f / 60, catTargets);
        Check(catTargets.All(target => !target.IsAlive), "cat level five chains two further teleport kills");

        _research.Reset(true);
        _research.Add(34);
        Check(_research.TryResearch(Tech.SwarmPath) && !_research.CanBuy(Tech.SplitNest) &&
            _research.TryResearch(Tech.PackWhistle) && _research.TryResearch(Tech.SplitNest) && _research.TryResearch(Tech.BurstSeed) &&
            eliteRanks.Concat(eliteOptions.SelectMany(pair => new[] { pair.Item1, pair.Item2 })).All(tech =>
                _research.ExcludedBy(tech) == Tech.SwarmPath && !_research.TryResearch(tech)),
            "choosing swarm locks every evolution main and side node");
        var alternativeSwarm = new ResearchProgress();
        alternativeSwarm.Reset(true);
        alternativeSwarm.Add(40);
        foreach (var tech in swarmRanks) Check(alternativeSwarm.TryResearch(tech), "side options are not required for main ranks");
        for (int i = 0; i < swarmOptions.Length; i++)
        {
            var (left, rightOption) = swarmOptions[i];
            Check(alternativeSwarm.TryResearch(rightOption) && alternativeSwarm.ExcludedBy(left) == rightOption &&
                !alternativeSwarm.TryResearch(left), "choosing a right-side option locks its left sibling");
        }
        var right = _baseStats with { DruidPath = DruidPath.Swarm, DruidSupport = DruidSupport.Split | DruidSupport.Burst };
        var source = new AnimalGuard(AnimalKind.Wolf, right, 0, home, home, _actors, _random);
        var targetOfBurst = EnemyScene.Instantiate<Enemy>();
        _actors.AddChild(targetOfBurst);
        targetOfBurst.Configure(home + Vector2.Right * 10, home, 100, 0, 0, false);
        _enemies.Add(targetOfBurst);
        _animals.Clear();
        _animals.Add(source);
        Check(source.Health == 18, "swarm wolf has sixty percent health");
        source.TakeHit(999);
        ResolveAnimalDeaths();
        Check(_animals.Count == 2 && _animals.All(animal => animal.IsOffspring && animal.Health == 5) &&
            targetOfBurst.CurrentHealth == 86, "adult death bursts and creates two smaller offspring");
        foreach (var child in _animals) child.TakeHit(999);
        ResolveAnimalDeaths();
        Check(_animals.Count == 0 && targetOfBurst.CurrentHealth == 86, "offspring do not retrigger death effects");
        var sample = new Totem(totemItem, AnimalKind.Wolf, _totems[0].Device, right, 0) { Count = 1 };
        Check(SummonRate(sample, 1) == SummonRate(sample, 50) && Math.Abs(SummonRate(sample, 50) - 1 / 0.7) < 0.001,
            "swarm rate ignores population");
        foreach (var (chosen, other) in new[] { swarmOptions[0], swarmOptions[1], swarmOptions[2], (Tech.BlastLag, Tech.WideBurst) })
            Check(_research.TryResearch(chosen) && _research.ExcludedBy(other) == chosen && !_research.TryResearch(other),
                $"{chosen} is available at its rank and excludes {other}");
        var boosted = LinkedStats(totemItem, Array.Empty<BoostLink>());
        Check(boosted.AttackSpeedPercent == 15 && boosted.OffspringHealthFraction == 0.35m &&
            boosted.OffspringDamageFraction == 0.25m && !boosted.SwiftDeploy && boosted.BlastLag &&
            boosted.DeathBurstRadius == 48 && boosted.SummonDamageMultiplier == 1.10m,
            "only the four purchased swarm side studies apply");
        _backpack.Add(new PlacedModule(DruidTotems.Modules[0], new Vector2I(1, 4)));
        Check(LinkedStats(totemItem, Array.Empty<BoostLink>()).AttackSpeedPercent == 25,
            "kinship requires two equipped totems of the same kind");
        var enlarged = new AnimalGuard(AnimalKind.Wolf, boosted with { DruidSupport = right.DruidSupport },
            0, home, home, _actors, _random);
        var farBurstTarget = EnemyScene.Instantiate<Enemy>();
        _actors.AddChild(farBurstTarget);
        farBurstTarget.Configure(home + Vector2.Right * 50, home, 200, 60, 0, false);
        float travelWithoutSlow = farBurstTarget.Position.DistanceTo(farBurstTarget.PredictPosition(0.25f));
        _enemies.Add(farBurstTarget);
        _animals.Add(enlarged);
        enlarged.TakeHit(999);
        ResolveAnimalDeaths();
        Check(_animals.Count == 2 && _animals.All(animal => animal.Health == 6 && animal.AttackDamage == 3.85m)
            && farBurstTarget.CurrentHealth == 185, "purchased offspring and burst effects apply to live actors");
        float travelSlowed = farBurstTarget.Position.DistanceTo(farBurstTarget.PredictPosition(0.25f));
        Check(Math.Abs(travelSlowed / travelWithoutSlow - 0.65f) < 0.001f, "burst survivors move 35% slower");

        _research.Reset(true);
        _research.Add(40);
        foreach (var tech in swarmRanks.Append(Tech.SharpToothCub).Append(Tech.WideBurst))
            Check(_research.TryResearch(tech), $"Alternate swarm research: {tech}");
        var wide = LinkedStats(totemItem, Array.Empty<BoostLink>());
        Check(wide.OffspringDamageFraction == 0.35m && wide.OffspringHealthFraction == 0.25m &&
            wide.DeathBurstRadius == 56 && !wide.BlastLag, "Sharp-tooth cub and wide burst");

        _research.Reset(true);
        _research.Add(40);
        foreach (var tech in eliteRanks.Append(Tech.Renewal))
            Check(_research.TryResearch(tech), $"Alternate evolution research: {tech}");
        Check(LinkedStats(totemItem, Array.Empty<BoostLink>()).HealOnKill == 2, "Lifeblood restores two HP");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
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
        Check(_choices.Visible && _picks.Select((button, i) => button.Text == (_offers[i] switch
        {
            Upgrade.Speed => UiText.Format("Summon rate  +{0}%", 7),
            Upgrade.Multiplier => UiText.Format("Summon multiplier  +{0}%", 7),
            _ => DruidUpgradeNames[(int)_offers[i]]
        })).All(ok => ok),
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
            Check(_stock[i]?.Module is { Science: 0, UpgradeLevel: 0 }, "druid shop");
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
        Study(Tech.TotemResonance);
        Check(_research.Has(Tech.TotemResonance), "shared totem research");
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
            Check(offer >= 0, "totem available: " + kind);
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
            var species = new System.Collections.Generic.HashSet<AnimalKind>();
            for (int roll = 0; roll < 250; roll++)
            {
                stock.Refresh(research, 9);
                for (int i = 0; i < ShopStock.SlotCount; i++)
                {
                    var module = stock[i]!.Module;
                    Check(module.Science == 0 && module.UpgradeLevel == 0, "no engineer research or upgraded stock");
                    if (module.Animal is { } kind) species.Add(kind);
                }
            }
            Check(species.Count == 4 && !research.Catalog.ContainsKey(Tech.BaseII), "all species enter the flat tree stock");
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
            var neighbors = DruidTotems.Supports.Where(m => m.RequiredStudy == null).Select(m => new PlacedModule(m, Vector2I.Down)).ToArray();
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
                Check(seen.Count == (druid ? DruidTotems.Supports.Count(m => m.RequiredStudy == null) : 0), "exclusive support pool");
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
            for (int i = 0; i < 400 && first.CurrentHealth > 228; i++)
                bear.Advance(1f / 60, targets);
            Check(first.CurrentHealth == 228 && second.CurrentHealth == 260, "first three single-target attacks");
            for (int i = 0; i < 120 && first.CurrentHealth == 228; i++)
                bear.Advance(1f / 60, targets);
            Check(first.CurrentHealth == 204 && second.CurrentHealth == 236, "fourth attack hits both enemies");
            var cat = new AnimalGuard(AnimalKind.Cat, stats, 0, origin, origin, _actors, _random);
            var raven = new AnimalGuard(AnimalKind.Raven, stats, 0, origin, origin, _actors, _random);
            cat.TakeHit(8);
            raven.TakeHit(100);
            Check(cat.Health == 15 && raven.Health == 17, "crouch and flight immunity");
            for (int i = 0; i < 120 && !cat.CanTakeHit; i++) cat.Advance(1f / 60, targets);
            Check(cat.CanTakeHit, "cat appearance opens hit window");
            cat.TakeHit(4);
            Check(cat.Health == 11, "cat can be injured during appearance");
            for (int i = 0; i < 150 && cat.CanTakeHit; i++) cat.Advance(1f / 60, targets);
            Check(!cat.CanTakeHit && first.CurrentHealth == 186 && second.CurrentHealth == 236, "cat attacks lowest HP then vanishes");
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
            Check(!wounded.IsAlive && strikes == 1 && hunter.Health == 28, "finishing bonus and on-kill heal");
            var sigilLink = links.Single(link => link.Booster.Module.BaseName == "Blood Sigil");
            Check(sigilLink.Booster.Module.Name == "吸血印记", "localized blood sigil name");
            var sigilStats = stats with { HealOnKill = LinkedStats(wolfModule, new[] { sigilLink }).HealOnKill };
            var sigilBear = new AnimalGuard(AnimalKind.Bear, sigilStats, 0, origin, origin, _actors, _random);
            int full = sigilBear.Health;
            sigilBear.TakeHit(7);
            var primary = MakePrey(18, 73);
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
