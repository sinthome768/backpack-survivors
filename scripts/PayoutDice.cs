using Godot;
using System.Linq;

public partial class PayoutDice : Control
{
    [Signal] public delegate void SettledEventHandler();
    internal DiceDemo Ore { get; private set; } = null!;
    internal DiceDemo Science { get; private set; } = null!;

    public override void _Ready()
    {
        Ore = GetNode<DiceDemo>("Left/Tray");
        Science = GetNode<DiceDemo>("Right/Tray");
        Ore.RollFinished += () => ShowResult("Left", Ore);
        Science.RollFinished += () => ShowResult("Right", Science);
    }

    internal void StartRoll(DiceTrack ore, DiceTrack research)
    {
        GetNode<Label>("Left/Heading").Text = $"{UiText.Ore}  {ore.Composition}";
        GetNode<Label>("Right/Heading").Text = $"{UiText.Research}  {research.Composition}";
        GetNode<Label>("Left/Result").Text = "";
        GetNode<Label>("Right/Result").Text = "";
        Ore.RollCampaign(ore.Sides);
        Science.RollCampaign(research.Sides);
    }

    private void ShowResult(string side, DiceDemo tray)
    {
        var faces = tray.PayoutFaces;
        GetNode<Label>($"{side}/Result").Text = $"{string.Join(" + ", faces)}  =  {faces.Sum()}";
        if (Ore.PayoutFaces.Length > 0 && Science.PayoutFaces.Length > 0)
            EmitSignal(SignalName.Settled);
    }
}
