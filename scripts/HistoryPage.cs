using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class HistoryPage : Control
{
    [Export] public PackedScene WaveRow { get; set; } = null!;
    private ItemList _list = null!;
    private VBoxContainer _rows = null!;
    private List<RunHistory> _runs = new();

    public override void _Ready()
    {
        _list = GetNode<ItemList>("Runs");
        _rows = GetNode<VBoxContainer>("Scroll/Waves");
        _list.ItemSelected += index => SelectRun((int)index);
        GetNode<Button>("Folder").Pressed += () => OS.ShellOpen(RunHistory.Folder);
    }

    internal void Reload()
    {
        _runs = RunHistory.LoadAll();
        _list.Clear();
        foreach (var run in _runs)
        {
            string result = UiText.Translate(run.Result switch
            {
                "evacuated" => "Evacuated", "failed" => "Failed", _ => "Unfinished"
            });
            int n = Balance.EndlessNumber(run.Waves.Count - 1);
            string entry = n > 0
                ? UiText.Format("{0:yyyy-MM-dd HH:mm}   {1} · Endless {2}", run.StartedAt.LocalDateTime, result, n)
                : UiText.Format("{0:yyyy-MM-dd HH:mm}   {1} · W{2}", run.StartedAt.LocalDateTime, result, run.Waves.Count);
            _list.AddItem(entry);
        }
        bool hasRuns = _runs.Count > 0;
        GetNode<Label>("Empty").Visible = !hasRuns;
        GetNode<Button>("Folder").Disabled = !System.IO.Directory.Exists(RunHistory.Folder);
        if (hasRuns) _list.Select(0);
        SelectRun(hasRuns ? 0 : -1);
    }

    private void SelectRun(int index)
    {
        foreach (var row in _rows.GetChildren())
        {
            _rows.RemoveChild(row);
            row.QueueFree();
        }
        GetNode<ScrollContainer>("Scroll").ScrollVertical = 0;
        if (index < 0) return;
        foreach (var wave in _runs[index].Waves)
        {
            var row = WaveRow.Instantiate<VBoxContainer>();
            _rows.AddChild(row);
            string status = UiText.Translate(wave.Result switch
            {
                "cleared" => "Cleared", "failed" => "Failed", _ => "Unfinished"
            });
            int n = Balance.EndlessNumber(wave.Number - 1);
            row.GetNode<Label>("Wave").Text = n > 0 ? UiText.Format("Endless {0}   ·   {1}", n, status)
                : UiText.Format("Wave {0}   ·   {1}", wave.Number, status);
            string bounty = wave.BountyOre > 0 ? UiText.Format(" + {0} bounty", wave.BountyOre) : "";
            row.GetNode<Label>("Income").Text = wave.Dice is { } dice
                ? UiText.Format("Ore +{0}  ({1})     RP +{2}     XP +{3}     Kills {4}", wave.OreEarned,
                    string.Join(" + ", dice) + bounty, wave.ResearchDice is { } researchDice
                        ? $"{wave.ResearchEarned}  ({string.Join(" + ", researchDice)})" : wave.ResearchEarned.ToString(),
                    wave.ExperienceEarned, wave.Kills)
                : wave.BountyOre > 0
                ? UiText.Format("Bounty +{0} [ore]     XP +{1}     Kills {2}", wave.BountyOre, wave.ExperienceEarned, wave.Kills)
                : UiText.Format(
                    "Ore +{0}  (base {1} + devices {2})     RP +{3}     XP +{4}     Kills {5}",
                    wave.OreEarned, wave.BaseOre, wave.DeviceOre, wave.ResearchEarned, wave.ExperienceEarned, wave.Kills);
            row.GetNode<Label>("Health").Text = UiText.Format("HP   Start {0}     Lowest {1}     Last {2}/{3}",
                wave.StartHealth, wave.LowestHealth, wave.LastHealth, wave.MaxHealth);
            var purchases = wave.PurchasesAfterWave.Select(p =>
            {
                string name = UiText.Translate(p.Item == "Sap Chalice" ? "Blood Sigil" : p.Item);
                if (p.UpgradeLevel > 0) name += $" +{p.UpgradeLevel}";
                return UiText.Format("{0} ({1} [ore])", name, p.OrePaid);
            });
            row.GetNode<Label>("Purchases").Text = wave.PurchasesAfterWave.Count == 0 ?
                UiText.Translate("No purchases") : UiText.Format("Purchased   {0}", string.Join("   ·   ", purchases));
        }
    }
}
