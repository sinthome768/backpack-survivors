using System;
using System.Collections.Generic;
using Godot;

internal enum AnimalKind { Wolf, Bear, Raven, Cat }

internal sealed record AnimalStats(int Health, int Damage, float AttackInterval, float SummonInterval, float Reach, float Speed);

internal static class DruidTotems
{
    internal static AnimalStats Stats(AnimalKind kind) => kind switch
    {
        AnimalKind.Wolf => new(32, 10, 0.95f, 9, 215, 155),
        AnimalKind.Bear => new(90, 17, 1.30f, 11, 82, 65),
        AnimalKind.Raven => new(18, 8, 1.5f, 14, 900, 245),
        _ => new(16, 13, 1.45f, 8, 270, 0)
    };

    internal static decimal Damage(AnimalStats species, BaseCombatStats stats, int linkedDamage) =>
        (species.Damage + stats.BonusDamage + stats.IndependentDamage + linkedDamage)
        * (1 + stats.DamagePercent / 100m) * stats.FinalMultiplier;

    internal static string Tooltip(Module module, BaseCombatStats stats, int linkedDamage = 0)
    {
        var species = Stats(module.Animal!.Value);
        return $"{module.Name}\n{module.Description}\n" +
            UiText.Format("HP {0}   Damage {1}", species.Health + stats.SummonHealth + stats.BonusHealth,
                BaseCombatStats.HealthLoss(Damage(species, stats, linkedDamage))) + "\n" +
            UiText.Format("Summon {0:0.#}s   Attack {1:0.##}s",
                species.SummonInterval / (1 + stats.AttackSpeedPercent / 100f), species.AttackInterval);
    }

    internal static readonly Module[] Modules =
    {
        Totem(AnimalKind.Wolf, 15, "##", Rarity.Common, "Wolves intercept nearby enemies."),
        Totem(AnimalKind.Bear, 18, "##/##", Rarity.Rare, "Bears guard the totem. Every fourth hit strikes an area."),
        Totem(AnimalKind.Raven, 22, "#", Rarity.VeryRare, "Untargetable ravens dive at enemy support."),
        Totem(AnimalKind.Cat, 12, "#", Rarity.Uncommon, "Cats blink to the weakest enemy and vanish after striking.")
    };

    internal static readonly Module SoulCollector = new("Soul Collector", "S",
        "Collect 20 souls for 1 RP. Unspent souls carry between waves.", new Color("#a9dac6"), 8,
        "SoulCollector", ModuleCategory.Economy, Footprint: "#",
        Icon: GD.Load<Texture2D>("res://assets/ui/pixel-svg/soul-collector.svg"));

    internal static readonly Module[] Supports =
    {
        Support("Bark Wrap", "BarkWrap", "bark-wrap", 8, "#", Rarity.Common, "Linked summons: +12 HP."),
        Support("Fang Stone", "FangStone", "fang-stone", 10, "#", Rarity.Uncommon, "Linked summons: +3 attack."),
        Support("Calling Drum", "CallingDrum", "calling-drum", 14, "##", Rarity.Uncommon, "Linked totems: +25% summon rate."),
        Support("Hunt Mark", "HuntMark", "hunt-mark", 13, "#", Rarity.Rare, "Linked hits: +6 damage at 20 HP or less."),
        Support("Blood Sigil", "SapChalice", "sap-chalice", 16, "##", Rarity.Rare, "Linked summons: heal 5 HP on a killing strike.")
    };

    private static Module Support(string name, string scene, string icon, int cost, string shape, Rarity tier, string effect) =>
        new Module(name, name[..1], effect, new Color("#b7c698"), cost, scene, ModuleCategory.Enhancement,
            Footprint: shape, Tier: tier, Icon: GD.Load<Texture2D>($"res://assets/ui/pixel-svg/{icon}.svg"))
            { TotemSupport = true };

    private static Module Totem(AnimalKind kind, int price, string footprint, Rarity tier, string description) =>
        new Module($"{kind} Totem", kind.ToString()[..1], description, new Color("#b7c698"), price,
            $"{kind}Totem", ModuleCategory.Weapon, Footprint: footprint, Tier: tier,
            Icon: GD.Load<Texture2D>($"res://assets/ui/pixel-svg/{kind.ToString().ToLowerInvariant()}-totem.svg"))
            { Animal = kind };
}

public partial class Main
{
    private sealed class Totem(AnimalKind kind, Node2D device, BaseCombatStats stats, int linkedDamage)
    {
        internal readonly AnimalKind Kind = kind;
        internal readonly Node2D Device = device;
        internal readonly BaseCombatStats Stats = stats;
        internal readonly int LinkedDamage = linkedDamage;
        internal float Remaining = 1;
        internal float SinceBirth;
        internal double TimeToBirth(float rate)
        {
            var clip = Motion.GetAnimation("summon");
            double contact = clip.TrackGetKeyTime(0, clip.GetMeta("spawn_frame").AsInt32());
            return Pending ? Math.Max(0, contact - Motion.CurrentAnimationPosition)
                : Math.Max(0, Remaining) / rate + contact;
        }
        internal int Count;
        internal bool Pending;
        internal readonly AnimationPlayer Motion = device.GetNode<AnimationPlayer>("AnimationPlayer");
    }

    private ProgressBar _summonProgress = null!;
    private Totem? _previewTotem;

    private float SummonRate(Totem totem) => (1 + totem.Stats.AttackSpeedPercent / 100f)
        * FireRateMultiplier(_time, _activeWave.Seconds);

    private void UpdateSummonPreview()
    {
        _summonProgress.Visible = _previewTotem != null;
        if (_previewTotem is not { } t) return;
        var center = _summonProgress.GetParent<Control>().GetGlobalTransform().AffineInverse() * t.Device.GlobalPosition;
        _summonProgress.Position = (center - new Vector2(_summonProgress.Size.X / 2, 30)).Round();
        double remaining = t.TimeToBirth(SummonRate(t));
        _summonProgress.Value = t.SinceBirth / Math.Max(0.001, t.SinceBirth + remaining);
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
        foreach (var totem in _totems)
        {
            totem.SinceBirth += dt;
            totem.Remaining -= dt * SummonRate(totem);
            if (totem.Remaining <= 0 && !totem.Pending)
            {
                totem.Remaining += DruidTotems.Stats(totem.Kind).SummonInterval;
                totem.Motion.Play("summon");
                totem.Motion.Advance(0);
                totem.Pending = true;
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
                births = 2;
                _vanguardAvailable = false;
            }
            for (int i = 0; i < births; i++)
            {
                var rest = origin + Vector2.Right.Rotated(totem.Count++ * 2.4f) * (18 + totem.Count % 3 * 7);
                _animals.Add(new AnimalGuard(totem.Kind, totem.Stats, totem.LinkedDamage, origin, rest, _actors, _random));
            }
        }
        for (int i = _animals.Count - 1; i >= 0; i--)
        {
            var animal = _animals[i];
            if (animal.Health > 0) animal.Advance(dt, _enemies);
            else _animals.RemoveAt(i);
        }
    }
}
