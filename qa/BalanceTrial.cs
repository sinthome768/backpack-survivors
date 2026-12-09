using Godot;
using System;
using System.Linq;
using System.Collections.Generic;

public partial class BalanceTrial : Node
{
    private Main.TrialPilot _pilot = null!;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        int difficulty = 3;
        if (DisplayServer.GetName() != "headless" || args.Length is < 2 or > 4 ||
            (args.Length >= 3 && args[2] is not ("progression" or "endless" or "druid" or "druid-two-wolves")) ||
            (args.Length == 4 && (!int.TryParse(args[3], out difficulty) || (uint)difficulty >= RunDifficulty.Levels.Length)))
            throw new InvalidOperationException("Use headless mode: seed route [progression|endless|druid|druid-two-wolves [difficulty 0-5]].");
        bool twoWolves = args.Length >= 3 && args[2] == "druid-two-wolves";
        _pilot = new Main.TrialPilot(GetNode<Main>("Game"), int.Parse(args[0]), int.Parse(args[1]),
            args.Length >= 3, args.Length >= 3 && args[2] == "endless", difficulty,
            twoWolves || (args.Length >= 3 && args[2] == "druid"));
    }

    public override void _Process(double delta)
    {
        try
        {
            if (_pilot.Step()) FinishTrial();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            SetProcess(false);
            GetTree().Quit(1);
        }
    }

    private async void FinishTrial()
    {
        SetProcess(false);
        var tree = GetTree();
        GetNode<Main>("Game").QueueFree();
        _pilot = null!;
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        // Release managed resource handles while Godot can still service finalizers.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        tree.Quit();
    }
}

public partial class Main
{
    internal sealed class TrialPilot(Main game, int seed, int route, bool progression, bool challengeEndless = false, int difficulty = 3, bool druid = false)
    {
        private bool _started;
        private int _waveStartHp;
        private int _reported;
        private float _lowestFraction = 1;
        private int _peakSpawnDirections;
        private int _observedBatches;
        private SpecialEnemyKind? _firstElite;
        private readonly HashSet<SpecialEnemyKind> _observedKinds = new();
        private int _encounterHealth;
        private bool _observedEncounter => _observedKinds.Count != 0;
        private bool InEndless => Balance.EndlessNumber(game._wave) > 0;
        private int RemainingShops => InEndless ? Math.Min(8, 100 - Balance.EndlessNumber(game._wave))
            : Balance.Waves.Length - game._wave - 1;
        private bool _observedBurrow;
        private int _broodCount;
        private float _encounterArrival;
        private string _kitAtStart = "";
        private readonly HashSet<string> _offeredModules = new();
        private readonly List<string> _purchasedModules = new();
        private string _lastPicks = "";
        private string _waitingForTech = "";
        private int _rpNeeded, _rpAtWaveStart;
        private readonly Random _choices = new(seed + 27011);

