using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class CellTradeTrial : Node
{
    public override async void _Ready()
    {
        try
        {
            var game = GetNode<Main>("Game");
            string role = OS.GetCmdlineUserArgs().FirstOrDefault() ?? "MiningBase";
            await game.CheckCellTrade(role);
            await game.StopMusicForExit();
            game.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await ToSignal(GetTree().CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout);
            GD.Print($"CELL TRADE PASSED {role}");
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
    internal async Task CheckCellTrade(string role)
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        async Task Page(string name)
        {
            for (int i = 0; i < 6500; i++)
            {
                if (!InputLocked && _screen.Name == name) return;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            throw new InvalidOperationException($"Expected {name}, got {_screen.Name} at wave {_wave}");
        }
        async Task Capture(string state)
        {
            if (DisplayServer.GetName() == "headless") return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            image.SavePng($"res://.godot/cell-shop-qa/{role}-{state}.png");
        }
        static void Press(Button button) => button.EmitSignal(BaseButton.SignalName.Pressed);
        Button[] Targets() => _shopBoard.GetChildren().OfType<Button>().ToArray();
        async Task ShopAfterWave()
        {
            await Page("WaveRewards");
            ContinueSummary();
            while (_pendingRewards > 0) ChooseUpgrade(Array.FindIndex(_offers, u => u != Upgrade.Cell));
            await Page("Shop");
        }

        var line = new ModuleGrid(3, 1);
        Check(!line.TryRemoveCell(Vector2I.Right) && line.TryRemoveCell(Vector2I.Zero) &&
            line.TryRemoveCell(Vector2I.Right) && !line.TryRemoveCell(Vector2I.Right * 2), "bridge or last cell");
        line.Clear();
        Check(line.Cells.Count == 3 && line.TryExpand(Vector2I.Left) && line.TryRemoveCell(Vector2I.Left), "reset and remove extension");

        _random.Seed = 1430;
        _stock.RandomSource = new Random(510);
        TranslationServer.SetLocale(role == "Druid" ? "en" : "zh_CN");
        await Page("MainMenu");
        Press(GetNode<Button>("MainMenu/Play"));
        await Page("CharacterSelect");
        GetNode<Button>($"CharacterSelect/Roster/Choices/{role}").ButtonPressed = true;
        Press(GetNode<Button>("CharacterSelect/StatsPanel/Confirm"));
        await Page("DifficultySelect");
        _difficulty = RunDifficulty.Levels[0];
        StartRun();
        await Page("Battle");
        await Capture("battle-grid");
        await ShopAfterWave();
        Check(_buyCell.Icon.GetSize() == new Vector2(16,16) && _sellCell.Icon != _buyCell.Icon &&
            !_buyCell.Disabled && !_sellCell.Disabled && CellPrice == 20, "opening shop");
        bool HasCorner(ModuleSlot slot) => slot.GetNode<Control>("Content/EmptyFrame/TopLeft").IsVisibleInTree();
        Check(HasCorner(_shopBoard.SlotsByCell[Vector2I.Zero]) &&
            !HasCorner(_shopBoard.SlotsByCell[Vector2I.Right]) &&
            HasCorner(_slots.First(s => !s.InBackpack && s.Cell == Vector2I.Zero)), "outer grid corners");
        await Capture("shop");
        int before = _gold;
        Press(_buyCell);
        Check(Targets().Length == 20 && !CanEditBackpack && _action.Disabled && _refreshShop.Disabled, "buy selection");
        await Capture("buy");
        _Input(new InputEventKey { Keycode = Key.Escape, Pressed = true });
        Check(_cellTrade == CellTrade.None && _gold == before && CanEditBackpack, "escape");
        Press(_sellCell);
        Check(Targets().Length == 25 - _backpack.Items.Sum(x => x.Shape.Length), "occupied sale targets");
        await Capture("sell");
        _Input(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true });
        Check(_cellTrade == CellTrade.None && _gold == before && !_sellCell.Disabled, "right-click");
        Press(_sellCell);
        SellCell(_backpack.Items.First().Origin);
        Check(_gold == before && _cellTrade == CellTrade.Sell, "occupied sale");
        Press(Targets().First());
        Check(_gold == before + 20 && _sellCell.Disabled && !_backpack.Cells.Contains(Vector2I.Zero)
            && !_battleSlots.Any(s => s.Cell == Vector2I.Zero) && _storage.Cells.Count == 48, "sell initial cell");
        Check(HasCorner(_shopBoard.SlotsByCell[Vector2I.Right]) && HasCorner(_shopBoard.SlotsByCell[Vector2I.Down]),
            "corners after sale");
        await Capture("sold");
        Press(_refreshShop);
        Press(_sellCell);
        Check(_sellCell.Disabled && _cellTrade == CellTrade.None, "reroll reset sale limit");
        _gold = 19;
        RefreshLoadout();
        Check(_buyCell.Disabled, "insufficient funds");
        _gold = 220;
        RefreshLoadout();
        foreach (int price in new[] { 20, 24, 30, 38, 48, 60 })
        {
            int balance = _gold;
            Check(CellPrice == price && !_buyCell.Disabled, "price sequence");
            Press(_buyCell);
            BuyCell(new Vector2I(100, 100));
            Check(_gold == balance && _cellTrade == CellTrade.Buy, "invalid expansion");
            var target = _backpack.Frontier.Contains(Vector2I.Zero) ? Vector2I.Zero : _backpack.Frontier.First();
            Press(Targets()[Array.IndexOf(_backpack.Frontier.ToArray(), target)]);
            Check(_gold == balance - price && _cellTrade == CellTrade.None && Targets().Length == 0 &&
                _battleSlots.Any(s => s.Cell == target) && _shopBoard.SlotsByCell.ContainsKey(target), "purchase");
        }
        Check(_gold == 0 && _buyCell.Disabled && _sellCell.Disabled && _backpack.Cells.Count == 30, "final balance");
        await Capture("extended-grid");
        Press(_action);
        await Page("Battle");
        Check(_battleSlots.Length == 30, "battle layout");
        await Page("WaveRewards");
        ContinueSummary();
        Check(_pendingRewards > 0, "expected second-wave upgrade");
        _offers[0] = Upgrade.Cell;
        ChooseUpgrade(0);
        var freeCell = _backpack.Frontier.First();
        PlaceExpansion(freeCell);
        while (_pendingRewards > 0) ChooseUpgrade(Array.FindIndex(_offers, u => u != Upgrade.Cell));
        await Page("Shop");
        Check(!_sellCell.Disabled && CellPrice == 74 && _backpack.Cells.Count == 31, "wave transition and free expansion");
        before = _gold;
        Press(_sellCell);
        SellCell(freeCell);
        Check(_gold == before + 20 && _sellCell.Disabled && CellPrice == 74, "selling a reward cell");
        StartRun();
        Check(CellPrice == 20 && _lastCellSaleWave == -1 && _backpack.Cells.Count == 25, "run reset");
        await Page("Battle");
    }
}
