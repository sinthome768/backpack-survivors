using System;
using System.Collections.Generic;
using System.Linq;

internal sealed class ShopStock
{
    public const int PerShelf = 3;
    public const int SlotCount = PerShelf * 2;
    public const int RefreshCost = 2;

    internal Random RandomSource { get; set; } = Random.Shared;
    private readonly PlacedModule?[] _offers = new PlacedModule?[SlotCount];
    private readonly bool[] _locks = new bool[SlotCount];
    public PlacedModule? this[int index] => _offers[index];
    public bool Locked(int index) => _locks[index];
    public void ToggleLock(int index)
    {
        if (_offers[index] != null) _locks[index] = !_locks[index];
    }

    public void Take(int index)
    {
        _offers[index] = null;
        _locks[index] = false;
    }

    private bool _firstShop = true;

    public void Reset()
    {
        Array.Clear(_offers);
        Array.Clear(_locks);
        _firstShop = true;
    }

    private static readonly int[,] Weights =
    {
        {78,20,2,0}, {72,24,4,0}, {65,28,7,0}, {58,31,10,1}, {51,33,14,2},
        {44,35,18,3}, {37,36,22,5}, {30,37,26,7}, {24,36,30,10}
    };

    internal bool Druid { get; set; }
    internal bool Gambler { get; set; }
    internal bool Gardener { get; set; }
    private bool Available(Module m) => m.Role == ModuleRole.Shared ||
        m.Role == (Druid ? ModuleRole.Druid : ModuleRole.Engineer);

    public Module RandomUpgrade()
    {
        if (Druid || Gardener) throw new InvalidOperationException("The druid has no upgraded stock.");
        var weapons = Module.Catalog.Concat(Module.Expansion).Concat(ResearchProgress.Equipment)
            .Where(m => m.IsWeapon && Available(m)).ToArray();
        return weapons[RandomSource.Next(weapons.Length)].Upgrade();
    }

    public void Refresh(ResearchProgress research, int wavesCleared)
    {
        if (Gardener)
        {
            var seeds = GardenerPlants.ShopPool(research.Tier);
            for (int i = 0; i < SlotCount; i++)
                if (!_locks[i]) _offers[i] = new PlacedModule(seeds[_firstShop ? i % seeds.Length : RandomSource.Next(seeds.Length)], default);
            _firstShop = false;
            return;
        }
        int equipmentTier = Druid || Gambler ? 4 : research.Tier;
        var pool = Module.Catalog.Concat(Module.Expansion.Where(m => (int)m.Tier < equipmentTier))
            .Concat(ResearchProgress.Equipment.Take(research.Tier switch { 1 => 0, 2 => 1, _ => 3 }))
            .Where(Available).ToList();
        if (Gambler)
        {
            pool.RemoveAll(m => m.Income > 0 || m.Science > 0);
            pool.Add(ResearchProgress.Equipment.Single(m => m.DeviceScene == "HeavyMortar"));
            pool.Add(GamblerKit.Cards);
            pool.Add(GamblerKit.Revolver);
            pool.AddRange(GamblerKit.Modules.Where(m => m.RequiredStudy is Tech tech && research.Has(tech)));
        }
        if (Druid)
        {
            pool.AddRange(DruidTotems.Modules);
            pool.Add(DruidTotems.SoulCollector);
            pool.AddRange(DruidTotems.Supports.Where(m => m.RequiredStudy is not { } study || research.Has(study)));
        }
        int minimumUpgrade = !Druid && research.Tier == 4 ? 1 : 0;
        bool upgradedStock = !Druid && research.Has(Tech.UpgradedStock);
        var row = Math.Clamp(wavesCleared, 1, Weights.GetLength(0)) - 1;
        var groups = pool.GroupBy(m => m.Tier).OrderBy(g => g.Key).ToArray();
        int Weight(Rarity tier) => Druid ? Math.Max(1, Weights[row, (int)tier]) : Weights[row, (int)tier];
        int total = groups.Sum(g => Weight(g.Key));
        var starters = Array.Empty<Module>();
        if (_firstShop)
            starters = Gambler
                ? Module.Catalog.Where(m => m.Income == 0 && m.Science == 0).Append(GamblerKit.Cards).Append(GamblerKit.Revolver).ToArray()
                : Druid
                ? new[] { DruidTotems.Modules[0], DruidTotems.SoulCollector, Module.Catalog.Single(m => m.DeviceScene == "Refinery") }
                : Module.Catalog.ToArray();
        RandomSource.Shuffle(starters);
        _firstShop = false;
        for (int i = 0; i < SlotCount; i++)
        {
            if (_locks[i]) continue;
            Module offer;
            if (i < starters.Length) offer = starters[i];
            else
            {
                int roll = RandomSource.Next(total);
                var group = groups.First(g => (roll -= Weight(g.Key)) < 0);
                offer = group.ElementAt(RandomSource.Next(group.Count()));
            }
            if (Gambler)
                offer = offer.DeviceScene switch
                {
                    "Mortar" => offer with { BaseDamage = 22, BaseInterval = 1.35f, DamageScalingPercent = 80 },
                    "HeavyMortar" => offer with { BaseDamage = 50, BaseInterval = 1.65f, DamageScalingPercent = 60 },
                    _ => offer
                };
            if (offer.IsWeapon)
            {
                int rolledUpgrade = upgradedStock ? RandomSource.Next(1000) switch
                {
                    < 700 => 0,
                    < 900 => 1,
                    < 970 => 2,
                    < 995 => 3,
                    _ => 4
                } : 0;
                int upgradeLevel = Math.Max(minimumUpgrade, rolledUpgrade);
                for (int level = offer.UpgradeLevel; level < upgradeLevel; level++)
                    offer = offer.Upgrade();
            }
            if (research.Has(Tech.Compact) && offer.DeviceScene == "SampleAnalyzer")
                offer = offer with { Footprint = "##" };
            _offers[i] = new PlacedModule(offer, default);
        }
    }
}
