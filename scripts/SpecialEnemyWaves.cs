using Godot;

internal readonly record struct SpecialEnemyEncounter(SpecialEnemyKind Kind, int Health, int Experience, double DamageMultiplier = 1);

internal static class SpecialEnemyWaves
{
    internal const float EliteArrival = 20f;
    internal const int CrawlerEscort = 4;

    private static readonly SpecialEnemyKind[] Elites =
        { SpecialEnemyKind.Charger, SpecialEnemyKind.Plateback, SpecialEnemyKind.Resonator };

    internal static SpecialEnemyEncounter? PickBoss(int waveIndex, RandomNumberGenerator random, RunDifficulty? difficulty = null)
    {
        if (!Balance.HasBoss(waveIndex)) return null;
        var kind = random.RandiRange(0, 1) == 0 ? SpecialEnemyKind.FaultDrill : SpecialEnemyKind.BroodQueen;
        return BossEncounter(kind, waveIndex, difficulty);
    }

    internal static SpecialEnemyEncounter BossEncounter(SpecialEnemyKind kind, int waveIndex, RunDifficulty? difficulty)
    {
        bool drill = kind == SpecialEnemyKind.FaultDrill;
        return new(kind,
            Balance.Scale(drill ? 5850 : 4950, Balance.HealthMultiplier(waveIndex) * (difficulty?.EnemyHealth ?? 1)), 31,
            Balance.DamageMultiplier(waveIndex) * (difficulty?.EnemyDamage ?? 1));
    }

    internal static SpecialEnemyEncounter? PickElite(int waveIndex, RandomNumberGenerator random, SpecialEnemyKind? previousElite, RunDifficulty? difficulty = null)
    {
        if (!Balance.HasElite(waveIndex)) return null;
        int excluded = previousElite is { } previous ? System.Array.IndexOf(Elites, previous) : -1;
        int draw = random.RandiRange(0, excluded < 0 ? Elites.Length - 1 : Elites.Length - 2);
        if (excluded >= 0 && draw >= excluded) draw++;
        var kind = Elites[draw];
        return new(kind, EliteHealth(kind, waveIndex, difficulty), waveIndex == 8 ? 4 : 8,
            Balance.DamageMultiplier(waveIndex) * (difficulty?.EnemyDamage ?? 1));
    }

    internal static int EliteHealth(SpecialEnemyKind kind, int waveIndex, RunDifficulty? difficulty = null)
    {
        int health = kind switch
        {
            SpecialEnemyKind.Charger => waveIndex == 8 ? 420 : 630,
            SpecialEnemyKind.Plateback => waveIndex == 8 ? 450 : 680,
            _ => waveIndex == 8 ? 370 : 550,
        };
        return Balance.Scale(health, Balance.HealthMultiplier(waveIndex) * (difficulty?.EnemyHealth ?? 1));
    }
}
