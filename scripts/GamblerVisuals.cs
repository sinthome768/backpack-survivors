using Godot;
using System;
using System.Collections.Generic;

internal sealed class GamblerVisuals
{
    private sealed record EffectVisual(Node2D Node, GamblerEffect Kind, double Expires, Enemy? Follows);
    private readonly List<EffectVisual> _visuals = new();
    internal readonly Dictionary<GamblerEffect, PackedScene> Scenes = new();
    private readonly Dictionary<GamblerEffect, PackedScene> _flightScenes = new();
    private readonly PackedScene _secondary = GD.Load<PackedScene>("res://scenes/effects/gambler/flight/secondary.tscn");
    internal static readonly GamblerEffect[][] FlightLayers =
    {
        new[] { GamblerEffect.Execution, GamblerEffect.Piercing, GamblerEffect.Impact },
        new[] { GamblerEffect.GhostFlame, GamblerEffect.Shield },
        new[] { GamblerEffect.Gather, GamblerEffect.Interrupt },
        new[] { GamblerEffect.Mark, GamblerEffect.Bounty }
    };
    private readonly Node2D _floorEffects, _worldEffects;
    private readonly Vector2 _basePosition;

    internal GamblerVisuals(Node2D floor, Node2D world, Vector2 basePosition)
    {
        _floorEffects = floor;
        _worldEffects = world;
        _basePosition = basePosition;
        foreach (var effect in Enum.GetValues<GamblerEffect>())
        {
            var name = GamblerEffects.Rule(effect).ResourceName;
            _flightScenes[effect] = GD.Load<PackedScene>($"res://scenes/effects/gambler/flight/{name}.tscn");
            Scenes[effect] = GD.Load<PackedScene>($"res://scenes/effects/gambler/{name}.tscn");
        }
    }

    internal void Clear()
    {
        for (int i = _visuals.Count - 1; i >= 0; i--) RemoveVisual(i);
    }

    internal void AddFlightEffects(Node2D projectile, GamblerShot shot)
    {
        // Keep the outline legible. One layer per role, with Quick Reload on the weapon only.
        bool layered = false;
        foreach (var layer in FlightLayers)
        {
            foreach (var effect in layer)
            {
                if (!shot.Has(effect)) continue;
                if (layered && effect == GamblerEffect.Bounty)
                {
                    var gold = _secondary.Instantiate<CpuParticles2D>();
                    gold.Color = new Color("#ceb069");
                    gold.Position = new Vector2(-7, 6);
                    projectile.AddChild(gold);
                }
                else
                {
                    var part = _flightScenes[effect].Instantiate<Node2D>();
                    if (layered && effect == GamblerEffect.Mark) part.Position = new Vector2(0, -3);
                    if (layered && effect is GamblerEffect.Gather or GamblerEffect.Interrupt)
                        part.Position = new Vector2(-8, 0);
                    // Put the flame or shell behind the tip and preserve the original projectile core.
                    projectile.AddChild(part);
                    if (effect is GamblerEffect.GhostFlame or GamblerEffect.Shield)
                        projectile.MoveChild(part, 0);
                }
                layered = true;
                break;
            }
        }
    }

    internal void Play(GamblerCue cue, GamblerEffects effects)
    {
        var (effect, position, direction, follow, scale, _) = cue;
        if (!Scenes.TryGetValue(effect, out var resource)) return;
        if (effect == GamblerEffect.Mark && follow != null)
            for (int i = _visuals.Count - 1; i >= 0; i--)
                if (_visuals[i].Kind == effect && _visuals[i].Follows == follow) RemoveVisual(i);
        var node = resource.Instantiate<Node2D>();
        node.Scale = Vector2.One * scale;
        (effect == GamblerEffect.GhostFlame ? _floorEffects : _worldEffects).AddChild(node);
        node.Position = effect == GamblerEffect.Shield ? _basePosition : follow?.Position ?? position;
        if (effect is GamblerEffect.Impact or GamblerEffect.Piercing)
            node.Rotation = direction.Angle();
        if (effect is GamblerEffect.GhostFlame or GamblerEffect.Mark)
            _visuals.Add(new EffectVisual(node, effect, effects.Time + 2, follow));
        else
            node.GetNode<AnimatedSprite2D>("Sprite").AnimationFinished += node.QueueFree;
    }

    internal void Update(GamblerEffects effects)
    {
        for (int i = _visuals.Count - 1; i >= 0; i--)
        {
            var visual = _visuals[i];
            if (effects.Time >= visual.Expires || (visual.Follows is { } target &&
                    (!GodotObject.IsInstanceValid(target) || !effects.HasMark(target))))
                RemoveVisual(i);
            else if (visual.Follows is { } follows)
                visual.Node.Position = follows.Position;
        }
    }

    private void RemoveVisual(int index)
    {
        _visuals[index].Node.QueueFree();
        _visuals.RemoveAt(index);
    }

}
