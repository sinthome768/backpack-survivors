using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;

internal enum PlantKind { Root, Thorn, Nut, Dew, Pod, Ore, Tonic }

// Plant state belongs to the placed instance, including while it is in storage.
// Existing module growth, upgrades and both original character catalogs are untouched.
internal static class GardenerPlants
{
    internal sealed record Plant(PlantKind Kind, Module Seed, Module Mature);
    private sealed class Progress { internal int Clears; }
    private static readonly ConditionalWeakTable<PlacedModule, Progress> Growth = new();
    internal static readonly Plant[] Catalog =
    {
        Make(PlantKind.Thorn, "Thorn Vine", "thorn-vine", "#", "###", 12, "Reflect 5 damage when the base is hit.", "Reflect 16 damage when the base is hit."),
        Make(PlantKind.Nut, "Nut Shrub", "nut-shrub", "#", "##/##", 10, "Start each wave with 10 shield.", "Start each wave with 60 shield."),
        Make(PlantKind.Dew, "Dew Flower", "dew-flower", "#", "##", 12, "Restore 2 health every 5 seconds.", "Restore 6 health every 5 seconds."),
        Make(PlantKind.Pod, "Burst Pod", "burst-pod", "##", "##/#.", 16, "When hit, retaliate around the base for 10 damage. Cooldown: 2 seconds.", "When hit, retaliate around the base for 30 damage. Cooldown: 2 seconds."),
        Make(PlantKind.Ore, "Ore Sprout", "ore-sprout", "#", "##", 10, "Produce {0} [ore] every 20 seconds of combat.", "Produce {0} [ore] every 20 seconds of combat.")
    };
    internal static readonly Module Root = new("Mother Root", "R", "Produces 5 ore every 20 seconds. Contacting enemies take 3 damage per second.", new Color("#a6c99a"), 0, "GardenRoot", ModuleCategory.Economy, Income: 5, Icon: Art("mother-root"));
    internal static readonly Module Tonic = new("Growth Tonic", "G", "Adjacent seedlings gain one extra growth per cleared wave. Does not stack.", new Color("#a6c99a"), 8, "GardenTonic", ModuleCategory.Enhancement, Icon: Art("growth-tonic"));
    internal static Texture2D Art(string name) => GD.Load<Texture2D>($"res://assets/ui/gardener/{name}.svg");
    private static Plant Make(PlantKind kind, string name, string icon, string small, string large, int price, string youngText, string matureText)
    {
        var seed = new Module(name + " Seed", "P", youngText, new Color("#a6c99a"), price, $"Garden{kind}Seed", kind == PlantKind.Ore ? ModuleCategory.Economy : ModuleCategory.Growth,
            Income: kind == PlantKind.Ore ? 2 : 0, Icon: Art(icon), Footprint: small);
        return new(kind, seed, seed with { BaseName = name, DeviceScene = $"Garden{kind}Mature", Footprint = large, BaseDescription = matureText, Income = kind == PlantKind.Ore ? 6 : 0 });
    }
    internal static Plant? Find(Module module) => Catalog.FirstOrDefault(p => p.Seed.DeviceScene == module.DeviceScene || p.Mature.DeviceScene == module.DeviceScene);
    internal static bool IsGarden(Module module) => module.DeviceScene.StartsWith("Garden", StringComparison.Ordinal);
    internal static bool IsMature(Module module) => Find(module) is { } p && module.DeviceScene == p.Mature.DeviceScene;
    internal static int ProgressOf(PlacedModule item) => Growth.GetOrCreateValue(item).Clears;
    internal static bool Adjacent(PlacedModule a, PlacedModule b) => a.Cells.Any(x => b.Cells.Any(y => (x-y).Abs().X + (x-y).Abs().Y == 1));
    internal static BoostLink[] GrowthLinks(ModuleGrid board) =>
        (from tonic in board.Items where tonic.Module == Tonic
         from plant in board.Items where Find(plant.Module) != null && !IsMature(plant.Module)
         let contacts = (from a in tonic.Cells from b in plant.Cells
                         where (a-b).Abs().X+(a-b).Abs().Y == 1 select new BoostContact(a,b)).ToArray()
         where contacts.Length > 0 select new BoostLink(tonic,plant,contacts)).ToArray();
    internal readonly record struct GrowthResult(int Matured, int Stored, int Waiting);

