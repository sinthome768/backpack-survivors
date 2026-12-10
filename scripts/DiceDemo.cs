using Godot;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;

public partial class DiceDemo : Control
{
    [Signal] public delegate void DieSettledEventHandler(int sides, int value);
    [Signal] public delegate void RollFinishedEventHandler();

    private static readonly int[] Sides = [4, 6, 8, 20];
    private static readonly Vector2[][] GroupStarts =
    [
        [new(-1.5f, 0.18f), new(1.5f, -0.18f)],
        [new(-1.64f, 0.8f), new(0, -1.54f), new(1.64f, 0.8f)],
        [new(-2.03f, -1.25f), new(-1.63f, 1.55f), new(1.75f, -1.70f), new(2.12f, 1.63f)],
        [new(-3.1f, -1.3f), new(-1.55f, 1.3f), new(0, -1.3f), new(1.55f, 1.3f), new(3.1f, -1.3f)]
    ];
    private const string Pending = "—";
    private const float EntranceTime = 0.64f;
    private const float DropSpeed = 16.8f;
    private const float SettleTime = 0.28f;
    private const float RollTimeLimit = 3.8f;
    private static readonly Vector3 TrayOffscreen = new(0, 0, 9.4f);

    [Export] private PackedScene[] _diceScenes = [];

    private sealed record DieRoll(int Slot, RigidBody3D Body, ConvexPolygonShape3D Hull, Vector3[] Corners, Vector3[] Faces)
    {
        public int SideCount => Faces.Length;
        public Vector3 RestDirection => SideCount == 4 ? Vector3.Down : Vector3.Up;
    }

    private readonly RandomNumberGenerator _random = new();
    private readonly List<DieRoll> _batch = [];
    private Node3D _tray = null!;
    private Node3D _dice = null!;
    private Camera3D _camera = null!;
    private Button _replay = null!;
    private Label[] _values = [];
    private Tween? _motion;
    [Export] public bool Campaign { get; set; }
    internal int[] PayoutFaces { get; private set; } = [];
    private int[] _campaignSides = [];
    private int _mode = 4;
    private int _nextSlot;
    private float _wait;
    private float _rollTime;
    private float _stillTime;

    public override void _Ready()
    {
        _tray = GetNode<Node3D>("Stage/World/Tray");
        _dice = GetNode<Node3D>("Stage/World/Dice");
        _camera = GetNode<Camera3D>("Stage/World/Camera");
        if (Campaign)
        {
            GetNode<Control>("Readout").Hide();
            SetPhysicsProcess(false);
            return;
        }
        var actions = GetNode<Control>("Readout/Actions");
        _replay = actions.GetNode<Button>("Replay");
        for (int mode = 1; mode <= Sides.Length; mode++)
        {
            int selected = mode;
            var button = actions.GetNode<Button>($"Modes/Mode{selected}");
            button.Pressed += () =>
            {
                if (_mode == selected)
                    return;
                _mode = selected;
                button.ButtonPressed = true;
                StartRoll();
            };
        }
        _values = new Label[Sides.Length];
        for (int i = 0; i < Sides.Length; i++)
            _values[i] = GetNode<Label>($"Readout/Results/D{Sides[i]}/Value");

        _replay.Pressed += StartRoll;
        StartRoll();
    }

    private int RollCount => !Campaign && _mode == 1 ? Sides.Length : _mode;

    internal void RollCampaign(int[] sides)
    {
        _campaignSides = (int[])sides.Clone();
        _mode = sides.Length;
        StartRoll();
    }

    private void StartRoll()
    {
        _motion?.Kill();
        foreach (Node die in _dice.GetChildren())
        {
            _dice.RemoveChild(die);
            die.QueueFree();
        }
        for (int slot = 0; slot < _values.Length; slot++)
        {
            _values[slot].Text = Pending;
            _values[slot].GetParent<Control>().Visible = slot < RollCount;
        }

        _nextSlot = 0;
        _batch.Clear();
        _wait = EntranceTime + 0.14f;
        if (Campaign) PayoutFaces = [];
        else _replay.Disabled = true;
        _tray.Position = TrayOffscreen;
        _motion = CreateTween().SetProcessMode(Tween.TweenProcessMode.Physics);
        _motion.TweenProperty(_tray, "position", Vector3.Zero, EntranceTime)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        SetPhysicsProcess(true);
    }

