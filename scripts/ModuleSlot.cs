using System.Linq;
using System.Collections.Generic;
using Godot;

public partial class ModuleSlot : PanelContainer
{
    private static readonly Side[] Sides = { Side.Left, Side.Top, Side.Right, Side.Bottom };
    private static readonly Vector2I[] Neighbors = { Vector2I.Left, Vector2I.Up, Vector2I.Right, Vector2I.Down };
    internal Main Game { get; set; } = null!;
    internal bool InBackpack { get; set; }
    internal int Index { get; set; }
    internal Vector2I Cell { get; set; }
    internal PlacedModule? DisplayedItem { get; private set; }

    private Control _artwork = null!;
    private TextureRect _emptyFrame = null!;
    private int _outerWidth;
    private ModuleCorners _corners = null!;
    private Label _symbol = null!;
    private TextureRect _icon = null!;
    private Label _detail = null!;
    private Control _top = null!, _bottom = null!, _left = null!, _right = null!;
    private Control _topLeft = null!;
    private Control _topRight = null!;
    private Control _bottomLeft = null!;
    private Control _bottomRight = null!;
    private ColorRect _rejectionFlash = null!;
    private AnimationPlayer _rejectionMotion = null!;
    private Color _emptyFill;
    private Color _cellFill;
    private Color _emptyBorder;
    private StyleBoxFlat _style = null!;

    public override void _Ready()
    {
        _artwork = GetNode<Control>("Content/Artwork");
        _emptyFrame = GetNode<TextureRect>("Content/EmptyFrame");
        _corners = GetNode<ModuleCorners>("Content/ModuleCorners");
        _symbol = _artwork.GetNode<Label>("Symbol");
        _icon = _artwork.GetNode<TextureRect>("Icon");
        _detail = _artwork.GetNode<Label>("Detail");
        var edges = GetNode("Content/BoostEdges");
        _top = edges.GetNode<Control>("Top");
        _bottom = edges.GetNode<Control>("Bottom");
        _left = edges.GetNode<Control>("Left");
        _right = edges.GetNode<Control>("Right");
        _topLeft = edges.GetNode<Control>("TopLeft");
        _topRight = edges.GetNode<Control>("TopRight");
        _bottomLeft = edges.GetNode<Control>("BottomLeft");
        _bottomRight = edges.GetNode<Control>("BottomRight");
        _rejectionFlash = GetNode<ColorRect>("Content/RejectionFlash");
        _rejectionMotion = GetNode<AnimationPlayer>("RejectionMotion");
        _style = (StyleBoxFlat)GetThemeStylebox("panel").Duplicate();
        _emptyFill = _style.BgColor;
        _emptyBorder = _style.BorderColor;
        _outerWidth = _style.BorderWidthLeft;
        _cellFill = _emptyFill;
        AddThemeStyleboxOverride("panel", _style);
        MouseEntered += () => Game?.HoverSlot(this, true);
        MouseExited += () =>
        {
            Game?.HoverSlot(this, false);
            Game?.ClearDropPreview(this);
        };
        VisibilityChanged += () => { if (!IsVisibleInTree()) Game?.HoverSlot(this, false); };
    }

    internal void ShowModule(PlacedModule? item, string detail, string tooltip)
    {
        if (DisplayedItem != item)
        {
            _rejectionMotion.Stop();
            _rejectionFlash.Hide();
        }
        DisplayedItem = item;
        var module = item?.Module;
        _emptyFrame.Visible = item is null;
        if (item is null) RefreshEmptyFrame();
        _artwork.Visible = item is not null;
        if (item is not null)
        {
            // Each occupied slot clips its part of the same artwork at the grid boundary.
            var bounds = BackpackBoard.Bounds(item.Shape);
            var topLeft = item.Shape.Length == bounds.Size.X * bounds.Size.Y
                ? (((Vector2)bounds.Position + (Vector2)bounds.Size / 2) * CustomMinimumSize - _artwork.Size / 2).Round()
                : PlacedModule.ContentPosition(item.Shape, CustomMinimumSize, _artwork.Size);
            _artwork.Position = topLeft - (Vector2)(Cell - item.Origin) * CustomMinimumSize
                - new Vector2(_style.GetContentMargin(Side.Left), _style.GetContentMargin(Side.Top));
        }
        _icon.Texture = module?.Icon;
        _icon.SelfModulate = module?.ArtTint ?? Colors.White;
        _icon.Visible = _icon.Texture is not null;
        _symbol.Visible = module is not null && !_icon.Visible;
        _symbol.Text = module?.Symbol ?? "";
        _detail.Text = detail;
        TooltipText = tooltip;
        var color = module?.Color ?? new Color("#41616a");
        _symbol.Modulate = color;
        _detail.Modulate = color;
        _cellFill = module is null ? _emptyFill : GetThemeColor(module.Category.ToString(), "ModuleFootprint");
        _style.BorderColor = module is null ? _emptyBorder : GetThemeColor(module.Tier.ToString(), "ModuleRarity");
        ShowEquipmentHover(false);
        _corners.Apply(module?.Role ?? ModuleRole.Shared, _style);
    }

