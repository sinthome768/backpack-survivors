using Godot;

internal readonly record struct MortarFlight(Vector2 Origin, Vector2 Landing, float Duration, float Lift, float WarningTime)
{
    internal static MortarFlight Predict(Vector2 origin, Enemy target, float range)
    {
        float fraction = Mathf.Clamp(origin.DistanceTo(target.Position) / range, 0f, 1f);
        float duration = Mathf.Lerp(0.4f, 0.7f, fraction);
        var landing = target.PredictPosition(duration);
        float clearance = Mathf.Lerp(32f, 64f, fraction);
        float rise = Mathf.Sqrt(clearance + Mathf.Max(0f, origin.Y - landing.Y));
        float fall = Mathf.Sqrt(clearance + Mathf.Max(0f, landing.Y - origin.Y));
        return new(origin, landing, duration, (rise + fall) * (rise + fall), Mathf.Max(0, rise / (rise + fall) - 0.08f));
    }

    internal Vector2 PointAt(float t) => Origin.Lerp(Landing, t) + Vector2.Up * (Lift * t * (1f - t));
}

public partial class MortarShell : Node2D
{
    private Node2D _body = null!;
    private Node2D _marker = null!;
    private MortarFlight _flight;
    private float _elapsed;
    internal Vector2 Landing => _flight.Landing;
    internal float StasisDuration { get; private set; }
    internal bool IsStasis => BlastEffect == "stasis_blast";
    internal string BlastEffect { get; private set; } = "mortar_blast";
    private Color _trailColor;
    private bool IsHeavy => BlastEffect == "heavy_blast";
    internal decimal Damage { get; private set; }
    internal float BlastRadius { get; private set; }

    internal void Launch(Vector2 origin, Enemy target, Module module, float range, decimal damage)
    {
        Position = origin;
        _flight = MortarFlight.Predict(origin, target, range);
        BlastEffect = module.DeviceScene switch
        {
            "HeavyMortar" => "heavy_blast",
            "StasisLauncher" => "stasis_blast",
            _ => "mortar_blast"
        };
        _trailColor = IsStasis ? new Color("#7cbfee") : IsHeavy ? new Color("#c08c67") : new Color("#8b95b9");
        Damage = damage;
        BlastRadius = module.BlastRadius;
        StasisDuration = module.StasisDuration;
        _body = GetNode<Node2D>("Body");
        _marker = GetNode<Node2D>("Marker");
        _body.GetNode<Polygon2D>("Shell").Visible = !IsStasis;
        _body.GetNode<Polygon2D>("Orb").Visible = IsStasis;
        if (IsHeavy)
        {
            var shell = _body.GetNode<Polygon2D>("Shell");
            shell.Scale = new Vector2(1.55f, 1.45f);
            shell.Color = new Color("#dba16b");
        }
        ((Line2D)_marker).DefaultColor = _trailColor;
        _marker.Position = Landing - origin;

        Advance(0f);
    }

    public override void _Draw()
    {
        if (_flight.Duration <= 0) return;
        for (int i = 1; i <= (IsHeavy ? 4 : 3); i++)
        {
            float time = _elapsed - i * 0.025f;
            if (time < 0) break;
            Vector2 head = (_flight.PointAt(time / _flight.Duration) - Position).Round();
            float earlier = Mathf.Max(0, time - 0.012f);
            Vector2 tail = (_flight.PointAt(earlier / _flight.Duration) - Position).Round();
            var color = _trailColor with { A = 1f - i * 0.16f };
            if (IsStasis)
                DrawRect(new Rect2(head - Vector2.One, new Vector2(3, 3)), color);
            else
                DrawLine(tail, head, color, IsHeavy ? 5 : 2);
        }
    }

    internal bool Advance(float dt)
    {
        _elapsed += dt;
        float t = Mathf.Min(_elapsed / _flight.Duration, 1f);
        Vector2 offset = Landing - Position;
        _body.Position = (_flight.PointAt(t) - Position).Round();
        _body.Rotation = (offset + Vector2.Up * (_flight.Lift * (1f - 2f * t))).Angle();
        _marker.Visible = t >= _flight.WarningTime && t < 1f;
        QueueRedraw();
        return t >= 1f;
    }
}
