internal readonly record struct Wave(int Seconds, int DensityBasis, int CrawlerHealth, int ArmorHealth,
    int PeakDirections, bool TimedElite = false, float FirstWarning = 0.12f)
{
    public float EnemiesPerSecond => (float)DensityBasis / Seconds;
}

internal static class Balance
{
    public const float PulseInterval = 0.45f;
    public const int PulseDamage = 8, PulsePrice = 15;
    public const int MortarDamage = 25, MortarPrice = 16;
    public const int HeavyDamage = 55, HeavyPrice = 20;

    public static int BaseGold(int waveIndex) => 10 + 3 * waveIndex / 2;
    public static readonly Wave[] Waves =
    {
        new(27, 23, 8, 16, 1),
        new(30, 28, 15, 30, 1),
        new(33, 35, 26, 52, 1),
        new(36, 43, 36, 72, 2),
        new(45, 42, 47, 94, 2),
        new(42, 62, 54, 108, 2),
        new(49, 61, 60, 120, 2),
        new(48, 80, 67, 134, 3),
        new(51, 94, 78, 156, 4, TimedElite: true),
        new(55, 73, 84, 168, 3),
        new(59, 115, 108, 216, 4, TimedElite: true),
        new(58, 109, 100, 200, 4),
        new(57, 132, 92, 184, 4),
        new(60, 120, 116, 232, 4),
        new(61, 99, 116, 232, 3, FirstWarning: 0.8f),
    };

    public static int EndlessNumber(int waveIndex) => System.Math.Max(0, waveIndex + 1 - Waves.Length);

    public static bool HasElite(int waveIndex) => waveIndex < Waves.Length
        ? Waves[waveIndex].TimedElite : EndlessNumber(waveIndex) % 5 == 0;

    public static bool HasBoss(int waveIndex) => waveIndex < Waves.Length
        ? waveIndex == Waves.Length - 1 : EndlessNumber(waveIndex) % 10 == 0;

    public static int Scale(int value, double multiplier) =>
        (int)System.Math.Min(int.MaxValue, System.Math.Round(value * multiplier, System.MidpointRounding.AwayFromZero));

    // Waves 6–15 add one percentage point per wave. Endless keeps its own progression.
    public static double HealthMultiplier(int waveIndex) => waveIndex < Waves.Length
        ? 1 + System.Math.Max(0, waveIndex + 1 - 5) / 100.0
        : System.Math.Pow(1.06, EndlessNumber(waveIndex));
    public static double DamageMultiplier(int waveIndex) => 1 + 0.025 * EndlessNumber(waveIndex);

    public static Wave ForWave(int waveIndex)
    {
        if (waveIndex < Waves.Length) return Waves[waveIndex];
        int n = EndlessNumber(waveIndex);
        var basis = Waves[^2];
        int count = Scale(basis.DensityBasis, 1 + 0.04 * n);
        if (n % 7 == 0) count = Scale(count, n < 21 ? 2 : 1.5);
        return basis with
        {
            DensityBasis = count,
            TimedElite = HasElite(waveIndex) && !HasBoss(waveIndex),
            FirstWarning = HasBoss(waveIndex) ? 0.8f : basis.FirstWarning,
        };
    }
}
