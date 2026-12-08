using System;

internal enum PassiveStat
{
    FlatDamage, AttackSpeed, DamagePercent, CritChance, CritDamage, Range,
    ArmoredDamage, MaxHealth, ContactReduction
}

internal sealed record PassiveBonus(PassiveStat Stat, int Initial, int Growth = 0)
{
    public int Amount(int clearedWaves) => Initial + Growth * Math.Min(3, clearedWaves / 2);

    public string ShortLabel(int clearedWaves) => FormatAmount(Amount(clearedWaves));

    public string GrowthDescription => Growth == 0 ? "" :
        UiText.Format("Every 2 equipped wave clears: {0}. Max {1}.", FormatAmount(Growth), FormatAmount(Amount(6)));

    private string FormatAmount(int amount) => Stat switch
    {
        PassiveStat.AttackSpeed or PassiveStat.DamagePercent or PassiveStat.CritChance or
            PassiveStat.CritDamage or PassiveStat.ArmoredDamage => $"+{amount}%",
        PassiveStat.ContactReduction => $"-{amount}",
        _ => $"+{amount}"
    };

    public BaseCombatStats Apply(BaseCombatStats stats, int clearedWaves)
    {
        int amount = Amount(clearedWaves);
        return Stat switch
        {
            PassiveStat.FlatDamage => stats with { BonusDamage = stats.BonusDamage + amount },
            PassiveStat.AttackSpeed => stats with { AttackSpeedPercent = stats.AttackSpeedPercent + amount },
            PassiveStat.DamagePercent => stats with { DamagePercent = stats.DamagePercent + amount },
            PassiveStat.CritChance => stats with { CritChancePercent = Math.Min(100, stats.CritChancePercent + amount) },
            PassiveStat.CritDamage => stats with { CritDamagePercent = stats.CritDamagePercent + amount },
            PassiveStat.Range => stats with { BonusRange = stats.BonusRange + amount },
            PassiveStat.ArmoredDamage => stats with { ArmoredDamagePercent = stats.ArmoredDamagePercent + amount },
            PassiveStat.MaxHealth => stats with { BonusHealth = stats.BonusHealth + amount },
            PassiveStat.ContactReduction => stats with { ContactReduction = stats.ContactReduction + amount },
            _ => throw new ArgumentOutOfRangeException(nameof(Stat))
        };
    }
}
