using Godot;

public partial class Shot : AnimatedSprite2D
{
    public override void _Ready() => AnimationFinished += QueueFree;

    internal void ShowEffect(string animation, Vector2 position, float rotation, float scale)
    {
        Position = position.Round();
        Rotation = rotation;
        Scale = Vector2.One * scale;
        ZIndex = animation == "mortar_blast" ? 1 : 2;
        Play(animation);
    }
}
