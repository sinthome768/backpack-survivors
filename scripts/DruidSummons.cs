using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum AnimalKind { Wolf, Bear, Raven, Cat }
internal enum DruidPath { None, Evolution, Swarm }

[Flags]
internal enum DruidSupport { None = 0, Crest = 1, Charm = 2, Crown = 4, Whistle = 8, Split = 16, Burst = 32 }

internal sealed record AnimalStats(int Health, int Damage, float AttackInterval, float SummonInterval, float Reach, float Speed);

internal static class DruidTotems
{
    internal static AnimalStats Stats(AnimalKind kind) => kind switch
    {
        AnimalKind.Wolf => new(30, 14, 0.78f, 10, 215, 155),
        AnimalKind.Bear => new(84, 24, 1.07f, 13, 82, 65),
        AnimalKind.Raven => new(17, 11, 1.24f, 16, 900, 245),
        _ => new(15, 18, 1.20f, 9, 270, 0)
    };

    internal static float SummonRate(BaseCombatStats stats) =>
        (1 + stats.AttackSpeedPercent / 100f) *
        (stats.DruidSupport.HasFlag(DruidSupport.Whistle) ? 1.35f : 1f) *
        (stats.DruidPath switch { DruidPath.Evolution => 1 / 1.35f, DruidPath.Swarm => 1 / 0.70f, _ => 1f });

    internal static int Capacity(AnimalKind kind) => kind switch
    {
        AnimalKind.Wolf => 2,
        AnimalKind.Bear => 1,
        _ => 3
    };

    internal static int Health(AnimalStats species, BaseCombatStats stats) =>
        BaseCombatStats.HealthLoss((species.Health + stats.SummonHealth + stats.BonusHealth) *
            stats.SummonHealthMultiplier * (stats.DruidPath == DruidPath.Swarm ? 0.60m : 1m));

    internal static decimal Damage(AnimalStats species, BaseCombatStats stats, int linkedDamage) =>
        (species.Damage + stats.BonusDamage + stats.IndependentDamage + linkedDamage)
        * (1 + stats.DamagePercent / 100m) * stats.FinalMultiplier * stats.SummonDamageMultiplier;

    internal static string Tooltip(Module module, BaseCombatStats stats, int linkedDamage = 0)
    {
        var species = Stats(module.Animal!.Value);
        string note = stats.DruidPath switch
        {
            DruidPath.Evolution => UiText.Format("Capacity {0} per totem", Capacity(module.Animal.Value)),
            DruidPath.None => UiText.Translate("Summoning slows when more than 10 animals are active."),
            _ => ""
        };
        return $"{module.Name}\n{module.Description}\n" +
            UiText.Format("HP {0}   Damage {1}", Health(species, stats), BaseCombatStats.HealthLoss(Damage(species, stats, linkedDamage))) + "\n" +
            UiText.Format("Summon {0:0.#}s   Attack {1:0.##}s", species.SummonInterval / SummonRate(stats), species.AttackInterval) +
            (note.Length > 0 ? "\n" + note : "");
    }

    internal static readonly Module[] Modules =
    {
        Totem(AnimalKind.Wolf, 15, "##", Rarity.Common, "Wolves intercept nearby enemies."),
        Totem(AnimalKind.Bear, 18, "##/##", Rarity.Rare, "Bears guard the totem. Every fourth hit strikes an area."),
        Totem(AnimalKind.Raven, 22, "#", Rarity.VeryRare, "Untargetable ravens dive at enemy support."),
        Totem(AnimalKind.Cat, 12, "#", Rarity.Uncommon, "Cats blink to the weakest enemy and vanish after striking.")
    };