        public bool Step()
        {
            if (game._changingPage) return false;
            if (!_started)
            {
                _started = true;
                game._random.Seed = (ulong)seed;
                game._stock.RandomSource = new Random(seed + 131);
                game._difficulty = RunDifficulty.Levels[difficulty];
                game._druid = druid;
                game.StartRun();
                if (druid && game._totems.Count(t => t.Kind == AnimalKind.Wolf) != 2)
                    throw new InvalidOperationException("Expected two active Wolf Totems on wave one.");
                if (druid)
                    GD.Print($"DRUID_START,{seed},{Array.IndexOf(RunDifficulty.Levels, game._difficulty)},{game.StartingEquipment.DeviceScene}");
                CaptureWaveStart();
                return false;
            }
            if (game._phase is Phase.Fighting or Phase.Cleared)
            {
                _lowestFraction = Math.Min(_lowestFraction, (float)game._health / game.MaxHealth);
                ObserveBatches();
                ObserveEncounter();
                return false;
            }

            if (game._phase == Phase.Settlement && game._summary.Visible)
            {
                ReportWave();
                if (challengeEndless && Balance.EndlessNumber(game._wave) >= 100) return true;
                game._continue.EmitSignal(BaseButton.SignalName.Pressed);
                return false;
            }
            if (game._phase == Phase.Settlement && game._choices.Visible)
            {
                if (game._offers.Distinct().Count() != 3) throw new InvalidOperationException("Duplicate upgrades.");
                int expand = Array.IndexOf(game._offers, Upgrade.Cell);
                int pick = expand >= 0 ? expand : 0;
                if (progression)
                {
                    // Economy follows the first offer. Other routes prioritize their build.
                    var priorities = route switch
                    {
                        1 => new[] { Upgrade.Speed, Upgrade.Damage, Upgrade.Multiplier },
                        2 => new[] { Upgrade.Multiplier, Upgrade.Speed, Upgrade.Damage },
                        3 => new[] { Upgrade.Damage, Upgrade.Multiplier, Upgrade.Speed },
                        _ => Array.Empty<Upgrade>()
                    };
                    if (druid)
                    {
                        bool crowded = game._backpack.Cells.Count() - game._backpack.Items.Sum(x => x.Shape.Length) < 4;
                        priorities = crowded
                            ? new[] { Upgrade.Cell, Upgrade.Damage, Upgrade.Speed, Upgrade.Multiplier, Upgrade.SummonHealth }
                            : new[] { Upgrade.Damage, Upgrade.Speed, Upgrade.Multiplier, Upgrade.SummonHealth, Upgrade.Cell };
                    }
                    pick = priorities.Select(x => Array.IndexOf(game._offers, x)).FirstOrDefault(i => i >= 0);
                    _lastPicks += game._offers[pick] + "|";
                }
                game._picks[pick].EmitSignal(BaseButton.SignalName.Pressed);
                return false;
            }
            if (game._phase == Phase.Settlement && game._expansion.Visible)
            {
                var cell = game._backpack.Frontier.First();
                game._expansion.GetChildren().OfType<Button>().First().EmitSignal(BaseButton.SignalName.Pressed);
                if (!game._backpack.CanPlace(new[] { Vector2I.Zero }, cell) ||
                    !game._battleSlots.Any(slot => slot.Cell == cell && slot.Size.X * slot.Scale.X > 0) ||
                    !game._slots.Any(slot => slot.InBackpack && slot.Cell == cell && slot.Size.X * slot.Scale.X > 0))
                    throw new InvalidOperationException("Missing expansion.");
                return false;
            }
            if (game._phase == Phase.Ended)
            {
                if (game._health == 0) ReportWave();
                else if (challengeEndless && !InEndless)
                {
                    game.GetNode<Button>("Results/Endless").EmitSignal(BaseButton.SignalName.Pressed);
                    return false;
                }
                return true;
            }
            Prepare();
            if (progression && !druid) OrderRefit();
            int previousHealth = game._health;
            game.StartWave();
            if (game._health != game._difficulty.Recover(previousHealth, game.MaxHealth))
                throw new InvalidOperationException("Unexpected wave-start healing.");
            CaptureWaveStart();
            return false;
        }

        private void CaptureWaveStart()
        {
            _waveStartHp = game._health;
            _rpAtWaveStart = game._research.Points;
            _lowestFraction = 1;
            _peakSpawnDirections = 0;
            _observedBatches = 0;
            _observedKinds.Clear();
            _encounterHealth = 0;
            _observedBurrow = false;
            _broodCount = 0;
            _encounterArrival = 0;
            ObserveEncounter();
            if (progression)
                _kitAtStart = string.Join("|", game._backpack.Items.Select(x => x.Module.DeviceScene +
                    (x.IsUpgrading ? "~offline" : x.Module.UpgradeLevel > 0 ? $"~{x.Module.UpgradeLevel}" : "")));
        }

        private void ObserveEncounter()
        {
            foreach (var enemy in game._enemies)
            {
                if (enemy.Special is not { } special) continue;
                _observedBurrow |= special.State == SpecialEnemyState.Burrowing;
                _broodCount = Math.Max(_broodCount, special.BroodsHatched);
                if (!_observedKinds.Add(special.Kind)) continue;
                _encounterHealth += special.MaxHealth;
                var wave = game._activeWave;
                float elapsed = wave.Seconds - game._time;
                float arrival = wave.TimedElite ? SpecialEnemyWaves.EliteArrival : 0;
                if (elapsed < arrival || elapsed > arrival + 0.02f)
                    throw new InvalidOperationException($"{special.Kind} appeared at {elapsed:F3}s on wave {game._wave + 1}.");
                if (game._wave == 8) _firstElite = special.Kind;
                if (game._wave == 10 && _firstElite == special.Kind)
                    throw new InvalidOperationException("The two elites matched.");
                _encounterArrival = elapsed;
                GD.Print(FormattableString.Invariant($"ARRIVAL,{seed},{route},{game._wave + 1},{special.Kind},{elapsed:F3},{special.MaxHealth}"));
            }
        }

