using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class DiceDemo
{
    internal void SeedCampaignCheck(ulong seed) => _random.Seed = seed;
}

public partial class Main
{
    private async Task CheckGamblerTree(Func<string, Task> capture, Func<Task> open, Func<Task> close,
        Func<string, Task> page, Func<Func<bool>, string, Task> until)
    {
        static void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException(message);
        }
        void Press(Tech tech) => _studies[tech].EmitSignal(BaseButton.SignalName.Pressed);
        var slots = Enumerable.Range(0, ShopStock.SlotCount).ToArray();
        void CheckStock(int expected)
        {
            var seen = new System.Collections.Generic.HashSet<Module>();
            for (int i = 0; i < 250; i++)
            {
                _stock.Refresh(_research, 8);
                foreach (int slot in slots)
                {
                    var module = _stock[slot]!.Module;
                    if (module.RequiredStudy is not Tech study) continue;
                    Check(_research.Has(study), $"locked stock {study}");
                    seen.Add(module);
                }
            }
            Check(seen.Count == expected, $"expected {expected} unlocked, saw {seen.Count}");
        }

        var independent = new ResearchProgress();
        independent.Reset(gambler: true);
        independent.Add(33);
        Check(!independent.TryResearch(Tech.LastChance) && independent.TryResearch(Tech.Clover) &&
            independent.TryResearch(Tech.HuntersTag) && independent.TryResearch(Tech.LastChance) &&
            independent.TryResearch(Tech.FortunesFavor) && independent.TryResearch(Tech.Evergreen) &&
            independent.Points == 0, "right first, then left");
        independent.Reset();
        Check(!independent.Has(Tech.LastChance) && !independent.CanBuy(Tech.Clover), "reset tree");