    internal static readonly Module SoulCollector = new("Soul Collector", "S",
        "Collect 25 souls for 1 RP. Unspent souls carry between waves.", new Color("#a9dac6"), 8,
        "SoulCollector", ModuleCategory.Economy, Footprint: "#",
        Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/soul-collector.svg"));

    internal static readonly Module[] Supports =
    {
        Support("Bark Wrap", "BarkWrap", "bark-wrap", 8, "#", Rarity.Common, "Linked summons: +12 HP."),
        Support("Fang Stone", "FangStone", "fang-stone", 10, "#", Rarity.Uncommon, "Linked summons: +3 attack."),
        Support("Calling Drum", "CallingDrum", "calling-drum", 14, "##", Rarity.Uncommon, "Linked totems: +25% summon rate."),
        Support("Hunt Mark", "HuntMark", "hunt-mark", 13, "#", Rarity.Rare, "Linked hits: +6 damage at 20 HP or less."),
        Support("Blood Sigil", "SapChalice", "sap-chalice", 16, "##", Rarity.Rare, "Linked summons: heal 5 HP on a killing strike."),
        Support("Training Stand", "BeastCrest", "beast-crest", 12, "#", Rarity.Uncommon, "Linked animals gain 1 extra XP per kill.", Tech.EvolutionPath),
        Support("Guardian Charm", "GuardianCharm", "sap-chalice", 14, "#", Rarity.Rare, "Linked animals restore 15% HP upon evolving.", Tech.GuardianCharm),
        Support("Beast Crown", "BeastCrown", "hunt-mark", 17, "#", Rarity.Rare, "Linked level 4 and 5 animals deal 10% more damage.", Tech.BeastCrown),
        Support("Breeding Nest", "PackWhistle", "pack-whistle", 12, "#", Rarity.Uncommon, "Linked totems summon 35% faster.", Tech.SwarmPath),
        Support("Split Nest", "SplitNest", "fang-stone", 14, "#", Rarity.Rare, "Linked animals split into 2 offspring when killed.", Tech.SplitNest),
        Support("Burst Seed", "BurstSeed", "calling-drum", 17, "#", Rarity.Rare, "Linked death burst\n100% ATK", Tech.BurstSeed)
    };

    private static Module Support(string name, string scene, string icon, int cost, string shape, Rarity tier, string effect,
        Tech? requiredStudy = null) =>
        new Module(name, name[..1], effect, new Color("#b7c698"), cost, scene, ModuleCategory.Enhancement,
            Footprint: shape, Tier: tier, Icon: GD.Load<Texture2D>($"res://assets/ui/pixel-svg/{icon}.svg"))
            { TotemSupport = true, RequiredStudy = requiredStudy };

    private static Module Totem(AnimalKind kind, int price, string footprint, Rarity tier, string description) =>
        new Module($"{kind} Totem", kind.ToString()[..1], description, new Color("#b7c698"), price,
            $"{kind}Totem", ModuleCategory.Weapon, Footprint: footprint, Tier: tier,
            Icon: GD.Load<Texture2D>($"res://assets/ui/pixel-svg/{kind.ToString().ToLowerInvariant()}-totem.svg"))
            { Animal = kind };
}

public partial class Main
{
    private const int FullSummonRateCount = 10;

    private sealed class Totem(PlacedModule item, AnimalKind kind, Node2D device, BaseCombatStats stats, int linkedDamage)
    {
        internal readonly PlacedModule Item = item;
        internal readonly AnimalKind Kind = kind;
        internal int Live;
        internal readonly Node2D Device = device;
        internal readonly BaseCombatStats Stats = stats;
        internal readonly int LinkedDamage = linkedDamage;
        internal double Remaining = 1;
        internal float SinceBirth;
        internal double TimeToBirth(double rate)
        {
            var clip = Motion.GetAnimation("summon");
            double contact = clip.TrackGetKeyTime(0, clip.GetMeta("spawn_frame").AsInt32());
            return Pending ? Math.Max(0, contact - Motion.CurrentAnimationPosition)
                : Math.Max(0, Remaining) / rate + contact;
        }
        internal int Count;
        internal bool Pending;
        private bool _backfillUsed;

        internal void ReleaseSlot()
        {
            Live--;
            if (!Stats.Backfill || _backfillUsed) return;
            Remaining = Math.Max(0, Remaining) * 0.85;
            _backfillUsed = true;
        }

        internal void ChargeNextSummon()
        {
            Remaining += DruidTotems.Stats(Kind).SummonInterval;
            _backfillUsed = false;
        }
        internal readonly AnimationPlayer Motion = device.GetNode<AnimationPlayer>("AnimationPlayer");
    }

    private ProgressBar _summonProgress = null!;
    private AnimalBattlePreview _animalExperience = null!;
    private Control _elitePreviewsLayer = null!;
    private readonly List<AnimalBattlePreview> _eliteAnimalPreviews = new();
    private Totem? _previewTotem;

