using System;
using System.Collections.Generic;
using Godot;

internal enum Tech
{
    BaseI, Salvage, Vouchers, Mining, Grant,
    BaseII, Workshop, Pulse, Shells,
    BaseIII, Compact, Locks, Coils, Independent,
    BaseIV, Armory, Overdrive, Armor, Swarm,
    TrailSense, FangTraining, ThickHide, KeenEyes, PackBond, Menagerie, Renewal, QuickCall, RazorClaws, FinishingInstinct,
    TotemResonance, WolfVanguard, SoulGathering, UpgradedStock
}

internal sealed record Study(string Name, string Description, int Tier, int Cost,
    Tech? Alternative = null, bool Headquarters = false, Tech? Prerequisite = null);

internal sealed class ResearchProgress
{
    public static readonly Dictionary<Tech, Study> Tree = new()
    {
        [Tech.BaseI] = new("Base I", "Basic equipment and supplies.", 1, 0, Headquarters: true),
        [Tech.Salvage] = new("Parts recovery", "Sell any item for 3 extra [ore].", 1, 2),
        [Tech.Vouchers] = new("Shop vouchers", "After each wave, reset free shop refreshes to 2.", 1, 2),
        [Tech.Mining] = new("Increased output", "Mining Shafts, Refineries and Deep Refineries each produce 1 extra [ore] every 20 seconds of combat.", 1, 2, Tech.Grant),
        [Tech.Grant] = new("Startup capital", "Receive 18 [ore] immediately.", 1, 2, Tech.Mining),
        [Tech.BaseII] = new("Base II", "Heavy Mortar and uncommon equipment can appear in shops.", 2, 4, Headquarters: true),
        [Tech.Workshop] = new("Weapon workshop", "Upgrade equipped weapons to +4. Each refit takes one wave.", 2, 3),
        [Tech.UpgradedStock] = new("Upgraded stock", "New shop stock can include weapons upgraded to +1 through +4.", 2, 5, Prerequisite: Tech.Workshop),
        [Tech.Pulse] = new("Pulse tuning", "Pulse guns gain 1 damage per shot.", 2, 3, Tech.Shells),
        [Tech.Shells] = new("Wide shells", "Mortar and Heavy Mortar blast radius +10%.", 2, 3, Tech.Pulse),
        [Tech.BaseIII] = new("Base III", "Deep Refinery, Alien Booster and rare equipment enter the shop pool.", 3, 8, Headquarters: true),
        [Tech.Compact] = new("Compact lab", "Sample analyzers occupy two cells and keep their full output.", 3, 4),
        [Tech.Locks] = new("Stock locks", "Toggle the lock on any offer to keep it across refreshes and waves.", 3, 4),
        [Tech.Coils] = new("Coil optimization", "Boost coils grant +2 weapon damage per shared edge.", 3, 4, Tech.Independent),
        [Tech.Independent] = new("Self powered", "Weapons without an adjacent booster gain +4 damage.", 3, 4, Tech.Coils),
        [Tech.BaseIV] = new("Base IV", "Very rare equipment enters the shop. Newly stocked weapons are at least +1.", 4, 12, Headquarters: true),
        [Tech.Armory] = new("Select armory", "Reveal one upgraded weapon to purchase here before the next wave.", 4, 6),
        [Tech.Overdrive] = new("Overdrive", "Fire 15% faster during the first and last 10 seconds of every wave.", 4, 6),
        [Tech.Armor] = new("Armor piercing", "Deal 15% more damage to armored enemies.", 4, 6, Tech.Swarm),
        [Tech.Swarm] = new("Swarm rounds", "Deal 15% more damage to ordinary enemies.", 4, 6, Tech.Armor)
    };

