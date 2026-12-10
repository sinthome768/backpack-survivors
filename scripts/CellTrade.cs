using System.Linq;
using Godot;

public partial class Main
{
    private enum CellTrade { None, Buy, Sell }
    private const int CellSalePrice = 20;
    private int _cellsBought, _lastCellSaleWave = -1;
    private int CellPrice => 20 + _cellsBought * (_cellsBought + 3);
    private CellTrade _cellTrade;
    private BackpackBoard _shopBoard = null!;
    private Button _buyCell = null!, _sellCell = null!;

    private void BindCellTrade()
    {
        var loadout = GetNode<Control>("Shop/Inventory/Loadout");
        _shopBoard = loadout.GetNode<BackpackBoard>("Backpack");
        _buyCell = loadout.GetNode<Button>("BuyCell");
        _sellCell = loadout.GetNode<Button>("SellCell");
        _buyCell.Pressed += () => ToggleCellTrade(CellTrade.Buy);
        _sellCell.Pressed += () => ToggleCellTrade(CellTrade.Sell);
    }

    private void RefreshCellTrade()
    {
        bool sold = _lastCellSaleWave == _wave;
        _buyCell.Text = $"{UiText.Ore} -{CellPrice}";
        _sellCell.Text = $"{UiText.Ore} +{CellSalePrice}";
        _buyCell.TooltipText = UiText.Translate("Buy a backpack cell. Price rises with each purchase.");
        _sellCell.TooltipText = UiText.Translate(sold ? "Already sold a cell this wave." :
            "Sell an empty cell once per wave. Keep the backpack connected.");
        _buyCell.Disabled = !IsPreparing || _gold < CellPrice;
        _sellCell.Disabled = !IsPreparing || sold || !_backpack.Cells.Any(_backpack.CanRemoveCell);
        _buyCell.SetPressedNoSignal(_cellTrade == CellTrade.Buy);
        _sellCell.SetPressedNoSignal(_cellTrade == CellTrade.Sell);
    }

    private bool CanTradeCells => !InputLocked && IsPreparing && _screen.Name == "Shop" &&
        !_moduleMenu.Visible && !_floating.Following;

    private void ToggleCellTrade(CellTrade trade)
    {
        if (!CanTradeCells || (trade == CellTrade.Buy ? _buyCell : _sellCell).Disabled)
        {
            RefreshCellTrade();
            return;
        }
        if (_cellTrade == trade)
        {
            FinishCellTrade(false);
            return;
        }
        _cellTrade = trade;
        RebuildShopBoard();
        RefreshLoadout();
        _shopBoard.GetChildren().OfType<Button>().First().GrabFocus(hideFocus: true);
    }

    private void BuyCell(Vector2I cell)
    {
        if (!CanTradeCells || _cellTrade != CellTrade.Buy || _gold < CellPrice || !_backpack.TryExpand(cell)) return;
        _gold -= CellPrice;
        _cellsBought++;
        FinishCellTrade(true);
    }

    private void SellCell(Vector2I cell)
    {
        if (!CanTradeCells || _cellTrade != CellTrade.Sell || _lastCellSaleWave == _wave ||
            !_backpack.TryRemoveCell(cell)) return;
        _gold += CellSalePrice;
        _lastCellSaleWave = _wave;
        FinishCellTrade(true);
    }

    private void FinishCellTrade(bool changed)
    {
        var source = _cellTrade == CellTrade.Buy ? _buyCell : _sellCell;
        _cellTrade = CellTrade.None;
        if (changed) RebuildBoards();
        else RebuildShopBoard();
        RefreshLoadout();
        (source.Disabled ? _action : source).GrabFocus(hideFocus: true);
    }
}