    private int SummonLoad() => _animals.Count(animal => animal.Health > 0) + _totems.Count(totem => totem.Pending);

    private double SummonRate(Totem totem, int summonLoad)
    {
        double rate = totem.Count == 0 && !totem.Pending
            ? 1 + totem.Stats.AttackSpeedPercent / 100f
            : DruidTotems.SummonRate(totem.Stats);
        double excess = totem.Stats.DruidPath == DruidPath.None ? Math.Max(0, summonLoad - FullSummonRateCount) : 0;
        return rate * FireRateMultiplier(_time, _activeWave.Seconds) / (1 + 0.5 * excess * excess);
    }

    private void UpdateSummonPreview()
    {
        _summonProgress.Visible = _previewTotem != null;
        if (_previewTotem is not { } t) return;
        var center = _summonProgress.GetParent<Control>().GetGlobalTransform().AffineInverse() * t.Device.GlobalPosition;
        _summonProgress.Position = (center - new Vector2(_summonProgress.Size.X / 2, 30)).Round();
        bool full = t.Stats.DruidPath == DruidPath.Evolution && t.Live >= DruidTotems.Capacity(t.Kind);
        double remaining = full ? double.PositiveInfinity : t.TimeToBirth(SummonRate(t, SummonLoad()));
        _summonProgress.Value = t.SinceBirth / Math.Max(0.001, t.SinceBirth + remaining);
    }

    private void UpdateAnimalExperience()
    {
        if (_research.DruidPath != DruidPath.Evolution || _previewTotem != null)
        {
            _animalExperience.Hide();
            return;
        }
        Vector2 pointer = _actors.GetLocalMousePosition();
        AnimalGuard? hovered = null;
        float best = 24 * 24;
        foreach (var animal in _animals)
        {
            if (animal.Health <= 0) continue;
            float distance = pointer.DistanceSquaredTo(animal.Position - new Vector2(0, 12));
            if (distance > best) continue;
            hovered = animal;
            best = distance;
        }
        if (hovered == null) _animalExperience.Hide();
        else _animalExperience.ShowAnimal(hovered);
    }

    private void UpdateEliteAnimalPreviews()
    {
        int shown = 0;
        if (_previewTotem is { Stats.DruidPath: DruidPath.Evolution } totem)
        {
            var field = _elitePreviewsLayer.GetParent<Control>();
            var arena = new Rect2(-field.Position, field.GetParent<Control>().Size).Grow(-4);
            foreach (var animal in _animals)
            {
                if (animal.Source != totem.Item || animal.Health <= 0) continue;
                if (shown == _eliteAnimalPreviews.Count)
                {
                    var scene = GD.Load<PackedScene>(_animalExperience.SceneFilePath);
                    var instance = scene.Instantiate<AnimalBattlePreview>();
                    _elitePreviewsLayer.AddChild(instance);
                    _eliteAnimalPreviews.Add(instance);
                }
                var preview = _eliteAnimalPreviews[shown];
                preview.ShowAnimal(animal, arena);
                while (preview.StatusRect.Intersects(_summonProgress.GetRect()) ||
                    _eliteAnimalPreviews.Take(shown).Any(other => preview.StatusRect.Intersects(other.StatusRect)))
                    preview.RaiseStatus();
                shown++;
            }
        }
        for (int i = shown; i < _eliteAnimalPreviews.Count; i++)
            _eliteAnimalPreviews[i].Hide();
    }

    private bool _vanguardAvailable;
    private readonly List<Totem> _totems = new();
    private readonly List<AnimalGuard> _animals = new();

    private AnimalGuard? NearestGuard(Vector2 position)
    {
        AnimalGuard? nearest = null;
        float best = 100 * 100;
        foreach (var animal in _animals)
        {
            if (!animal.CanTakeHit) continue;
            float distance = position.DistanceSquaredTo(animal.Position);
            if (distance > best) continue;
            nearest = animal;
            best = distance;
        }
        return nearest;
    }

