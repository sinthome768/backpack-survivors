using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class GamblerCampaignTrial : Node
{
    public override async void _Ready()
    {
        try
        {
            var game = GetNode<Main>("Game");
            await game.CheckGamblerCampaign();
            await game.StopMusicForExit();
            foreach (var player in game.FindChildren("*", "AudioStreamPlayer").OfType<AudioStreamPlayer>())
                player.Stop();
            game.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            // The dummy audio mixer runs in real time even with accelerated simulation.
            await Task.Delay(250);
            GD.Print("GAMBLER CAMPAIGN PASSED");
            GetTree().Quit();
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
    internal async Task CheckGamblerCampaign()
    {
        static void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException(message);
        }
        async Task Until(Func<bool> done, string stage)
        {
            for (int i = 0; i < 12000; i++)
            {
                if (done()) return;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            throw new InvalidOperationException($"Timeout at {stage}: {_screen.Name} {_phase} {_time} HP {_health}");
        }
        Task Page(string name) => Until(() => !InputLocked && _screen.Name == name, name);
        async Task Capture(string name)
        {
            if (DisplayServer.GetName() == "headless") return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            image.SavePng($"res://.godot/gambler-{name}.png");
        }
        void Press(string path) => GetNode<Button>(path).EmitSignal(BaseButton.SignalName.Pressed);
        void Choose(string name) => GetNode<Button>($"CharacterSelect/Roster/Choices/{name}").ButtonPressed = true;
        const string panel = "Shop/ResearchPanel/GamblerStudies";
        async Task EnterTreePanel()
        {
            Press("Shop/Research");
            await Until(() => !InputLocked && _researchPanel.Visible, "open research");
            Check(GetNode<Control>(panel).IsVisibleInTree() && !_researchPanel.GetNode<Control>("Studies").Visible &&
                !_researchPanel.GetNode<Control>("DruidStudies").Visible, "gambler research");
        }
        async Task LeaveTreePanel()
        {
            Press("Shop/ResearchPanel/Close");
            await Until(() => !InputLocked && !_researchPanel.Visible, "close research");
        }
        var args = OS.GetCmdlineUserArgs();
        bool opening = args.FirstOrDefault() == "opening";
        bool baseline = opening || args.FirstOrDefault() == "baseline";
        var trays = GetNode<PayoutDice>("PayoutDice");
        var ore = _research.OreDice;
        var research = _research.ResearchDice;
        int rolls = 0;
        bool creditedEarly = false;
        foreach (var tray in new[] { trays.Ore, trays.Science })
            tray.DieSettled += (sides, value) =>
            {
                if (value >= 1 && value <= sides) rolls++;
                if (rolls <= 7 && (_gold != 16 || _research.Points != 0)) creditedEarly = true;
            };
        _random.Seed = 1430;
        _stock.RandomSource = new Random(510);
        if (baseline) SeedGamblerBaseline(int.Parse(args[2]), trays);
        TranslationServer.SetLocale("zh_CN");
        await Page("MainMenu");
        Press("MainMenu/Play");
        await Page("CharacterSelect");
        Choose("Druid");
        Choose("Gambler");
        void CheckLuck(string path)
        {
            var readout = GetNode<Control>(path);
            var icon = readout.GetNode<TextureRect>("Icon");
            Check(icon.IsVisibleInTree() && icon.Texture.ResourcePath == "res://assets/ui/attributes/luck.svg" &&
                readout.GetNode<Label>("Value").Text == Luck.ToString() &&
                UiText.Translate(readout.TooltipText).Contains("每升三级"), $"luck readout at {path}");
        }
        Check(Luck == 2 && !_druid && StartingEquipment == GamblerKit.Cards, "selection");
        CheckLuck("CharacterSelect/StatsPanel/Luck");
        await Capture("select");
        Press("CharacterSelect/StatsPanel/Confirm");
        await Page("DifficultySelect");
        Check(LabelAt("DifficultySelect/Profile/Character").Text == "Gambler", "difficulty");
        int difficulty = baseline ? int.Parse(args[1]) : args.Contains("standard") ? 3 : 0;
        GetNode<Button>($"DifficultySelect/Choices/Row/Level{difficulty}").ButtonPressed = true;
        Press("DifficultySelect/Rules/Start");
        await Page("Battle");
        void CheckStarter() => Check(_backpack.Items.Count == 2 && _weapons.Single().Module == GamblerKit.Cards &&
            _weapons.Single().AdjacentDamage == 1 && _backpack.Items.Any(i => i.Module == GamblerKit.StartingCoil && i.CanMove)
            && _gold == 16 && _wave == 0 && _level == 1 && Luck == 2 && _difficulty == RunDifficulty.Levels[difficulty], "starter");
        CheckStarter();
        if (opening)
        {
            int first = int.Parse(args[2]), count = int.Parse(args[3]);
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    SeedGamblerBaseline(first + i, trays);
                    Press("DifficultySelect/Rules/Start");
                    await Page("Battle");
                    CheckStarter();
                }
                await Until(() => !InputLocked && (_screen.Name == "WaveRewards" || _screen.Name == "Results"), "opening");
                var wave = RecordedWave!;
                Check(wave.Number == 1 && wave.StartHealth == 50 && wave.Result == (_health > 0 ? "cleared" : "failed"),
                    "opening outcome");
                GD.Print($"OPENING,{difficulty},{first+i},{_health},{wave.LowestHealth},{wave.MaxHealth},{wave.Kills},{_spawned}");
            }
            return;
        }
        if (baseline)
        {
            Check(_difficulty == RunDifficulty.Levels[difficulty] && args[3] is "cards" or "revolver", "baseline options");
            await MeasureGamblerCampaign(difficulty, int.Parse(args[2]), args[3], EnterTreePanel, LeaveTreePanel, Page, Until);
            return;
        }
        await Until(() => _pulseBolts.Any(b => b.GetNode<Sprite2D>("Card").Visible), "card projectile");
        await Page("PayoutDice");
        Check(rolls == 0 && _gold == 16 && _waveMinedOre == 0 &&
            trays.Ore.IsPhysicsProcessing() && trays.Science.IsPhysicsProcessing(), "both trays started");
        await Until(() => rolls == 7, "initial dice");
        await Capture("dice");
        await Page("WaveRewards");
        await Capture("summary");
        void CheckTray(DiceDemo tray, DiceTrack track)
        {
            var bodies = tray.GetNode<Node3D>("Stage/World/Dice").GetChildren().Cast<RigidBody3D>()
                .OrderBy(die => die.Position.X).ToArray();
            var camera = tray.GetNode<Camera3D>("Stage/World/Camera");
            Check(bodies.Select(b => b.GetNode("Faces").GetChildCount()).Order().SequenceEqual(track.Sides.Order()),
                $"physical dice {track.Composition}");
            for (int i = 0; i < bodies.Length; i++)
            {
                var die = bodies[i];
                var faces = die.GetNode("Faces").GetChildren().Cast<Marker3D>().ToArray();
                var direction = faces.Length == 4 ? camera.GlobalBasis.Z : Vector3.Up;
                var face = faces.MaxBy(f => (die.Basis * f.Position).Normalized().Dot(direction))!;
                Check(die.Freeze && face.Name == $"Face{tray.PayoutFaces[i]}", "physical result");
            }
        }
        void CheckRoll(int before, int wave)
        {
            var faces = trays.Ore.PayoutFaces;
            var rp = trays.Science.PayoutFaces;
            Check(!creditedEarly && rolls == 7 * wave && faces.Length == 5 && rp.Length == 2 &&
                _gold == before + faces.Sum() && _research.Points == rp.Sum() &&
                RecordedWave is { BaseOre: 0, DeviceOre: 0 } && RecordedWave.OreEarned == faces.Sum() &&
                RecordedWave.ResearchEarned == rp.Sum() && _summary.GetNode<Label>("Gold").Text == $"+{faces.Sum()}" &&
                _summary.GetNode<Label>("Science").Text == $"+{rp.Sum()}", "dual payout / history");
            CheckTray(trays.Ore, ore);
            CheckTray(trays.Science, research);
            GD.Print($"Wave {wave}: {ore.Composition} = {string.Join("+", faces)}, {research.Composition} = {string.Join("+", rp)}, balance {_gold}, RP {_research.Points}, luck {Luck}");
        }
        CheckRoll(16, 1);
        Check(_level >= 3 && Luck == 2 + (_level - 1) / 3 && _research.Points is >= 2 and <= 8, "level growth / RP");
        ContinueSummary();
        while (_pendingRewards > 0) ChooseUpgrade(Array.FindIndex(_offers, u => u != Upgrade.Cell));
        await Page("Shop");
        CheckLuck("Shop/Luck");
        await Capture("shop");
        if (OS.GetCmdlineUserArgs().Contains("campaign"))
        {
            await PlayGamblerCampaign(EnterTreePanel, LeaveTreePanel, Page, Until);
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("combat"))
        {
            await CheckGamblerCombat(Capture, Page, Until);
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("tree"))
        {
            await CheckGamblerTree(Capture, EnterTreePanel, LeaveTreePanel, Page, Until);
            return;
        }
        // Provide exactly enough RP to exercise one upgrade per side, even on a double one.
        _research.Add(8 - _research.Points);
        await EnterTreePanel();
        await ToSignal(GetTree().CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout);
        await Capture("research");
        Press($"{panel}/Ore");
        Check(ore.Composition == "4D6 + 1D8" && _research.Points == 5, "ore upgrade");
        Press($"{panel}/Science");
        Press($"{panel}/Science");
        Check(research.Composition == "1D4 + 1D6" && _research.Points == 0 && !_research.TryResearch(Tech.Grant),
            "research upgrade / insufficient RP");
        await LeaveTreePanel();
        var slots = Enumerable.Range(0, ShopStock.SlotCount).ToArray();
        bool ValidStock() => slots.All(i => _stock[i]!.Module switch
        {
            { DeviceScene: "Mortar" } m => m is { BaseDamage: 22, BaseInterval: 1.35f, DamageScalingPercent: 80 },
            { DeviceScene: "HeavyMortar" } m => m is { BaseDamage: 50, BaseInterval: 1.65f, DamageScalingPercent: 60 },
            { Income: 0, Science: 0 } => true,
            _ => false
        });
        Check(ValidStock() && slots.Any(i => _stock[i]!.Module.DeviceScene == "Mortar"), "first shop and gambler mortar");
        int slot = slots.First(i => _stock[i]!.Module == GamblerKit.Revolver);
        Buy(slot);
        Check(QuickTransferModule(_slots.First(s => !s.InBackpack && s.DisplayedItem?.Module == GamblerKit.Revolver)), "equip revolver");
        for (int i = 1; i <= 100; i++)
        {
            _stock.Refresh(_research, i);
            Check(ValidStock(), "gambler mortar stats and no mining or analyzer stock");
        }
        int balance = _gold;
        StartWave();
        await Page("Battle");
        var revolver = _weapons.Single(w => w.Cylinder != null);
        Check(revolver.Cylinder is { Dice: >= 1 and <= 6, IsLoading: true }, "opening D6");
        CheckLuck("Battle/Columns/Loadout/Luck");
        await Capture("battle");
        await Until(() => !revolver.Cylinder!.IsLoading, "loaded");
        await Until(() => revolver.Cylinder!.IsLoading, "empty and rerolled");
        await Until(() => rolls == 14, "mixed dice");
        await Capture("mixed-dice");
        await Page("WaveRewards");
        CheckRoll(balance, 2);
        var saved = RunHistory.LoadAll().Single(r => r.RunId == _history!.RunId);
        Check(saved.Waves.Count == 2 && saved.Waves[1].Dice!.SequenceEqual(trays.Ore.PayoutFaces) &&
            saved.Waves[1].ResearchDice!.SequenceEqual(trays.Science.PayoutFaces), "saved dice");
        ContinueSummary();
        while (_pendingRewards > 0) ChooseUpgrade(Array.FindIndex(_offers, u => u != Upgrade.Cell));
        await Page("Shop");
        _research.Add(80 - _research.Points);
        await EnterTreePanel();
        foreach (var (name, track) in new[] { ("Ore", ore), ("Science", research) })
        {
            for (int i = 0; i < track.Sides.Length * 2 - 1; i++)
            {
                var expected = (int[])track.Sides.Clone();
                expected[Array.IndexOf(expected, expected.Min())] = track.Next;
                Press($"{panel}/{name}");
                Check(track.Sides.SequenceEqual(expected), "lowest sides first");
            }
            Press($"{panel}/{name}");
            Check(track.Maxed && GetNode<Button>($"{panel}/{name}").Disabled, "maxed out");
        }
        Check(ore.Composition == "5D20" && research.Composition == "2D8" && _research.Points == 0, "upgrade cost");
        await LeaveTreePanel();
        balance = _gold;
        StartWave();
        await Page("Battle");
        FinishWave(true);
        await Until(() => rolls == 21, "max dice");
        await Capture("max-dice");
        await Page("WaveRewards");
        CheckRoll(balance, 3);
        ContinueSummary();
        while (_pendingRewards > 0) ChooseUpgrade(Array.FindIndex(_offers, u => u != Upgrade.Cell));
        await Page("Shop");
        StartWave();
        await Page("Battle");
        _health = 0;
        await Page("Results");
        Check(rolls == 21 && RecordedWave!.OreEarned == 0 && RecordedWave.ResearchEarned == 0 &&
            _gold == balance + trays.Ore.PayoutFaces.Sum(), "no payout for defeat");
        Press("Results/Menu");
        await Page("MainMenu");
        Press("MainMenu/Play");
        await Page("CharacterSelect");
        Choose("MiningBase");
        Press("CharacterSelect/StatsPanel/Confirm");
        await Page("DifficultySelect");
        // Keep the engineer income check independent of the preceding combat rolls.
        _random.Seed = 1430;
        GetNode<Button>("DifficultySelect/Choices/Row/Level0").ButtonPressed = true;
        Press("DifficultySelect/Rules/Start");
        await Page("Battle");
        Check(!GetNode<Control>("Battle/Columns/Loadout/Luck").Visible, "no luck readout for engineer");
        Check(!_gambler && _openResearch.Visible && _backpack.Items.Any(i => i.Module.Income > 0) && Luck == 0, "engineer reset");
        await Page("WaveRewards");
        Check(ore.Composition == "5D6" && research.Composition == "2D4" && rolls == 21 && RecordedWave!.BaseOre == 10 && RecordedWave.DeviceOre > 0 &&
            !_summary.GetNode<Control>("Dice").Visible, "standard income");
    }
}