    internal static GrowthResult ClearWave(ModuleGrid board, ModuleGrid storage)
    {
        // Award growth against the completed wave's layout before changing any footprints.
        var seedlings = board.Items.Where(i => Find(i.Module) != null && !IsMature(i.Module))
            .OrderBy(i => i.Origin.Y).ThenBy(i => i.Origin.X).ToArray();
        foreach (var item in seedlings)
            Growth.GetOrCreateValue(item).Clears = Math.Min(2, ProgressOf(item) + (board.Items.Any(i => i.Module == Tonic && Adjacent(i, item)) ? 2 : 1));

        var pending = seedlings.Where(i => ProgressOf(i) >= 2 && i.CanMove).ToList();
        int matured = 0, stored = 0;
        bool changed;
        do
        {
            changed = false;
            foreach (var item in pending.ToArray())
            {
                var shape = MatureShape(item);
                bool staysEquipped = board.CanPlace(shape, item.Origin, item);
                var destination = staysEquipped ? item.Origin : storage.FindSpace(shape);
                // Neither grid has room: retain the seedling and its full progress intact.
                if (destination is not { } cell) continue;
                if (!staysEquipped)
                {
                    board.Remove(item);
                    storage.Add(item);
                    stored++;
                }
                item.Origin = cell;
                item.Shape = shape;
                item.Module = Find(item.Module)!.Mature;
                matured++;
                pending.Remove(item);
                changed = true;
            }
            // Moving a plant to storage can free a footprint that was blocked earlier.
        } while (changed && pending.Count > 0);
        return new GrowthResult(matured, stored, pending.Count);
    }
    internal static Vector2I[] MatureShape(PlacedModule item)
    {
        var shape = Find(item.Module)!.Mature.Cells;
        for (int i=0; i<item.QuarterTurns; i++)
        {
            int bottom = shape.Max(c => c.Y);
            shape = shape.Select(c => new Vector2I(bottom-c.Y, c.X)).ToArray();
        }
        return shape;
    }
    internal static string Tooltip(PlacedModule item)
    {
        string text = item.Module.Name + "\n" + item.Module.Description;
        if (Find(item.Module) is not { } plant) return text;
        text += "\n" + (IsMature(item.Module) ? UiText.Translate("Mature") : UiText.Format("Seedling · Growth {0}/2", ProgressOf(item)));
        if (!IsMature(item.Module))
            text += "\n" + UiText.Translate("Mature footprint:") + "\n" + string.Join("\n", plant.Mature.Footprint.Split('/').Select(r => r.Replace('#','■').Replace('.','·'))) + "\n" + UiText.Translate("Grows automatically after a cleared wave. Moves to storage if equipment space is blocked.")
                + "\n" + UiText.Translate("If storage also has no room, growth waits until a later wave.");
        return text;
    }
    internal static readonly Dictionary<Tech, Study> Research = new()
    {
        [Tech.BaseI] = new("Greenhouse I", "Seeds and growth tonic are available.",1,0,Headquarters:true),
        [Tech.BaseII] = new("Greenhouse II", "Unlock Burst Pods. Plant damage and shield +10% per greenhouse tier.",2,4,Headquarters:true),
        [Tech.BaseIII] = new("Greenhouse III", "Plant damage and shield +10% per greenhouse tier.",3,8,Headquarters:true),
        [Tech.BaseIV] = new("Greenhouse IV", "Plant damage and shield +10% per greenhouse tier.",4,12,Headquarters:true),
        [Tech.Salvage] = ResearchProgress.Tree[Tech.Salvage],
        [Tech.Vouchers] = ResearchProgress.Tree[Tech.Vouchers],
        [Tech.Grant] = ResearchProgress.Tree[Tech.Grant] with { Alternative = null },
        [Tech.Locks] = ResearchProgress.Tree[Tech.Locks]
    };
    internal static Module[] ShopPool(int tier) => Catalog.Where(p => tier>=2 || p.Kind!=PlantKind.Pod).Select(p=>p.Seed).Append(Tonic).ToArray();
}
