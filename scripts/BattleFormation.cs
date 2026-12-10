using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleFormation : Node2D
{
    [Export] public PackedScene CableScene { get; set; } = null!;
    [Export] public PackedScene UpgradeRigScene { get; set; } = null!;
    [Export] public ShaderMaterial OutlineMaterial { get; set; } = null!;
    private Node2D? _highlighted;
    private static readonly Vector2 CellSize = new(36, 36);
    private readonly List<Rect2> _occupied = new();
    private readonly List<Node2D> _deviceBodies = new();
    private readonly Dictionary<Texture2D, List<Vector2I>> _opaquePixels = new();
    private Node2D _devices = null!;
    private Node2D _cables = null!;

    public override void _Ready()
    {
        _originalCenter = Position + CellSize * 2.5f;
        _devices = GetNode<Node2D>("Devices");
        _cables = GetNode<Node2D>("Cables");
    }

    private Vector2 _originalCenter;

    internal void FitBackpack(IEnumerable<Vector2I> cells)
    {
        var bounds = BackpackBoard.Bounds(cells);
        float scale = Mathf.Min(1, 8f / Mathf.Max(bounds.Size.X, bounds.Size.Y));
        Scale = Vector2.One * scale;
        Position = _originalCenter - ((Vector2)bounds.Position + (Vector2)bounds.Size / 2) * CellSize * scale;
    }

    internal void Highlight(Node2D? device)
    {
        if (_highlighted == device) return;
        if (_highlighted != null)
        {
            RenderingServer.CanvasItemSetCanvasGroupMode(_highlighted.GetCanvasItem(),
                RenderingServer.CanvasGroupMode.Disabled);
            // fitEmpty inserts a rectangle into the otherwise empty device root.
            RenderingServer.CanvasItemClear(_highlighted.GetCanvasItem());
            _highlighted.Material = null;
        }

        _highlighted = device;
        if (device == null) return;
        // Composite the animated parts first to outline the assembled machine.
        device.Material = OutlineMaterial;
        RenderingServer.CanvasItemSetCanvasGroupMode(device.GetCanvasItem(),
            RenderingServer.CanvasGroupMode.Transparent, clearMargin: 8, fitEmpty: true, fitMargin: 4);
    }

    internal void Clear()
    {
        _occupied.Clear();
        _deviceBodies.Clear();
        _opaquePixels.Clear();
        foreach (var layer in new[] { _cables, _devices })
        foreach (var child in layer.GetChildren())
        {
            layer.RemoveChild(child);
            child.QueueFree();
        }
    }

    internal void RemoveDevice(PlacedModule item, Node2D device)
    {
        if (_highlighted == device) Highlight(null);
        foreach (var cell in item.Cells)
            _occupied.Remove(new Rect2((Vector2)cell * CellSize, CellSize));
        _deviceBodies.RemoveAll(body => body.GetParent() == device);
        _devices.RemoveChild(device);
        device.QueueFree();
    }

    internal void ConnectDevices(Node2D booster, Node2D weapon)
    {
        var cable = CableScene.Instantiate<BoostCable>();
        _cables.AddChild(cable);
        var baseOffset = new Vector2(0, 9);
        cable.Attach(booster.Position + baseOffset, weapon.Position + baseOffset);
    }

    internal Node2D Place(PlacedModule item)
    {
        var cells = item.Cells.ToArray();
        foreach (var cell in cells)
        {
            var corner = (Vector2)cell * CellSize;
            _occupied.Add(new Rect2(corner, CellSize));
        }

        var device = GD.Load<PackedScene>($"res://scenes/devices/{item.Module.DeviceScene}.tscn").Instantiate<Node2D>();
        var bodySize = new Vector2(32, 32);
        device.Position = PlacedModule.ContentPosition(cells, CellSize, bodySize) + bodySize / 2;
        if (item.Module.FiresPulseBolt)
            device.GetNode<Node2D>("Aim").Rotation = item.QuarterTurns * Mathf.Pi * 0.5f;
        else if (item.Module.BlastRadius == 0)
            device.Rotation = item.QuarterTurns * Mathf.Pi * 0.5f;
        if (item.Module.UpgradeLevel > 0)
        {
            foreach (Sprite2D sprite in device.FindChildren("*", "Sprite2D"))
                sprite.SelfModulate = item.Module.ArtTint;
        }
        _devices.AddChild(device, true);
        foreach (var child in device.GetChildren())
        {
            if (child is not (Sprite2D or AnimatedSprite2D)) continue;
            _deviceBodies.Add((Node2D)child);
            break;
        }
        if (item.IsUpgrading)
        {
            var rig = UpgradeRigScene.Instantiate<Node2D>();
            device.AddChild(rig);
            rig.Rotation = -device.Rotation;
            var hammer = rig.GetNode<Marker2D>("HammerContact");
            rig.Position = (new Vector2(8, 0) - hammer.Position).Rotated(-device.Rotation);
        }
        return device;
    }

    // A multi-cell machine can be approached at any exposed part of its footprint.
    internal Vector2 NearestContact(Vector2 globalSpawn)
    {
        var spawn = ToLocal(globalSpawn);
        var nearest = Vector2.Zero;
        float best = float.PositiveInfinity;
        foreach (var rect in _occupied)
        {
            var edge = spawn.Clamp(rect.Position, rect.End);
            var distance = spawn.DistanceSquaredTo(edge);
            if (distance >= best) continue;
            best = distance;
            nearest = edge;
        }
        return ToGlobal(nearest);
    }

    internal Vector2? NearestVisibleContact(Vector2 globalPoint)
    {
        Vector2? nearest = null;
        float best = float.PositiveInfinity;
        foreach (var body in _deviceBodies)
        {
            if (!body.IsVisibleInTree()) continue;
            var (texture, source, origin, flipH, flipV) = BodyFrame(body);
            if (texture == null) continue;
            var transform = body.GlobalTransform;
            var localPoint = transform.AffineInverse() * globalPoint;
            var rect = new Rect2(origin, source.Size);
            if (globalPoint.DistanceSquaredTo(transform * localPoint.Clamp(rect.Position, rect.End)) >= best) continue;

            foreach (var pixel in OpaquePixels(texture))
            {
                if (!source.HasPoint(pixel)) continue;
                var inFrame = pixel - source.Position;
                if (flipH) inFrame.X = source.Size.X - inFrame.X - 1;
                if (flipV) inFrame.Y = source.Size.Y - inFrame.Y - 1;
                var pixelOrigin = origin + (Vector2)inFrame;
                // Stay within the visible pixel when the contact lies on an edge between two pixels.
                var point = transform * localPoint.Clamp(pixelOrigin + Vector2.One * 0.125f,
                    pixelOrigin + Vector2.One * 0.875f);
                float distance = globalPoint.DistanceSquaredTo(point);
                if (distance >= best || (body is PulseMount mount && mount.HasBarrelClearanceAt(point))) continue;
                best = distance;
                nearest = point;
            }
        }
        return nearest;
    }

    private static (Texture2D? Texture, Rect2I Source, Vector2 Origin, bool FlipH, bool FlipV) BodyFrame(Node2D body)
    {
        if (body is Sprite2D sprite)
        {
            if (sprite.Texture == null) return default;
            var region = sprite.RegionEnabled ? sprite.RegionRect : new Rect2(Vector2.Zero, sprite.Texture.GetSize());
            var size = (Vector2I)(region.Size / new Vector2(sprite.Hframes, sprite.Vframes));
            var source = new Rect2I((Vector2I)region.Position + sprite.FrameCoords * size, size);
            return (sprite.Texture, source, sprite.GetRect().Position, sprite.FlipH, sprite.FlipV);
        }
        var animated = (AnimatedSprite2D)body;
        var frame = animated.SpriteFrames.GetFrameTexture(animated.Animation, animated.Frame);
        var frameSize = frame.GetSize();
        var origin = animated.Offset - (animated.Centered ? frameSize * 0.5f : Vector2.Zero);
        return (frame, new Rect2I(Vector2I.Zero, (Vector2I)frameSize), origin, animated.FlipH, animated.FlipV);
    }

    private List<Vector2I> OpaquePixels(Texture2D texture)
    {
        if (_opaquePixels.TryGetValue(texture, out var pixels)) return pixels;
        pixels = new List<Vector2I>();
        using var image = texture.GetImage();
        if (image == null || image.IsEmpty()) return pixels;
        var bounds = image.GetUsedRect();
        for (int y = bounds.Position.Y; y < bounds.End.Y; y++)
            for (int x = bounds.Position.X; x < bounds.End.X; x++)
                if (image.GetPixel(x, y).A > 0.5f) pixels.Add(new Vector2I(x, y));
        _opaquePixels.Add(texture, pixels);
        return pixels;
    }
}
