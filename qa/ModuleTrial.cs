using System;
using System.Linq;
using Godot;

public partial class ModuleTrial : Node
{
    public override async void _Ready()
    {
        try
        {
            if (DisplayServer.GetName() != "headless") throw new InvalidOperationException("Run headless.");
            var game = GetNode<Main>("Game");
            await game.VerifyInventoryShortcuts();
            game.VerifyModules();
            GD.Print("MODULE TRIAL PASSED");
            var tree = GetTree();
            await game.StopMusicForExit();
            foreach (var player in game.FindChildren("*", "AudioStreamPlayer").OfType<AudioStreamPlayer>())
                player.Stop();
            game.QueueFree();
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            // Allow the dummy audio driver to release the final firing sounds.
            await System.Threading.Tasks.Task.Delay(250);
            tree.Quit();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }
}

public partial class Main
{
    internal async System.Threading.Tasks.Task VerifyInventoryShortcuts()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        var previousScreen = _screen;
        previousScreen.Hide();
        _screen = GetNode<Control>("Shop");
        _screen.Show();
        _phase = Phase.Preparing;

        var gun = new PlacedModule(StartingWeapon, new Vector2I(6, 5));
        var core = new PlacedModule(Module.MiningCore, new Vector2I(2, 2), isFixed: true);
        _storage.Add(gun);
        _backpack.Add(core);
        RefreshLoadout();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var viewport = GetViewport();
        ModuleSlot Slot(bool equipped, Vector2I cell) => _slots.Single(s => s.InBackpack == equipped && s.Cell == cell);
        Vector2 Hover(ModuleSlot slot)
        {
            var point = slot.GetGlobalTransformWithCanvas() * (slot.Size / 2);
            viewport.PushInput(new InputEventMouseMotion { Position = point, GlobalPosition = point }, true);
            Check(_hoveredSlot == slot, "Inventory cell did not receive hover");
            return point;
        }
        void Click(Vector2 point, bool twice = false)
        {
            viewport.PushInput(new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left, Position = point, GlobalPosition = point, Pressed = true, DoubleClick = twice
            }, true);
            viewport.PushInput(new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left, Position = point, GlobalPosition = point
            }, true);
        }
        void Rotate(bool echo = false) =>
            viewport.PushInput(new InputEventKey { Keycode = Key.R, Pressed = true, Echo = echo });
        ColorRect Flash(ModuleSlot slot) => slot.GetNode<ColorRect>("Content/RejectionFlash");
        bool IsFlashing(ModuleSlot slot) => Flash(slot).Visible && Flash(slot).SelfModulate.A > 0;

        var start = Slot(false, gun.Origin);
        var end = Slot(false, gun.Origin + Vector2I.Right);
        var point = Hover(end);
        Check(end.GetNode<Label>("Content/Artwork/Detail").IsVisibleInTree(), "Hover displays a weapon's damage");
        Click(point);
        Check(_storage.At(start.Cell) == gun, "Single click equipped the module");
        Rotate();
        Check(gun.QuarterTurns == 0 && IsFlashing(start) && IsFlashing(end), "Out-of-bounds rotation did not flash the full module");
        start.GetNode<AnimationPlayer>("RejectionMotion").Advance(0.25);
        Check(!IsFlashing(start), "Rejection flash did not end");
        var blockers = _backpack.Cells.Where(cell => cell != core.Origin)
            .Select(cell => new PlacedModule(Module.MiningCore, cell)).ToArray();
        foreach (var blocker in blockers) _backpack.Add(blocker);
        RefreshLoadout();
        Click(point, twice: true);
        Check(_storage.At(start.Cell) == gun && IsFlashing(start) && IsFlashing(end), "Full backpack did not reject equip");
        foreach (var blocker in blockers) _backpack.Remove(blocker);
        Click(point, twice: true);
        Check(_storage.Items.Count == 0 && _backpack.At(Vector2I.Zero) == gun && !IsFlashing(end),
            "Double-click equip did not use the first available spot or clear the old flash");

        point = Hover(Slot(true, Vector2I.Zero));
        Rotate();
        Rotate(echo: true);
        Check(gun.QuarterTurns == 1 && _backpack.At(Vector2I.Down) == gun, "Hover rotation failed or repeated while held");

        foreach (var cell in _storage.Cells)
            _storage.Add(new PlacedModule(Module.MiningCore, cell));
        RefreshLoadout();
        Click(point, twice: true);
        Check(_backpack.At(Vector2I.Zero) == gun && IsFlashing(Slot(true, Vector2I.Down)), "Full warehouse did not reject unequip");
        _storage.Clear();
        Click(point, twice: true);
        Check(_storage.At(Vector2I.Down) == gun && gun.QuarterTurns == 1 && _backpack.Items.Single() == core,
            "Double-click unequip did not preserve orientation");
        Hover(Slot(false, Vector2I.Down));
        Rotate();
        Check(gun.QuarterTurns == 2 && _storage.At(Vector2I.Right) == gun, "Warehouse hover rotation failed");

        point = Hover(Slot(true, core.Origin));
        Click(point, twice: true);
        Rotate();
        Check(_backpack.At(core.Origin) == core && core.QuarterTurns == 0 && IsFlashing(Slot(true, core.Origin)),
            "Fixed module accepted a shortcut or did not flash");

        _storage.Clear();
        _backpack.Clear();
        _screen.Hide();
        _screen = previousScreen;
        _screen.Show();
        _phase = Phase.Menu;
        RefreshLoadout();
    }

    internal void VerifyModules()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        Check(PercentUpgrade == 15, "Engineer speed and damage upgrades");
        _gambler = true;
        Check(PercentUpgrade == 10, "Gambler speed and damage upgrades");
        _gambler = false;
        Module Find(string id) => Module.Expansion.Single(module => module.DeviceScene == id);
        var upgradePremiums = new[] { 0, 2, 6, 11, 19 };
        var unlocked = ResearchProgress.Equipment;
        var all = Module.Catalog.Concat(Module.Expansion).Concat(unlocked).ToArray();
        Check(all.Length == 26 && all.Count(m => m.Passive != null) == 9 && all.All(m => m.Icon != null), "Missing module or icon");
        VerifyModuleFootprintColors(all, Check);
        VerifyExclusiveCorners(Check);
        var alien = unlocked.Single(m => m.DeviceScene == "AlienBooster");
        Check(alien.Cells.SequenceEqual(new[] { Vector2I.Zero, Vector2I.Right }) && alien.AdjacentDamage == 7,
            "Alien booster footprint and damage");
        var testGun = new PlacedModule(StartingWeapon, new Vector2I(2, 2));
        var array = new PlacedModule(Find("FireControl"), new Vector2I(0, 1));
        var reactor = new PlacedModule(Find("OverloadReactor"), Vector2I.Zero);
        Check(ModuleGrid.ContactsBetween(array, testGun).Any(), "Diagonal fire control");
        Check(!ModuleGrid.ContactsBetween(reactor, testGun).Any(), "Reactor should not connect diagonally");
        testGun.Origin = new Vector2I(3, 0);
        Check(ModuleGrid.ContactsBetween(reactor, testGun).Any(), "Reactor reaches across one cell");
        testGun.Origin += Vector2I.Right;
        Check(!ModuleGrid.ContactsBetween(reactor, testGun).Any(), "Reactor range limit");
        var grid = new ModuleGrid(5, 5);
        var mortar = new PlacedModule(Module.Catalog.Single(m => m.DeviceScene == "Mortar"), new Vector2I(1, 1));
        var coil = new PlacedModule(Module.Catalog.Single(m => m.DeviceScene == "AmplifierCoil"), new Vector2I(2, 2));
        var neighboringGun = new PlacedModule(StartingWeapon, new Vector2I(3, 2));
        grid.Add(mortar);
        grid.Add(coil);
        grid.Add(neighboringGun);
        var links = grid.BoostLinks();
        Check(DamageBonus(mortar, links) == 2 && DamageBonus(neighboringGun, links) == 1, "Shared coil edges per weapon");
        _research.Add(18);
        Check(_research.TryResearch(Tech.Mining) && _research.TryResearch(Tech.BaseII) &&
            _research.TryResearch(Tech.BaseIII) && _research.TryResearch(Tech.Coils) && _research.Points == 0, "Research costs");
        Check(DamageBonus(mortar, links) == 4 && DamageBonus(neighboringGun, links) == 2, "Optimized shared edges");
        foreach (var producer in all.Append(Module.MiningCore))
        {
            int extra = producer.DeviceScene is "MiningCore" or "Refinery" or "DeepRefinery" ? 1 : 0;
            Check(DeviceIncome(new PlacedModule(producer, default)) == producer.Income + extra, "Increased output: " + producer.BaseName);
        }
        _research.Reset();
        _research.Add(16);
        Check(_research.TryResearch(Tech.BaseII) && _research.TryResearch(Tech.BaseIII) &&
            _research.TryResearch(Tech.Independent), "Self powered unlock");
        Check(LinkedStats(mortar, links).NormalDamage(mortar.Module, DamageBonus(mortar, links)) ==
            _loadoutStats.NormalDamage(mortar.Module, 2), "Linked weapon earned self powered damage");
        grid.Remove(coil);
        Check(LinkedStats(mortar, grid.BoostLinks()).NormalDamage(mortar.Module, 0) ==
            _loadoutStats.NormalDamage(mortar.Module, 6), "Unlinked mortar must gain the full 6 damage");
        _research.Add(3);
        Check(_research.TryResearch(Tech.Pulse) && EffectiveWeapon(StartingWeapon).Damage == StartingWeapon.Damage + 2,
            "Pulse tuning adds two damage per shot");
        _research.Reset();
        _research.Add(7);
        Check(_research.TryResearch(Tech.BaseII) && _research.TryResearch(Tech.Shells), "Wide shells unlock");
        var heavyMortar = all.Single(m => m.DeviceScene == "HeavyMortar");
        Check(mortar.Module is { BaseDamage: 25, BaseInterval: 1.25f, DamageScalingPercent: 90, BlastRadius: 44 } &&
            heavyMortar is { BaseDamage: 55, BaseInterval: 1.50f, DamageScalingPercent: 75, BlastRadius: 46 },
            "Engineer mortar damage, firing intervals, scaling and radii");
        Check(StartingStats.WeaponTooltip(mortar.Module).Contains("1.25"), "Mortar tooltip retains hundredths");
        foreach (var mortarType in new[] { mortar.Module, heavyMortar })
            Check(Mathf.IsEqualApprox(EffectiveWeapon(mortarType).BlastRadius, mortarType.BlastRadius * 1.30f),
                "Wide shells increase both mortar radii by 30%");
        _research.Reset();
        var stock = new ShopStock { RandomSource = new Random(8731) };
        Module[] Offers() => Enumerable.Range(0, 6).Select(i => stock[i]!.Module).ToArray();
        stock.Refresh(_research, 1);
        Check(Module.Catalog.All(Offers().Contains), "First shop is missing a starter");
        _research.Add(40);
        Check(!_research.TryResearch(Tech.Locks), "Tier gate bypass");
        Check(_research.TryResearch(Tech.BaseII) && _research.Points == 36, "Base II price");
        Check(_research.TryResearch(Tech.BaseIII) && _research.TryResearch(Tech.Locks), "Stock lock research");
        Check(_research.TryResearch(Tech.Grant) && !_research.TryResearch(Tech.Mining), "Exclusive choice");
        stock.ToggleLock(1);
        stock.ToggleLock(4);
        var lockedFirst = stock[1];
        var lockedSecond = stock[4];
        stock.Refresh(_research, 4);
        Check(stock[1] == lockedFirst && stock[4] == lockedSecond, "Locked goods moved");
        stock.Take(1);
        stock.ToggleLock(4);
        stock.Refresh(_research, 5);
        Check(!stock.Locked(1) && stock[1] != lockedFirst && stock[4] != lockedSecond, "Released goods retained");
        Check(_research.TryResearch(Tech.BaseIV) && _research.TryResearch(Tech.Overdrive), "Base IV");
        Check(FireRateMultiplier(30, 31) == 1.25f && FireRateMultiplier(15, 31) == 1 &&
            FireRateMultiplier(10, 31) == 1.25f && FireRateMultiplier(9, 18) == 1.25f, "Overdrive windows");
        foreach (int wave in new[] { 1, 5, 9 })
        {
            var counts = new int[4];
            for (int i = 0; i < 2500; i++)
            {
                stock.Refresh(_research, wave);
                foreach (var m in Offers())
                {
                    Check(m.UpgradeLevel == (m.IsWeapon ? 1 : 0), "Base IV should give every new weapon +1 before upgraded stock research");
                    counts[(int)m.Tier]++;
                }
            }
            int[] expected = wave == 1 ? new[] {78,20,2,0} :
                wave == 5 ? new[] {51,33,14,2} : new[] {24,36,30,10};
            for (int tier = 0; tier < 4; tier++)
                Check(Math.Abs(counts[tier] / 150.0 - expected[tier]) < 1.5, "Unexpected rarity distribution");
        }
        VerifyUpgradedStock(Check);

        _phase = Phase.Preparing;
        _wave = 9;
        _stock.RandomSource = new Random(916);
        _gold = 8;
        _researchPanel.Show();
        Study(Tech.Workshop);
        _research.Add(4);
        Study(Tech.Vouchers);
        Study(Tech.Salvage);
        Check(_research.Has(Tech.Vouchers) && _research.Has(Tech.Salvage) && _freeRefreshes == 0,
            "Vouchers should first be granted after a wave");
        var starter = new PlacedModule(StartingWeapon, Vector2I.Zero);
        _storage.Add(starter);
        _researchPanel.Hide();
        _menuSlot = _slots.First(slot => !slot.InBackpack && slot.Cell == Vector2I.Zero);
        UpgradeWeapon();
        Check(_gold == 8 && starter.Module.UpgradeLevel == 0 && !starter.IsUpgrading, "Warehouse accepted an upgrade");
        _storage.Clear();
        foreach (var item in new[] { starter, coil, starter })
        {
            _storage.Add(item);
            _menuSlot = _slots.First(slot => !slot.InBackpack && slot.Cell == item.Origin);
            int goldBeforeSale = _gold;
            SellModule();
            Check(_gold - goldBeforeSale == item.Module.Cost * 4 / 5 + 3, "Every sale must receive the recovery bonus");
        }
        _gold = 5000;
        var expansionIds = Module.Expansion.Select(m => m.DeviceScene).ToHashSet();
        var purchased = new System.Collections.Generic.HashSet<string>();
        for (int refresh = 0; refresh < 250 && purchased.Count < Module.Expansion.Length; refresh++)
        {
            RefreshShop();
            for (int i = 0; i < ShopStock.SlotCount; i++)
            {
                var offer = _stock[i]?.Module;
                if (offer == null || !expansionIds.Contains(offer.DeviceScene) || purchased.Contains(offer.DeviceScene)) continue;
                int before = _gold;
                int expectedPrice = offer.Cost + upgradePremiums[offer.UpgradeLevel];
                if (offer.UpgradeLevel > 0)
                {
                    var shelfCard = _shelves[i / ShopStock.PerShelf].GetChild<ShopCard>(i % ShopStock.PerShelf);
                    Check(shelfCard.BuyButton.Text == $"{UiText.Ore} {expectedPrice}",
                        "The shelf should show the upgrade premium");
                    _gold = expectedPrice - 1;
                    Buy(i);
                    Check(_stock[i]?.Module == offer && _storage.Items.Count == 0, "Purchase accepted without the premium");
                    _gold = before;
                }
                Buy(i);
                var bought = _storage.Items.Single();
                Check(bought.Module == offer && _stock[i] == null && before - _gold == expectedPrice,
                    "Purchase mismatch");
                Relocate(bought, false, true, new Vector2I(0, 0));
                Check(_backpack.At(Vector2I.Zero) == bought, "Equip after purchase");
                _backpack.Remove(bought);
                purchased.Add(offer.DeviceScene);
            }
        }
        Check(purchased.Count == Module.Expansion.Length, "New modules unavailable in shop");
        _wave = 0;
        _backpack.Clear();
        var gun = new PlacedModule(StartingWeapon, new Vector2I(2, 2));
        _backpack.Add(gun);
        PlacedModule Equip(string id, int x, int y)
        {
            var item = new PlacedModule(Find(id), new Vector2I(x, y));
            Check(_backpack.CanPlace(item.Shape, item.Origin), $"Invalid fixture placement: {id}");
            _backpack.Add(item);
            return item;
        }
        Equip("CoolingFan", 2, 1);
        Equip("OverloadReactor", 0, 2);
        Equip("OverloadReactor", 2, 3);
        _backpack.TryExpand(new Vector2I(5, 2));
        Equip("FireControl", 4, 2);
        RefreshEquipmentStats();
        var stats = LinkedStats(gun, _backpack.BoostLinks());
        Check(stats.AttackSpeedPercent == 55 && stats.FinalMultiplier == 1.15m, "Reactor cap or fan link");
        Check(stats.CritChancePercent == 40 && stats.CritDamagePercent == 175, "Fire control link");

        _backpack.Clear();
        _backpack.Add(gun);
        var miningCore = new PlacedModule(Module.MiningCore, new Vector2I(4, 4));
        _backpack.Add(miningCore);
        Equip("RepairStation", 0, 0);
        var armor = Equip("BufferArmor", 0, 1);
        Check(armor.Shape.Length == 3 && _backpack.At(new Vector2I(1, 2)) == null, "L-shaped armor cutout");
        starter.Origin = new Vector2I(3, 1);
        _backpack.Add(starter);
        var stasis = new PlacedModule(Find("StasisLauncher"), new Vector2I(0, 3));
        _backpack.Add(stasis);
        ModuleSlot SlotFor(PlacedModule item) => _slots.Single(s => s.InBackpack && s.Cell == item.Origin);
        foreach (var item in new[] { starter, stasis })
        {
            int before = _gold;
            var slot = SlotFor(item);
            _menuSlot = slot;
            UpgradeWeapon();
            Check(before - _gold == 8 && item.IsUpgrading && item.Module.UpgradeLevel == 0, "Workshop order");
            _menuSlot = slot;
            UpgradeWeapon();
            TransferModule();
            RotateModule();
            SellModule();
            CloseModuleMenu();
            Check(_gold == before - 8 && _backpack.At(slot.Cell) == item && item.QuarterTurns == 0 &&
                !BeginModuleDrag(slot, Vector2.Zero), "Construction lock");
        }
        StartWave();
        Check(_weapons.Count == 1 && _weapons[0].Device == _devices[gun], "Only the working gun should fire");
        foreach (var item in new[] { starter, stasis })
            Check(_devices[item].GetNode<AnimatedSprite2D>("WeaponUpgradeRig/Hammer").IsPlaying(), "Missing construction loop");
        Check(_shield == 18 && _repairPerTick == 6, "Defenses not armed on wave start");
        var armorMotion = _devices.Single(pair => pair.Key.Module.DeviceScene == "BufferArmor").Value
            .GetNode<AnimationPlayer>("AnimationPlayer");
        TakeContactDamage(4);
        Check(armorMotion.CurrentAnimation == "absorb", "Local shield flash");
        TakeContactDamage(27);
        Check(armorMotion.CurrentAnimation == "shatter", "Local shield shatter");
        Check(_health == MaxHealth - 13 && _shield == 0, "Shield absorption");
        TickRepairs(4.99);
        Check(_health == MaxHealth - 13, "Premature repair");
        TickRepairs(0.01);
        Check(_health == MaxHealth - 7, "Five-second repair");
        TickRepairs(10);
        Check(_health == MaxHealth, "Repair cap");
        Enemy Dummy(Vector2 pos, int hp, bool armor = false)
        {
            var enemy = EnemyScene.Instantiate<Enemy>();
            _actors.AddChild(enemy);
            enemy.Configure(pos, pos + Vector2.Right * 200, hp, 100, 4, armor);
            _enemies.Add(enemy);
            return enemy;
        }

        var isolated = Dummy(Vector2.Right * 100, 100);
        int arcDamage = 0;
        isolated.Damaged += (_, loss) => arcDamage += loss;
        FireArc(isolated, Vector2.Zero, 18);
        Check(arcDamage == 28, "Isolated arc target must take 18 + 6 + 4");
        _enemies.Remove(isolated);
        var wreck = Dummy(Vector2.Right * 38, 1);
        wreck.Hit(2, Vector2.Right);
        RemoveDefeated();
        Check(!wreck.IsAlive && !wreck.IsWreck && !_enemies.Contains(wreck), "Death exits combat first");
        wreck.GetNode<AnimatedSprite2D>("Crawler").EmitSignal(AnimatedSprite2D.SignalName.AnimationFinished);
        Check(wreck.IsWreck && !wreck.IsQueuedForDeletion(), "Wreck persists until settlement");
        foreach (var module in all)
        {
            var device = _formation.Place(new PlacedModule(module, Vector2I.Zero));
            if (!module.IsWeapon || !Module.Expansion.Contains(module)) continue;
            var weapon = new Weapon(module, 0, new BaseCombatStats(CritChancePercent: 0), device);
            var pivot = _actors.ToLocal(weapon.Aim.GlobalPosition);
            _enemies.Clear();
            var first = Dummy(pivot + Vector2.Right * 20, module.DeviceScene == "ScatterGun" ? 12 : 18);
            var second = Dummy(pivot + Vector2.Right * 50, 12, true);
            var third = Dummy(pivot + Vector2.Right * 90, 8);
            var fourth = Dummy(pivot + Vector2.Right * 120, 6);
            var fifth = Dummy(pivot + Vector2.Right * 145, 6);
            var sixth = Dummy(pivot + Vector2.Right * 170, 1);
            Check(NearestEnemy(pivot, 320, armoredOnly: true) == second, "Armor priority");
            weapon.Aim.LookAt(first.GlobalPosition);
            Fire(weapon, first, pivot);
            switch (module.DeviceScene)
            {
                case "Railgun":
                    Check(!first.IsAlive && !second.IsAlive && !third.IsAlive && fourth.IsAlive, "Pierce limit");
                    break;
                case "ArcTower":
                    Check(module.Tier == Rarity.Rare && !first.IsAlive && !second.IsAlive && !third.IsAlive &&
                        !fourth.IsAlive && !fifth.IsAlive && sixth.IsAlive, "Rare arc tower chains to five targets");
                    break;
                case "ScatterGun":
                    Check(_pulseBolts.Count == 3, "Missing pellets");
                    foreach (var bolt in _pulseBolts) bolt.Advance(1, _enemies, out _);
                    Check(!first.IsAlive, "Close-range pellet damage");
                    break;
                case "StasisLauncher":
                    var shell = _mortarShells.Single();
                    first.Position = shell.Landing;
                    Detonate(shell);
                    Check(first.IsAlive && Mathf.IsEqualApprox(first.Position.DistanceTo(first.PredictPosition(0.1f)), 6.5f),
                        "Stasis slow");
                    break;
            }
        }
        int beforeMining = _gold;
        TickMining(15);
        Check(_gold == beforeMining, "No ore before a complete mining cycle");
        int wavePayout = Balance.BaseGold(_wave);
        int expectedGold = _gold + wavePayout;
        FinishWave(true);
        Check(_freeRefreshes == 2, "First wave voucher refill");
        Check(_gold == expectedGold && wreck.IsQueuedForDeletion(), "Wave settlement and wreck cleanup");
        Check(_summary.GetNode<Label>("Gold").Text == $"+{wavePayout + _waveMinedOre}", "Summary shows wave payout");
        Check(starter.CanMove && starter.Module.UpgradeLevel == 1 && starter.Module.Damage == 10 &&
            stasis.CanMove && stasis.Module.UpgradeLevel == 1 && stasis.Module.Damage == 0, "Wave-end upgrades");
        _phase = Phase.Preparing;
        _wave++;
        RefreshShop();
        Check(_gold == expectedGold && _freeRefreshes == 1, "Use one voucher before the next wave");
        _gold = 12;
        _menuSlot = SlotFor(starter);
        UpgradeWeapon();
        CloseModuleMenu();
        Check(_gold == 12 && !starter.IsUpgrading, "Underfunded second upgrade accepted");
        StartWave();
        Check(_weapons.Count == 3 && !_devices[starter].HasNode("WeaponUpgradeRig"), "Finished weapons did not return");
        Check(_waveMinedOre == 0 && miningCore.MiningSeconds >= 15, "Mining progress carries into the next wave");
        TickMining(5);
        Check(_gold == 17 && _waveMinedOre == 5, "Carried mining cycle pays exactly once");
        var launcher = _weapons.Single(w => w.Device == _devices[stasis]);
        var origin = _actors.ToLocal(launcher.Aim.GlobalPosition);
        var target = Dummy(origin + Vector2.Right * 40, 1);
        Fire(launcher, target, origin);
        var upgradedShell = _mortarShells.Single();
        // With 100 movement speed, a full two-second slow would travel 130 pixels.
        // Use a longer approach so the contact position cannot cap the measured distance.
        var runner = EnemyScene.Instantiate<Enemy>();
        _actors.AddChild(runner);
        runner.Configure(upgradedShell.Landing, upgradedShell.Landing + Vector2.Right * 500, 10, 100, 4, false);
        _enemies.Add(runner);
        Detonate(upgradedShell);
        var start = runner.Position;
        runner.Advance(2);
        Check(Mathf.IsEqualApprox(start.DistanceTo(runner.Position), 130), "Upgraded stasis duration");
        start = runner.Position;
        runner.Advance(0.1f);
        Check(Mathf.IsEqualApprox(start.DistanceTo(runner.Position), 10), "Stasis did not expire");
        FinishWave(true);
        Check(_freeRefreshes == 2, "Unused vouchers must not carry over");
        _phase = Phase.Preparing;
        _backpack.Clear();
        var onlyWeapon = new PlacedModule(Find("StasisLauncher"), Vector2I.Zero);
        _backpack.Add(onlyWeapon);
        _menuSlot = SlotFor(onlyWeapon);
        UpgradeWeapon();
        StartWave();
        Check(_phase == Phase.Fighting && _weapons.Count == 0 && onlyWeapon.IsUpgrading,
            "A lone stasis launcher must be able to spend a wave offline");
        FinishWave(true);
        Check(onlyWeapon.Module.UpgradeLevel == 1 && onlyWeapon.CanMove, "Solo refit did not finish");

        var prices = new[] { 8, 13, 21, 34 };
        var tints = new[] { Colors.White, new Color("#b2e9b9"), new Color("#b4dcff"), new Color("#d9c1ff"), new Color("#ffb9bc") };
        for (int level = 1; level < 4; level++)
        {
            _phase = Phase.Preparing;
            _gold = prices[level];
            _menuSlot = SlotFor(onlyWeapon);
            UpgradeWeapon();
            Check(_gold == 0 && onlyWeapon.IsUpgrading, $"Level {level + 1} order");
            StartWave();
            Check(_weapons.Count == 0 && onlyWeapon.Module.UpgradeLevel == level, "Construction advanced early");
            FinishWave(true);
            Check(onlyWeapon.Module.UpgradeLevel == level + 1 && onlyWeapon.CanMove, "Refit completion");
        }
        _phase = Phase.Preparing;
        _gold = 100;
        _menuSlot = SlotFor(onlyWeapon);
        UpgradeWeapon();
        Check(_gold == 100 && !onlyWeapon.IsUpgrading, "Fifth upgrade accepted");

        var card = FindChildren("*", "Panel").OfType<ShopCard>().First();
        var slotIcon = SlotFor(onlyWeapon);
        foreach (var initial in all.Where(m => m.IsWeapon))
        {
            var module = initial;
            for (int level = 0; level <= 4; level++)
            {
                Check(module.UpgradeLevel == level && module.Damage == initial.Damage * new[] { 1m, 1.25m, 1.25m, 1.50m, 1.50m }[level]
                    && Mathf.IsEqualApprox(module.Interval, initial.Interval / (level >= 2 ? 1.25f : 1f)), "Upgrade stats");
                int expectedPrice = initial.Cost + prices.Take(level).Sum() + upgradePremiums[level];
                Check(module.PurchasePrice == expectedPrice, "Finished weapon price includes the rounded 25 percent premium");
                Check(RunDifficulty.Levels[4].ShelfPrice(module) == (int)Math.Ceiling(expectedPrice * 1.3m),
                    "High difficulty shelf price includes the upgrade premium");
                if (initial.StasisDuration > 0)
                    Check(module.StasisDuration == new[] { 1.5f, 2f, 2f, 2.5f, 2.5f }[level], "Stasis progression");
                var placed = new PlacedModule(module, onlyWeapon.Origin);
                var model = _formation.Place(placed);
                var sprites = model.FindChildren("*", "Sprite2D").Cast<Sprite2D>().ToArray();
                slotIcon.ShowModule(placed, "", "");
                card.ShowOffer(module, true, _baseStats);
                Check(sprites.Length > 0 && sprites.All(sprite => sprite.SelfModulate == tints[level])
                    && slotIcon.GetNode<TextureRect>("Content/Artwork/Icon").SelfModulate == tints[level]
                    && card.GetNode<TextureRect>("Preview/Icon").SelfModulate == tints[level], "Weapon level tint");
                if (level < 4)
                {
                    Check(module.NextUpgradeCost == prices[level], "Upgrade price");
                    module = module.Upgrade();
                    continue;
                }
                Check(module.Upgrade() == module && module.Cost == initial.Cost + 76, "Max level");
                var weapon = new Weapon(module, 0, new BaseCombatStats(CritChancePercent: 0), model);
                var pivot = _actors.ToLocal(weapon.Aim.GlobalPosition);
                _enemies.Clear();
                var dummy = Dummy(pivot + Vector2.Right * 80, 10000);
                weapon.Aim.LookAt(dummy.GlobalPosition);
                int ShotCount() => module.DeviceScene switch
                {
                    "ArcTower" or "Railgun" => _actors.GetChildren().OfType<Line2D>().Count(),
                    "ScatterGun" or "PulseGun" => _pulseBolts.Count,
                    _ => _mortarShells.Count
                };
                int ordinary = module.DeviceScene == "ScatterGun" ? 3 : 1;
                int triggers = 0;
                _random.Seed = 5317;
                for (int attack = 0; attack < 16; attack++)
                {
                    int before = ShotCount();
                    Fire(weapon, dummy, pivot);
                    int emitted = ShotCount() - before;
                    Check(emitted == ordinary || emitted == ordinary + 1, $"Extra shot count: {module.Name}");
                    triggers += emitted - ordinary;
                }
                Check(triggers > 0 && triggers < 16, $"Both firing outcomes: {module.Name}");
            }
        }
        VerifyPassiveBonuses(Check);
    }

    private static void VerifyUpgradedStock(Action<bool, string> check)
    {
        var research = new ResearchProgress();
        research.Add(11);
        check(!research.TryResearch(Tech.UpgradedStock) && research.TryResearch(Tech.BaseII), "Upgraded stock requires Base II");
        check(!research.TryResearch(Tech.UpgradedStock) && research.TryResearch(Tech.Workshop), "Upgraded stock requires the weapon workshop");
        check(!research.TryResearch(Tech.UpgradedStock), "Upgraded stock requires five RP");

        var stock = new ShopStock { RandomSource = new Random(8021) };
        stock.Refresh(research, 1);
        check(Enumerable.Range(0, ShopStock.SlotCount).All(i => stock[i]?.Module.UpgradeLevel == 0),
            "The weapon workshop alone should not upgrade stock");
        research.Add(1);
        check(research.TryResearch(Tech.UpgradedStock) && research.Points == 0, "Upgraded stock should cost five RP");

        CheckDistribution(new[] { 70.0, 20.0, 7.0, 2.5, 0.5 });
        research.Add(20);
        check(research.TryResearch(Tech.BaseIII) && research.TryResearch(Tech.BaseIV), "Base IV access");
        CheckDistribution(new[] { 0.0, 90.0, 7.0, 2.5, 0.5 });

        void CheckDistribution(double[] expected)
        {
            var levels = new int[5];
            for (int roll = 0; roll < 4000; roll++)
            {
                stock.Refresh(research, 9);
                for (int i = 0; i < ShopStock.SlotCount; i++)
                {
                    var module = stock[i]!.Module;
                    if (module.IsWeapon) levels[module.UpgradeLevel]++;
                    else check(module.UpgradeLevel == 0, "Upgraded stock modified a non-weapon");
                }
            }

            int total = levels.Sum();
            for (int level = 0; level < levels.Length; level++)
            {
                double rate = levels[level] * 100.0 / total;
                check(expected[level] == 0 ? levels[level] == 0 : levels[level] > 0 && Math.Abs(rate - expected[level]) < 1.5,
                    $"Base {research.Tier} stock +{level} rate was {rate:F2}%");
            }
        }
    }

    private void VerifyModuleFootprintColors(Module[] modules, Action<bool, string> check)
    {
        var card = FindChildren("*", "Panel").OfType<ShopCard>().First();
        var preview = card.GetNode<GridContainer>("Preview/Cells");
        var cardFill = ((StyleBoxFlat)card.GetThemeStylebox("panel")).BgColor;
        var emptyFill = ((StyleBoxFlat)_slots[0].GetThemeStylebox("panel")).BgColor;

        static bool HasOutline(StyleBoxFlat style, Vector2I[] shape, Vector2I cell, int width) =>
            style.BorderWidthLeft == (shape.Contains(cell + Vector2I.Left) ? 0 : width) &&
            style.BorderWidthTop == (shape.Contains(cell + Vector2I.Up) ? 0 : width) &&
            style.BorderWidthRight == (shape.Contains(cell + Vector2I.Right) ? 0 : width) &&
            style.BorderWidthBottom == (shape.Contains(cell + Vector2I.Down) ? 0 : width);

        foreach (var module in modules.Append(Module.MiningCore))
        {
            var fill = new Color(module.Category switch
            {
                ModuleCategory.Economy => "#53401F",
                ModuleCategory.Weapon => "#543040",
                ModuleCategory.Enhancement => "#263F5A",
                ModuleCategory.Growth => "#24483B",
                _ => throw new InvalidOperationException("Unknown module category")
            });
            var border = new Color(module.Tier switch
            {
                Rarity.Common => "#918D87",
                Rarity.Uncommon => "#83AD8C",
                Rarity.Rare => "#83A8D8",
                Rarity.VeryRare => "#B79AD5",
                _ => throw new InvalidOperationException("Unknown module rarity")
            });
            var item = new PlacedModule(module, Vector2I.Zero);
            foreach (var slot in _slots)
                slot.ShowModule(item.Shape.Contains(slot.Cell) ? item : null, "", "");
            foreach (var slot in _slots.Where(slot => slot.DisplayedItem == item))
            {
                var style = (StyleBoxFlat)slot.GetThemeStylebox("panel");
                check(style.BgColor.IsEqualApprox(fill) && style.BorderColor.IsEqualApprox(border) &&
                    !slot.GetNode<Control>("Content/EmptyFrame").Visible &&
                    HasOutline(style, item.Shape, slot.Cell, 3), $"Slot footprint: {module.Name}, cell {slot.Cell}");
                slot.ShowEquipmentHover(true);
                check(style.BorderColor.IsEqualApprox(border) && HasOutline(style, item.Shape, slot.Cell, 4),
                    $"Hovered footprint: {module.Name}, cell {slot.Cell}");
                check(!slot.GetNode<Label>("Content/Artwork/Detail").Visible,
                    $"Empty hover label occupied a row: {module.Name}, cell {slot.Cell}");
                if (module.DeviceScene == "HeavyMortar")
                {
                    var artwork = slot.GetNode<Control>("Content/Artwork");
                    var inset = new Vector2(style.GetContentMargin(Side.Left), style.GetContentMargin(Side.Top));
                    var center = (Vector2)slot.Cell * slot.CustomMinimumSize + inset + artwork.Position + artwork.Size / 2;
                    check(center.IsEqualApprox(slot.CustomMinimumSize), $"Heavy mortar artwork is off-center at {slot.Cell}");
                }
                slot.ShowEquipmentHover(false);
            }

            if (module == Module.MiningCore) continue;
            card.ShowOffer(module, true, _baseStats);
            check(((StyleBoxFlat)card.GetThemeStylebox("panel")).BgColor == cardFill, "Product card fill changed");
            foreach (var cell in preview.GetChildren())
            {
                int i = cell.GetIndex();
                var tile = cell.GetNode<Panel>("Tile");
                var position = new Vector2I(i % preview.Columns, i / preview.Columns);
                var style = (StyleBoxFlat)tile.GetThemeStylebox("panel");
                bool occupied = item.Shape.Contains(position);
                check(tile.Visible == occupied && (!occupied || (style.BgColor.IsEqualApprox(fill) &&
                    style.BorderColor.IsEqualApprox(border) && HasOutline(style, item.Shape, position, 1))),
                    $"Shop footprint: {module.Name}, cell {i}");
            }
        }
        foreach (var slot in _slots)
        {
            slot.ShowModule(null, "", "");
            check(((StyleBoxFlat)slot.GetThemeStylebox("panel")).BgColor == emptyFill, "Empty slot fill changed");
            check(slot.GetNode<Control>("Content/EmptyFrame").Visible, "Missing empty slot frame");
        }
        card.ShowOffer(null, false, _baseStats);
    }

    private void VerifyExclusiveCorners(Action<bool, string> check)
    {
        var card = FindChildren("*", "Panel").OfType<ShopCard>().First();
        var cells = card.GetNode<GridContainer>("Preview/Cells");
        var slot = _slots.First(s => s.Cell == Vector2I.Zero);
        var mortar = Module.Catalog.Single(m => m.DeviceScene == "Mortar").Upgrade();
        var shared = Module.Expansion.Single(m => m.DeviceScene == "StasisLauncher");
        var samples = DruidTotems.Modules.Concat(DruidTotems.Supports).Append(DruidTotems.SoulCollector)
            .Select(m => (Module: m, Role: ModuleRole.Druid))
            .Concat(GamblerKit.Modules.Append(GamblerKit.Cards).Append(GamblerKit.Revolver)
                .Select(m => (Module: m, Role: ModuleRole.Gambler)))
            .Append((mortar, ModuleRole.Engineer)).Append((shared, ModuleRole.Shared));

        foreach (var (module, role) in samples)
        {
            var item = new PlacedModule(module, Vector2I.Zero);
            card.ShowOffer(module, true, _baseStats);
            foreach (var pos in item.Shape)
            {
                var tile = cells.GetChild(pos.Y * cells.Columns + pos.X).GetNode<Panel>("Tile");
                CheckCorners(tile.GetNode<Control>("ModuleCorners"), item.Shape, pos, role);
            }
            for (int turn = 0; turn < 4; turn++)
            {
                foreach (var pos in item.Shape)
                {
                    item.Origin = slot.Cell - pos;
                    slot.ShowModule(item, "", "");
                    CheckCorners(slot.GetNode<Control>("Content/ModuleCorners"), item.Shape, pos, role);
                }
                item.ApplyRotation(item.RotatedShape());
            }
        }
        slot.ShowModule(null, "", "");
        check(!slot.GetNode<Control>("Content/ModuleCorners").Visible, "Empty slot retained its corners");
        card.ShowOffer(null, false, _baseStats);

        void CheckCorners(Control corners, Vector2I[] shape, Vector2I pos, ModuleRole role)
        {
            bool decorated = role is ModuleRole.Engineer or ModuleRole.Druid;
            check(corners.Visible == decorated, $"Incorrect corner style for {role}");
            foreach (var corner in corners.GetChildren().Cast<TextureRect>())
            {
                var horizontal = corner.FlipH ? Vector2I.Right : Vector2I.Left;
                var vertical = corner.FlipV ? Vector2I.Down : Vector2I.Up;
                bool exposed = decorated && !shape.Contains(pos + horizontal) && !shape.Contains(pos + vertical);
                check(corner.Visible == exposed, $"Incorrect exposed corner at {pos}/{corner.Name}");
                if (!exposed) continue;
                var art = role == ModuleRole.Engineer ? "plate" : corner.FlipH == corner.FlipV ? "leaf" : "twig";
                check(corner.Texture?.ResourcePath == $"res://assets/ui/module-corners/{art}.png", $"Incorrect {art} artwork");
            }
        }
    }

    private void VerifyPassiveBonuses(Action<bool, string> check)
    {
        _phase = Phase.Preparing;
        _wave = 1;
        _level = 1;
        _enemies.Clear();
        _backpack.Clear();
        _storage.Clear();
        _baseStats = StartingStats with { BonusDamage = 2 };
        _backpack.Add(new PlacedModule(StartingWeapon, Vector2I.Zero));

        PlacedModule Equip(string device)
        {
            var module = Module.Expansion.Single(m => m.DeviceScene == device);
            var item = new PlacedModule(module, _backpack.FindSpace(module.Cells)!.Value);
            _backpack.Add(item);
            return item;
        }
        Equip("PressureCapacitor");
        Equip("FrequencyChip");
        var processor = Equip("CalibrationProcessor");
        Equip("TargetingChip");
        var impact = Equip("ImpactAnalyzer");
        Equip("WidebandAntenna");
        var antenna = Equip("WidebandAntenna");
        Equip("CarapaceAnalyzer");
        var frame = Equip("LoadBearingFrame");
        Equip("ShockMount");

        RefreshLoadout();
        var rangeValue = LabelAt("Shop/BaseStatsPanel/Stats/Range");
        check(_loadoutStats == new BaseCombatStats(BonusDamage: 3, AttackSpeedPercent: 8, DamagePercent: 5,
            CritChancePercent: 30, CritDamagePercent: 170, BonusRange: 40, ArmoredDamagePercent: 12,
            BonusHealth: 10, ContactReduction: 1) && rangeValue.Text == "+40", "Equipped passive stats should stack");
        check(_backpack.BoostLinks().Length == 0, "Passive devices do not need a booster link");

        Relocate(antenna, true, false, Vector2I.Zero);
        check(rangeValue.Text == "+20" && _loadoutStats.WeaponRange(StartingWeapon) == StartingWeapon.Range + 20,
            "The range panel and weapon preview should update when unequipping");
        var slot = _slots.Single(s => s.InBackpack && s.Cell == Vector2I.Zero);
        check(slot.TooltipText.Contains("253"), "Weapon tooltip is missing its effective range");
        StartWave();
        check(_health == 60, "The frame did not raise starting health");
        TakeContactDamage(4);
        TakeContactDamage(7);
        check(_health == 51, "Contact damage reduction");
        var gun = _weapons.Single();
        var pivot = _actors.ToLocal(gun.Aim.GlobalPosition);
        var target = EnemyScene.Instantiate<Enemy>();
        _actors.AddChild(target);
        target.Configure(pivot + Vector2.Right * 249, pivot, 1, 100, 4, false);
        _enemies.Add(target);
        check(NearestEnemy(pivot, StartingWeapon.Range) == null && NearestEnemy(pivot, gun.Range) == target,
            "The weapon cannot acquire a target within its extra range");
        gun.Aim.LookAt(target.GlobalPosition);
        Fire(gun, target, pivot);
        var shot = _pulseBolts.Last();
        check(shot.Advance(1, _enemies, out var hit) && hit == target && !target.IsAlive,
            "The pulse bolt did not reach its expanded range");
        SpawnEnemy(NextEnemyKind(), SpawnPoints[0]);
        var crawler = _enemies.Last();
        var wave = Balance.Waves[_wave];
        _spawned = Enumerable.Range(1, wave.DensityBasis).First(i => EnemyRoster.KindAt(_wave, i) == EnemyKind.Armored) - 1;
        SpawnEnemy(NextEnemyKind(), SpawnPoints[0]);
        var armor = _enemies.Last();
        check(!crawler.IsArmored && crawler.IncomingMultiplier == 1m && armor.IsArmored &&
            armor.IncomingMultiplier == 1.12m, "Armor damage should only apply to armored enemies");
        FinishWave(true);
        check(processor.PassiveWaveClears == 1 && impact.PassiveWaveClears == 1 && frame.PassiveWaveClears == 1,
            "Equipped growth did not receive one clear");

        Relocate(impact, true, false, new Vector2I(2, 0));
        _phase = Phase.Preparing;
        StartWave();
        FinishWave(true);
        check(impact.PassiveWaveClears == 1, "Growth continued in storage");
        Relocate(impact, false, true, _backpack.FindSpace(impact.Shape)!.Value);
        check(_loadoutStats.DamagePercent == 6 && MaxHealth == 62 && _loadoutStats.CritDamagePercent == 170,
            "Second clear bonuses or stored progress");
        _phase = Phase.Preparing;
        StartWave();
        FinishWave(true);
        RefreshLoadout();
        check(impact.PassiveWaveClears == 2 && _loadoutStats.CritDamagePercent == 175 &&
            processor.Module.Passive!.Amount(10) == 8 && frame.Module.Passive!.Amount(10) == 16 &&
            impact.Module.Passive!.Amount(10) == 35, "Growth must resume and cap per item");
    }
}