    internal void ShowBoostEdges(HashSet<(Vector2I Cell, Vector2I Direction)> edges)
    {
        _topLeft.Visible = edges.Contains((Cell, new Vector2I(-1, -1)));
        _topRight.Visible = edges.Contains((Cell, new Vector2I(1, -1)));
        _bottomLeft.Visible = edges.Contains((Cell, new Vector2I(-1, 1)));
        _bottomRight.Visible = edges.Contains((Cell, new Vector2I(1, 1)));
        _top.Visible = edges.Contains((Cell, Vector2I.Up));
        _bottom.Visible = edges.Contains((Cell, Vector2I.Down));
        _left.Visible = edges.Contains((Cell, Vector2I.Left));
        _right.Visible = edges.Contains((Cell, Vector2I.Right));
    }

    internal void ShowDropPreview(Color color)
    {
        var hint = GetNode<ColorRect>("Content/DropHint");
        hint.Visible = color != Colors.White;
        hint.Color = new Color(color, 0.32f);
    }

    private void RefreshEmptyFrame()
    {
        var parent = GetParent();
        bool Exposed(Vector2I next) => parent switch
        {
            BackpackBoard board => !board.SlotsByCell.ContainsKey(next),
            GridContainer grid => next.X < 0 || next.X >= grid.Columns || next.Y < 0 ||
                next.Y * grid.Columns + next.X >= grid.GetChildCount(),
            _ => true
        };

        bool top = Exposed(Cell + Vector2I.Up), bottom = Exposed(Cell + Vector2I.Down);
        bool left = Exposed(Cell + Vector2I.Left), right = Exposed(Cell + Vector2I.Right);
        _emptyFrame.GetNode<Control>("TopLeft").Visible = top && left;
        _emptyFrame.GetNode<Control>("TopRight").Visible = top && right;
        _emptyFrame.GetNode<Control>("BottomLeft").Visible = bottom && left;
        _emptyFrame.GetNode<Control>("BottomRight").Visible = bottom && right;

        // At small scales, back each shared line once in case sampling skips the rim.
        bool compact = Scale.X <= 0.5f;
        int width = compact ? Mathf.RoundToInt(1 / Scale.X) : _outerWidth;
        _style.BorderWidthLeft = left || compact ? width : 0;
        _style.BorderWidthTop = top || compact ? width : 0;
        _style.BorderWidthRight = right ? width : 0;
        _style.BorderWidthBottom = bottom ? width : 0;
    }

    internal void ShowEquipmentHover(bool hovered)
    {
        _detail.Visible = hovered && !string.IsNullOrWhiteSpace(_detail.Text);
        _style.BgColor = hovered ? _cellFill.Lerp(_style.BorderColor, 0.08f) : _cellFill;
        if (DisplayedItem is not { } item) return;
        int borderWidth = GetThemeConstant(hovered ? "hover_outline_width" : "outline_width", "ModuleFootprint");
        for (int i = 0; i < Sides.Length; i++)
        {
            var next = Cell + Neighbors[i];
            bool drawBorder = !item.Shape.Contains(next - item.Origin);
            _style.SetBorderWidth(Sides[i], drawBorder ? borderWidth : 0);
        }
    }

    internal void FlashShortcutRejection()
    {
        _rejectionMotion.Stop();
        _rejectionMotion.Play("reject");
        _rejectionMotion.Advance(0);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true } click) return;

        if ((click.ButtonIndex == MouseButton.Right && Game.OpenModuleMenu(this)) ||
            (click.ButtonIndex == MouseButton.Left && click.DoubleClick && Game.QuickTransferModule(this)))
            AcceptEvent();
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (Game == null || !Game.BeginModuleDrag(this, atPosition)) return default;
        return Index;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) =>
        data.VariantType == Variant.Type.Int && Game.PreviewDrop(data.AsInt32(), this);

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (data.VariantType == Variant.Type.Int)
            Game.MoveModule(data.AsInt32(), this);
    }
}
