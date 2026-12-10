using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    internal async Task VerifyDifficultySelection()
    {
        static void Check(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        async Task WaitForPage()
        {
            for (int frame = 0; frame < 120 && _changingPage; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check(!_changingPage, "Page transition timed out");
        }

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SetPhysicsProcess(false);
        var baseChoice = GetNode<Button>("CharacterSelect/Roster/Choices/MiningBase");
        var deploy = GetNode<Button>("CharacterSelect/StatsPanel/Confirm");
        GetNode<Button>("MainMenu/Play").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        baseChoice.ButtonPressed = true;
        deploy.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        var page = GetNode<DifficultySelect>("DifficultySelect");
        Check(_screen == page && page.SelectedLevel == 0 && _history == null, "Difficulty defaults to 0 before a run");
        double[] healthModifiers = { 0.5, 0.7, 0.9, 1, 1, 1 };
        double[] damageModifiers = { 0.5, 0.75, 0.9, 1, 1, 1 };
        for (int tier = 0; tier < 6; tier++)
        {
            page.GetNode<Button>($"Choices/Row/Level{tier}").ButtonPressed = true;
            var rules = RunDifficulty.Levels[tier];
            var description = page.GetNode<Label>("Rules/Description");
            var lines = description.Text.Split('\n');
            Check(lines.All(line => description.GetThemeFont("font").GetStringSize(line,
                fontSize: description.GetThemeFontSize("font_size")).X <= 614), "Rule text fits the panel");
            Check(page.SelectedLevel == tier && lines.Length == (tier == 5 ? 5 : tier == 4 ? 4 : 3) &&
                lines.Contains("Two bosses on wave 15") == (tier == 5) &&
                lines.Contains("More expensive shops") == (tier >= 4) &&
                lines.Contains(tier == 5 ? "Heal 50% of missing HP between waves" : "Fully heal between waves") &&
                rules.EnemyHealth == healthModifiers[tier] && rules.EnemyDamage == damageModifiers[tier] &&
                rules.ShelfPrice(7) == (tier >= 4 ? 10 : 7) &&
                rules.Recover(31, 50) == (tier == 5 ? 41 : 50), "Rules for difficulty " + tier);
            var normal = EnemyRoster.Stats(EnemyKind.Crawler, 0, rules);
            var elite = SpecialEnemyWaves.PickElite(8, new RandomNumberGenerator { Seed = 1 }, null, rules)!.Value;
            var boss = SpecialEnemyWaves.PickBoss(14, new RandomNumberGenerator { Seed = 1 }, rules)!.Value;
            int baseElite = elite.Kind switch
            {
                SpecialEnemyKind.Charger => 420, SpecialEnemyKind.Plateback => 450, _ => 370
            };
            int baseBoss = boss.Kind == SpecialEnemyKind.FaultDrill ? 5850 : 4950;
            Check(normal.Health == Balance.Scale(Balance.Waves[0].CrawlerHealth, healthModifiers[tier]) &&
                normal.ContactDamage == Balance.Scale(4, damageModifiers[tier]) &&
                elite.Health == Balance.Scale(baseElite, 1.04 * healthModifiers[tier]) &&
                boss.Health == Balance.Scale(baseBoss, 1.10 * healthModifiers[tier]) &&
                elite.DamageMultiplier == damageModifiers[tier] && boss.DamageMultiplier == damageModifiers[tier],
                "Enemy scaling for difficulty " + tier);
        }
        page.GetNode<Button>("Back").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_screen.Name == "CharacterSelect" && baseChoice.ButtonPressed && !deploy.Disabled,
            "Returning from difficulty keeps the selected character");
        deploy.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        page.GetNode<Button>("Rules/Start").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_screen.Name == "Battle" && _wave == 0 && _difficulty == RunDifficulty.Levels[5] &&
            _health == MaxHealth, "Starting difficulty 5 enters wave one with full health");
        _health = MaxHealth - 9;
        FinishWave(true);
        await WaitForPage();
        ContinueSummary();
        await WaitForPage();
        var offer = _stock[0]!.Module;
        int price = (int)Math.Ceiling(offer.Cost * 1.30m);
        var buy = _shelves[0].GetChild<ShopCard>(0).BuyButton;
        _gold = price - 1;
        RefreshLoadout();
        Check(buy.Text == $"{UiText.Ore} {price}" && buy.Disabled, "Shelf displays and checks the marked-up price");
        Buy(0);
        Check(_stock[0] != null && _gold == price - 1, "Insufficient ore cannot buy the item");
        _gold = price;
        RefreshLoadout();
        Check(!buy.Disabled, "Item is affordable at its marked-up price");
        buy.EmitSignal(BaseButton.SignalName.Pressed);
        Check(_gold == 0 && _stock[0] == null &&
            _history!.Waves[0].PurchasesAfterWave.Single().OrePaid == price, "Purchase charges and records the shelf price");
        _action.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_wave == 1 && _health == MaxHealth - 4, "Difficulty 5 restores half of an odd health deficit");

        _wave = Balance.Waves.Length - 2;
        FinishWave(true);
        await WaitForPage();
        ContinueSummary();
        await WaitForPage();
        _action.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        var drill = _enemies.Single(enemy => enemy.Special?.Kind == SpecialEnemyKind.FaultDrill);
        var queen = _enemies.Single(enemy => enemy.Special?.Kind == SpecialEnemyKind.BroodQueen);
        Check(_wave == 14 && _enemies.Count == 2 && drill.Special!.MaxHealth == 6435 && queen.Special!.MaxHealth == 5445 &&
            (drill.Position + queen.Position).IsEqualApprox(SpawnCenter * 2), "Both final bosses spawn at opposite entrances");
        _time = 0;
        drill.Hit(10000, Vector2.Zero);
        _PhysicsProcess(1.0 / 60);
        Check(_phase == Phase.Fighting && _enemies.SequenceEqual(new[] { queen }), "The surviving boss holds the wave open");
        queen.Hit(10000, Vector2.Zero);
        _PhysicsProcess(1.0 / 60);
        Check(_phase == Phase.Cleared && _enemies.Count == 0, "Defeating both bosses clears the final wave");
        while (_phase == Phase.Cleared) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await WaitForPage();
    }
}
