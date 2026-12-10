using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    // QA only. Use independent streams and keep the same seeds across routes and difficulties.
    private void SeedGamblerBaseline(int seed, PayoutDice trays)
    {
        _random.Seed = (ulong)seed;
        _stock.RandomSource = new Random(seed + 1000);
        _procRandom = new Random(seed + 2000);
        _luckRoll = new Random(seed + 3000);
        typeof(Main).GetField(nameof(_reloadRandom), BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(this, new Random(seed + 4000));
        trays.Ore.SeedCampaignCheck((ulong)seed + 5000);
        trays.Science.SeedCampaignCheck((ulong)seed + 6000);
        GetNode<DiceDemo>("LastChance").SeedCampaignCheck((ulong)seed + 7000);
    }

    private async Task MeasureGamblerCampaign(int difficulty, int seed, string route,
        Func<Task> open, Func<Task> close, Func<string, Task> page, Func<Func<bool>, string, Task> until)
    {
        var waves = new List<object>();
        var rolls = new List<int>();
        var tray = GetNode<DiceDemo>("LastChance");
        tray.RollFinished += () => rolls.Add(tray.PayoutFaces.Single());
        int refreshes = 0;
        while (true)
        {
            rolls.Clear();
            var start = new
            {
                gold = _gold, rp = _research.Points, level = _level, luck = Luck, refreshes,
                cells = _backpack.Cells.Count, used = _backpack.Items.Sum(i => i.Shape.Length),
                kit = _backpack.Items.Select(i => i.Module.DeviceScene).ToArray(),
                tech = new[] { Tech.Clover, Tech.HuntersTag, Tech.Evergreen, Tech.LastChance, Tech.FortunesFavor }
                    .Where(_research.Has).Select(t => t.ToString()).ToArray(),
                links = _weapons.SelectMany(w => w.Links).Select(l => l.Effect.ToString()).ToArray(),
                oreDice = _research.OreDice.Composition, scienceDice = _research.ResearchDice.Composition,
                elite = _elite?.Kind.ToString(), boss = _boss?.Kind.ToString()
            };
            await until(() => !InputLocked && (_screen.Name == "WaveRewards" || _screen.Name == "Results"), "baseline wave");
            var wave = RecordedWave!;
            if (wave.Number != waves.Count + 1 || _gold != start.gold + wave.OreEarned ||
                (wave.Result == "cleared") != (_health > 0))
                throw new InvalidOperationException("Unexpected baseline wave or income");
            waves.Add(new
            {
                wave.Number, wave.Result, start, wave.StartHealth, wave.LowestHealth, wave.LastHealth,
                wave.MaxHealth, wave.Kills, wave.OreEarned, wave.ResearchEarned, wave.BountyOre, wave.Dice,
                wave.ResearchDice, luckAfter = Luck, rolls = rolls.ToArray(), remaining = Math.Round(_time, 2)
            });
            if (_health == 0 || wave.Number == Balance.Waves.Length) break;
            ContinueSummary();
            while (_pendingRewards > 0)
            {
                await page("WaveRewards");
                ChooseUpgrade(Enumerable.Range(0, _offers.Length).OrderBy(i => (int)_offers[i]).First());
            }
            await page("Shop");
            refreshes = await ShopGamblerCampaign(open, close, route == "revolver");
            StartWave();
            await page("Battle");
        }
        GD.Print("GAMBLER_BASELINE " + JsonSerializer.Serialize(new { difficulty, seed, route, waves },
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    }
}
