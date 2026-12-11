using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class Main
{
    private int _shield, _repairPerTick;
    private double _repairElapsed;

    private float FireRateMultiplier(float remaining, float duration) =>
        _research.Has(Tech.Overdrive) && (duration - remaining < 10 || remaining <= 10) ? 1.25f : 1f;

    private Module EffectiveWeapon(Module module) => module.DeviceScene switch
    {
        "PulseGun" when _research.Has(Tech.Pulse) => module with { TuningDamage = 2 },
        "Mortar" or "HeavyMortar" when _research.Has(Tech.Shells) => module with { BlastRadius = module.BlastRadius * 1.3f },
        _ => module
    };

    private Module EffectiveDevice(Module module) => module.DeviceScene switch
    {
        "MiningCore" or "Refinery" or "DeepRefinery" when _research.Has(Tech.Mining) => module with { Income = module.Income + 1 },
        "SoulCollector" when _research.Has(Tech.SoulGathering) => module with { BaseDescription = "Collect 22 souls for 1 RP. Unspent souls carry between waves." },
        "AmplifierCoil" when _research.Has(Tech.Coils) => module with { AdjacentDamage = module.AdjacentDamage + 1 },
        _ => module
    };

    private BoostLink[] EquippedBoostLinks() => _gardener ? GardenerPlants.GrowthLinks(_backpack) : _backpack.BoostLinks(_research.Has(Tech.TotemResonance));

    private int EquippedCount(string device) => _backpack.Items.Count(item => item.Module.DeviceScene == device);

    private void RefreshEquipmentStats()
    {
        _loadoutStats = _baseStats with { DruidPath = _research.DruidPath };
        foreach (var item in _backpack.Items)
            if (item.Module.Passive is { } passive)
                _loadoutStats = passive.Apply(_loadoutStats, item.PassiveWaveClears);
        _health = Math.Min(_health, MaxHealth);
    }

    private void PlayDeviceActivation(string scene, string animation = "activate")
    {
        foreach (var (item, device) in _devices)
        {
            if (item.Module.DeviceScene != scene) continue;
            var motion = device.GetNode<AnimationPlayer>("AnimationPlayer");
            motion.Play(animation);
            motion.Seek(0, update: true);
        }
    }

    private void TickRepairs(double seconds)
    {
        _repairElapsed += seconds;
        int ticks = (int)((_repairElapsed + 0.0001) / 5);
        if (ticks == 0) return;
        _repairElapsed -= ticks * 5;
        int repaired = Math.Min(MaxHealth, _health + ticks * _repairPerTick);
        if (repaired > _health)
            PlayDeviceActivation("RepairStation");
        _health = repaired;
    }

    private void TakeContactDamage(int damage, bool contact = true)
    {
        if (_revivalGrace > 0) return;
        if (contact) damage = Math.Max(0, damage - _loadoutStats.ContactReduction);
        if (_gamblerEffects != null) damage = _gamblerEffects.Absorb(damage);
        int absorbed = Math.Min(damage, _shield);
        _shield -= absorbed;
        if (absorbed > 0)
            PlayDeviceActivation("BufferArmor", _shield > 0 ? "absorb" : "shatter");
        _health = Math.Max(0, _health - (damage - absorbed));
        if (damage > absorbed && RecordedWave is { } wave)
            wave.LowestHealth = Math.Min(wave.LowestHealth, _health);
    }

    private BaseCombatStats LinkedStats(PlacedModule item, BoostLink[] links)
    {
        var stats = _loadoutStats;
        if (item.Module.Animal is AnimalKind kind)
        {
            bool resonance = links.Any(link => link.Weapon == item && link.Booster.Module == DruidTotems.SoulCollector);
            bool kinship = _research.Has(Tech.PackBond) && _backpack.Items.Count(placed => placed.Module.Animal == kind) >= 2;
            bool chorus = _research.Has(Tech.Menagerie) && _backpack.Items.Select(placed => placed.Module.Animal)
                .OfType<AnimalKind>().Distinct().Count() >= 3;
            bool eliteII = _research.Has(Tech.BeastCrest);
            stats = stats with
            {
                DruidPath = _research.DruidPath,
                AttackSpeedPercent = stats.AttackSpeedPercent + (resonance ? 15 : 0) + (_research.Has(Tech.QuickCall) ? 15 : 0)
                    + (kinship ? 10 : 0) + (chorus ? 15 : 0),
                BonusRange = stats.BonusRange + (_research.Has(Tech.TrailSense) ? 40 : 0),
                SummonHealth = stats.SummonHealth + (_research.Has(Tech.ThickHide) ? 6 : 0),
                HealOnKill = stats.HealOnKill + (_research.Has(Tech.Renewal) ? 2 : 0),
                SummonHealthMultiplier = eliteII ? 1.05m : 1m,
                SummonDamageMultiplier = eliteII ? 1.05m : _research.Has(Tech.PackWhistle) ? 1.10m : 1m,
                FirstEliteHitXp = _research.Has(Tech.Drill) ? 2 : 0,
                FirstStrike = _research.Has(Tech.FirstStrike),
                Backfill = _research.Has(Tech.Backfill),
                CritChancePercent = stats.CritChancePercent + (_research.Has(Tech.KeenEyes) ? 5 : 0),
                CritDamagePercent = stats.CritDamagePercent + (_research.Has(Tech.RazorClaws) ? 30 : 0),
                SwiftDeploy = _research.Has(Tech.SwiftDeploy),
                OffspringHealthFraction = _research.Has(Tech.SturdyOffspring) ? 0.35m : 0.25m,
                OffspringDamageFraction = _research.Has(Tech.SharpToothCub) ? 0.35m : 0.25m,
                DeathBurstRadius = _research.Has(Tech.WideBurst) ? 56 : 48,
                BlastLag = _research.Has(Tech.BlastLag)
            };
        }
        var druidSupport = DruidSupport.None;
        int fans = 0, arrays = 0;
        bool reactor = false;
        foreach (var link in links)
        {
            if (link.Weapon != item) continue;
            var booster = link.Booster.Module;
            druidSupport |= booster.RequiredStudy switch
            {
                Tech.EvolutionPath => DruidSupport.Crest,
                Tech.GuardianCharm => DruidSupport.Charm,
                Tech.BeastCrown => DruidSupport.Crown,
                Tech.SwarmPath => DruidSupport.Whistle,
                Tech.SplitNest => DruidSupport.Split,
                Tech.BurstSeed => DruidSupport.Burst,
                _ => DruidSupport.None
            };
            switch (booster.DeviceScene)
            {
                case "BarkWrap": stats = stats with { SummonHealth = stats.SummonHealth + 12 }; break;
                case "FangStone": stats = stats with { BonusDamage = stats.BonusDamage + 3 }; break;
                case "CallingDrum": stats = stats with { AttackSpeedPercent = stats.AttackSpeedPercent + 25 }; break;
                case "HuntMark": stats = stats with { FinisherDamage = stats.FinisherDamage + 6 }; break;
                case "SapChalice": stats = stats with { HealOnKill = stats.HealOnKill + 5 }; break;
                case "CoolingFan": fans++; break;
                case "FireControl": arrays++; break;
                case "OverloadReactor": reactor = true; break;
            }
        }
        return stats with
        {
            DruidSupport = druidSupport,
            AttackSpeedPercent = stats.AttackSpeedPercent + fans * 20 + (reactor ? 35 : 0),
            FinalMultiplier = reactor ? 1.15m : 1m,
            IndependentDamage = _research.Has(Tech.Independent) && !links.Any(link => link.Weapon == item) ? 6 : 0,
            CritChancePercent = Math.Min(100, stats.CritChancePercent + arrays * 20),
            CritDamagePercent = stats.CritDamagePercent + arrays * 25
        };
    }

    private void LaunchBolt(Vector2 start, Vector2 direction, decimal damage, float range,
        Knockback knockback, HashSet<Enemy>? volleyHits = null, GamblerShot? shot = null)
    {
        var bolt = PulseBoltScene.Instantiate<PulseBolt>();
        _actors.AddChild(bolt);
        bolt.Launch(start, direction, damage, range, knockback, volleyHits, card: shot != null);
        if (shot != null)
        {
            bolt.CardShot = shot;
            _gamblerArt!.AddFlightEffects(bolt, shot);
        }
        _pulseBolts.Add(bolt);
    }

    private void FireArc(Enemy first, Vector2 muzzle, decimal damage)
    {
        var visited = new HashSet<Enemy>();
        Vector2 previous = muzzle;
        int hop = 0;
        Enemy? target = first;
        foreach (int strength in new[] { 18, 12, 8, 6, 6 })
        {
            if (target == null) break;
            Vector2 contact = target.Position;
            var direction = previous.DirectionTo(contact);
            float delay = hop * 0.045f;
            bool repeat = visited.Contains(target);
            if (!repeat) DrawBeam(ArcPoints(previous, contact, hop), new Color("#b9a5ff"), Math.Max(1, 4 - hop), delay);
            Effect("arc_hit", contact, direction.Angle(), 2f - hop * 0.25f, delay);
            previous = contact;
            hop++;
            target.Hit(damage * strength / (repeat ? 36 : 18), direction);
            visited.Add(target);
            target = NearestEnemy(contact, 85, excluded: visited) ?? (hop < 3 && target.IsTargetable ? target : null);
        }
    }

    private static Vector2[] ArcPoints(Vector2 start, Vector2 end, int hop)
    {
        var normal = start.DirectionTo(end).Orthogonal();
        int segments = Mathf.Clamp(Mathf.CeilToInt(start.DistanceTo(end) / 12f), 3, 16);
        var points = new Vector2[segments + 1];
        points[0] = start;
        points[segments] = end;
        float amplitude = Mathf.Min(5 - hop, start.DistanceTo(end) / 8f);
        for (int i = 1; i < segments; i++)
        {
            float kink = (i % 2 == 0 ? 1 : -1) * (i % 3 == 0 ? 0.5f : 1f);
            points[i] = (start.Lerp(end, (float)i / segments) + normal * amplitude * kink).Round();
        }
        return points;
    }

    private void FireRail(Vector2 pivot, Vector2 muzzle, Vector2 direction, float range, decimal damage)
    {
        var hits = new List<(float Entry, Enemy Target)>();
        foreach (var enemy in _enemies)
        {
            if (!enemy.IsTargetable) continue;
            var offset = enemy.Position - pivot;
            float along = offset.Dot(direction);
            float across = offset.Cross(direction);
            float chord = enemy.HitRadius * enemy.HitRadius - across * across;
            if (chord < 0) continue;
            float half = Mathf.Sqrt(chord);
            float entry = Mathf.Max(0, along - half);
            if (along + half >= 0 && entry <= range)
                hits.Add((entry, enemy));
        }
        var end = pivot + direction * range;
        int pierced = 0;
        foreach (var hit in hits.OrderBy(hit => hit.Entry).Take(3))
        {
            var point = pivot + direction * hit.Entry;
            hit.Target.Hit(damage, direction);
            Effect("rail_hit", point, direction.Angle());
            if (++pierced == 3) end = point;
        }
        DrawBeam(new[] { muzzle, end }, new Color("#cff6ff"), 2, 0);
    }

    private void DrawBeam(Vector2[] points, Color color, float width, float delay)
    {
        var beam = new Line2D { Points = points, Width = width, Visible = delay == 0, DefaultColor = color, ZIndex = 2 };
        _actors.AddChild(beam);
        var fade = beam.CreateTween();
        if (delay > 0)
            fade.TweenCallback(Callable.From(beam.Show)).SetDelay(delay);
        fade.TweenProperty(beam, "modulate:a", 0f, 0.09);
        fade.TweenCallback(Callable.From(beam.QueueFree));
    }
}