        _research.Add(33 - _research.Points);
        await open();
        Check(_studies.Count == 5 && !_studies[Tech.Clover].Disabled && _studies[Tech.LastChance].Disabled, "root");
        CheckStock(0);
        Press(Tech.LastChance);
        Press(Tech.Clover);
        Press(Tech.Clover);
        Check(_research.Points == 30 && _studies[Tech.LastChance].Disabled, "root purchase");
        CheckStock(3);
        Press(Tech.Evergreen);
        CheckStock(6);
        Check(!_studies[Tech.HuntersTag].Disabled && !_studies[Tech.LastChance].Disabled, "branches");
        Press(Tech.LastChance);
        CheckStock(8);
        Press(Tech.HuntersTag);
        CheckStock(11);
        await ToSignal(GetTree().CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout);
        await capture("tree");
        InspectStudy(Tech.FortunesFavor);
        await capture("fortune");
        DismissStudy(Tech.FortunesFavor);
        Press(Tech.FortunesFavor);
        CheckStock(13);
        Check(_research.Points == 0 && _studies.Values.All(b => b.Disabled), "all studies complete");
        await close();
        _gold = 200;
        for (int i = 0; i < 5000; i++)
        {
            _stock.Refresh(_research, 8);
            if (slots.Count(j => _stock[j]!.Module.RequiredStudy != null) >= 4) break;
        }
        RefreshLoadout();
        await ToSignal(GetTree().CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout);
        await capture("charms");
        GD.Print("GAMBLER TREE & STOCK PASSED");
        if (OS.GetCmdlineUserArgs().Contains("stock-only")) return;
        bool TransferCharm(PlacedModule item, bool fromEquipped)
        {
            RefreshLoadout();
            return QuickTransferModule(_slots.First(s => s.InBackpack == fromEquipped && s.DisplayedItem == item));
        }
        PlacedModule Purchase(Module module, bool equip)
        {
            int slot = -1;
            for (int i = 0; i < 500 && slot < 0; i++)
            {
                _stock.Refresh(_research, 8);
                slot = Array.FindIndex(slots, j => _stock[j]!.Module == module);
            }
            Check(slot >= 0, module.BaseName);
            Buy(slot);
            var item = _storage.Items.Last();
            Check(item.Module == module, "purchased charm");
            if (equip) Check(TransferCharm(item, false), "equip charm");
            return item;
        }
        Check(Enumerable.Range(1, 10).Select(GamblerKit.LuckAt).SequenceEqual(new[] { 2, 2, 2, 3, 3, 3, 4, 4, 4, 5 }),
            "luck every three levels");
        int original = Luck;
        var first = Purchase(GamblerKit.Clover, true);
        var second = Purchase(GamblerKit.Clover, true);
        var reserve = Purchase(GamblerKit.Clover, false);
        var chip = Purchase(GamblerKit.Evergreen, true);
        var tag = Purchase(GamblerKit.HuntersTag, true);
        Check(Luck == original + 2, "clover stacking");
        _runLuck += 9 - Luck;
        _health = 0;
        Check(ApplyRevival(1) == 0 && _health == MaxHealth && Luck == 9, "natural one");
        _health = 0;
        Check(ApplyRevival(10) == 0 && _health == 0 && Luck == 9, "failed roll");
        Check(ApplyRevival(9) == 2 && _health == (MaxHealth + 1) / 2 && Luck == 4 &&
            !_backpack.Items.Contains(first) && !_backpack.Items.Contains(second) &&
            _storage.Items.Contains(reserve) && _backpack.Items.Contains(chip) && _backpack.Items.Contains(tag),
            "9 Luck, two clovers: lose five, protect storage and growth");
        Check(TransferCharm(reserve, false) && Luck == 5 && TransferCharm(reserve, true) && Luck == 4,
            "equipment cannot erase permanent loss");
        for (int i = 0; i < 6; i++) Purchase(GamblerKit.Clover, true);
        _health = 0;
        Check(ApplyRevival(2) == 5 && Luck == 5 && EquippedCount("Clover") == 1,
            "destroy only enough clovers to cover loss");
        Check(TransferCharm(_backpack.Items.Single(i => i.Module == GamblerKit.Clover), true) && Luck == 4,
            "spare clover is still functional");
        _runLuck += 21 - Luck;
        _health = 0;
        Check(ApplyRevival(20) == 0 && _health == 0 && Luck == 21, "natural twenty");
        _health = MaxHealth;
        int before = Luck;
        _luckRoll = new Random(735);
        var expectedRolls = new Random(735);
        int expectedLuck = 0;
        for (int i = 0; i < 10000; i++)
        {
            if (expectedRolls.Next(100) < 1) expectedLuck++;
            RollKillLuck();
        }
        Check(Luck - before == expectedLuck && expectedLuck > 0, "kill luck");
        int kept = Luck;
        Check(TransferCharm(tag, true) && Luck == kept, "permanent kill luck");
        _runLuck = 0;
        int prior = Luck;
        async Task ClearForChips(int earned)
        {
            StartWave();
            await page("Battle");
            FinishWave(true);
            await page("WaveRewards");
            Check(Luck == prior + earned, "equipped chip payout");
            ContinueSummary();
            while (_pendingRewards > 0) ChooseUpgrade(Array.FindIndex(_offers, u => u != Upgrade.Cell));
            await page("Shop");
        }
        await ClearForChips(0);
        Check(chip.PassiveWaveClears == 1 && TransferCharm(chip, true), "bank first chip clear");
        var otherChip = Purchase(GamblerKit.Evergreen, true);
        await ClearForChips(0);
        Check(chip.PassiveWaveClears == 1 && otherChip.PassiveWaveClears == 1 && TransferCharm(chip, false),
            "stored chip pauses, new chip counts independently");
        await ClearForChips(2);
        Check(TransferCharm(chip, true) && TransferCharm(otherChip, true) && Luck == prior + 2, "permanent wave luck");
        Check(TransferCharm(reserve, false), "equip reserve");
        var extra = Purchase(GamblerKit.Clover, true);
        _runLuck += 19 - Luck;
        var tray = GetNode<DiceDemo>("LastChance");
        StartWave();
        await page("Battle");
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            tray.SeedCampaignCheck(1430);
            _health = 0;
            await page("LastChance");
            var remaining = _time;
            await until(() => tray.PayoutFaces.Length == 1, "single D20");
            int face = tray.PayoutFaces.Single();
            GD.Print($"Death roll {attempt}: D20 {face}, HP {_health}, Luck {Luck}");
            Check(_time == remaining && tray.GetNode<Node3D>("Stage/World/Dice").GetChildCount() == 1, "paused");
            if (attempt == 1)
            {
                await capture("revive");
                Check(face is > 1 and < 20 && Luck == 9 && !_devices.ContainsKey(extra) &&
                    !_devices.ContainsKey(reserve), "live clover removal");
                await page("Battle");
                Check(_battleSlots.All(s => s.DisplayedItem?.Module != GamblerKit.Clover), "removed clovers in HUD");
                int hp = _health;
                TakeContactDamage(999);
                Check(_health == hp && _revivalGrace > 0, "invulnerable");
                await until(() => _revivalGrace <= 0, "grace expired");
            }
            else
            {
                Check(face > Luck && _health == 0, "same roll now fails after loss");
                await capture("defeat");
                await page("Results");
                Check(RecordedWave!.Dice == null && RecordedWave.ResearchDice == null, "no dice on failure");
            }
        }
        GD.Print("GAMBLER LUCK & LAST CHANCE PASSED");
    }
}