    public override void _PhysicsProcess(double delta)
    {
        float step = (float)delta;
        if (_batch.Count == 0)
        {
            _wait -= step;
            if (_wait <= 0)
                LaunchBatch();
            return;
        }

        bool still = true;
        for (int i = 0; i < _batch.Count; i++)
        {
            var body = _batch[i].Body;
            if (body.Freeze)
                continue;
            if (body.Position.Y < -1.5f)
            {
                RepeatDie(i);
                return;
            }
            // Transition from the quick entrance to normal gravity near the tray.
            if (body.Position.Y < 2.15f && body.GravityScale < 1.0f)
            {
                body.GravityScale = 1.0f;
                body.LinearDamp = _mode == 1 ? 2.9f : 1.45f;
                body.AngularDamp = _mode == 1 ? 3.6f : 2.45f;
            }
            still &= body.LinearVelocity.LengthSquared() <= 0.09f * 0.09f &&
                body.AngularVelocity.LengthSquared() <= 0.24f * 0.24f;
        }

        _rollTime += step;
        _stillTime = still ? _stillTime + step : 0;
        if (_stillTime < SettleTime && _rollTime < RollTimeLimit)
            return;

        // Each die stays dynamic while the batch can still knock it out of place.
        foreach (DieRoll roll in _batch)
            roll.Body.Freeze = true;
        SetPhysicsProcess(false);
        SettleBatch(0);
    }

    private void LaunchBatch()
    {
        int count = _mode == 1 ? 1 : _mode;
        for (int i = 0; i < count; i++)
            _batch.Add(DropDie(_nextSlot++, grouped: _mode > 1));
        _rollTime = 0;
        _stillTime = 0;
    }

    private DieRoll DropDie(int slot, bool grouped)
    {
        int kind = Campaign ? System.Array.IndexOf(Sides, _campaignSides[slot]) : slot;
        int sides = Sides[kind];
        var die = _diceScenes[kind].Instantiate<RigidBody3D>();
        // Keep five large dice inside the same tray. The shared demo hull stays unchanged.
        if (Campaign && _mode == 5 && sides is 8 or 20)
        {
            float scale = sides == 20 ? 0.74f : 0.86f;
            die.GetNode<MeshInstance3D>("Model").Scale *= scale;
            var collision = die.GetNode<CollisionShape3D>("Hull");
            var points = ((ConvexPolygonShape3D)collision.Shape).Points;
            collision.Shape = new ConvexPolygonShape3D { Points = points.Select(p => p * scale).ToArray() };
        }
        Vector2 start = RollCount == 1 ? Vector2.Zero : grouped ? GroupStarts[_mode - 2][slot] :
            new Vector2(Mathf.Lerp(-3.62f, 3.62f, slot / (RollCount - 1f)), -0.24f);
        Vector2 drift = new(_random.RandfRange(-0.18f, 0.18f), _random.RandfRange(-0.18f, 0.18f));
        // Converging paths meet above the middle of the tray without overlapping at spawn.
        Vector2 velocity = grouped ? -start * 1.18f + drift : drift;
        die.CanSleep = false;
        die.GravityScale = 0.42f;
        die.Position = new Vector3(start.X, 11.2f, start.Y);
        die.Quaternion = RandomOrientation();
        die.LinearVelocity = new Vector3(velocity.X, -DropSpeed, velocity.Y);
        die.AngularVelocity = new Vector3(
            _random.RandfRange(4.6f, 7.4f) * (_random.Randf() < 0.5f ? -1 : 1),
            _random.RandfRange(-5.6f, 5.6f),
            _random.RandfRange(-2.7f, 2.7f));
        _dice.AddChild(die);

        Node faces = die.GetNode("Faces");
        var normals = new Vector3[sides];
        for (int i = 0; i < sides; i++)
            normals[i] = faces.GetNode<Marker3D>($"Face{i + 1}").Position;
        var hull = (ConvexPolygonShape3D)die.GetNode<CollisionShape3D>("Hull").Shape;
        return new DieRoll(slot, die, hull, hull.Points, normals);
    }

    private void RepeatDie(int index)
    {
        DieRoll roll = _batch[index];
        _dice.RemoveChild(roll.Body);
        roll.Body.QueueFree();
        _batch[index] = DropDie(roll.Slot, grouped: false);
        _rollTime = 0;
        _stillTime = 0;
        SetPhysicsProcess(true);
    }

    private Quaternion RandomOrientation()
    {
        float fraction = _random.Randf();
        float firstAngle = _random.Randf() * Mathf.Tau;
        float secondAngle = _random.Randf() * Mathf.Tau;
        float firstRadius = Mathf.Sqrt(1 - fraction);
        float secondRadius = Mathf.Sqrt(fraction);
        return new Quaternion(firstRadius * Mathf.Sin(firstAngle), firstRadius * Mathf.Cos(firstAngle),
            secondRadius * Mathf.Sin(secondAngle), secondRadius * Mathf.Cos(secondAngle));
    }

    private static bool IsOnTray(DieRoll roll)
    {
        RigidBody3D die = roll.Body;
        if (Mathf.Abs(die.Position.X) > 5.05f || Mathf.Abs(die.Position.Z) > 2.24f)
            return false;

        return Mathf.Abs(die.Position.Y - RestHeight(roll, die.Basis)) <= 0.095f;
    }

