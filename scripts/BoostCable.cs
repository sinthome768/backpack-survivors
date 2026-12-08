using Godot;

public partial class BoostCable : Line2D
{
    internal void Attach(Vector2 source, Vector2 target)
    {
        var direction = source.DirectionTo(target);
        float length = source.DistanceTo(target);
        // Let the cable hang below horizontal runs and bow sideways on vertical runs.
        var slack = new Vector2(Mathf.Abs(direction.Y), Mathf.Abs(direction.X)) * Mathf.Clamp(length * 0.16f, 5, 14);
        Vector2 OnCable(float t) =>
            (source.Lerp(target, t) + slack * (4 * t * (1 - t))).Snapped(Vector2.One * 2);
        float cuff = Mathf.Min(0.25f, 16 / length);
        var first = OnCable(cuff);
        var last = OnCable(1 - cuff);
        // The core's stretched UV starts at the booster, independent of its position on the board.
        var path = new[] { source, first, OnCable(0.35f), OnCable(0.5f), OnCable(0.65f), last, target };
        Points = path;
        var core = GetNode<Line2D>("Core");
        core.Points = path;
        float pathLength = 0;
        for (int i = 1; i < path.Length; i++)
            pathLength += path[i - 1].DistanceTo(path[i]);
        ((ShaderMaterial)core.Material).SetShaderParameter("path_length", pathLength);
        var plugA = GetNode<Node2D>("PlugA");
        plugA.Position = first;
        plugA.Rotation = source.AngleToPoint(first);
        var plugB = GetNode<Node2D>("PlugB");
        plugB.Position = last;
        plugB.Rotation = target.AngleToPoint(last);
    }
}
