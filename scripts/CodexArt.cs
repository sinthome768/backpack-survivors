using System;
using System.Linq;
using Godot;

// Read only the artwork. No combat actors, attacks or particles run in the codex.
internal static class CodexArt
{
    internal static string RoleFile(ModuleRole role) => role == ModuleRole.Shared
        ? "engineer" : role.ToString().ToLowerInvariant();

    internal static Texture2D Portrait(ModuleRole role) =>
        GD.Load<Texture2D>($"res://assets/ui/portraits/{RoleFile(role)}.png");

    private static Texture2D[] Slice(Texture2D sheet, int columns, int rows, int[] frames)
    {
        int width = sheet.GetWidth() / columns, height = sheet.GetHeight() / rows;
        return frames.Select(index => (Texture2D)new AtlasTexture
        {
            Atlas = sheet,
            Region = new Rect2(index % columns * width, index / columns * height, width, height)
        }).ToArray();
    }

    internal static Texture2D[] Enemy(CodexCatalog.Creature entry) => Slice(
        GD.Load<Texture2D>($"res://assets/battle/{entry.File}.png"), entry.Columns, entry.Rows,
        Enumerable.Range(0, entry.Frames).ToArray());

    internal static Texture2D[] Animal(AnimalKind kind, int level)
    {
        string file = level == 1 ? kind.ToString() : $"evolution/{kind}{level}";
        return ReadScene($"summons/{file}", kind == AnimalKind.Cat ? "scratch" : "idle");
    }

    internal static Texture2D[] Device(Module module)
    {
        if (module.IsWeapon) return [module.Icon!];
        string pose = module.DeviceScene switch
        {
            "SoulCollector" => "absorb", "BufferArmor" => "activate",
            _ => module.Animal.HasValue ? "summon" : "work"
        };
        var frames = ReadScene("devices/" + module.DeviceScene, pose);
        return frames.Length == 0 ? [module.Icon!] : frames;
    }

    private static Texture2D[] ReadScene(string file, string pose)
    {
        var root = GD.Load<PackedScene>($"res://scenes/{file}.tscn").Instantiate();
        try
        {
            if (root.GetNodeOrNull<AnimatedSprite2D>("Drill") is { } drill)
                return Enumerable.Range(0, drill.SpriteFrames.GetFrameCount("mine"))
                    .Select(i => drill.SpriteFrames.GetFrameTexture("mine", i)).ToArray();

            var sprite = root.GetChildren().OfType<Sprite2D>().FirstOrDefault();
            if (sprite == null) return [];
            var motion = root.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
            int[] frames = [sprite.Frame];
            if (motion != null && motion.HasAnimation(pose))
            {
                var clip = motion.GetAnimation(pose);
                int track = clip.FindTrack($"{sprite.Name}:frame", Animation.TrackType.Value);
                if (track >= 0) frames = Enumerable.Range(0, clip.TrackGetKeyCount(track))
                    .Select(i => clip.TrackGetKeyValue(track, i).AsInt32()).ToArray();
            }
            return Slice(sprite.Texture, sprite.Hframes, sprite.Vframes, frames);
        }
        finally { root.Free(); }
    }
}
