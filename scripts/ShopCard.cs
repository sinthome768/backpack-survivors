using System.Linq;
using Godot;

public partial class ShopCard : Panel
{
    internal Button BuyButton { get; private set; } = null!;
    internal Button LockButton { get; private set; } = null!;
    private Control _preview = null!;
    private GridContainer _grid = null!;
    private TextureRect _icon = null!;
    private Label _title = null!;
    private Label _description = null!;
    private Control[] _cells = null!;

    public override void _Ready()
    {
        LockButton = GetNode<Button>("Lock");
        BuyButton = GetNode<Button>("Buy");
        _preview = GetNode<Control>("Preview");
        _grid = _preview.GetNode<GridContainer>("Cells");
        _icon = _preview.GetNode<TextureRect>("Icon");
        _title = GetNode<Label>("Title");
        _description = GetNode<Label>("Description");
        _cells = _grid.GetChildren().Cast<Control>().ToArray();
    }

    internal void ShowLock(bool visible, bool locked, bool canShop)
    {
        LockButton.Visible = visible;
        LockButton.Disabled = !canShop;
        LockButton.SetPressedNoSignal(locked);
        LockButton.TooltipText = UiText.Translate(locked ? "Unlock offer" : "Lock offer");
        LockButton.Modulate = locked ? new Color("#ffd28a") : new Color("#bdb7ae");
        LockButton.GetNode<Line2D>("Shackle").Position = locked ? Vector2.Zero : new Vector2(4, -3);
    }

    internal void ShowOffer(Module? module, bool canBuy, BaseCombatStats stats, int? price = null, string effectHint = "")
    {
        Visible = module is not null;
        BuyButton.Disabled = !canBuy;
        TooltipText = module switch
        {
            { Effect: not null } => effectHint,
            { Animal: not null } => DruidTotems.Tooltip(module, stats),
            { IsWeapon: true } => stats.WeaponTooltip(module),
            { Passive: { Growth: > 0 } growth } => growth.GrowthDescription,
            _ => ""
        };
        if (module != null && GardenerPlants.IsGarden(module)) TooltipText = GardenerPlants.Tooltip(new PlacedModule(module,default));
        BuyButton.TooltipText = TooltipText;
        if (module is null) return;

        _title.Text = module.Name;
        GetNode<Label>("Tier").Text = module.TierName;
        bool arc = module.DeviceScene == "ArcTower" && module.UpgradeLevel == 0;
        _description.Text = arc ? UiText.Translate("Chains up to five hits.") : module.Description;
        if (arc)
        {
            TooltipText += "\n" + module.Description;
            BuyButton.TooltipText = TooltipText;
        }
        BuyButton.Text = $"{UiText.Ore} {price ?? module.PurchasePrice}";
        _icon.Texture = module.Icon;
        _icon.SelfModulate = module.ArtTint;

        var cellSize = _cells[0].CustomMinimumSize;
        var fill = GetThemeColor(module.Category.ToString(), "ModuleFootprint");
        var border = GetThemeColor(module.Tier.ToString(), "ModuleRarity");
        var shape = module.Cells;
        int width = shape.Max(cell => cell.X) + 1;
        int height = shape.Max(cell => cell.Y) + 1;
        var footprintSize = new Vector2(width, height) * cellSize;
        var freeSpace = _preview.Size - footprintSize;
        // Tall previews extend upward so their bottom edge stays clear of the title.
        _grid.Position = new Vector2(freeSpace.X / 2, Mathf.Min(freeSpace.Y / 2, freeSpace.Y)).Round();
        var iconOffset = width == 2 && height == 2 && shape.Length == 4
            ? ((footprintSize - _icon.Size) / 2).Round()
            : PlacedModule.ContentPosition(shape, cellSize, _icon.Size);
        _icon.Position = _grid.Position + iconOffset;
        for (int i = 0; i < _cells.Length; i++)
        {
            var tile = _cells[i].GetNode<Panel>("Tile");
            var cell = new Vector2I(i % _grid.Columns, i / _grid.Columns);
            tile.Visible = shape.Contains(cell);
            if (!tile.Visible) continue;

            var style = (StyleBoxFlat)tile.GetThemeStylebox("panel");
            style.BgColor = fill;
            style.BorderColor = border;
            style.BorderWidthLeft = shape.Contains(cell + Vector2I.Left) ? 0 : 1;
            style.BorderWidthTop = shape.Contains(cell + Vector2I.Up) ? 0 : 1;
            style.BorderWidthRight = shape.Contains(cell + Vector2I.Right) ? 0 : 1;
            style.BorderWidthBottom = shape.Contains(cell + Vector2I.Down) ? 0 : 1;
            tile.GetNode<ModuleCorners>("ModuleCorners").Apply(module.Role, style);
        }
    }
}
