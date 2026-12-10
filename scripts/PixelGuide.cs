using Godot;

public partial class PixelGuide : Node2D
{
    [Export] public Color Ink { get; set; } = Colors.White;
    [Export(PropertyHint.Range, "1,8")] public int DashPixels { get; set; } = 1;
    [Export(PropertyHint.Range, "1,8")] public int GapPixels { get; set; } = 2;
    private const int Pixel = 2;
    private Vector2[] _path = System.Array.Empty<Vector2>();

    internal void SetCircle(float radius)
    {
        _path = new Vector2[129];
        for (int i = 0; i < _path.Length; i++)
            _path[i] = Vector2.FromAngle(Mathf.Tau * i / (_path.Length - 1)) * radius;
        QueueRedraw();
    }

    internal void SetPerimeter(Vector2 size)
    {
        _path = new[] { Vector2.Zero, new Vector2(size.X, 0), size, new Vector2(0, size.Y), Vector2.Zero };
        QueueRedraw();
    }

    internal void SetAim(Vector2 muzzle, Vector2 target, MortarFlight? flight)
    {
        int segments = flight.HasValue ? 32 : 1;
        if (_path.Length != segments + 1) _path = new Vector2[segments + 1];
        _path[0] = muzzle;
        if (flight is { } arc)
            for (int i = 1; i <= segments; i++)
                _path[i] = arc.PointAt(i / (float)segments);
        else
            _path[1] = target;
        QueueRedraw();
    }

    public override void _Draw()
    {
        // Carry spacing across segment joins so the dots stay even around the apex.
        float next = 0;
        int stamp = 0;
        var size = Vector2.One * Pixel;
        for (int i = 1; i < _path.Length; i++)
        {
            var direction = _path[i] - _path[i - 1];
            float length = direction.Length();
            for (; next < length; next += Pixel, stamp++)
            {
                if (stamp % (DashPixels + GapPixels) >= DashPixels) continue;
                var point = _path[i - 1] + direction * (next / length);
                DrawRect(new Rect2(point.Snapped(size), size), Ink);
            }
            next -= length;
        }
    }
}
