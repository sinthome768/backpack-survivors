using Godot;

internal static partial class GamblerKit
{
    private static Module Charm(string name, string description, string device, string icon, Tech study, int price,
        Rarity tier, GamblerEffect? effect = null) =>
        new Module(name, "G", description, new Color("#d39cab"), price, device,
            effect == null ? ModuleCategory.Growth : ModuleCategory.Enhancement,
            Icon: GD.Load<Texture2D>($"res://assets/ui/{icon}.svg"), Tier: tier)
        { RequiredStudy = study, Effect = effect };

    private static Module EffectModule(GamblerEffect effect, string name, string description, Tech study, int price,
        Rarity tier = Rarity.Uncommon) =>
        Charm(name, description, $"Gambler{effect}", $"pixel-svg/gambler/{GamblerEffects.Rule(effect).ResourceName}",
            study, price, tier, effect);

    internal static readonly Module Clover = Charm("Four-leaf clover", "+1 Luck while equipped.", "Clover",
        "attributes/luck", Tech.Clover, 6, Rarity.Common);
    internal static readonly Module Evergreen = Charm("Evergreen chip", "+1 permanent Luck every 2 waves cleared while equipped.", "Evergreen",
        "pixel-svg/gambler/evergreen", Tech.Evergreen, 16, Rarity.Uncommon);
    internal static readonly Module HuntersTag = Charm("Hunter's tag", "Each kill has a 1% chance to grant +1 permanent Luck.",
        "HuntersTag", "pixel-svg/gambler/hunters_tag", Tech.HuntersTag, 16, Rarity.Uncommon);

    internal static readonly Module[] Modules =
    [
        Clover, Evergreen, HuntersTag,
        EffectModule(GamblerEffect.Impact, "Impact shot", "Knock enemies back. Collisions deal 100% damage.", Tech.Clover, 8, Rarity.Common),
        EffectModule(GamblerEffect.Piercing, "Piercing", "Hit two more targets for 65% damage.", Tech.Clover, 10),
        EffectModule(GamblerEffect.Gather, "Gather shot", "Pull up to three nearby enemies inward.", Tech.Evergreen, 10),
        EffectModule(GamblerEffect.GhostFlame, "Ghost flame", "Burn for 40% damage every 0.5s for 2s.", Tech.Evergreen, 12),
        EffectModule(GamblerEffect.Execution, "Execution pin", "Execute normal enemies at 25% HP or less.", Tech.HuntersTag, 12),
        EffectModule(GamblerEffect.Bounty, "Bounty tag", "+1 [ore] on direct kills or executions that grant XP.", Tech.HuntersTag, 10),
        EffectModule(GamblerEffect.Shield, "Shield chip", "+1 shield for 3s. Stacks up to 3.", Tech.LastChance, 12),
        EffectModule(GamblerEffect.Interrupt, "Offbeat", "Interrupt a support enemy's cast.", Tech.LastChance, 10),
        EffectModule(GamblerEffect.Mark, "Weak spot", "Mark for 2s. A different weapon deals +60% damage.", Tech.FortunesFavor, 14),
        EffectModule(GamblerEffect.QuickReload, "Quick reload", "Revolver only. Reload 0.35s faster once per cylinder.", Tech.FortunesFavor, 12)
    ];
}
