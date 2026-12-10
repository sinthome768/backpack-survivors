using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BackpackBoard : Control
{
    [Export] public PackedScene SlotScene { get; set; } = null!;
    [Export] public PackedScene ExpansionScene { get; set; } = null!;
    [Export] public PackedScene SaleScene { get; set; } = null!;

    internal readonly Dictionary<Vector2I, ModuleSlot> SlotsByCell = new();

    internal static Rect2I Bounds(IEnumerable<Vector2I> cells)
    {
        var min = cells.Aggregate((a, b) => a.Min(b));
        var max = cells.Aggregate((a, b) => a.Max(b));
        return new Rect2I(min, max - min + Vector2I.One);
    }

    internal ModuleSlot[] Populate(ModuleGrid grid, Main game, Action<Vector2I>? select = null,
        Action<Vector2I>? sell = null)
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        SlotsByCell.Clear();
        var slots = new List<ModuleSlot>();
        var frontier = select == null ? Array.Empty<Vector2I>() : grid.Frontier.ToArray();
        var bounds = Bounds(grid.Cells.Concat(frontier));
        var cellSize = Size / (Vector2)bounds.Size;
        float side = Mathf.Floor(Mathf.Min(cellSize.X, cellSize.Y));
        var origin = ((Size - (Vector2)bounds.Size * side) / 2).Floor();
        void Place(Control node, Vector2I cell)
        {
            AddChild(node);
            node.Scale = Vector2.One * (side / node.Size.X);
            node.Position = origin + (Vector2)(cell - bounds.Position) * side;
        }
        foreach (var cell in grid.Cells)
        {
            var slot = SlotScene.Instantiate<ModuleSlot>();
            slot.Game = game;
            slot.Cell = cell;
            slot.Index = slots.Count;
            slot.InBackpack = true;
            Place(slot, cell);
            slots.Add(slot);
            SlotsByCell.Add(cell, slot);
        }
        var candidates = frontier.ToHashSet();
        if (sell != null)
        {
            foreach (var cell in grid.Cells.Where(grid.CanRemoveCell))
            {
                var button = SaleScene.Instantiate<Button>();
                Place(button, cell);
                button.MouseEntered += () => button.GrabFocus();
                button.Pressed += () => sell(cell);
            }
        }
        foreach (var cell in frontier)
        {
            var button = ExpansionScene.Instantiate<Button>();
            Place(button, cell);
            // Equipped cells own their outside edges. Candidates share one line between them.
            var outline = (StyleBoxFlat)button.GetThemeStylebox("normal").Duplicate();
            if (SlotsByCell.ContainsKey(cell + Vector2I.Left)) outline.BorderWidthLeft = 0;
            if (SlotsByCell.ContainsKey(cell + Vector2I.Up)) outline.BorderWidthTop = 0;
            if (SlotsByCell.ContainsKey(cell + Vector2I.Right) || candidates.Contains(cell + Vector2I.Right)) outline.BorderWidthRight = 0;
            if (SlotsByCell.ContainsKey(cell + Vector2I.Down) || candidates.Contains(cell + Vector2I.Down)) outline.BorderWidthBottom = 0;
            button.AddThemeStyleboxOverride("normal", outline);
            button.MouseEntered += () => button.GrabFocus();
            button.Pressed += () => select!(cell);
        }
        return slots.ToArray();
    }
}
