using System;
using System.Linq;

internal sealed class DiceTrack(int count, int initial, int middle, int final, int firstCost, int secondCost)
{
    public int[] Sides { get; } = Enumerable.Repeat(initial, count).ToArray();
    public int Lowest => Sides.Min();
    public bool Maxed => Lowest == final;
    public int Next => Lowest == initial ? middle : final;
    public int Cost => Lowest == initial ? firstCost : secondCost;
    public string Composition => string.Join(" + ", Sides.GroupBy(x => x).OrderBy(g => g.Key)
        .Select(g => $"{g.Count()}D{g.Key}"));

    public void Reset() => Array.Fill(Sides, initial);
    public void Upgrade() => Sides[Array.IndexOf(Sides, Lowest)] = Next;
}
