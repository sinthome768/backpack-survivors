using System.Collections.Generic;
using Godot;

public partial class Main
{
    [Export] public PackedScene FloatingTextScene { get; set; } = null!;
    private static readonly Color DamageTextColor = new("#ffd08a");
    private static readonly Color GoldTextColor = new("#a6e18e");
    private static readonly Color ScienceTextColor = new("#99dfff");
    private Node2D _floatingText = null!;
    private AnimationPlayer _waveFinishMotion = null!;
    private int _nextHitOffset;

    private Label FloatText(Vector2 worldPosition, string text, Color color)
    {
        var popup = FloatingTextScene.Instantiate<Node2D>();
        _floatingText.AddChild(popup);
        popup.Position = _floatingText.ToLocal(worldPosition).Round();
        var label = popup.GetNode<Label>("Text");
        label.Text = text;
        label.SelfModulate = color;
        var motion = popup.GetNode<AnimationPlayer>("Motion");
        motion.AnimationFinished += _ => popup.QueueFree();
        motion.Play("rise");
        return label;
    }

    private void ShowDamage(Enemy enemy, int loss)
    {
        if (!_settings.DamageNumbers) return;
        int offset = (_nextHitOffset++ % 3 - 1) * 18;
        FloatText(enemy.GlobalPosition + new Vector2(offset, -enemy.HitRadius - 8), loss.ToString(), DamageTextColor);
    }

    private void ShowKillExperience(Enemy enemy, int experience)
    {
        if (_settings.ResourceNumbers)
            FloatText(enemy.GlobalPosition + new Vector2(0, 10), UiText.Format("+{0} XP", experience), ScienceTextColor);
    }

    private void TickMining(double delta)
    {
        const int interval = 20;
        List<Rect2>? positions = null;
        foreach (var (item, device) in _devices)
        {
            if (item.Module.Income == 0 || (_gardener && _time <= 0)) continue;
            item.MiningSeconds += delta;
            int cycles = (int)((item.MiningSeconds + 1e-9) / interval);
            if (cycles == 0) continue;
            item.MiningSeconds = System.Math.Max(0, item.MiningSeconds - cycles * interval);
            int ore = cycles * DeviceIncome(item);
            _gold += ore;
            _waveMinedOre += ore;
            if (_settings.ResourceNumbers)
                ShowIncome(device.GlobalPosition, $"+{ore}{UiText.Ore}", GoldTextColor, positions ??= new());
        }
    }

    private bool ShowScienceIncome()
    {
        if (!_settings.ResourceNumbers) return false;
        var positions = new List<Rect2>();
        foreach (var (item, device) in _devices)
        {
            int science = item.Module.Science;
            if (science > 0)
                ShowIncome(device.GlobalPosition, UiText.Format("+{0} RP", science), ScienceTextColor, positions);
        }
        return positions.Count > 0;
    }

    private void ShowIncome(Vector2 origin, string text, Color color, List<Rect2> positions)
    {
        var label = FloatText(origin + new Vector2(0, -22), text, color);
        var popup = label.GetParent<Node2D>();
        float width = label.GetMinimumSize().X + 6;
        var bounds = new Rect2(popup.Position - new Vector2(width / 2, 12), new Vector2(width, 24));
        while (positions.Exists(other => other.Intersects(bounds)))
        {
            popup.Position -= new Vector2(0, 24);
            bounds.Position -= new Vector2(0, 24);
        }
        positions.Add(bounds);
    }
}
