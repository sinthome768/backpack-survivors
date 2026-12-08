using Godot;

public partial class PulseMount : Sprite2D
{
    private Sprite2D _barrel = null!;
    private ShaderMaterial _material = null!;

    public override void _Ready()
    {
        _barrel = GetNode<Sprite2D>("../Aim/Barrel");
        _material = (ShaderMaterial)Material;
        _Process(0);
    }

    public override void _Process(double delta)
    {
        // Map base pixels to the rotating, recoiling barrel's texture.
        var toBarrel = _barrel.GlobalTransform.AffineInverse() * GlobalTransform;
        _material.SetShaderParameter("basis_x", toBarrel.X);
        _material.SetShaderParameter("basis_y", toBarrel.Y);
        _material.SetShaderParameter("origin", toBarrel.Origin - _barrel.GetRect().Position);
    }

    internal bool HasBarrelClearanceAt(Vector2 globalPoint)
    {
        // Match the one-pixel cutout around the barrel in PulseMount.gdshader.
        var point = _barrel.ToLocal(globalPoint);
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
                if (_barrel.IsPixelOpaque(point + new Vector2(x, y))) return true;
        return false;
    }
}
