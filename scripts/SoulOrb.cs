using Godot;
using System;
using System.Collections.Generic;

public partial class SoulOrb : Node2D
{
    private const float Rise = 19f;
    private const float Pixel = 2f;
    private static readonly Color Pale = new("#dce7c8"), Moss = new("#97bd89"), Shade = new("#67876a");
    private readonly record struct Mote(Vector2 Origin, Vector2 Velocity, float Born, float Lifetime, int Size);
    private readonly List<Mote> _motes = new(64);
    private readonly RandomNumberGenerator _visualRandom = new();
    private float _age;
    private bool _arrived;

    internal Vector2 OldestParticlePosition => _motes.Count > 0 ? _motes[0].Origin : Position;

    internal void Fly(Vector2 start, Vector2 target, double duration, Action onArrival)
    {
        var crest = start + Vector2.Up * Rise;
        var direction = crest.DirectionTo(target);
        float length = Rise + crest.DistanceTo(target);
        var light = GetNode<Sprite2D>("Light");
        float nextEmission = 0;

        Vector2 PointAt(float distance) => distance <= Rise
            ? start + Vector2.Up * distance
            : crest.MoveToward(target, distance - Rise);

        void Move(float distance)
        {
            // Emit along the route so even a fast or low-frame-rate flight leaves separate clusters.
            while (nextEmission <= distance)
            {
                var origin = PointAt(nextEmission);
                var side = nextEmission <= Rise ? Vector2.Right : direction.Orthogonal();
                EmitMote(origin, side, false);
                if (_visualRandom.Randf() < 0.55f) EmitMote(origin, side, true);
                nextEmission += _visualRandom.RandfRange(6, 10);
            }
            Position = PointAt(distance);
            QueueRedraw();
        }

        Position = start;
        var flight = CreateTween();
        var move = Callable.From<float>(Move);
        flight.TweenMethod(move, 0f, Rise, 0.19).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        flight.TweenMethod(move, Rise, length, duration).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        flight.TweenCallback(Callable.From(() =>
        {
            light.Hide();
            _arrived = true;
            onArrival();
        }));
    }

    private void EmitMote(Vector2 origin, Vector2 side, bool spark)
    {
        float offset = spark ? _visualRandom.RandfRange(4, 9) : _visualRandom.RandfRange(0, 2);
        if (_visualRandom.Randf() < 0.5f) offset = -offset;
        var drift = side * offset * 1.4f + Vector2.Up * _visualRandom.RandfRange(2, 8);
        int size = spark ? 2 : _visualRandom.RandiRange(2, 3) * 2;
        _motes.Add(new Mote(origin + side * offset, drift, _age, _visualRandom.RandfRange(0.64f, 0.92f), size));
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        for (int i = _motes.Count - 1; i >= 0; i--)
            if (_age - _motes[i].Born >= _motes[i].Lifetime) _motes.RemoveAt(i);
        if (_arrived && _motes.Count == 0) QueueFree();
        else QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var mote in _motes)
        {
            float elapsed = _age - mote.Born;
            float phase = elapsed / mote.Lifetime;
            int size = phase < 0.35f ? mote.Size : phase < 0.66f ? Math.Min(4, mote.Size) : 2;
            var ink = phase < 0.23f && mote.Size > 2 ? Pale : phase < 0.68f ? Moss : Shade;
            var center = mote.Origin + mote.Velocity * (Mathf.Floor(elapsed * 16) / 16f);
            var corner = ((center - Vector2.One * size / 2f) / Pixel).Round() * Pixel;
            DrawRect(new Rect2(corner - Position, new Vector2(size, size)), ink);
        }
    }
}