        private void ObserveBatches()
        {
            var wave = game._activeWave;
            int warnings = game._spawnWarnings.Count(warning => warning.Visible);
            if (warnings != game._pendingDirections || warnings > wave.PeakDirections ||
                (game._time <= 0 && warnings > 0))
                throw new InvalidOperationException($"Wave {game._wave + 1} showed {warnings} unexpected warnings.");
            _peakSpawnDirections = Math.Max(_peakSpawnDirections, warnings);
            _observedBatches = game._batchesSpawned;
        }

        private void ResearchBuild()
        {
            var plan = route switch
            {
                0 => new[] { Tech.Mining, Tech.BaseII, Tech.Workshop, Tech.Shells, Tech.BaseIII, Tech.Independent },
                1 => new[] { Tech.BaseII, Tech.Pulse, Tech.Workshop, Tech.BaseIII, Tech.Coils, Tech.BaseIV },
                2 => new[] { Tech.BaseII, Tech.Shells, Tech.Workshop, Tech.BaseIII, Tech.Independent, Tech.BaseIV },
                _ => new[] { Tech.BaseII, Tech.BaseIII, Tech.BaseIV, Tech.Overdrive, Tech.Armor, Tech.Workshop, Tech.Shells, Tech.Coils }
            };
            if (druid)
                plan = route == 1
                    ? new[] { Tech.SwarmPath, Tech.SoulGathering, Tech.PackWhistle, Tech.SplitNest, Tech.BurstSeed, Tech.QuickCall, Tech.SturdyOffspring, Tech.WideBurst, Tech.TotemResonance, Tech.Vouchers,
                        Tech.SwiftDeploy, Tech.PackBond, Tech.Menagerie, Tech.SharpToothCub, Tech.BlastLag }
                    : new[] { Tech.EvolutionPath, Tech.SoulGathering, Tech.BeastCrest, Tech.GuardianCharm, Tech.BeastCrown, Tech.TrailSense, Tech.ThickHide, Tech.Renewal, Tech.TotemResonance, Tech.Vouchers,
                        Tech.Drill, Tech.FirstStrike, Tech.Backfill, Tech.KeenEyes, Tech.RazorClaws };
            game._researchPanel.Show();
            _waitingForTech = "";
            _rpNeeded = 0;
            foreach (var tech in plan)
            {
                if (game._research.Has(tech) || game._research.ExcludedBy(tech).HasValue) continue;
                if (!game._research.CanBuy(tech))
                {
                    _rpNeeded = game._research.Catalog[tech].Cost - game._research.Points;
                    if (_rpNeeded > 0) _waitingForTech = tech.ToString();
                    break;
                }
                game.Study(tech);
            }
            game._researchPanel.Hide();
        }

        private void OrderRefit()
        {
            var weapons = game._backpack.Items.Where(x => x.Module.Damage > 0).ToList();
            if (weapons.Count < 3 || RemainingShops == 0) return;
            var item = weapons.Where(x => x.Module.CanUpgrade && !x.IsUpgrading && game._gold >= x.Module.NextUpgradeCost)
                .OrderByDescending(x => (float)x.Module.Damage / x.Module.Interval).FirstOrDefault();
            if (item == null) return;
            var slot = game._slots.First(s => s.InBackpack && game.GetItem(s) == item);
            if (game.CanOrderUpgrade(slot, item) && game.OpenModuleMenu(slot)) game.UpgradeWeapon();
        }