    private static (int Value, Vector3 Normal) ClosestFace(DieRoll roll, Vector3 direction)
    {
        int value = 0;
        Vector3 closest = Vector3.Zero;
        float alignment = -1.0f;
        for (int i = 0; i < roll.Faces.Length; i++)
        {
            Vector3 faceNormal = (roll.Body.Basis * roll.Faces[i]).Normalized();
            float dot = faceNormal.Dot(direction);
            if (dot > alignment)
            {
                alignment = dot;
                closest = faceNormal;
                value = i + 1;
            }
        }
        return (value, closest);
    }

    private static float RestHeight(DieRoll roll, Basis basis)
    {
        float height = float.NegativeInfinity;
        foreach (Vector3 corner in roll.Corners)
            height = Mathf.Max(height, -(basis * corner).Y);
        return height;
    }

    private void SettleBatch(int first)
    {
        for (int i = first; i < _batch.Count; i++)
        {
            DieRoll roll = _batch[i];
            var (_, normal) = ClosestFace(roll, roll.RestDirection);
            if (normal.Dot(roll.RestDirection) >= 0.985f && IsOnTray(roll))
                continue;

            // Correct one pose at a time so the next die checks against its final position.
            FinishOnFace(i, roll, normal);
            return;
        }
        RecordBatch();
    }

    private void FinishOnFace(int index, DieRoll roll, Vector3 normal)
    {
        // Finish the rock onto the closest face if a die balances on an edge or leans on the rim.
        RigidBody3D die = roll.Body;
        Transform3D start = die.Transform;
        Quaternion from = start.Basis.GetRotationQuaternion();
        Quaternion to = new Quaternion(normal, roll.RestDirection) * from;
        var destination = ClearRestPosition(roll, new Basis(to));
        if (destination == null)
        {
            RepeatDie(index);
            return;
        }

        Vector3 end = destination.Value;
        _motion = CreateTween().SetProcessMode(Tween.TweenProcessMode.Physics);
        _motion.TweenMethod(Callable.From<float>(weight =>
        {
            Basis basis = new(from.Slerp(to, weight));
            Vector3 position = start.Origin.Lerp(end, weight);
            position.Y = Mathf.Max(position.Y, RestHeight(roll, basis));
            die.Transform = new Transform3D(basis, position);
        }), 0.0f, 1.0f, 0.23)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _motion.TweenCallback(Callable.From(() => SettleBatch(index + 1)));
    }

    private static Vector3? ClearRestPosition(DieRoll roll, Basis basis)
    {
        const int diceLayer = 2;
        RigidBody3D die = roll.Body;
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = roll.Hull,
            CollisionMask = diceLayer,
            Exclude = [die.GetRid()]
        };
        PhysicsDirectSpaceState3D space = die.GetWorld3D().DirectSpaceState;
        float height = RestHeight(roll, basis);
        Vector3 original = die.Position;
        Vector3 nearby = new(Mathf.Clamp(original.X, -3.9f, 3.9f), height, Mathf.Clamp(original.Z, -1.0f, 1.0f));
        query.Transform = new Transform3D(basis, nearby);
        if (space.IntersectShape(query, 1).Count == 0)
            return nearby;

        Vector3? nearest = null;
        float distance = float.PositiveInfinity;
        for (int x = -4; x <= 4; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                Vector3 position = new(x * 0.95f, height, z * 0.95f);
                float squared = position.DistanceSquaredTo(nearby);
                if (squared >= distance)
                    continue;
                query.Transform = new Transform3D(basis, position);
                if (space.IntersectShape(query, 1).Count == 0)
                {
                    nearest = position;
                    distance = squared;
                }
            }
        }
        return nearest;
    }

    private void RecordBatch()
    {
        // The sum reads left to right even when dice cross during their fall.
        if (Campaign) _batch.Sort((a, b) => a.Body.Position.X.CompareTo(b.Body.Position.X));
        var results = new (int Sides, int Value)[_batch.Count];
        for (int i = 0; i < _batch.Count; i++)
        {
            DieRoll roll = _batch[i];
            // In the orthographic view, the D4 is read from its most visible marked face.
            Vector3 direction = roll.SideCount == 4 ? _camera.GlobalBasis.Z : Vector3.Up;
            int value = ClosestFace(roll, direction).Value;
            if (!Campaign) _values[roll.Slot].Text = value.ToString(CultureInfo.InvariantCulture);
            results[i] = (roll.SideCount, value);
        }
        _batch.Clear();
        _wait = 0.28f;

        bool finished = _nextSlot == RollCount;
        SetPhysicsProcess(!finished);
        if (Campaign) PayoutFaces = results.Select(result => result.Value).ToArray();
        else _replay.Disabled = !finished;
        foreach (var (sides, value) in results)
            EmitSignal(SignalName.DieSettled, sides, value);
        if (finished)
            EmitSignal(SignalName.RollFinished);
    }
}
