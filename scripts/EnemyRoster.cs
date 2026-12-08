internal enum EnemyKind
{
    Crawler, Armored, Runner, Splitter, Larva, Tank, Summoner, Buffer, BroodLarva,
}

internal readonly record struct EnemyStats(int Health, float Speed, int ContactDamage, float ContactOffset,
    float HitRadius = 0, bool Armored = false);

internal static class EnemyRoster
{
    private static readonly (int Ordinal, EnemyKind Kind)[][] WaveVariants =
    {
        System.Array.Empty<(int, EnemyKind)>(),
        System.Array.Empty<(int, EnemyKind)>(),
        new[] { (3, EnemyKind.Runner), (10, EnemyKind.Runner) },
        new[] { (4, EnemyKind.Runner), (10, EnemyKind.Splitter), (17, EnemyKind.Runner) },
        new[] { (4, EnemyKind.Tank), (6, EnemyKind.Runner), (14, EnemyKind.Splitter), (26, EnemyKind.Runner) },
        new[] { (4, EnemyKind.Tank), (7, EnemyKind.Runner), (10, EnemyKind.Summoner),
            (16, EnemyKind.Splitter), (23, EnemyKind.Runner) },
        new[] { (5, EnemyKind.Tank), (7, EnemyKind.Runner), (14, EnemyKind.Buffer),
            (18, EnemyKind.Splitter), (34, EnemyKind.Runner) },
        new[] { (4, EnemyKind.Tank), (6, EnemyKind.Runner), (13, EnemyKind.Summoner), (22, EnemyKind.Runner),
            (28, EnemyKind.Buffer), (34, EnemyKind.Splitter), (42, EnemyKind.Runner) },
        new[] { (5, EnemyKind.Runner), (11, EnemyKind.Tank), (15, EnemyKind.Summoner), (18, EnemyKind.Runner),
            (24, EnemyKind.Splitter), (31, EnemyKind.Buffer), (39, EnemyKind.Runner), (46, EnemyKind.Splitter),
            (55, EnemyKind.Tank), (61, EnemyKind.Runner) },
        new[] { (5, EnemyKind.Runner), (12, EnemyKind.Tank), (20, EnemyKind.Runner),
            (23, EnemyKind.Splitter), (28, EnemyKind.Buffer), (34, EnemyKind.Runner), (43, EnemyKind.Splitter) },
    };

    private static readonly int[] RunnerHealth = { 16, 20, 24, 27, 30, 34, 39, 44 };
    private static readonly int[] SplitterHealth = { 35, 42, 49, 54, 60, 70, 79 };
    private static readonly int[] LarvaHealth = { 10, 12, 14, 15, 17, 20, 22 };
    private static readonly int[] TankHealth = { 188, 216, 240, 268, 312, 352 };
    private static readonly int[] SummonerHealth = { 54, 60, 67, 78, 88 };
    private static readonly int[] BufferHealth = { 48, 54, 62, 70 };

    // Repeat the authored formation when the longer wave needs more enemies.
    private static readonly (int Count, int Armored)[] Formations =
        { (10, 0), (14, 1), (19, 2), (25, 3), (28, 4), (40, 5), (42, 5), (55, 8), (66, 9), (53, 7) };

    internal static EnemyKind KindAt(int waveIndex, int ordinal, SpecialEnemyKind? boss = null)
    {
        int formation = waveIndex < Formations.Length ? waveIndex : Balance.HasBoss(waveIndex) ? 9 : 8;
        var (count, armored) = Formations[formation];
        int slot = (ordinal - 1) % count + 1;
        if (ordinal == 14 && boss == SpecialEnemyKind.FaultDrill) return EnemyKind.Summoner;
        foreach (var (position, kind) in WaveVariants[formation])
            if (position == slot) return kind;
        bool armor = (slot * armored + count / 2) / count != ((slot - 1) * armored + count / 2) / count;
        return armor ? EnemyKind.Armored : EnemyKind.Crawler;
    }

    internal static EnemyStats Stats(EnemyKind kind, int waveIndex, RunDifficulty? difficulty = null)
    {
        int tier = System.Math.Min(waveIndex, WaveVariants.Length - 1);
        var wave = Balance.ForWave(waveIndex);
        EnemyStats stats = kind switch
        {
            EnemyKind.Crawler => new(wave.CrawlerHealth, 85, 4, 22),
            EnemyKind.Armored => new(wave.ArmorHealth, 65, 7, 26, Armored: true),
            EnemyKind.Runner => new(RunnerHealth[tier - 2], 150, 3, 16, 10),
            EnemyKind.Splitter => new(SplitterHealth[tier - 3], 75, 4, 24, 18),
            EnemyKind.Larva => new(LarvaHealth[tier - 3], 105, 2, 15, 10),
            EnemyKind.Tank => new(TankHealth[tier - 4], 32, 9, 32, 26, Armored: true),
            EnemyKind.Summoner => new(SummonerHealth[tier - 5], 65, 0, 24, 18),
            EnemyKind.Buffer => new(BufferHealth[tier - 6], 80, 0, 24, 18),
            EnemyKind.BroodLarva => new(BroodSpawn.LarvaHealth, BroodSpawn.LarvaSpeed, BroodSpawn.LarvaImpact, 16, 12),
            _ => throw new System.ArgumentOutOfRangeException(nameof(kind)),
        };
        double health = Balance.HealthMultiplier(waveIndex) * (difficulty?.EnemyHealth ?? 1);
        if (kind is not (EnemyKind.Crawler or EnemyKind.Armored or EnemyKind.BroodLarva) && waveIndex >= 10)
            health *= wave.CrawlerHealth / (double)Balance.Waves[9].CrawlerHealth;
        return stats with { Health = Balance.Scale(stats.Health, health),
            ContactDamage = Balance.Scale(stats.ContactDamage, Balance.DamageMultiplier(waveIndex) * (difficulty?.EnemyDamage ?? 1)) };
    }
}
