using System.Collections.Generic;
using Godot;

public partial class BalanceReadout : HBoxContainer
{
    [Export] public string Caption { get; set; } = "";
    [Export] public PackedScene DigitScene { get; set; } = null!;
    private readonly List<(Control Slot, Label Current, Label Next)> _digits = new();
    private HBoxContainer _strip = null!;
    private Label _delta = null!;
    private Tween? _motion;
    private int _balance;
    private double _shown;

    public override void _Ready()
    {
        GetNode<Label>("Caption").Text = Caption;
        _strip = GetNode<HBoxContainer>("Digits");
        _delta = GetNode<Label>("DeltaSlot/Delta");
        Render(0, 0);
    }

    internal void SetBalance(int amount, bool animate)
    {
        if (amount == _balance) return;
        int difference = amount - _balance;
        _balance = amount;
        _motion?.Kill();

        if (!animate)
        {
            _delta.Hide();
            Render(amount, 0);
            return;
        }

        _delta.Text = difference > 0 ? $"+{difference}" : difference.ToString();
        _delta.Modulate = difference > 0 ? new Color("#a6e18e") : new Color("#ff8783");
        _delta.Position = new Vector2(0, 5);
        _delta.Show();

        double from = _shown;
        int direction = System.Math.Sign(amount - from);
        double duration = System.Math.Clamp(System.Math.Abs(amount - from) * 0.075, 0.22, 0.65);
        _motion = CreateTween();
        _motion.TweenProperty(_delta, "position:y", 0f, 0.13).SetEase(Tween.EaseType.Out);
        _motion.TweenMethod(Callable.From<double>(value => Render(value, direction)), from, (double)amount, duration);
        _motion.TweenInterval(0.12);
        _motion.TweenProperty(_delta, "modulate:a", 0f, 0.18);
        _motion.TweenCallback(Callable.From(_delta.Hide));
    }

    private void Render(double value, int direction)
    {
        _shown = value;
        int current = direction < 0 ? (int)System.Math.Ceiling(value) : (int)System.Math.Floor(value);
        float travel = (float)System.Math.Abs(value - current);
        string before = current.ToString();
        string after = travel > 0 ? (current + direction).ToString() : before;
        int width = System.Math.Max(before.Length, after.Length);
        before = before.PadLeft(width);
        after = after.PadLeft(width);

        while (_digits.Count < width)
        {
            var slot = DigitScene.Instantiate<Control>();
            _strip.AddChild(slot);
            _digits.Add((slot, slot.GetNode<Label>("Current"), slot.GetNode<Label>("Next")));
        }
        for (int i = 0; i < _digits.Count; i++)
        {
            var (slot, outgoing, incoming) = _digits[i];
            slot.Visible = i < width;
            if (!slot.Visible) continue;
            outgoing.Text = before[i].ToString();
            bool moving = before[i] != after[i];
            incoming.Visible = moving;
            float height = slot.CustomMinimumSize.Y;
            outgoing.Position = new Vector2(0, moving ? -direction * travel * height : 0);
            if (!moving) continue;
            incoming.Text = after[i].ToString();
            incoming.Position = new Vector2(0, direction * (1 - travel) * height);
        }
    }
}
