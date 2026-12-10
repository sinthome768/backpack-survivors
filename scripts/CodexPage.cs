using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using static UiText;

public partial class CodexPage : Control
{
    [Export] public PackedScene TileScene { get; set; } = null!;
    [Export] public PackedScene RowScene { get; set; } = null!;
    [Export] public PackedScene CardScene { get; set; } = null!;
    [Export] public PackedScene AnimalScene { get; set; } = null!;

    private enum Tab { Modules, Characters, Summons, Enemies, Technology }
    private sealed record Entry(string Key, string Name, Texture2D Icon, ModuleRole Role, string Description,
        string Category, Module? Item = null, AnimalKind? Animal = null, Study? Study = null,
        CodexCatalog.Creature? Enemy = null, Module? Starter = null);

    private CodexProgress _progress = null!;
    private Control _research = null!;
    private Control _body = null!;
    private Timer _animation = null!;
    private TextureRect _art = null!;
    private Button[] _tabs = [], _levels = [];
    private Texture2D[] _frames = [];
    private int _frame;
    private Tab _tab;
    private readonly List<Entry> _entries = new();
    private GridContainer? _grid;
    private int _selected;
    private const int Segments = 24;

    public override void _Ready()
    {
        _body = GetNode<Control>("Detail/Body");
        _animation = GetNode<Timer>("Detail/Stage/Animation");
        _art = GetNode<TextureRect>("Detail/Stage/Art");
        _animation.Timeout += () => _art.Texture = _frames[_frame = (_frame + 1) % _frames.Length];
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree()) _animation.Stop();
            else if (_frames.Length > 1) _animation.Start();
        };
        var meter = GetNode<Control>("Footer/Meter");
        for (int i = 1; i < Segments; i++) meter.AddChild(meter.GetChild(0).Duplicate());
        _tabs = GetNode("Tabs").GetChildren().Cast<Button>().ToArray();
        foreach (var tab in _tabs)
            tab.Pressed += () => Browse((Tab)tab.GetIndex());
        _levels = _body.GetNode("Levels").GetChildren().Cast<Button>().ToArray();
        foreach (var level in _levels)
            level.Pressed += () => Select(_selected, level.GetIndex() + 1);
    }

    internal void Open(CodexProgress progress, Control research)
    {
        _progress = progress;
        _research = research;
        Browse(Tab.Modules);
    }

    private void Browse(Tab tab)
    {
        if (_grid != null)
        {
            foreach (var child in _grid.GetChildren())
            {
                _grid.RemoveChild(child);
                child.QueueFree();
            }
        }
        _tab = tab;
        _tabs[(int)tab].ButtonPressed = true;
        GetNode<Control>("Modules").Visible = tab == Tab.Modules;
        GetNode<Control>("Characters").Visible = tab == Tab.Characters;
        GetNode<Control>("Summons").Visible = tab == Tab.Summons;
        var scroll = GetNode<ScrollContainer>("Scroll");
        scroll.Visible = tab is Tab.Enemies or Tab.Technology;
        scroll.ScrollVertical = 0;
        _grid = GetNode<GridContainer>(scroll.Visible ? "Scroll/Rows" : tab.ToString());
        _entries.Clear();
        switch (tab)
        {
            case Tab.Modules:
                foreach (var item in CodexCatalog.Modules)
                    _entries.Add(new(CodexProgress.ModuleKey(item), item.Name, item.Icon!, item.Role, item.Description,
                        item.Category.ToString(), Item: item));
                break;
            case Tab.Characters:
                foreach (var hero in CodexCatalog.Characters)
                    _entries.Add(new(CodexProgress.Character(hero.Role), Translate(hero.Name), CodexArt.Portrait(hero.Role),
                        hero.Role, Translate(hero.Description), "Characters", Starter: hero.Starter));
                break;
            case Tab.Summons:
                foreach (var kind in CodexCatalog.Forms.Keys)
                    _entries.Add(new(CodexProgress.Animal(kind, 1), Translate(kind.ToString()), CodexArt.Animal(kind, 1)[0],
                        ModuleRole.Druid, "", "Summons", Animal: kind));
                break;
            case Tab.Enemies:
                foreach (var enemy in CodexCatalog.Enemies)
                    _entries.Add(new("enemy/" + enemy.Id, Translate(enemy.Name), CodexArt.Enemy(enemy)[0],
                        ModuleRole.Shared, Translate(enemy.Description), enemy.Kind, Enemy: enemy));
                break;
            case Tab.Technology:
                AddStudies(ModuleRole.Engineer, "Studies", ResearchProgress.Tree);
                AddStudies(ModuleRole.Druid, "DruidStudies", ResearchProgress.DruidTree);
                AddStudies(ModuleRole.Gambler, "GamblerStudies", ResearchProgress.GamblerTree);
                break;
        }
        var template = tab switch
        {
            Tab.Modules => TileScene, Tab.Characters => CardScene, Tab.Summons => AnimalScene, _ => RowScene
        };
        for (int i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            var button = template.Instantiate<Button>();
            _grid.AddChild(button);
            int index = i;
            button.Pressed += () => Select(index);
            var state = _progress[entry.Key];
            var icon = button.GetNode<TextureRect>("Icon");
            icon.Texture = entry.Icon;
            bool unknown = IsUndiscovered(entry);
            if (unknown) icon.SelfModulate = GetThemeColor("Unknown", "Codex");
            else if (state != Discovery.Owned) icon.SelfModulate = GetThemeColor("Seen", "Codex");
            if (entry.Item is { } item)
            {
                button.TooltipText = unknown ? "" : entry.Name;
                button.GetNode<Label>("Unknown").Visible = unknown;
                var style = (StyleBoxFlat)button.GetNode<Panel>("Surface").GetThemeStylebox("panel");
                style.BgColor = GetThemeColor(state == Discovery.Owned ? item.Category.ToString() : "Locked", "Codex");
                style.BorderColor = state == Discovery.Owned ? RarityColor(item) : GetThemeColor("MutedEdge", "Codex");
            }
            else button.GetNode<Label>("Name").Text = unknown ? "???" : entry.Name;
        }
        UpdateCount();
        int first = _entries.FindIndex(e => _progress[e.Key] == Discovery.Owned);
        if (first < 0) first = _entries.FindIndex(e => !IsUndiscovered(e));
        Select(Math.Max(0, first));
    }

    private void AddStudies(ModuleRole role, string group, Dictionary<Tech, Study> studies)
    {
        foreach (var (tech, study) in studies)
        {
            var icon = _research.GetNode<Button>($"{group}/{tech}").Icon ?? CodexArt.Portrait(role);
            _entries.Add(new(CodexProgress.Study(role, tech), Translate(study.Name), icon, role,
                Translate(study.Description), role == ModuleRole.Engineer ? "Engineering Base" : role.ToString(), Study: study));
        }
    }

    private bool IsUndiscovered(Entry entry) => _tab is Tab.Modules or Tab.Enemies or Tab.Summons &&
        _progress[entry.Key] == Discovery.Unknown;
    private Color RarityColor(Module item) => GetThemeColor(item.Tier.ToString(), "Codex");

    private void UpdateCount()
    {
        int owned = _entries.Count(e => _progress[e.Key] == Discovery.Owned), total = _entries.Count;
        if (_tab == Tab.Summons)
        {
            total *= _levels.Length;
            owned = CodexCatalog.Forms.Keys.Sum(kind => Enumerable.Range(1, _levels.Length)
                .Count(level => _progress[CodexProgress.Animal(kind, level)] == Discovery.Owned));
        }
        GetNode<Label>("Footer/Caption").Text = _tab == Tab.Modules ? "Owned" : _tab.ToString();
        GetNode<Label>("Footer/Count").Text = Format("{0} / {1}", owned, total);
        var meter = GetNode<Control>("Footer/Meter");
        meter.Visible = _tab == Tab.Modules;
        for (int i = 0; i < Segments; i++)
            meter.GetChild<ColorRect>(i).Color = GetThemeColor(i < Mathf.RoundToInt(Segments * owned / (float)total)
                ? "Filled" : "Empty", "Codex");
    }

    private void Select(int index, int level = 1)
    {
        _selected = index;
        var entry = _entries[index];
        var item = entry.Item;
        foreach (Button button in _grid!.GetChildren())
        {
            bool selected = button.GetIndex() == index;
            button.SetPressedNoSignal(selected);
            if (item != null) button.GetNode<Node2D>("Selection").Visible = selected;
        }
        var state = _progress[entry.Key];
        bool hidden = IsUndiscovered(entry);
        var status = GetNode<Label>("Detail/Stage/Status");
        status.Text = _tab switch
        {
            Tab.Characters => state == Discovery.Owned ? "Used" : "Unused",
            Tab.Technology => state == Discovery.Owned ? "Studied" : "Not studied",
            Tab.Enemies when !hidden => state == Discovery.Owned ? "Defeated" : "Encountered",
            Tab.Summons when !hidden => "Summoned",
            _ => state.ToString()
        };
        status.SelfModulate = state == Discovery.Owned ? Colors.White : GetThemeColor("Seen", "Codex");
        GetNode<Label>("Detail/Stage/Number").Text = $"No. {index + 1:000}";
        GetNode<TextureRect>("Detail/Stage/Backdrop").Texture =
            GD.Load<Texture2D>($"res://assets/ui/battle-sidebar/{CodexArt.RoleFile(entry.Role)}.svg");
        _body.GetNode<Label>("Heading/Name").Text = hidden ? "???" : entry.Name;
        _body.GetNode<Label>("Heading/Price").Text = !hidden && item is { Cost: > 0 } ? $"{Ore} {item.Cost}" : "";
        _body.GetNode<Control>("Meta").Visible = !hidden;
        _body.GetNode<Control>("Rule").Visible = !hidden;
        var tier = _body.GetNode<Label>("Meta/Tier");
        tier.Visible = _body.GetNode<Control>("Meta/Pipe").Visible = item != null;
        if (item != null)
        {
            tier.Text = item.TierName;
            tier.SelfModulate = RarityColor(item);
        }
        _body.GetNode<Label>("Meta/Category").Text = entry.Category;
        var shape = _body.GetNode<GridContainer>("Meta/Shape");
        shape.Visible = item != null;
        if (item != null)
        {
            var cells = item.Cells;
            shape.Columns = cells.Max(c => c.X) + 1;
            int count = shape.Columns * (cells.Max(c => c.Y) + 1);
            foreach (ColorRect cell in shape.GetChildren())
            {
                int i = cell.GetIndex();
                cell.Visible = i < count;
                cell.SelfModulate = cells.Contains(new Vector2I(i % shape.Columns, i / shape.Columns))
                    ? Colors.White : Colors.Transparent;
            }
        }

        _body.GetNode<Control>("Levels").Visible = entry.Animal != null && !hidden;
        for (int i = 1; i <= 3; i++) _body.GetNode<Control>("Stat" + i).Hide();
        var description = _body.GetNode<Label>("Description");
        description.Text = hidden ? "" : entry.Description;
        if (!hidden)
        {
            if (entry.Animal is { } kind)
            {
                description.Text = Translate(CodexCatalog.Forms[kind][level - 1]);
                foreach (var button in _levels)
                {
                    int n = button.GetIndex() + 1;
                    button.Disabled = _progress[CodexProgress.Animal(kind, n)] != Discovery.Owned;
                    button.SetPressedNoSignal(n == level);
                }
            }
            if (item?.Passive is { Growth: > 0 } passive) description.Text += "\n" + passive.GrowthDescription;
            if (level == 1) ShowStats(entry);
        }
        ShowArt(entry, state, hidden, level);
    }

    private void ShowStats(Entry entry)
    {
        void Row(int index, string key, string value, StatSymbol? symbol = null)
        {
            var row = _body.GetNode<Control>("Stat" + index);
            row.Show();
            row.GetNode<Label>("Key").Text = key;
            row.GetNode<Label>("Value").Text = value;
            var icon = row.GetNode<TextureRect>("Icon");
            icon.Visible = symbol != null;
            icon.Texture = symbol?.Icon;
        }
        static string Seconds(float seconds) => Format("{0} s", seconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        if (entry.Item?.Animal is { } animal)
        {
            var stats = DruidTotems.Stats(animal);
            Row(1, "Summon interval", Seconds(stats.SummonInterval), StatSymbol.SummonRate);
            Row(2, "Summon health", stats.Health.ToString(), StatSymbol.SummonHealth);
            Row(3, "Summon damage", stats.Damage.ToString(), StatSymbol.Damage);
        }
        else if (entry.Item is { IsWeapon: true } weapon)
        {
            if (weapon.StasisDuration > 0) Row(1, "Blast radius", weapon.BlastRadius.ToString());
            else Row(1, "Base damage", weapon.DeviceScene == "ScatterGun" ? $"3 × {weapon.BaseDamage / 3}" : weapon.BaseDamage.ToString(), StatSymbol.Damage);
            Row(2, "Attack interval", Seconds(weapon.BaseInterval), StatSymbol.AttackSpeed);
            Row(3, "Range", weapon.Range.ToString(), StatSymbol.Range);
        }
        else if (entry.Animal is { } species)
        {
            var stats = DruidTotems.Stats(species);
            Row(1, "Base HP", stats.Health.ToString(), StatSymbol.SummonHealth);
            Row(2, "Base damage", stats.Damage.ToString(), StatSymbol.Damage);
            Row(3, "Attack interval", Seconds(stats.AttackInterval), StatSymbol.AttackSpeed);
        }
        else if (entry.Enemy is { } foe)
        {
            Row(1, "First wave", foe.Wave.ToString());
            Row(2, "Base HP on arrival", foe.Health.ToString());
        }
        else if (entry.Starter is { } starter)
        {
            Row(1, "Starting module", entry.Role == ModuleRole.Druid ? Format("{0} ×2", starter.Name) : starter.Name);
            Row(2, "", entry.Role == ModuleRole.Gambler ? GamblerKit.StartingCoil.Name : Module.MiningCore.Name);
        }
        else if (entry.Study is { } study)
        {
            if (entry.Role == ModuleRole.Engineer) Row(1, "Base tier", study.Tier.ToString());
            Row(2, "Research cost", Format("{0} RP", study.Cost));
        }
    }

    private void ShowArt(Entry entry, Discovery state, bool hidden, int level)
    {
        _animation.Stop();
        _frame = 0;
        _frames = entry switch
        {
            _ when hidden => [entry.Icon],
            { Item: { } item } when state == Discovery.Owned => CodexArt.Device(item),
            { Animal: { } kind } => CodexArt.Animal(kind, level),
            { Enemy: { } enemy } => CodexArt.Enemy(enemy),
            _ => [entry.Icon]
        };
        var still = GetNode<TextureRect>("Detail/Stage/Still");
        still.Visible = _frames.Length == 1;
        _art.Visible = !still.Visible;
        var target = still.Visible ? still : _art;
        target.Texture = _frames[0];
        target.SelfModulate = hidden ? GetThemeColor("Unknown", "Codex") :
            state == Discovery.Seen && entry.Item != null ? GetThemeColor("Seen", "Codex") : Colors.White;
        if (_frames.Length > 1 && IsVisibleInTree()) _animation.Start();
    }
}