    public static readonly Dictionary<Tech, Study> DruidTree = new()
    {
        [Tech.TotemResonance] = new("Totem resonance", "Totems next to one or more Soul Collectors gain 15% summon speed.", 1, 2),
        [Tech.Vouchers] = Tree[Tech.Vouchers],
        [Tech.WolfVanguard] = new("Wolf vanguard", "The first Wolf Totem to summon each wave calls two wolves.", 1, 2, Tech.SoulGathering),
        [Tech.SoulGathering] = new("Soul gathering", "Soul Collectors grant 1 RP per 18 souls.", 1, 2, Tech.WolfVanguard),
        [Tech.Locks] = Tree[Tech.Locks],
        [Tech.BaseI] = new("Grove I", "Wolf Totems and Soul Collectors enter the shop.", 1, 0, Headquarters: true),
        [Tech.BaseII] = new("Grove II", "Cat Totems enter the shop.", 2, 3, Headquarters: true),
        [Tech.TrailSense] = new("Trail sense", "Animals detect enemies 40 pixels farther away.", 2, 3),
        [Tech.FangTraining] = new("Honed fangs", "Animals gain 3 attack.", 2, 3, Tech.ThickHide),
        [Tech.ThickHide] = new("Thick hide", "Animals gain 14 maximum HP.", 2, 3, Tech.FangTraining),
        [Tech.BaseIII] = new("Grove III", "Bear Totems enter the shop.", 3, 6, Headquarters: true),
        [Tech.KeenEyes] = new("Keen eyes", "Animals gain 8 percentage points of critical chance.", 3, 4),
        [Tech.PackBond] = new("Pack bond", "With two or more totems of one species, that species gains +15% damage.", 3, 4, Tech.Menagerie),
        [Tech.Menagerie] = new("Wild chorus", "With three different species equipped, all totems summon 15% faster.", 3, 4, Tech.PackBond),
        [Tech.BaseIV] = new("Grove IV", "Raven Totems enter the shop.", 4, 9, Headquarters: true),
        [Tech.Renewal] = new("Lifeblood", "Animals recover 3 HP on a killing strike.", 4, 6),
        [Tech.QuickCall] = new("Primal call", "All totems gain 15% summon speed.", 4, 6),
        [Tech.RazorClaws] = new("Razor claws", "Animal critical damage increases by 30 percentage points.", 4, 6, Tech.FinishingInstinct),
        [Tech.FinishingInstinct] = new("Finishing instinct", "Animals deal 8 extra damage to enemies at 20 HP or less.", 4, 6, Tech.RazorClaws),
    };

    public IReadOnlyDictionary<Tech, Study> Catalog { get; private set; } = Tree;

    public static readonly Module[] Equipment =
    {
            new Module("Heavy Mortar", "H", "Deals {1} area damage at long range.", new Color("#aebcff"), Balance.HeavyPrice, "HeavyMortar", ModuleCategory.Weapon,
                BaseDamage: Balance.HeavyDamage, BaseInterval: 1.65f, Range: 350, BlastRadius: 46, DamageScalingPercent: 60,
                Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/heavy-mortar.svg"),
                Tier: Rarity.Rare, Footprint: "##/##"),
        
            new Module("Deep Refinery", "D", "Produce {0} [ore] every 20 seconds of combat.", new Color("#ffdc91"), 9, "DeepRefinery", ModuleCategory.Economy,
                Income: 9,
                Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/deep-refinery.svg"),
                Tier: Rarity.Uncommon, Footprint: "###/..#"),
        
            new Module("Alien Booster", "A", "Adjacent weapons gain +{0} damage.", new Color("#e0a7ff"), 9, "AlienBooster", ModuleCategory.Enhancement,
                AdjacentDamage: 7,
                Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/alien-booster.svg"),
                Tier: Rarity.Rare, Footprint: "##")
    };

    private readonly HashSet<Tech> _owned = new() { Tech.BaseI };
    public int Tier { get; private set; } = 1;
    public int Points { get; private set; }
    public bool Has(Tech tech) => _owned.Contains(tech);
    public void Add(int points) => Points += points;

    public bool CanBuy(Tech tech)
    {
        return Catalog.TryGetValue(tech, out var node) && !Has(tech) && Points >= node.Cost &&
            (node.Headquarters ? Tier == node.Tier - 1 : Tier >= node.Tier) &&
            (node.Prerequisite is not Tech prerequisite || Has(prerequisite)) &&
            !(node.Alternative is Tech other && Has(other));
    }

    public bool TryResearch(Tech tech)
    {
        if (!CanBuy(tech)) return false;
        var node = Catalog[tech];
        Points -= node.Cost;
        _owned.Add(tech);
        if (node.Headquarters) Tier = node.Tier;
        return true;
    }

    public void Reset(bool druid = false)
    {
        Catalog = druid ? DruidTree : Tree;
        Points = 0;
        Tier = 1;
        _owned.Clear();
        _owned.Add(Tech.BaseI);
    }
}
