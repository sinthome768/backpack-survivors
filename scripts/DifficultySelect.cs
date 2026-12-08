using Godot;

public partial class DifficultySelect : Control
{
    internal int SelectedLevel { get; private set; }
    internal string SelectedButtonPath => $"Choices/Row/Level{SelectedLevel}";

    public override void _Ready()
    {
        foreach (Button button in GetNode<HBoxContainer>("Choices/Row").GetChildren())
        {
            int level = button.GetIndex();
            button.Toggled += pressed =>
            {
                if (!pressed) return;
                SelectedLevel = level;
                RefreshRules();
            };
        }
        RefreshRules();
    }

    internal void SetCharacter(string name, Texture2D portrait)
    {
        GetNode<Label>("Profile/Character").Text = name;
        GetNode<TextureRect>("Profile/Portrait").Texture = portrait;
    }

    internal void RefreshRules()
    {
        var rules = RunDifficulty.Levels[SelectedLevel];
        var lines = new System.Collections.Generic.List<string>(5)
        {
            rules.EnemyHealth == 1 ? UiText.Translate("Standard enemy health")
                : UiText.Format("{0:0}% less enemy health", (1 - rules.EnemyHealth) * 100),
            rules.EnemyDamage == 1 ? UiText.Translate("Standard enemy damage")
                : UiText.Format("{0:0}% less enemy damage", (1 - rules.EnemyDamage) * 100),
        };
        if (rules.PricePercent > 100)
            lines.Add(UiText.Translate("More expensive shops"));
        lines.Add(rules.RecoveryPercent == 100
            ? UiText.Translate("Fully heal between waves")
            : UiText.Format("Heal {0}% of missing HP between waves", rules.RecoveryPercent));
        if (rules.DoubleFinalBoss) lines.Add(UiText.Translate("Two bosses on wave 15"));
        GetNode<Label>("Rules/Description").Text = string.Join("\n", lines);
    }
}
