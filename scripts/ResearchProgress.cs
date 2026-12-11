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
    TotemResonance, WolfVanguard, SoulGathering, UpgradedStock,
    EvolutionPath, SwarmPath, BeastCrest, GuardianCharm, BeastCrown, PackWhistle, SplitNest, BurstSeed, SturdyOffspring, WideBurst,
    Drill, FirstStrike, Backfill, SwiftDeploy, SharpToothCub, BlastLag,
    Clover, Evergreen, HuntersTag, LastChance, FortunesFavor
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
        [Tech.Pulse] = new("Pulse tuning", "Pulse guns gain 2 damage per shot.", 2, 3, Tech.Shells),
        [Tech.Shells] = new("Wide shells", "Mortar and Heavy Mortar blast radius +30%.", 2, 3, Tech.Pulse),
        [Tech.BaseIII] = new("Base III", "Deep Refinery, Alien Booster and rare equipment enter the shop pool.", 3, 8, Headquarters: true),
        [Tech.Compact] = new("Compact lab", "Sample analyzers occupy two cells and keep their full output.", 3, 4),
        [Tech.Locks] = new("Stock locks", "Toggle the lock on any offer to keep it across refreshes and waves.", 3, 4),
        [Tech.Coils] = new("Coil optimization", "Boost coils grant +2 weapon damage per shared edge.", 3, 4, Tech.Independent),
        [Tech.Independent] = new("Self powered", "Weapons without an adjacent booster gain +6 damage.", 3, 4, Tech.Coils),
        [Tech.BaseIV] = new("Base IV", "Very rare equipment enters the shop. Newly stocked weapons are at least +1.", 4, 12, Headquarters: true),
        [Tech.Armory] = new("Select armory", "Reveal one upgraded weapon to purchase here before the next wave.", 4, 6),
        [Tech.Overdrive] = new("Overdrive", "Fire 25% faster during the first and last 10 seconds of every wave.", 4, 6),
        [Tech.Armor] = new("Armor piercing", "Deal 15% more damage to armored enemies.", 4, 6, Tech.Swarm),
        [Tech.Swarm] = new("Swarm rounds", "Deal 15% more damage to ordinary enemies.", 4, 6, Tech.Armor)
    };

    public static readonly Dictionary<Tech, Study> DruidTree = new()
    {
        [Tech.BaseI] = new("Grove", "All four Totems can appear in shops.", 1, 0),
        [Tech.TotemResonance] = new("Totem resonance", "Totems next to one or more Soul Collectors gain 15% summon speed.", 1, 2),
        [Tech.Vouchers] = Tree[Tech.Vouchers],
        [Tech.WolfVanguard] = new("Wolf vanguard", "The first Wolf Totem to summon each wave calls two wolves.", 1, 2),
        [Tech.SoulGathering] = new("Soul gathering", "Soul Collectors grant 1 RP per 22 souls.", 1, 2),
        [Tech.EvolutionPath] = new("Evolution I", "Training Stands enter the shop. Animals earn XP and evolve up to level 5. Each totem has its own capacity and summons more slowly.", 1, 0, Tech.SwarmPath),
        [Tech.TrailSense] = new("Trail sense", "Animals detect enemies 40 pixels farther away.", 1, 2, Tech.ThickHide, Prerequisite: Tech.EvolutionPath),
        [Tech.ThickHide] = new("Thick hide", "Animals gain 6 maximum HP.", 1, 2, Tech.TrailSense, Prerequisite: Tech.EvolutionPath),
        [Tech.BeastCrest] = new("Evolution II", "Animals gain 5% maximum HP and attack.", 1, 2, Prerequisite: Tech.EvolutionPath),
        [Tech.Drill] = new("Drill", "Each animal earns 2 extra XP the first time it damages each elite enemy or boss.", 1, 2, Tech.FirstStrike, Prerequisite: Tech.BeastCrest),
        [Tech.FirstStrike] = new("First strike", "Each animal deals 20% more damage on its first damaging hit each wave.", 1, 2, Tech.Drill, Prerequisite: Tech.BeastCrest),
        [Tech.GuardianCharm] = new("Evolution III", "Guardian Charms enter the shop. Adjacent totems heal their animals for 15% max HP when they evolve.", 1, 4, Prerequisite: Tech.BeastCrest),
        [Tech.Renewal] = new("Lifeblood", "Animals recover 2 HP on a killing strike.", 1, 3, Tech.Backfill, Prerequisite: Tech.GuardianCharm),
        [Tech.Backfill] = new("Backfill", "When an animal dies, its totem takes 15% less time to finish charging the next summon.", 1, 3, Tech.Renewal, Prerequisite: Tech.GuardianCharm),
        [Tech.BeastCrown] = new("Evolution IV", "Beast Crowns enter the shop. Adjacent totems grant level 4 and 5 animals 10% more damage.", 1, 6, Prerequisite: Tech.GuardianCharm),
        [Tech.KeenEyes] = new("Keen eyes", "Animals gain 5 percentage points of critical chance.", 1, 4, Tech.RazorClaws, Prerequisite: Tech.BeastCrown),
        [Tech.RazorClaws] = new("Rending claw", "Animals gain 30 percentage points of critical damage.", 1, 4, Tech.KeenEyes, Prerequisite: Tech.BeastCrown),
        [Tech.SwarmPath] = new("Swarm I", "Breeding Nests enter the shop. Animals have 60% health. Repeat summons take 70% of the time, regardless of the number alive.", 1, 0, Tech.EvolutionPath),
        [Tech.QuickCall] = new("Primal call", "All totems gain 15% summon speed.", 1, 2, Tech.SwiftDeploy, Prerequisite: Tech.SwarmPath),
        [Tech.SwiftDeploy] = new("Swift deploy", "Animals move 20% faster for the first 3 seconds after spawning.", 1, 2, Tech.QuickCall, Prerequisite: Tech.SwarmPath),
        [Tech.PackWhistle] = new("Swarm II", "Animals gain 10% attack.", 1, 2, Prerequisite: Tech.SwarmPath),
        [Tech.PackBond] = new("Kinship", "Equipping at least two matching totems gives those totems 10% summon speed.", 1, 2, Tech.Menagerie, Prerequisite: Tech.PackWhistle),
        [Tech.Menagerie] = new("Beast chorus", "Equipping at least three kinds of totem gives all totems 15% summon speed.", 1, 2, Tech.PackBond, Prerequisite: Tech.PackWhistle),
        [Tech.SplitNest] = new("Swarm III", "Split Nests enter the shop. Adjacent totems produce 2 offspring when an adult is killed.", 1, 4, Prerequisite: Tech.PackWhistle),
        [Tech.SturdyOffspring] = new("Sturdy offspring", "Offspring inherit 35% of adult maximum HP.", 1, 3, Tech.SharpToothCub, Prerequisite: Tech.SplitNest),
        [Tech.SharpToothCub] = new("Sharp-tooth cub", "Offspring inherit 35% of adult attack.", 1, 3, Tech.SturdyOffspring, Prerequisite: Tech.SplitNest),
        [Tech.BurstSeed] = new("Swarm IV", "Burst Seeds enter the shop. Adjacent totems trigger a 48-pixel burst for 100% attack when an adult dies.", 1, 6, Prerequisite: Tech.SplitNest),
        [Tech.WideBurst] = new("Wide burst", "Death bursts gain 8 pixels of radius.", 1, 4, Tech.BlastLag, Prerequisite: Tech.BurstSeed),
        [Tech.BlastLag] = new("Blast lag", "Enemies that survive damage from a death burst are slowed by 35% for 1.2 seconds.", 1, 4, Tech.WideBurst, Prerequisite: Tech.BurstSeed),
    };

    public IReadOnlyDictionary<Tech, Study> Catalog { get; private set; } = Tree;

    public static readonly Module[] Equipment =
    {
            new Module("Heavy Mortar", "H", "Deals {1} area damage at long range.", new Color("#aebcff"), Balance.HeavyPrice, "HeavyMortar", ModuleCategory.Weapon,
                BaseDamage: Balance.HeavyDamage, BaseInterval: 1.50f, Range: 350, BlastRadius: 46, DamageScalingPercent: 75,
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
    public DruidPath DruidPath => Has(Tech.EvolutionPath) ? DruidPath.Evolution : Has(Tech.SwarmPath) ? DruidPath.Swarm : DruidPath.None;
    public int Points { get; private set; }
    public bool Has(Tech tech) => _owned.Contains(tech);
    public void Add(int points) => Points += points;

    public Tech? ExcludedBy(Tech tech)
    {
        while (Catalog.TryGetValue(tech, out var study))
        {
            if (study.Alternative is Tech alternative && Has(alternative)) return alternative;
            if (study.Prerequisite is not Tech prerequisite) break;
            tech = prerequisite;
        }
        return null;
    }

    public bool CanBuy(Tech tech)
    {
        return Catalog.TryGetValue(tech, out var node) && !Has(tech) && Points >= node.Cost &&
            (node.Headquarters ? Tier == node.Tier - 1 : Tier >= node.Tier) &&
            MeetsPrerequisite(tech) &&
            ExcludedBy(tech) == null;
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

    public static readonly Dictionary<Tech, Study> GamblerTree = new()
    {
        [Tech.Clover] = new("Four-leaf clover", "Unlock Four-leaf Clover, Impact Shot and Piercing. Each equipped clover adds 1 Luck.", 1, 3),
        [Tech.Evergreen] = new("Evergreen chip", "Unlock Evergreen Chip, Gather Shot and Ghost Flame. Each chip grants 1 permanent Luck every 2 waves cleared while equipped.", 1, 5, Prerequisite: Tech.Clover),
        [Tech.HuntersTag] = new("Hunter's tag", "Unlock Hunter's Tag, Execution Pin and Bounty Tag. Each tag has a 1% chance per kill to grant 1 permanent Luck.", 1, 5, Prerequisite: Tech.Clover),
        [Tech.LastChance] = new("Last chance", "At 0 HP roll D20. Roll at or below Luck to revive at half HP and halve Luck, losing equipped clovers first. 1 fully heals for free. 20 ends the run. Unlock Shield Chip and Offbeat.", 1, 8),
        [Tech.FortunesFavor] = new("Fortune's favor", "Each failed weapon effect has a 25% chance to roll again once. Unlock Weak Spot and Quick Reload.", 1, 12, Prerequisite: Tech.LastChance)
    };

    public bool MeetsPrerequisite(Tech tech) => tech == Tech.LastChance
        ? Has(Tech.Evergreen) || Has(Tech.HuntersTag)
        : Catalog[tech].Prerequisite is not Tech prerequisite || Has(prerequisite);

    public DiceTrack OreDice { get; } = new(5, 6, 8, 20, 3, 9);
    public DiceTrack ResearchDice { get; } = new(2, 4, 6, 8, 5, 9);

    public bool CanUpgrade(DiceTrack track) => Catalog == GamblerTree &&
        (track == OreDice || track == ResearchDice) && !track.Maxed && Points >= track.Cost;

    public bool TryUpgrade(DiceTrack track)
    {
        if (!CanUpgrade(track)) return false;
        Points -= track.Cost;
        track.Upgrade();
        return true;
    }

    public void Reset(bool druid = false, bool gambler = false, bool gardener = false)
    {
        Catalog = gardener ? GardenerPlants.Research : gambler ? GamblerTree : druid ? DruidTree : Tree;
        OreDice.Reset();
        ResearchDice.Reset();
        Points = 0;
        Tier = 1;
        _owned.Clear();
        _owned.Add(Tech.BaseI);
    }
}
