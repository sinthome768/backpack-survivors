using System;
using System.Linq;
using Godot;

public partial class Main
{
    private GamblerEffects? _gamblerEffects;
    private GamblerVisuals? _gamblerArt;
    private Random _procRandom = new();
    private int TotalShield => _shield + (_gamblerEffects?.Shield ?? 0);
    private int WaveBounty => _gamblerEffects?.BountyOre ?? 0;

    private void StartGamblerCombat()
    {
        _gamblerArt ??= new GamblerVisuals(_actors.GetNode<Node2D>("../FloorEffects"), _actors, SpawnCenter);
        _gamblerEffects = new GamblerEffects(_enemies);
        _gamblerEffects.Played += OnGamblerCue;
    }

    private void OnGamblerCue(GamblerCue cue)
    {
        if (cue.Effect == GamblerEffect.Bounty)
        {
            _gold++;
            if (_settings.ResourceNumbers)
                FloatText(_actors.ToGlobal(cue.Position) + Vector2.Up * 36, $"+1{UiText.Ore}", GoldTextColor);
        }
        _gamblerArt!.Play(cue, _gamblerEffects!);
    }

    private static GamblerModule[] EffectLinks(PlacedModule item, BoostLink[] links) =>
        links.Where(link => link.Weapon == item && link.Booster.Module.Effect.HasValue)
            .Select(link => new GamblerModule(link.Booster.Module.Effect!.Value, link.Booster.Origin)).ToArray();

    private GamblerShot RollShot(Weapon weapon, decimal damage) =>
        GamblerEffects.Roll(weapon.Cylinder != null, damage, weapon.Links, Luck, _procRandom,
            _research.Has(Tech.FortunesFavor), weapon.Device.GetInstanceId());

    private string EffectHint(GamblerEffect effect)
    {
        var rule = GamblerEffects.Rule(effect);
        double rate = rule.TriggerChance(Luck, _research.Has(Tech.FortunesFavor));
        return UiText.Format(rule.RevolverOnly ? "Adjacent Dice Revolver · {0:0.#%} per shot"
            : "Adjacent Card Shooter or Dice Revolver · {0:0.#%} per shot", rate);
    }

    // Revolver damage remains instant. The brief tracer carries the same visual layers as a card.
    private void ShowRevolverTrace(GamblerShot shot, Vector2 muzzle, Vector2 target)
    {
        if (!shot.Triggered.Any(link => link.Effect != GamblerEffect.QuickReload)) return;
        var trace = (Node2D)_actors.GetNode<Node2D>("../RoundProjectile").Duplicate();
        trace.Position = muzzle;
        trace.Rotation = muzzle.DirectionTo(target).Angle();
        _gamblerArt!.AddFlightEffects(trace, shot);
        _actors.AddChild(trace);
        trace.Show();
        var motion = trace.CreateTween();
        motion.TweenProperty(trace, "position", target, 0.09);
        motion.TweenCallback(Callable.From(trace.QueueFree));
    }
}
