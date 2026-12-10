using System;
using System.Linq;
using Godot;

public partial class Main
{
    // Can be negative when a revival consumes some of the level-based Luck.
    private int _runLuck;
    private double _revivalGrace;
    private Random _luckRoll = new();

    private void RollKillLuck()
    {
        foreach (var item in _backpack.Items)
            if (item.Module.DeviceScene == "HuntersTag" && _luckRoll.Next(100) == 0)
                _runLuck++;
    }

    private int ApplyRevival(int face)
    {
        if (face == 20 || (face != 1 && face > Luck)) return 0;
        _health = face == 1 ? MaxHealth : (MaxHealth + 1) / 2;
        _revivalGrace = 2;
        if (face == 1) return 0;

        int loss = (Luck + 1) / 2;
        var clovers = _backpack.Items.Where(i => i.Module.DeviceScene == "Clover").Take(loss).ToArray();
        foreach (var clover in clovers)
        {
            _backpack.Remove(clover);
            if (_devices.Remove(clover, out var device)) _formation.RemoveDevice(clover, device);
        }
        _runLuck -= loss - clovers.Length;
        return clovers.Length;
    }

    private async void RollLastChance()
    {
        _phase = Phase.LastChance;
        SelectBattlePreview(null);
        var battle = GetNode<Control>("Battle");
        battle.ProcessMode = ProcessModeEnum.Disabled;
        int before = Luck;
        var tray = GetNode<DiceDemo>("LastChance");
        var verdict = tray.GetNode<Label>("Verdict");
        var consequence = tray.GetNode<Label>("Consequence");
        tray.GetNode<Label>("Heading/Luck").Text = before.ToString();
        verdict.Text = UiText.Format("D20  ≤  {0}", Math.Clamp(before, 1, 19));
        consequence.Text = UiText.Translate("1 always saves you. 20 always ends the run.");
        ShowScreen("LastChance");
        await ToSignal(tray, DiceDemo.SignalName.RollFinished);
        int face = tray.PayoutFaces.Single();
        int destroyed = ApplyRevival(face);
        verdict.Text = UiText.Format("D20  ·  {0}    {1}", face,
            UiText.Translate(face == 1 ? "Full recovery" : _health > 0 ? "Revived" : "Defeated"));
        consequence.Text = _health == 0 ? "" : face == 1 ? UiText.Translate("Full HP. Luck preserved.") :
            destroyed == 0 ? UiText.Format("Luck {0} → {1}", before, Luck) :
            UiText.Format("Luck {0} → {1}    Clovers lost: {2}", before, Luck, destroyed);
        await ToSignal(GetTree().CreateTimer(1.65), SceneTreeTimer.SignalName.Timeout);
        battle.ProcessMode = ProcessModeEnum.Inherit;
        if (_health == 0)
        {
            FinishWave(false);
            return;
        }
        RefreshSlots(_battleSlots, EquippedBoostLinks());
        RefreshExperience();
        RefreshHeader();
        ShowScreen("Battle");
        _phase = Phase.Fighting;
    }
}
