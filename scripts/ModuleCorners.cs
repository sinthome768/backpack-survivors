using Godot;

public partial class ModuleCorners : Control
{
    [Export] public Texture2D Leaf { get; set; } = null!;
    [Export] public Texture2D Twig { get; set; } = null!;
    [Export] public Texture2D Plate { get; set; } = null!;
    [Export] public Texture2D Diamond { get; set; } = null!;
    [Export] public int Radius { get; set; } = 4;

    private TextureRect _topLeft = null!, _topRight = null!, _bottomLeft = null!, _bottomRight = null!;

    public override void _Ready()
    {
        _topLeft = GetNode<TextureRect>("TopLeft");
        _topRight = GetNode<TextureRect>("TopRight");
        _bottomLeft = GetNode<TextureRect>("BottomLeft");
        _bottomRight = GetNode<TextureRect>("BottomRight");
    }

    internal void Apply(ModuleRole role, StyleBoxFlat panel)
    {
        Visible = role != ModuleRole.Shared;
        var main = role switch { ModuleRole.Druid => Leaf, ModuleRole.Gambler => Diamond, _ => Plate };
        var other = role == ModuleRole.Druid ? Twig : main;
        SetCorner(_topLeft, Corner.TopLeft, main, panel.BorderWidthTop, panel.BorderWidthLeft);
        SetCorner(_topRight, Corner.TopRight, other, panel.BorderWidthTop, panel.BorderWidthRight);
        SetCorner(_bottomLeft, Corner.BottomLeft, other, panel.BorderWidthBottom, panel.BorderWidthLeft);
        SetCorner(_bottomRight, Corner.BottomRight, main, panel.BorderWidthBottom, panel.BorderWidthRight);

        void SetCorner(TextureRect image, Corner corner, Texture2D texture, int horizontal, int vertical)
        {
            bool exposed = Visible && horizontal > 0 && vertical > 0;
            panel.SetCornerRadius(corner, exposed ? Radius : 0);
            image.Visible = exposed;
            if (exposed) image.Texture = texture;
        }
    }
}