        private void ReportWave()
        {
            int number = ++_reported;
            var wave = game._activeWave;
            bool survived = game._health > 0;
            if (survived && (game._time != 0 || game._spawned == 0 || _observedBatches == 0))
                throw new InvalidOperationException($"Wave {number} finished without completing its spawn timer.");
            int specials = (Balance.HasElite(number - 1) ? 1 : 0) + (Balance.HasBoss(number - 1) ? 1 : 0);
            if (game._difficulty.HasDoubleBoss(number - 1)) specials++;
            if ((survived || Balance.HasBoss(number - 1)) && _observedKinds.Count != specials)
                throw new InvalidOperationException($"Incorrect special encounter on wave {number}.");
            int plannedEnemies = game._spawned + _observedKinds.Count;
            int totalEnemies = plannedEnemies + game._generatedEnemies;
            if (survived && game._waveKills != totalEnemies)
                throw new InvalidOperationException($"Wave {number} cleared with {totalEnemies - game._waveKills} enemies alive.");
            GD.Print($"BATCHES,{seed},{route},{number},{wave.Seconds},{_observedBatches},{_peakSpawnDirections}");
            GD.Print($"ENEMIES,{seed},{route},{number},{plannedEnemies},{game._generatedEnemies},{game._waveKills}");
            if (_observedEncounter)
                GD.Print($"ENCOUNTER,{seed},{route},{number},{string.Join("+", _observedKinds)},{_observedBurrow},{_broodCount}");
            string kit = string.Join("+", game._backpack.Items.Select(item => item.Module.DeviceScene));
            if (progression)
            {
                var techs = string.Join("|", Enum.GetValues<Tech>().Where(game._research.Has));
                var low = Math.Min(_lowestFraction, (float)game._health / game.MaxHealth);
                string encounter = _observedEncounter
                    ? FormattableString.Invariant($"{string.Join("+", _observedKinds)},{_encounterArrival:F3},{_encounterHealth},{_observedBurrow},{_broodCount}")
                    : ",,,,";
                GD.Print(FormattableString.Invariant($"PROGRESSION,{seed},{route},{number},{_waveStartHp},{game._health},{game.MaxHealth},{low:F5},{game._waveKills},{plannedEnemies},{game._level},{game._research.Tier},{techs},{_lastPicks.TrimEnd('|')},{_kitAtStart},{_rpAtWaveStart},{game._research.Points},{_waitingForTech},{_rpNeeded},{encounter},{string.Join("|", _offeredModules.OrderBy(id => id, StringComparer.Ordinal))},{string.Join("|", _purchasedModules)}"));
                _lastPicks = "";
            }
            GD.Print(FormattableString.Invariant($"TRIAL,{seed},{route},{number},{_waveStartHp},{game._health},{plannedEnemies},{game._gold},{kit}"));

        }

        private void Prepare()
        {
            _offeredModules.Clear();
            _purchasedModules.Clear();
            if (progression) ResearchBuild();
            else if (route == 3)
                game._research.TryResearch(Tech.BaseII);
            bool refreshed = false, benched = false;
            int druidRefreshes = 0;
            int nextWave = game._wave + 1;
            int targetGuns = nextWave switch { 2 => 2, <= 4 => 3, <= 7 => 4, _ => 5 };
            if (_lowestFraction < 0.7f) targetGuns++;
            // Leave room for the existing refit policy to take one weapon offline.
            if (game._research.Has(Tech.Workshop) && RemainingShops > 0) targetGuns++;
            while (true)
            {
                int guns = game._backpack.Items.Count(x => x.Module.Damage > 0 && !x.IsUpgrading);
                bool needGun = !druid && progression && guns < targetGuns;
                int bestSlot = -1;
                Placement best = default;
                for (int i = 0; i < ShopStock.SlotCount; i++)
                {
                    if (game._stock[i]?.Module is not { } module) continue;
                    _offeredModules.Add(module.DeviceScene);
                    if (!game.CanBuy(module)) continue;
                    bool gun = module.Damage > 0;
                    if (needGun && guns < 2 && !gun && game._gold - game._difficulty.ShelfPrice(module) < game._difficulty.ShelfPrice(Balance.PulsePrice)) continue;
                    var placement = BestPlacement(module, !benched);
                    if (placement.Score <= 0) continue;
                    if (needGun && gun) placement = placement with { Score = placement.Score + 4 };
                    if (placement.Score <= best.Score) continue;
                    best = placement;
                    bestSlot = i;
                }
                if (bestSlot < 0)
                {
                    if (druid)
                    {
                        if (druidRefreshes >= 4 || !game.CanRefreshShop ||
                            game._gold < game._difficulty.ShelfPrice(10) + ShopStock.RefreshCost) break;
                        druidRefreshes++;
                        game.RefreshShop();
                        continue;
                    }
                    if (!refreshed && game._gold >= game._difficulty.ShelfPrice(Balance.PulsePrice) + ShopStock.RefreshCost &&
                        game._backpack.Items.Sum(item => item.Shape.Length) < 24)
                    {
                        refreshed = true;
                        game.RefreshShop();
                        continue;
                    }
                    break;
                }
                game.Buy(bestSlot);
                var item = game._storage.Items[^1];
                if (best.Blocker is { } blocker)
                {
                    game.Relocate(blocker, true, !best.Bench, best.Destination);
                    benched |= best.Bench;
                }
                _purchasedModules.Add(item.Module.DeviceScene);
                for (int turn = 0; turn < best.Rotation; turn++)
                    item.ApplyRotation(item.RotatedShape());
                if (!game._backpack.CanPlace(item.Shape, best.Cell))
                    throw new InvalidOperationException("Purchase no longer fits the proposed layout.");
                game.Relocate(item, false, true, best.Cell);
            }
        }

