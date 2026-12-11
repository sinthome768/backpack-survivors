using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class Main
{
    private bool _gardener;
    private int _gardenShieldBonus, _gardenHealingBonus;
    private float _gardenContactClock, _gardenPodCooldown;
    private readonly Dictionary<Tech, Button> _gardenStudies = new();
    private GardenerPlants.GrowthResult _gardenGrowth;
    private decimal GardenMultiplier => (1 + _loadoutStats.DamagePercent / 100m) * (1 + (_research.Tier - 1) * 0.1m);
    private int GardenValue(PlantKind kind, int seed, int mature) => _backpack.Items.Where(i => GardenerPlants.Find(i.Module)?.Kind == kind).Sum(i => GardenerPlants.IsMature(i.Module) ? mature : seed);

    private void StartGarden()
    {
        _backpack.Clear();
        _backpack.Add(new PlacedModule(GardenerPlants.Root, new(2,2), true));
        _backpack.Add(new PlacedModule(GardenerPlants.Catalog[0].Mature,new(1,0)));
        _backpack.Add(new PlacedModule(GardenerPlants.Catalog[0].Mature,new(1,4)));
        _backpack.Add(new PlacedModule(GardenerPlants.Catalog[1].Mature,new(0,1)));
        _gardenShieldBonus = _gardenHealingBonus = 0;
        _gardenGrowth = default;
    }
    private void PrepareGardenCombat()
    {
        if (!_gardener) return;
        _shield = BaseCombatStats.HealthLoss((GardenValue(PlantKind.Nut,10,60) + _gardenShieldBonus) * (1 + (_research.Tier-1)*0.1m));
        _repairPerTick = GardenValue(PlantKind.Dew,2,6) + _gardenHealingBonus;
        _gardenContactClock = _gardenPodCooldown = 0;
    }
    private void GardenRetaliate(Enemy enemy, int incoming)
    {
        if (!_gardener || incoming <= 0 || _health <= 0) return;
        int thorns = GardenValue(PlantKind.Thorn,5,16);
        if (thorns > 0 && enemy.IsTargetable)
        {
            enemy.Hit((thorns + _loadoutStats.BonusDamage) * GardenMultiplier, Vector2.Zero);
            DrawBeam(new[] { EnemyContact(enemy.Position), enemy.Position },new Color("#a6c99a"),2,0);
        }
        int pods = GardenValue(PlantKind.Pod,10,30);
        if (pods == 0 || _gardenPodCooldown > 0) return;
        _gardenPodCooldown = 2;
        foreach (var target in _enemies.Where(e => e.IsTargetable && e.Position.DistanceTo(EnemyContact(e.Position)) <= 80).ToArray())
            target.Hit((pods + _loadoutStats.BonusDamage) * GardenMultiplier,Vector2.Zero);
    }
    private void TickGarden(float dt)
    {
        if (!_gardener) return;
        _gardenPodCooldown = Math.Max(0,_gardenPodCooldown-dt);
        _gardenContactClock += dt;
        if (_gardenContactClock < 1) return;
        _gardenContactClock -= 1;
        // Passive root contact only. No target acquisition, projectile or remote damage.
        foreach (var enemy in _enemies.Where(e => e.IsTargetable && e.Position.DistanceTo(EnemyContact(e.Position)) <= e.HitRadius + 18).ToArray())
            enemy.Hit(3,Vector2.Zero);
    }
    private void SetPlantMenuDescription(PlacedModule item)
    {
        if (!_gardener) return;
        if (GardenerPlants.IsGarden(item.Module)) _menuPanel.GetNode<Label>("Description").Text = GardenerPlants.Find(item.Module) == null ? item.Module.Description : GardenerPlants.IsMature(item.Module) ? UiText.Translate("Mature") : UiText.Format("Seedling · Growth {0}/2", GardenerPlants.ProgressOf(item));
    }
    private void ShowGardenGrowthSummary()
    {
        var label = _summary.GetNode<Label>("GardenGrowth");
        label.Visible = _gardener && (_gardenGrowth.Matured > 0 || _gardenGrowth.Waiting > 0);
        if (!label.Visible) return;
        label.Text = UiText.Format("Plants matured: {0} · Moved to storage: {1}", _gardenGrowth.Matured, _gardenGrowth.Stored);
        if (_gardenGrowth.Waiting > 0)
            label.Text += "\n" + UiText.Format("No room in either grid: {0} waiting", _gardenGrowth.Waiting);
    }
    internal (PlacedModule Item, ModuleGrid Grid, BackpackBoard Board)? GardenPreview()
    {
        if (!_gardener || !IsPreparing || _floating.Item != null || _hoveredSlot is not {InBackpack:true} slot || GetItem(slot) is not {} item || GardenerPlants.Find(item.Module)==null || GardenerPlants.IsMature(item.Module)) return null;
        return (item,_backpack,GetNode<BackpackBoard>("Shop/Inventory/Loadout/Backpack"));
    }
    private bool ChooseGardenUpgrade(Upgrade upgrade)
    {
        if (!_gardener) return false;
        switch(upgrade)
        {
            case Upgrade.Damage: _baseStats = _baseStats with { BonusDamage = _baseStats.BonusDamage+3 }; break;
            case Upgrade.Multiplier: _baseStats = _baseStats with { DamagePercent = _baseStats.DamagePercent+10 }; break;
            case Upgrade.Speed: _gardenShieldBonus += 12; break;
            case Upgrade.CritChance: _gardenHealingBonus += 2; break;
            default: return false;
        }
        _pendingRewards--;
        NextRewardOrShop();
        return true;
    }
    private void GardenUpgradeButton(Button button, Upgrade upgrade)
    {
        if (!_gardener) return;
        var (text, icon) = upgrade switch
        {
            Upgrade.Damage => ("Retaliation +3", "retaliation"),
            Upgrade.Speed => ("Starting shield +12", "root-shield"),
            Upgrade.Multiplier => ("Plant damage +10%", "thorn-vine"),
            Upgrade.CritChance => ("Restore +2 health every 5 seconds", "dew-flower"),
            _ => ("Expand backpack  +1 cell", "")
        };
        button.Text = UiText.Translate(text);
        button.TooltipText = "";
        button.GetNode<TextureRect>("StatIcon").Texture = icon.Length>0 ? GardenerPlants.Art(icon) : null;
    }
    private void ShowGardenStats(GridContainer grid, BaseCombatStats stats)
    {
        bool preview = grid == GetNode<GridContainer>("CharacterSelect/StatsPanel/Stats");
        var rows = new[] {
            ("BonusDamage","retaliation","Retaliation",$"+{stats.BonusDamage}"),
            ("AttackSpeed","root-shield","Starting shield",$"+{(preview ? 0 : _gardenShieldBonus)}"),
            ("DamageBonus","thorn-vine","Plant damage",$"{stats.DamagePercent}%"),
            ("CritChance","dew-flower","Health per 5 seconds",$"+{(preview ? 0 : _gardenHealingBonus)}"),
            ("CritDamage","mother-root","Base health",$"{(preview ? 50 : MaxHealth)}"),
            ("Range","growth-rate","Waves to mature","2") };
        foreach(var (node,icon,name,value) in rows)
        {
            grid.GetNode<TextureRect>(node+"Icon").Texture = GardenerPlants.Art(icon);
            grid.GetNode<TextureRect>(node+"Icon").TooltipText = UiText.Translate(name);
            grid.GetNode<Label>(node).Text = value;
            grid.GetNode<Label>(node).TooltipText = UiText.Translate(name);
        }
    }
}
