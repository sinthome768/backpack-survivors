using Godot;
using System.Linq;

internal static partial class GamblerKit
{
    internal static int LuckAt(int level) => 2 + (level - 1) / 3;

    internal static readonly Module StartingCoil = Module.Catalog.Single(m => m.DeviceScene == "AmplifierCoil");
    internal static readonly Module Cards = new("Card Shooter", "C", "Throws a card every {0:0.##}s.", new Color("#dc7386"),
        14, "CardShooter", ModuleCategory.Weapon, BaseDamage: 4, BaseInterval: 0.25f, Range: 240,
        Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/card-shooter.svg"), Footprint: "##", FiresPulseBolt: true);
    internal static readonly Module Revolver = new("Dice Revolver", "D", "Roll D6 for ammo. Targets highest HP.", new Color("#ecad65"),
        18, "DiceRevolver", ModuleCategory.Weapon, BaseDamage: 28, BaseInterval: 0.55f, Range: 285,
        Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/dice-revolver.svg"), Footprint: "##/.#",
        FiresPulseBolt: true, Tier: Rarity.Uncommon);
}

public partial class Main
{
    private int Luck => _gambler ? GamblerKit.LuckAt(_level) + _runLuck + EquippedCount("Clover") : 0;

    private void ShowLuck(string path, int luck)
    {
        var readout = GetNode<Control>(path);
        readout.Visible = _gambler;
        if (_gambler) readout.GetNode<Label>("Value").Text = luck.ToString();
    }

    private Enemy? HighestHealthEnemy(Vector2 pivot, float range)
    {
        Enemy? target = null;
        foreach (var enemy in _enemies)
            if (enemy.IsTargetable && pivot.DistanceSquaredTo(enemy.Position) <= range * range &&
                (target == null || enemy.CurrentHealth > target.CurrentHealth))
                target = enemy;
        return target;
    }

    private static void RefreshCylinder(Weapon weapon)
    {
        var cylinder = weapon.Cylinder!;
        var die = weapon.Device.GetNode<Sprite2D>("Die");
        die.Visible = cylinder.IsLoading;
        die.Frame = cylinder.Dice - 1;
        var rounds = weapon.Device.GetNode<Node2D>("Rounds");
        rounds.Visible = !cylinder.IsLoading;
        for (int i = 0; i < rounds.GetChildCount(); i++)
            rounds.GetChild<CanvasItem>(i).Visible = i < cylinder.Rounds;
    }

    private void Reload(Weapon weapon)
    {
        weapon.Cylinder!.BeginLoad(_reloadRandom);
        RefreshCylinder(weapon);
    }

    private readonly System.Random _reloadRandom = new();

    private void FireRevolver(Weapon weapon, Enemy target, Vector2 muzzle, Vector2 direction, decimal damage)
    {
        var shot = RollShot(weapon, damage);
        if (weapon.Cylinder!.Fire(shot.Has(GamblerEffect.QuickReload)))
            OnGamblerCue(new GamblerCue(GamblerEffect.QuickReload, _actors.ToLocal(weapon.Device.GlobalPosition), direction));
        if (weapon.Cylinder.Rounds == 0) Reload(weapon);
        else RefreshCylinder(weapon);
        DrawBeam([muzzle, target.Position], new Color("#ffce8a"), 2, 0);
        ImpactOn(target, target.Position, direction.Angle());
        ShowRevolverTrace(shot, muzzle, target.Position);
        _gamblerEffects!.Hit(shot, target, target.Position, direction);
        _pulseFire.Play();
    }
}
