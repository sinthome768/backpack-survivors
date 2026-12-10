using Godot;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    private int SoulsPerPoint => _research.Has(Tech.SoulGathering) ? 22 : 25;
    private readonly List<Marker2D> _collectors = new();
    private readonly Dictionary<Node2D, Marker2D> _soulFlights = new();
    private PackedScene? _soulOrbScene;
    private int _souls, _waveSoulResearch;

    private void ReleaseSoul(Vector2 origin)
    {
        if (_collectors.Count == 0) return;
        var intake = _collectors.MinBy(marker => marker.GlobalPosition.DistanceSquaredTo(origin))!;
        _soulOrbScene ??= GD.Load<PackedScene>("res://scenes/SoulOrb.tscn");
        var orb = _soulOrbScene.Instantiate<SoulOrb>();
        _actors.AddChild(orb);
        _soulFlights.Add(orb, intake);
        double duration = Mathf.Clamp(origin.DistanceTo(intake.GlobalPosition) / 560f, 0.26f, 0.68f);
        orb.Fly(_actors.ToLocal(origin + Vector2.Up * 4), _actors.ToLocal(intake.GlobalPosition),
            duration, () => CollectSoul(orb));
    }

    private bool RedeemSouls()
    {
        if (_souls < SoulsPerPoint) return false;
        _souls -= SoulsPerPoint;
        _research.Add(1);
        return true;
    }

    private void CollectSoul(Node2D orb)
    {
        if (!_soulFlights.Remove(orb, out var intake)) return;
        var motion = intake.GetParent().GetNode<AnimationPlayer>("AnimationPlayer");
        motion.Play("absorb");
        motion.Seek(0, update: true);
        _souls++;
        if (!RedeemSouls()) return;
        _waveSoulResearch++;
        if (_settings.ResourceNumbers)
            FloatText(intake.GlobalPosition + Vector2.Up * 12, UiText.Format("+{0} RP", 1), ScienceTextColor);
    }
}