        private readonly record struct Placement(double Score, int Rotation, Vector2I Cell,
            PlacedModule? Blocker = null, Vector2I Destination = default, bool Bench = false);

        private static Vector2I? FindSpaceOutside(ModuleGrid grid, PlacedModule item, HashSet<Vector2I> reserved)
        {
            foreach (var cell in grid.Cells)
            {
                var origin = cell - item.Shape[0];
                if (grid.CanPlace(item.Shape, origin, item) && !item.Shape.Any(c => reserved.Contains(origin + c)))
                    return origin;
            }
            return null;
        }

        // Opportunity cost of giving up an equipped module for a late shop offer.
        private double BenchCost(PlacedModule item, Module offer)
        {
            var old = item.Module;
            if (old.DeviceScene == offer.DeviceScene || old.UpgradeLevel > 0) return double.PositiveInfinity;
            if ((old.DeviceScene, offer.DeviceScene) is ("AmplifierCoil", "AlienBooster") or ("CoolingFan", "OverloadReactor"))
                return 3 * game._backpack.Items.Count(weapon => ModuleGrid.ContactsBetween(item, weapon).Any());
            if (offer.DeviceScene == "FireControl" && old.Passive?.Stat is PassiveStat.CritChance or PassiveStat.CritDamage)
                return 6;
            if (old.Income > 0 || old.Science > 0)
                return Math.Min(18, RemainingShops * (old.Income + old.Science * 2));
            if (old.IsWeapon && game._backpack.Items.Any(x => x != item && !x.IsUpgrading &&
                x.Module.DeviceScene == old.DeviceScene))
                return 7 + (double)old.Damage / old.Interval * 0.2;
            return double.PositiveInfinity;
        }

