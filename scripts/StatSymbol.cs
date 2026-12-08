using Godot;

internal sealed class StatSymbol
{
    internal static readonly StatSymbol Damage = new("flat-damage", "Flat damage", "Summon damage");
    internal static readonly StatSymbol Multiplier = new("damage-bonus", "Damage bonus", "Summon multiplier");
    internal static readonly StatSymbol CritChance = new("crit-chance", "Crit chance", "Summon crit chance");
    internal static readonly StatSymbol CritDamage = new("crit-damage", "Crit damage", "Summon crit damage");
    internal static readonly StatSymbol AttackSpeed = new("attack-speed", "Attack speed");
    internal static readonly StatSymbol SummonRate = new("summon-rate", "Summon rate");
    internal static readonly StatSymbol Range = new("range", "Range");
    internal static readonly StatSymbol SummonHealth = new("summon-health", "Summon health");

    internal Texture2D Icon { get; }
    private readonly string _name, _druidName;

    private StatSymbol(string file, string name, string? druidName = null)
    {
        Icon = GD.Load<Texture2D>($"res://assets/ui/attributes/{file}.svg");
        _name = name;
        _druidName = druidName ?? name;
    }

    internal string Name(bool druid) => druid ? _druidName : _name;
}
