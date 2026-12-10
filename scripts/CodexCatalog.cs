using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class CodexCatalog
{
    private static readonly string[] DisplayOrder =
    [
        "PulseGun", "ScatterGun", "Mortar", "HeavyMortar", "StasisLauncher",
        "Railgun", "ArcTower", "CardShooter", "DiceRevolver", "WolfTotem",
        "CatTotem", "BearTotem", "RavenTotem", "MiningCore", "Refinery",
        "DeepRefinery", "SampleAnalyzer", "SoulCollector", "AmplifierCoil", "AlienBooster",
        "RepairStation", "CoolingFan", "BufferArmor", "FireControl", "OverloadReactor",
        "PressureCapacitor", "FrequencyChip", "CalibrationProcessor", "TargetingChip", "ImpactAnalyzer",
        "WidebandAntenna", "CarapaceAnalyzer", "LoadBearingFrame", "ShockMount", "BarkWrap",
        "FangStone", "CallingDrum", "HuntMark", "SapChalice", "BeastCrest",
        "GuardianCharm", "BeastCrown", "PackWhistle", "SplitNest", "BurstSeed",
        "Clover", "Evergreen", "HuntersTag", "GamblerImpact", "GamblerPiercing",
        "GamblerGather", "GamblerGhostFlame", "GamblerExecution", "GamblerBounty", "GamblerShield",
        "GamblerInterrupt", "GamblerMark", "GamblerQuickReload",
    ];

    internal static readonly Module[] Modules = Module.Catalog.Concat(Module.Expansion)
        .Concat(ResearchProgress.Equipment).Append(Module.MiningCore)
        .Concat(DruidTotems.Modules).Append(DruidTotems.SoulCollector).Concat(DruidTotems.Supports)
        .Append(GamblerKit.Cards).Append(GamblerKit.Revolver).Concat(GamblerKit.Modules)
        .OrderBy(m => Array.IndexOf(DisplayOrder, m.DeviceScene) switch { -1 => int.MaxValue, var i => i }).ToArray();

    internal sealed record Character(ModuleRole Role, string Name, string Description, Module Starter);
    internal static readonly Character[] Characters =
    [
        new(ModuleRole.Engineer, "Engineering Base",
            "Mine ore, research upgrades and refit weapons between waves.", Module.Catalog[0]),
        new(ModuleRole.Druid, "Druid",
            "Summon animals with totems. Gather souls and choose Evolution or Swarm.", DruidTotems.Modules[0]),
        new(ModuleRole.Gambler, "Gambler",
            "Roll dice for ore and RP after each wave. Luck improves effect chances.", GamblerKit.Cards),
    ];

    internal static readonly Dictionary<AnimalKind, string[]> Forms = new()
    {
        [AnimalKind.Wolf] =
        [
            "Summons a wolf to intercept nearby enemies.",
            "Longer pounce.",
            "Pounces also sweep.",
            "Pursues another target after a kill.",
            "A werewolf that lunges through targets every third hit.",
        ],
        [AnimalKind.Cat] =
        [
            "Summons a cat that blinks to the weakest enemy and fades after striking.",
            "Kills speed up the next attack.",
            "Scratches again if the target survives.",
            "Blinks again after a kill.",
            "Up to two extra blinks per attack.",
        ],
        [AnimalKind.Bear] =
        [
            "Summons a bear to guard the totem. Every fourth hit strikes an area.",
            "Swipes hit an extra target.",
            "Slams every third attack.",
            "The slam slows for 1.2 seconds.",
            "A second shockwave hits the outer ring.",
        ],
        [AnimalKind.Raven] =
        [
            "Summons a raven that dives at enemy support units first.",
            "Interrupts support abilities.",
            "Hits an extra target during a dive.",
            "Sweeps back at the original target.",
            "Pecks up to three times per dive.",
        ],
    };

    internal sealed record Creature(string Id, string Name, string Description, string File, int Wave,
        int Columns, int Rows, int Frames, string Kind, int Health);

    private static Creature Regular(EnemyKind kind, string name, string effect, string file, int wave, int columns = 4, int rows = 1) =>
        new(kind.ToString(), name, effect, file, wave, columns, rows, columns, "Normal", EnemyRoster.Stats(kind, wave - 1).Health);

    private static Creature Special(SpecialEnemyKind kind, string name, string effect, string folder, int rows, bool boss = false) =>
        new(kind.ToString(), name, effect, $"special_enemies/{folder}/body", boss ? 15 : 9, 6, rows, boss ? 6 : 4,
            boss ? "Boss" : "Elite", boss ? SpecialEnemyWaves.BossEncounter(kind, 14, null).Health : SpecialEnemyWaves.EliteHealth(kind, 8));

    internal static readonly Creature[] Enemies =
    [
        Regular(EnemyKind.Crawler, "Crawler",
            "Closes in on devices and bites.",
            "crawler", 1, 1),
        Regular(EnemyKind.Armored, "Armored",
            "Armor halves knockback distance and recovery time.",
            "armored", 2, 1),
        Regular(EnemyKind.Runner, "Runner",
            "Quickly closes the gap to a device.",
            "enemies/runner_walk", 3),
        Regular(EnemyKind.Splitter, "Splitter",
            "Splits into 3 larvae on death.",
            "enemies/sac_walk", 4),
        Regular(EnemyKind.Larva, "Larva",
            "Emerges from a dead Splitter and rushes toward devices.",
            "enemies/larva_walk", 4),
        Regular(EnemyKind.Tank, "Rockback",
            "Moves slowly and winds up a ram attack.",
            "enemies/rock_walk", 5),
        Regular(EnemyKind.Summoner, "Summoner",
            "Calls a Crawler or Armored enemy every 3 seconds, up to 3 times.",
            "enemies/nest_walk", 6),
        Regular(EnemyKind.Buffer, "Buffer",
            "Boosts the speed and contact damage of up to 3 enemies.",
            "enemies/wing_walk", 7),
        Special(SpecialEnemyKind.Charger, "Charger",
            "Charges along the arrow after a 0.8-second windup.",
            "charger", 6),
        Special(SpecialEnemyKind.Plateback, "Plateback",
            "Each of 6 plates absorbs half a hit, up to 6 damage.",
            "plateback", 4),
        Special(SpecialEnemyKind.Resonator, "Resonator",
            "Grants 35% movement speed to up to 4 nearby Crawlers.",
            "resonator", 4),
        Special(SpecialEnemyKind.FaultDrill, "Fault Drill",
            "Burrows at 55% HP and resurfaces opposite after 1.2 seconds.",
            "fault_drill", 6, true),
        Special(SpecialEnemyKind.BroodQueen, "Brood Queen",
            "Fires spikes. Hatches 6 larvae at 70% and 35% HP.",
            "brood_queen", 6, true),
        Regular(EnemyKind.BroodLarva, "Brood Larva",
            "Keeps attacking after the Brood Queen dies.",
            "special_enemies/brood_queen/larva", 15, 4, 4),
    ];
}