    private void TickSummons(float dt)
    {
        if (_totems.Count == 0) return;
        int summonLoad = _research.DruidPath == DruidPath.None ? SummonLoad() : 0;
        foreach (var totem in _totems)
        {
            int openSlots = totem.Stats.DruidPath == DruidPath.Evolution ? DruidTotems.Capacity(totem.Kind) - totem.Live : int.MaxValue;
            if (openSlots <= 0)
            {
                if (!totem.Motion.IsPlaying()) totem.Motion.Play("idle");
                continue;
            }
            totem.SinceBirth += dt;
            totem.Remaining -= dt * SummonRate(totem, summonLoad);
            if (totem.Remaining <= 0 && !totem.Pending)
            {
                totem.ChargeNextSummon();
                totem.Motion.Play("summon");
                totem.Motion.Advance(0);
                totem.Pending = true;
                summonLoad++;
            }
            if (!totem.Pending)
            {
                if (!totem.Motion.IsPlaying()) totem.Motion.Play("idle");
                continue;
            }
            var clip = totem.Motion.GetAnimation("summon");
            if (totem.Motion.IsPlaying() && totem.Motion.CurrentAnimationPosition <
                clip.TrackGetKeyTime(0, clip.GetMeta("spawn_frame").AsInt32())) continue;
            totem.Pending = false;
            totem.SinceBirth = 0;
            var origin = _actors.ToLocal(totem.Device.GetNode<Marker2D>("SummonOrigin").GlobalPosition);
            int births = 1;
            if (_vanguardAvailable && totem.Kind == AnimalKind.Wolf)
            {
                births = Math.Min(2, openSlots);
                _vanguardAvailable = false;
                summonLoad += births - 1;
            }
            for (int i = 0; i < births; i++)
            {
                var rest = origin + Vector2.Right.Rotated(totem.Count++ * 2.4f) * (18 + totem.Count % 3 * 7);
                totem.Item.AnimalExperience.TryDequeue(out int experience);
                _animals.Add(new AnimalGuard(totem.Kind, totem.Stats, totem.LinkedDamage, origin, rest, _actors, _random,
                    totem.Item, experience));
                _codex.Mark(CodexProgress.Animal(totem.Kind, _animals[^1].Level));
                totem.Live++;
            }
        }
        foreach (var animal in _animals)
        {
            if (animal.Health <= 0) continue;
            int previous = animal.Level;
            animal.Advance(dt, _enemies);
            for (int level = previous + 1; level <= animal.Level; level++)
                _codex.Mark(CodexProgress.Animal(animal.Kind, level));
        }
    }

    private void ResolveAnimalDeaths()
    {
        for (int i = _animals.Count - 1; i >= 0; i--)
        {
            var animal = _animals[i];
            if (animal.Health > 0) continue;
            _animals.RemoveAt(i);
            var totem = _totems.Find(t => t.Item == animal.Source);
            if (!animal.IsOffspring) totem?.ReleaseSlot();
            if (animal.IsOffspring || animal.Stats.DruidPath != DruidPath.Swarm) continue;
            if (animal.Stats.DruidSupport.HasFlag(DruidSupport.Burst))
            {
                float radius = animal.Stats.DeathBurstRadius;
                Effect("mortar_blast", animal.Position, 0, 2 * radius / 48);
                foreach (var enemy in _enemies)
                {
                    if (!enemy.IsTargetable || enemy.Position.DistanceTo(animal.Position) > radius + enemy.HitRadius) continue;
                    int before = enemy.CurrentHealth;
                    enemy.Hit(animal.AttackDamage, animal.Position.DirectionTo(enemy.Position));
                    if (animal.Stats.BlastLag && enemy.IsAlive && enemy.CurrentHealth < before)
                        enemy.ApplyStasis(1.2f);
                }
            }
            if (!animal.Stats.DruidSupport.HasFlag(DruidSupport.Split)) continue;
            const int offspringCount = 2;
            for (int child = 0; child < offspringCount; child++)
            {
                var point = animal.Position + Vector2.Right.Rotated(Mathf.Tau * child / offspringCount) * 12;
                _animals.Add(new AnimalGuard(animal.Kind, animal.Stats, animal.LinkedDamage, point, point,
                    _actors, _random, animal.Source, offspring: true));
            }
        }
    }

    private void StoreSurvivingAnimals()
    {
        if (_research.DruidPath != DruidPath.Evolution) return;
        foreach (var totem in _totems)
        foreach (var animal in _animals.Where(a => a.Source == totem.Item && a.Health > 0).OrderByDescending(a => a.Experience))
            totem.Item.AnimalExperience.Enqueue(animal.Experience);
    }
}