        private Placement BestPlacement(Module module, bool mayBench)
        {
            var grid = game._backpack;
            int owned = grid.Items.Count(x => x.Module.DeviceScene == module.DeviceScene);
            double value = module.DeviceScene switch
            {
                "PulseGun" => route == 1 ? 14 : 9,
                "Mortar" => route == 2 ? 16 : 10,
                "HeavyMortar" => 20,
                "AmplifierCoil" => 3,
                "SampleAnalyzer" when route == 3 && owned == 0 && game._wave <= 2 => 25,
                "Refinery" when route == 0 && owned == 0 && game._wave <= 2 => 18,
                _ => 0
            };
            if (progression)
            {
                value = module.DeviceScene switch
                {
                    "SampleAnalyzer" when route == 3 && owned < 2 && game._wave <= 3 => 22,
                    "RepairStation" when owned == 0 => route == 0 ? 16 : 8,
                    "ScatterGun" => route == 0 ? 12 : 8,
                    "Railgun" => route == 2 ? 19 : 14,
                    "HeavyMortar" => route == 2 ? 19 : 12,
                    "ArcTower" => 21,
                    "StasisLauncher" when owned == 0 => 5 + Math.Min(12, grid.Items
                        .Where(x => x.Module.Damage > 0 && !x.IsUpgrading)
                        .Sum(x => 0.35 * module.StasisDuration / x.Module.Interval) * 2),
                    "BufferArmor" when owned == 0 => 9 + 12 * (1 - _lowestFraction),
                    "DeepRefinery" when owned == 0 => Math.Clamp(
                        game.EffectiveDevice(module).Income * RemainingShops - game._difficulty.ShelfPrice(module), 0, 20),
                    "CoolingFan" or "FireControl" or "AlienBooster" => 5,
                    "OverloadReactor" => 10,
                    _ => value
                };
                if (module.Passive is { } bonus && grid.Items.Count(x => x.Module.Damage > 0) >= 2)
                {
                    // Buy global bonuses once the build has enough weapons to benefit.
                    value = bonus.Stat switch
                    {
                        PassiveStat.FlatDamage or PassiveStat.AttackSpeed => route == 1 ? 13 : 10,
                        PassiveStat.Range or PassiveStat.ArmoredDamage => route == 2 ? 12 : 9,
                        PassiveStat.MaxHealth or PassiveStat.ContactReduction => route == 0 ? 12 : 8,
                        _ => 10
                    };
                    value -= 3 * owned;
                }
                if (module.UpgradeLevel > 0) value += 2;
            }
            if (druid)
            {
                int totems = grid.Items.Count(x => x.Module.Animal.HasValue);
                value = module.DeviceScene switch
                {
                    "SoulCollector" when owned == 0 => 100,
                    "WolfTotem" when totems < 3 => 65,
                    "BearTotem" when owned == 0 => 55,
                    "RavenTotem" => 50 - Math.Min(owned, 5),
                    "WolfTotem" => 39 - Math.Min(owned, 6),
                    "CatTotem" => 44 - Math.Min(owned, 6),
                    "BearTotem" => 38 - Math.Min(owned, 6),
                    "RepairStation" when owned == 0 && totems >= 3 => 35,
                    "BeastCrest" or "GuardianCharm" or "BeastCrown" or "PackWhistle" or "SplitNest" or "BurstSeed"
                        when owned == 0 && totems >= 2 => 42,
                    "CallingDrum" or "FangStone" when totems >= 2 => 25,
                    "BarkWrap" or "HuntMark" or "SapChalice" when totems >= 3 => 18,
                    "StasisLauncher" when totems >= 3 && owned == 0 => 22,
                    _ => 0
                };
            }
            if (value == 0) return default;
            if (module.Damage > 0) value -= Math.Min(owned, 4) * 0.85;
            var ghost = new PlacedModule(module, default);
            Placement best = default;
            var cells = grid.Cells.ToHashSet();
            var storage = game._storage;
            var purchaseSpace = storage.FindSpace(module.Cells)!.Value;
            var reserved = module.Cells.Select(c => purchaseSpace + c).ToHashSet();
            for (int turn = 0; turn < 4; turn++)
            {
                foreach (var cell in grid.Cells)
                {
                    ghost.Origin = cell - ghost.Shape[0];
                    var footprint = ghost.Cells.ToHashSet();
                    if (!footprint.IsSubsetOf(cells)) continue;
                    var occupants = footprint.Select(grid.At).OfType<PlacedModule>().Distinct().ToArray();
                    PlacedModule? blocker = null;
                    Vector2I destination = default;
                    bool bench = false;
                    double moveCost = 0;
                    if (occupants.Length > 0)
                    {
                        if (!progression || occupants.Length != 1 || ghost.Shape.Length < 2) continue;
                        blocker = occupants[0];
                        if (!blocker.CanMove) continue;
                        Vector2I? space = null;
                        if (!blocker.Module.IsWeapon && !blocker.Module.IsBooster)
                            space = FindSpaceOutside(grid, blocker, footprint);
                        moveCost = 2;
                        if (space is null)
                        {
                            if (!mayBench || game._wave < 4) continue;
                            moveCost = BenchCost(blocker, module);
                            if (double.IsPositiveInfinity(moveCost)) continue;
                            space = FindSpaceOutside(storage, blocker, reserved);
                            if (space is null) continue;
                            bench = true;
                        }
                        destination = space.Value;
                    }

                    double score = value;
                    bool linked = false;
                    foreach (var other in grid.Items)
                    {
                        if (other.IsUpgrading || other == blocker) continue;
                        bool supporting = module.IsBooster || (druid && module == DruidTotems.SoulCollector);
                        var gunItem = supporting ? other : ghost;
                        var boostItem = supporting ? ghost : other;
                        int contacts = ModuleGrid.ContactsBetween(boostItem, gunItem, druid).Count();
                        if (contacts == 0) continue;
                        var booster = boostItem.Module;
                        var weapon = gunItem.Module;
                        linked = true;
                        if (druid)
                        {
                            score += 3;
                            continue;
                        }
                        double damage = (double)weapon.Damage;
                        double gain = booster.DeviceScene switch
                        {
                            "CoolingFan" => damage * 0.20,
                            "FireControl" => damage * 0.20,
                            "OverloadReactor" => damage * (1.35 * 1.15 - 1),
                            "AmplifierCoil" => game.EffectiveDevice(booster).AdjacentDamage * contacts,
                            _ => booster.AdjacentDamage
                        };
                        score += Math.Min(9, gain / weapon.Interval * 0.6);
                    }
                    if (module.IsBooster && !linked) continue;
                    score += _choices.NextDouble() * 1.4 - moveCost;
                    if (score > best.Score) best = new(score, turn, ghost.Origin, blocker, destination, bench);
                }
                ghost.ApplyRotation(ghost.RotatedShape());
            }
            return best;
        }
    }
}
