using System;
using Godot;
using System.Linq;

internal enum Rarity { Common, Uncommon, Rare, VeryRare }
internal enum ModuleCategory { Economy, Weapon, Enhancement, Growth }
internal enum ModuleRole { Shared, Engineer, Druid, Gambler }
internal readonly record struct Knockback(int Distance, float RecoverySeconds);

internal sealed record Module(
    string BaseName, string Symbol, string BaseDescription, Color Color, int Cost, string DeviceScene, ModuleCategory Category,
    int BaseDamage = 0, float BaseInterval = 0, float Range = 0, float BlastRadius = 0,
    int AdjacentDamage = 0, int Income = 0, int Science = 0, Texture2D? Icon = null,
    string Footprint = "#", bool FiresPulseBolt = false, int DamageScalingPercent = 100, Rarity Tier = Rarity.Common, int UpgradeLevel = 0)
{
    public PassiveBonus? Passive { get; init; }
    public Knockback Knockback { get; init; }

    public Vector2I[] Cells => Footprint.Split('/').SelectMany((row, y) =>
        row.Select((cell, x) => (cell, x)).Where(entry => entry.cell == '#')
            .Select(entry => new Vector2I(entry.x, y))).ToArray();

    public string TierName => UiText.Translate(Tier == Rarity.VeryRare ? "Very Rare" : Tier.ToString());
    private static readonly int[] UpgradePrices = { 8, 13, 21, 34 };
    private static readonly Color[] UpgradeTints =
    {
        Colors.White, new("#b2e9b9"), new("#b4dcff"), new("#d9c1ff"), new("#ffb9bc")
    };
    public bool CanUpgrade => IsWeapon && UpgradeLevel < UpgradePrices.Length;
    public int NextUpgradeCost => CanUpgrade ? UpgradePrices[UpgradeLevel] : 0;
    public int PurchasePrice => Cost + (int)Math.Ceiling(UpgradePrices.Take(UpgradeLevel).Sum() * 0.25m);
    public Color ArtTint => UpgradeTints[UpgradeLevel];
    public bool HasExtraShot => UpgradeLevel == 4;
    public string Name => UpgradeLevel == 0 ? UiText.Translate(BaseName) : $"{UiText.Translate(BaseName)} +{UpgradeLevel}";
    public int TuningDamage { get; init; }
    public decimal Damage => BaseDamage * (UpgradeLevel >= 3 ? 1.50m : UpgradeLevel >= 1 ? 1.25m : 1m) + TuningDamage;
    public float Interval => UpgradeLevel >= 2 ? BaseInterval / 1.25f : BaseInterval;
    public float StasisDuration => DeviceScene != "StasisLauncher" ? 0f :
        UpgradeLevel >= 3 ? 2.5f : UpgradeLevel >= 1 ? 2f : 1.5f;
    public string Description => Describe(0);
    public string Describe(int clearedWaves) =>
        Passive is { } passive ? UiText.Format(BaseDescription, passive.Amount(clearedWaves)) :
        Income > 0 ? UiText.Format(BaseDescription, Income) :
        AdjacentDamage > 0 ? UiText.Format(BaseDescription, AdjacentDamage) :
        UpgradeLevel == 0 ? UiText.Format(BaseDescription, BaseInterval, BaseDamage) :
        StasisDuration > 0 ? UiText.Format("Area slow: 35% for {0:0.#}s.", StasisDuration) :
        UiText.Format("{0:0.##} base damage.", Damage);
    public string NextUpgradeEffect => UpgradeLevel switch
    {
        0 or 2 => StasisDuration > 0 ? "+0.5s slow duration" : "+25% of base damage",
        1 => "+25% attack speed",
        3 => "50% chance of one extra shot",
        _ => ""
    };
    public Module Upgrade() => CanUpgrade
        ? this with { UpgradeLevel = UpgradeLevel + 1, Cost = Cost + NextUpgradeCost }
        : this;
    public AnimalKind? Animal { get; init; }
    public bool IsArmament => Animal.HasValue || IsWeapon;
    public bool IsWeapon => Interval > 0;
    public bool TotemSupport { get; init; }
    public Tech? RequiredStudy { get; init; }
    public GamblerEffect? Effect { get; init; }
    public ModuleRole Role
    {
        get
        {
            if (Effect != null || DeviceScene is "CardShooter" or "DiceRevolver" or "Clover" or "Evergreen" or "HuntersTag") return ModuleRole.Gambler;
            if (Animal.HasValue || TotemSupport || DeviceScene == "SoulCollector") return ModuleRole.Druid;
            if (Science != 0 || (IsWeapon && DeviceScene != "StasisLauncher")) return ModuleRole.Engineer;
            return ModuleRole.Shared;
        }
    }
    public bool IsBooster => Effect != null || TotemSupport || AdjacentDamage > 0 || DeviceScene is "CoolingFan" or "FireControl" or "OverloadReactor";

    public static readonly Module MiningCore = new("Mining Shaft", "M", "Produce {0} [ore] every 20 seconds of combat.",
        new Color("#efc47b"), 0, "MiningCore", ModuleCategory.Economy, Income: 5,
        Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/mining-core.svg"));

    public static readonly Module[] Catalog =
    {
        new("Pulse Gun", "P", "Fires every {0:0.##}s for {1} damage.", new Color("#58dddf"), Balance.PulsePrice, "PulseGun", ModuleCategory.Weapon,
            BaseDamage: Balance.PulseDamage, BaseInterval: Balance.PulseInterval, Range: 233,
            Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/pulse-gun.svg"), Footprint: "##", FiresPulseBolt: true)
            { Knockback = new(6, 0.10f) },
        new("Mortar", "M", "Deals {1} damage in an area.", new Color("#8ea7ff"), Balance.MortarPrice, "Mortar", ModuleCategory.Weapon,
            BaseDamage: Balance.MortarDamage, BaseInterval: 1.35f, Range: 345, BlastRadius: 44, DamageScalingPercent: 80,
            Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/mortar.svg"), Tier: Rarity.Uncommon, Footprint: "##/#."),
        new("Boost Coil", "+", "Each shared edge grants +{0} weapon damage.", new Color("#c2a2fd"), 6, "AmplifierCoil", ModuleCategory.Enhancement,
            AdjacentDamage: 1,
            Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/amplifier-coil.svg")),
        new("Refinery", "R", "Produce {0} [ore] every 20 seconds of combat.", new Color("#efc47b"), 8, "Refinery", ModuleCategory.Economy,
            Income: 5,
            Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/refinery.svg")),
        new("Sample Analyzer", "S", "Earn 2 RP per wave.", new Color("#7ce4b1"), 6, "SampleAnalyzer", ModuleCategory.Economy,
            Science: 2,
            Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/sample-analyzer.svg"), Footprint: "###")
    };

    private static Module New(ModuleCategory category, string name, string id, string icon, Rarity tier, int cost,
        string footprint, string effect, string color, int damage = 0, float interval = 0, float range = 0, float radius = 0) =>
        new(name, name[..1], effect, new Color(color), cost, id, category, damage, interval, range, radius,
            Icon: GD.Load<Texture2D>($"res://assets/ui/pixel-svg/{icon}.svg"), Footprint: footprint, Tier: tier);

    public static readonly Module[] Expansion =
    {
        New(ModuleCategory.Enhancement, "Repair Station", "RepairStation", "repair-station", Rarity.Common, 7, "#", "Heal 6 HP every 5s.", "#7ce4b1"),
        New(ModuleCategory.Weapon, "Scatter Gun", "ScatterGun", "scatter-gun", Rarity.Common, 12, "##", "3 pellets at close range.", "#e5ac78", 12, 1, 125)
            with { Knockback = new(24, 0.22f) },
        New(ModuleCategory.Enhancement, "Cooling Fan", "CoolingFan", "cooling-fan", Rarity.Uncommon, 9, "##", "Linked weapons: +20% speed.", "#83ccea"),
        New(ModuleCategory.Weapon, "Stasis Launcher", "StasisLauncher", "stasis-launcher", Rarity.Uncommon, 11, "##/#.", "Area slow: 35% for 1.5s.", "#87b2f5", interval: 2.4f, range: 240, radius: 52),
        New(ModuleCategory.Weapon, "Railgun", "Railgun", "railgun", Rarity.Rare, 21, "###", "Pierces 3. Targets armor first.", "#adc4fb", 36, 1.8f, 320),
        New(ModuleCategory.Enhancement, "Buffer Armor", "BufferArmor", "buffer-armor", Rarity.Rare, 16, "##/#.", "Start each wave with 18 shield.", "#85bad6"),
        New(ModuleCategory.Enhancement, "Fire Control", "FireControl", "fire-control", Rarity.Rare, 15, "##/#.", "Adjacent or diagonal: +20% crit chance, +25% crit damage.", "#e5a6b8"),
        New(ModuleCategory.Weapon, "Arc Tower", "ArcTower", "arc-tower", Rarity.Rare, 26, "###/.#.", "Chains to 5: 18 / 12 / 8 / 6 / 6. Only jumps 2 and 3 can repeat at half damage.", "#a8a4ff", 18, 0.95f, 190),
        New(ModuleCategory.Enhancement, "Overload Reactor", "OverloadReactor", "overload-reactor", Rarity.VeryRare, 24, "##/##", "Up to 2 cells in a straight line: +35% attack speed, +15% damage.", "#efab81"),
        New(ModuleCategory.Enhancement, "Boost Capacitor", "PressureCapacitor", "pressure-capacitor", Rarity.Common, 9, "#",
            "Flat damage +{0}", "#e5ac78") with { Passive = new(PassiveStat.FlatDamage, 1) },
        New(ModuleCategory.Enhancement, "Frequency Chip", "FrequencyChip", "frequency-chip", Rarity.Common, 10, "#",
            "Attack speed +{0}%", "#83ccea") with { Passive = new(PassiveStat.AttackSpeed, 8) },
        New(ModuleCategory.Growth, "Calibrator", "CalibrationProcessor", "calibration-processor", Rarity.Uncommon, 12, "##",
            "Damage bonus +{0}%", "#a8a4ff") with { Passive = new(PassiveStat.DamagePercent, 5, 1) },
        New(ModuleCategory.Enhancement, "Targeting Chip", "TargetingChip", "targeting-chip", Rarity.Common, 8, "#",
            "Crit chance +{0}%", "#e5a6b8") with { Passive = new(PassiveStat.CritChance, 10) },
        New(ModuleCategory.Growth, "Impact Analyzer", "ImpactAnalyzer", "impact-analyzer", Rarity.Uncommon, 10, "#",
            "Crit damage +{0}%", "#efab81") with { Passive = new(PassiveStat.CritDamage, 20, 5) },
        New(ModuleCategory.Enhancement, "Range Antenna", "WidebandAntenna", "wideband-antenna", Rarity.Uncommon, 10, "##",
            "Weapon range +{0}", "#85bad6") with { Passive = new(PassiveStat.Range, 20) },
        New(ModuleCategory.Enhancement, "Shell Analyzer", "CarapaceAnalyzer", "carapace-analyzer", Rarity.Rare, 11, "##",
            "Damage vs. armor +{0}%", "#e6b56f") with { Passive = new(PassiveStat.ArmoredDamage, 12) },
        New(ModuleCategory.Growth, "Support Frame", "LoadBearingFrame", "load-bearing-frame", Rarity.Uncommon, 9, "#",
            "Max health +{0}", "#7ce4b1") with { Passive = new(PassiveStat.MaxHealth, 10, 2) },
        New(ModuleCategory.Enhancement, "Shock Mount", "ShockMount", "shock-mount", Rarity.Rare, 13, "##",
            "Contact damage -{0}", "#adc4fb") with { Passive = new(PassiveStat.ContactReduction, 1) }
    };
}
