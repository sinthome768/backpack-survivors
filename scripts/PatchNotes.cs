using Godot;

public partial class PatchNotes : Control
{
    [Export] public PackedScene VersionScene { get; set; } = null!;
    [Export] public PackedScene SectionScene { get; set; } = null!;

    internal sealed record Release(string Version, string Date, string Title, string Content, string Fixes, string Improvements);

    private static readonly Release[] Releases =
    [
        new("v0.1.7", "2026-12-11", "Update progress and patch notes",
            "The game shows this version's patch notes after a successful update.",
            "—",
            "Improved automatic update progress messages." +
            "\nThe Windows game, launcher and installer now use the Engineer portrait as their icon."),
        new("v0.1.6", "2026-12-11", "Backpack menu and new icon",
            "The main menu is now a 6×4 backpack. Click a module to select it, then click it again to open it. Drag to move it. Press R or right-click to rotate." +
            "\nImproved background visuals.",
            "—",
            "The Windows game, launcher and installer now share a colorful backpack icon."),
        new("v0.1.5", "2026-12-11", "Patch notes and automatic updates",
            "Select the version in the bottom right of the main menu to read current and past patch notes.",
            "Fixed module icons shifting on hover when there were no stats to show.",
            "Starting with this version, the Windows main menu shows download progress. If an update fails, you can keep playing."),
        new("v0.1.4", "2026-12-11", "The Gambler, Codex and cell trading",
            "The Gambler rolls 5D6 for ore and 2D4 for research after each win. Upgrade dice one at a time." +
            "\nEffects boost adjacent Card Shooters and Dice Revolvers. Luck improves your odds of revival with Last Chance." +
            "\nBuy cells for 20, 24, then 30 ore and up. Sell one empty cell per wave for 20 ore." +
            "\nThe Codex tracks 58 modules, characters, summons, enemies and research across runs." +
            "\nEnemy HP drops in waves 1–4 and is halved in wave 1. Bonus HP rises from 1% to 10% over waves 6–15." +
            "\nEngineering Base attack speed and damage upgrades rise from 10% to 15%. Mortar damage rises from 22 to 25, Heavy Mortar from 50 to 55." +
            "\nDruid research now costs 25 souls instead of 20, or 22 instead of 18 with Soul Gathering. Summon rate and damage upgrades drop from 10% to 7%." +
            "\nAnimals need 40 and 72 XP for levels 4 and 5, up from 32 and 56. Split Nest spawns 2 offspring instead of 3.",
            "—",
            "Added an optional CRT filter and clearer backpack and storage grids. Hover over an Evolution totem to see targets and attack cooldowns."),
        new("v0.1.3", "2026-12-10", "More reliable update checks",
            "—",
            "Fixed update checks failing when GitHub hit its request limit.",
            "—"),
        new("v0.1.2", "2026-12-10", "Windows release checks",
            "—",
            "—",
            "Windows builds now verify the main menu version before release."),
        new("v0.1.1", "2026-12-10", "First Windows test build",
            "Choose the Engineering Base or Druid. Defend against 15 waves on six difficulties, then continue in Endless mode." +
            "\nBuild your defenses in a 5×5 backpack. Buy modules, expand and research upgrades between waves.",
            "—",
            "Run History shows kills, income, HP and purchases by wave." +
            "\nThe Windows x64 installer includes automatic update checks at launch."),
    ];

    private VBoxContainer _versions = null!;
    private VBoxContainer _sections = null!;

    public override void _Ready()
    {
        _versions = GetNode<VBoxContainer>("List/Versions");
        _sections = GetNode<VBoxContainer>("Paper/Scroll/Inset/Sections");
        var group = new ButtonGroup();
        foreach (var release in Releases)
        {
            var row = VersionScene.Instantiate<Button>();
            row.Text = release.Version;
            row.GetNode<Label>("Date").Text = release.Date;
            row.ButtonGroup = group;
            row.Pressed += () => Display(release);
            _versions.AddChild(row);
        }
    }

    internal void OpenLatest()
    {
        _versions.GetChild<Button>(0).ButtonPressed = true;
        GetNode<ScrollContainer>("List").ScrollVertical = 0;
        Display(Releases[0]);
    }

    internal static Release? FindRelease(string version) =>
        System.Array.Find(Releases, release => release.Version == version);

    private void Display(Release release)
    {
        GetNode<Label>("Paper/Heading").Text = release.Title;
        FillSections(_sections, SectionScene, release);
        GetNode<ScrollContainer>("Paper/Scroll").ScrollVertical = 0;
    }

    internal static void FillSections(VBoxContainer sections, PackedScene sectionScene, Release release)
    {
        foreach (var child in sections.GetChildren())
        {
            sections.RemoveChild(child);
            child.QueueFree();
        }

        AddSection("Content Updates", release.Content);
        AddSection("Bug Fixes", release.Fixes);
        AddSection("Quality of Life", release.Improvements);

        void AddSection(string topic, string body)
        {
            var section = sectionScene.Instantiate<VBoxContainer>();
            section.GetNode<Label>("Topic").Text = topic;
            section.GetNode<Label>("Body").Text = body;
            sections.AddChild(section);
        }
    }
}
