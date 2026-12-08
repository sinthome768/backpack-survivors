internal sealed record RunDifficulty(double EnemyHealth, double EnemyDamage, int PricePercent, int RecoveryPercent,
    bool DoubleFinalBoss = false)
{
    internal static readonly RunDifficulty[] Levels =
    {
        new(0.50, 0.50, 100, 100),
        new(0.70, 0.75, 100, 100),
        new(0.90, 0.90, 100, 100),
        new(1.00, 1.00, 100, 100),
        new(1.00, 1.00, 130, 100),
        new(1.00, 1.00, 130, 50, DoubleFinalBoss: true),
    };

    internal bool HasDoubleBoss(int waveIndex) => DoubleFinalBoss && waveIndex == Balance.Waves.Length - 1;

    internal int ShelfPrice(int cost) => (cost * PricePercent + 99) / 100;
    internal int ShelfPrice(Module module) => ShelfPrice(module.PurchasePrice);

    internal int Recover(int health, int maximum) =>
        health + ((maximum - health) * RecoveryPercent + 99) / 100;
}
