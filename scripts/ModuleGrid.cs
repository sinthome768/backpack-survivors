using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class PlacedModule(Module module, Vector2I origin, bool isFixed = false)
{
    public Module Module { get; set; } = module;
    public bool IsFixed { get; } = isFixed;
    public bool IsUpgrading { get; set; }
    public int PassiveWaveClears { get; set; }
    public double MiningSeconds { get; set; }
    internal Queue<int> AnimalExperience { get; } = new();
    public bool CanMove => !IsFixed && !IsUpgrading;
    public Vector2I Origin { get; set; } = origin;
    public int QuarterTurns { get; private set; }
    public Vector2I[] Shape { get; set; } = module.Cells;
    public IEnumerable<Vector2I> Cells => Shape.Select(cell => Origin + cell);

    internal static Vector2 ContentPosition(Vector2I[] cells, Vector2 cellSize, Vector2 iconSize)
    {
        var center = new Vector2(cells.Average(cell => (float)cell.X) + 0.5f,
            cells.Average(cell => (float)cell.Y) + 0.5f) * cellSize;
        var padding = (iconSize / 2 + Vector2.One * 2).Min(cellSize / 2);
        var best = Vector2.Zero;
        float nearest = float.PositiveInfinity;
        // A concave item's center can fall in a cutout. Keep the whole icon inside
        // a filled row or column, as close to the occupied area's center as possible.
        foreach (var cell in cells)
        {
            foreach (var axis in new[] { Vector2I.Right, Vector2I.Down })
            {
                var next = cell + axis;
                var end = cells.Contains(next) ? next : cell;
                var point = center.Clamp((Vector2)cell * cellSize + padding,
                    (Vector2)(end + Vector2I.One) * cellSize - padding);
                float distance = point.DistanceSquaredTo(center);
                if (distance >= nearest) continue;
                best = point;
                nearest = distance;
            }
        }
        return (best - iconSize / 2).Round();
    }

    public void ApplyRotation(Vector2I[] rotated)
    {
        Shape = rotated;
        QuarterTurns = (QuarterTurns + 1) % 4;
    }

    public Vector2I[] RotatedShape()
    {
        int bottom = Shape.Max(cell => cell.Y);
        return Shape.Select(cell => new Vector2I(bottom - cell.Y, cell.X))
            .OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToArray();
    }
}

internal readonly record struct BoostContact(Vector2I BoosterCell, Vector2I WeaponCell);
internal sealed record BoostLink(PlacedModule Booster, PlacedModule Weapon, BoostContact[] Contacts);

internal sealed class ModuleGrid
{
    private static readonly Vector2I[] Directions =
        { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down };

    private readonly int _width, _height;
    private readonly List<Vector2I> _cells = new();
    private readonly List<PlacedModule> _items = new();

    public ModuleGrid(int width, int height)
    {
        _width = width;
        _height = height;
        Clear();
    }

    public IReadOnlyList<PlacedModule> Items => _items;
    public Vector2I CellAtIndex(int index) => _cells[index];
    public IReadOnlyList<Vector2I> Cells => _cells;
    private bool Contains(Vector2I cell) => _cells.Contains(cell);
    public IEnumerable<Vector2I> Frontier => Cells.SelectMany(cell => Directions.Select(d => cell + d))
        .Distinct().Where(cell => !Contains(cell));
    public bool TryExpand(Vector2I cell)
    {
        if (Contains(cell) || !Directions.Any(d => Contains(cell + d))) return false;
        _cells.Add(cell);
        return true;
    }

    public bool CanRemoveCell(Vector2I cell)
    {
        if (_cells.Count <= 1 || !Contains(cell) || At(cell) != null) return false;

        // All remaining cells must be reachable without crossing the sold cell.
        var remaining = _cells.ToHashSet();
        remaining.Remove(cell);
        var start = remaining.First();
        remaining.Remove(start);
        var pending = new Stack<Vector2I>();
        pending.Push(start);
        while (pending.TryPop(out var current))
            foreach (var direction in Directions)
                if (remaining.Remove(current + direction)) pending.Push(current + direction);
        return remaining.Count == 0;
    }

    public bool TryRemoveCell(Vector2I cell) => CanRemoveCell(cell) && _cells.Remove(cell);

    public PlacedModule? At(Vector2I cell) =>
        _items.Find(item => item.Shape.Contains(cell - item.Origin));

    public void Add(PlacedModule item) => _items.Add(item);
    public void Remove(PlacedModule item) => _items.Remove(item);
    public void Clear()
    {
        _items.Clear();
        _cells.Clear();
        for (int i = 0; i < _width * _height; i++)
            _cells.Add(new Vector2I(i % _width, i / _width));
    }

    public bool CanPlace(Vector2I[] shape, Vector2I origin, PlacedModule? moving = null) =>
        shape.All(offset =>
        {
            var cell = origin + offset;
            if (!Contains(cell))
                return false;
            var occupant = At(cell);
            return occupant is null || occupant == moving;
        });

    public Vector2I? FindSpace(Vector2I[] shape)
    {
        foreach (var cell in Cells)
        {
            var origin = cell - shape[0];
            if (CanPlace(shape, origin))
                return origin;
        }

        return null;
    }

    public static IEnumerable<BoostContact> ContactsBetween(PlacedModule booster, PlacedModule weapon, bool totemResonance = false)
    {
        bool collectorLink = totemResonance && booster.Module == DruidTotems.SoulCollector && weapon.Module.Animal.HasValue;
        if ((!booster.Module.IsBooster && !collectorLink) || !weapon.Module.IsArmament || weapon.IsUpgrading) yield break;
        if (booster.Module.TotemSupport && !weapon.Module.Animal.HasValue) yield break;
        if (booster.Module.Effect is { } effect &&
            (weapon.Module.DeviceScene is not ("CardShooter" or "DiceRevolver") ||
             (GamblerEffects.Rule(effect).RevolverOnly && weapon.Module.DeviceScene != "DiceRevolver"))) yield break;
        string type = booster.Module.DeviceScene;
        if (weapon.Module.Animal == null && weapon.Module.Damage == 0 && type is not ("CoolingFan" or "OverloadReactor")) yield break;
        foreach (var source in booster.Cells)
        foreach (var target in weapon.Cells)
        {
            var delta = (target - source).Abs();
            bool connected = delta.X + delta.Y == 1 || type switch
            {
                "FireControl" => delta == Vector2I.One,
                "OverloadReactor" => delta == new Vector2I(2, 0) || delta == new Vector2I(0, 2),
                _ => false
            };
            if (connected) yield return new BoostContact(source, target);
        }
    }

    public BoostLink[] BoostLinks(bool totemResonance = false) =>
        (from booster in _items
         where booster.Module.IsBooster || (totemResonance && booster.Module == DruidTotems.SoulCollector)
         from weapon in _items where weapon.Module.IsArmament
         let contacts = ContactsBetween(booster, weapon, totemResonance).ToArray()
         where contacts.Length > 0
         select new BoostLink(booster, weapon, contacts)).ToArray();
}
