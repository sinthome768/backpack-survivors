internal sealed record BaseCombatStats(
    decimal BonusDamage = 0,
    int AttackSpeedPercent = 0,
    int DamagePercent = 0,
    int CritChancePercent = 20,
    int CritDamagePercent = 150,
    decimal FinalMultiplier = 1,
    int BonusRange = 0,
    int ArmoredDamagePercent = 0,
    int BonusHealth = 0,
    int ContactReduction = 0)
{
    public bool SpeedAffectsSummonsOnly { get; init; }
    public int FinisherDamage { get; init; }
    public int HealOnKill { get; init; }
    public int SummonHealth { get; init; }
    public DruidPath DruidPath { get; init; }
    public DruidSupport DruidSupport { get; init; }
    public decimal SummonHealthMultiplier { get; init; } = 1;
    public decimal SummonDamageMultiplier { get; init; } = 1;
    public int FirstEliteHitXp { get; init; }
    public bool FirstStrike { get; init; }
    public bool Backfill { get; init; }
    public bool SwiftDeploy { get; init; }
    public decimal OffspringDamageFraction { get; init; } = 0.25m;
    public bool BlastLag { get; init; }
    public decimal OffspringHealthFraction { get; init; } = 0.25m;
    public float DeathBurstRadius { get; init; } = 48;
    public int IndependentDamage { get; init; }

    public decimal NormalDamage(Module weapon, int adjacentDamage) =>
        (weapon.Damage + BonusDamage * weapon.DamageScalingPercent / 100m + adjacentDamage + IndependentDamage)
        * (1 + DamagePercent / 100m) * FinalMultiplier;

    public float ShotInterval(Module weapon) => SpeedAffectsSummonsOnly ? weapon.Interval : weapon.Interval / (1 + AttackSpeedPercent / 100f);
    public float WeaponRange(Module weapon) => weapon.Range + BonusRange;

    public static int HealthLoss(decimal damage) =>
        (int)decimal.Round(damage, System.MidpointRounding.AwayFromZero);

    public string WeaponTooltip(Module weapon, int adjacentDamage = 0)
    {
        string extra = weapon.HasExtraShot ? "\n" + UiText.Translate("50% chance of one extra shot") : "";
        bool preciseInterval = weapon.Role == ModuleRole.Gambler || weapon.DeviceScene is "Mortar" or "HeavyMortar";
        string interval = UiText.Format(preciseInterval ? "Shot interval  {0:0.##} s" : "Shot interval  {0:0.0} s", ShotInterval(weapon));
        if (weapon.DeviceScene == "DiceRevolver")
            extra += "\n" + UiText.Translate("D6 rounds per reload (1.8 s). Targets highest HP.");
        string range = UiText.Format("Range  {0:0.##}", WeaponRange(weapon));
        if (weapon.Damage == 0)
            return $"{weapon.Name}\n{weapon.Description}\n{interval}\n{range}{extra}";
        int damage = HealthLoss(NormalDamage(weapon, adjacentDamage));
        string displayed = weapon.DeviceScene == "ScatterGun"
            ? $"{HealthLoss(NormalDamage(weapon, adjacentDamage) / 3)} x 3" : damage.ToString();
        string linked = adjacentDamage > 0 ? UiText.Format(" (+{0} linked)", adjacentDamage) : "";
        string knockback = weapon.Knockback.Distance > 0
            ? "\n" + UiText.Format("Knockback  {0} px", weapon.Knockback.Distance) : "";
        return $"{weapon.Name}\n" + UiText.Format("Damage  {0}", displayed) + $"{linked}\n{interval}\n{range}{knockback}\n" +
            UiText.Format("Crit  {0}% / {1}%", CritChancePercent, CritDamagePercent) + extra;
    }

    public decimal ShotDamage(Module weapon, int adjacentDamage, int rollFrom1To100)
    {
        decimal damage = NormalDamage(weapon, adjacentDamage);
        return rollFrom1To100 <= CritChancePercent ? damage * CritDamagePercent / 100m : damage;
    }
}
