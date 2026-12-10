using System.Linq;
using Godot;

public partial class Main
{
    private SpecialEnemyKind? _previousElite;
    private SpecialEnemyEncounter? _elite, _boss;
    private Enemy? _eliteActor;
    private Vector2 _eliteEntrance;

    private Vector2 EnemyContact(Vector2 position) =>
        _actors.ToLocal(_formation.NearestContact(_actors.ToGlobal(position)));

    private Enemy SpawnEnemy(EnemyKind kind, Vector2 position, bool generated = false)
    {
        var stats = EnemyRoster.Stats(kind, _wave, _difficulty);
        var scene = EnemyVariantScenes.TryGetValue(kind.ToString(), out var variant) ? variant : EnemyScene;
        var enemy = scene.Instantiate<Enemy>();
        _actors.AddChild(enemy);
        enemy.Configure(kind, stats, position, EnemyContact(position), SpawnCenter, grantsRewards: !generated);
        if (kind == EnemyKind.Tank) enemy.TargetVisibleDevice(_formation.NearestVisibleContact);
        AddEnemy(enemy);
        if (generated) _generatedEnemies++;
        return enemy;
    }

    private void AddEnemy(Enemy enemy)
    {
        enemy.IncomingMultiplier = _research.Has(enemy.IsArmored ? Tech.Armor : Tech.Swarm) ? 1.15m : 1m;
        if (enemy.IsArmored) enemy.IncomingMultiplier *= 1 + _loadoutStats.ArmoredDamagePercent / 100m;
        enemy.Damaged += ShowDamage;
        _enemies.Add(enemy);
        _codex.Mark(CodexProgress.Foe(enemy), Discovery.Seen);
    }

    private void PrepareEncounter()
    {
        _eliteActor = null;
        _elite = SpecialEnemyWaves.PickElite(_wave, _random, _previousElite, _difficulty);
        if (_elite is { } elite) _previousElite = elite.Kind;
        _boss = SpecialEnemyWaves.PickBoss(_wave, _random, _difficulty);
        if (_boss is not { } boss) return;
        _lastBatchStart = _random.RandiRange(0, SpawnPoints.Length - 1);
        SpawnEncounter(boss, SpawnPoints[_lastBatchStart]);
        var oppositeEntrance = SpawnPoints[(_lastBatchStart + SpawnPoints.Length / 2) % SpawnPoints.Length];
        if (_difficulty.HasDoubleBoss(_wave))
        {
            var secondKind = boss.Kind == SpecialEnemyKind.FaultDrill ? SpecialEnemyKind.BroodQueen : SpecialEnemyKind.FaultDrill;
            SpawnEncounter(SpecialEnemyWaves.BossEncounter(secondKind, _wave, _difficulty), oppositeEntrance);
        }
        if (_elite is { } companion)
        {
            _eliteEntrance = oppositeEntrance;
            _eliteActor = SpawnEncounter(companion, _eliteEntrance);
        }
    }

    private Enemy SpawnEncounter(SpecialEnemyEncounter encounter, Vector2 entrance)
    {
        var arena = new SpecialEnemyArena(SpawnCenter, SpawnPoints, EnemyContact);
        var enemy = SpecialEnemyScene.Instantiate<Enemy>();
        _actors.AddChild(enemy);
        enemy.ConfigureSpecial(encounter, entrance, arena);
        enemy.Special!.BroodHatched += SpawnBrood;
        AddEnemy(enemy);
        return enemy;
    }

    private void SpawnResonatorCompanion(int index)
    {
        var entrance = _eliteEntrance;
        var tangent = (entrance - SpawnCenter).Orthogonal().Normalized();
        float offset = (index - 1.5f) * SpawnSpacing;
        SpawnEnemy(EnemyKind.Crawler, (entrance + tangent * offset).Round());
    }

    private void UpdateEnemyResonance()
    {
        if (_eliteActor?.Special is not { Kind: SpecialEnemyKind.Resonator } resonator) return;
        var crawlers = _enemies.Select((enemy, index) => (enemy, index))
            .Where(entry => entry.enemy.IsAlive && entry.enemy.Special == null && entry.enemy.Kind == EnemyKind.Crawler);
        var affected = resonator.ResonatingCrawlers(crawlers.Select(entry => (entry.index, entry.enemy.Position))).ToArray();
        foreach (var (enemy, index) in crawlers) enemy.Resonating = affected.Contains(index);
        _eliteActor.Resonating = affected.Length > 0;
    }

    private void SpawnBrood(BroodSpawn brood)
    {
        foreach (var entrance in new[] { brood.Left, brood.Right })
        {
            var tangent = (entrance - SpawnCenter).Orthogonal().Normalized();
            for (int i = 0; i < BroodSpawn.LarvaePerSide; i++)
            {
                var offset = (i - (BroodSpawn.LarvaePerSide - 1) * 0.5f) * 24f;
                SpawnEnemy(EnemyKind.BroodLarva, (entrance + tangent * offset).Round(), generated: true);
            }
        }
    }

    private void SpawnLarvae(Enemy parent)
    {
        var origin = parent.ActionOrigin is { } feet ? feet - new Vector2(0, 6) : parent.Position;
        const int count = 3;
        for (int i = 0; i < count; i++)
        {
            var offset = Vector2.Right.Rotated(Mathf.Tau * i / count) * 12;
            SpawnEnemy(EnemyKind.Larva, origin + offset, generated: true);
        }
    }

    private void AdvanceEnemyAbilities(float dt)
    {
        // Newly summoned enemies join combat on the following movement tick.
        int count = _enemies.Count;
        for (int i = 0; i < count; i++)
        {
            var caster = _enemies[i];
            if (!caster.AdvanceAbility(dt)) continue;
            if (caster.Kind == EnemyKind.Summoner)
                caster.PlayAbility(() => SummonFrom(caster));
            else if (_enemies.Any(CanReceiveEmpowerment))
                caster.PlayAbility(() => EmpowerFrom(caster));
        }
    }

    private void SummonFrom(Enemy caster)
    {
        var kind = _random.RandiRange(1, 4) == 1 ? EnemyKind.Armored : EnemyKind.Crawler;
        var inward = caster.Position.DirectionTo(EnemyContact(caster.Position));
        var position = caster.ActionOrigin is { } feet
            ? feet - new Vector2(0, kind == EnemyKind.Armored ? 16 : 10)
            : caster.Position + inward * 14;
        SpawnEnemy(kind, position, generated: true);
    }

    private static bool CanReceiveEmpowerment(Enemy enemy) => enemy.IsAlive && enemy.Special == null && !enemy.IsSupport;

    private void EmpowerFrom(Enemy caster)
    {
        var allies = _enemies.Where(CanReceiveEmpowerment).ToList();
        int targetCount = Mathf.Min(3, allies.Count);
        for (int target = 0; target < targetCount; target++)
        {
            int pick = _random.RandiRange(0, allies.Count - 1);
            var ally = allies[pick];
            if (caster.ActionOrigin is { } source)
                DrawBeam(new[] { source, ally.Position }, new Color("#c799ec"), 1.5f, 0);
            caster.EmpowerAlly(ally, BuffReceiveScene);
            allies.RemoveAt(pick);
        }
    }
}
