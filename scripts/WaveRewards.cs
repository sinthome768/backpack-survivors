using Godot;
using System;
using System.Linq;

public partial class Main
{
    private enum Upgrade { Damage, Speed, Multiplier, CritChance, CritDamage, Cell, SummonHealth }
    private int PercentUpgrade => _druid ? 7 : _gambler ? 10 : 15;
    private static readonly string[] UpgradeNames =
    {
        "Damage  +2", "Attack speed  +{0}%", "Damage multiplier  +{0}%",
        "Critical chance  +5%", "Critical damage  +20%", "Expand backpack  +1 cell"
    };
    private static readonly string[] DruidUpgradeNames =
    {
        "Summon damage  +1", "Summon rate  +{0}%", "Summon multiplier  +{0}%",
        "Summon crit chance  +5%", "Summon crit damage  +20%", "Expand backpack  +1 cell", "Summon health  +8"
    };
    private int _level = 1, _experience, _pendingRewards, _waveKills, _waveExperience;
    private int NextLevelCost => 6 + (_level - 1) * 4;
    private readonly Upgrade[] _offers = new Upgrade[3];
    private Control _summary = null!, _choices = null!;
    private BackpackBoard _expansion = null!;
    private Button _continue = null!;
    private Button[] _picks = null!;
    private Label _rewardTitle = null!;

    private void RebuildBoards()
    {
        RebuildShopBoard();
        _battleSlots = GetNode<BackpackBoard>("Battle/Columns/Loadout/Backpack").Populate(_backpack, this);
    }

    private void RebuildShopBoard()
    {
        _hoveredSlot = null;
        _dropPreview = null;
        var equipped = _shopBoard.Populate(_backpack, this,
            _cellTrade == CellTrade.Buy ? BuyCell : null,
            _cellTrade == CellTrade.Sell ? SellCell : null);
        var storage = GetNode("Shop/Inventory/Loadout/Storage").GetChildren().Cast<ModuleSlot>().ToArray();
        for (int i = 0; i < storage.Length; i++)
        {
            storage[i].Game = this;
            storage[i].Cell = _storage.CellAtIndex(i);
            storage[i].Index = equipped.Length + i;
        }
        _slots = equipped.Concat(storage).ToArray();
    }

    private void BindWaveRewards()
    {
        _rewardTitle = LabelAt("WaveRewards/Title");
        _summary = GetNode<Control>("WaveRewards/Summary");
        _choices = GetNode<Control>("WaveRewards/Choices");
        _expansion = GetNode<BackpackBoard>("WaveRewards/Expansion");
        _continue = _summary.GetNode<Button>("Continue");
        _continue.Pressed += ContinueSummary;
        _picks = _choices.GetChildren().Cast<Button>().ToArray();
        for (int i = 0; i < _picks.Length; i++)
        {
            int index = i;
            _picks[i].Pressed += () => ChooseUpgrade(index);
        }
    }

    private void GainExperience(int amount)
    {
        _waveExperience += amount;
        _experience += amount;
        while (_experience >= NextLevelCost)
        {
            _experience -= NextLevelCost;
            _level++;
            _pendingRewards++;
            _health += 5;
        }
        RefreshExperience();
        RefreshHeader();
    }

    private void RefreshExperience()
    {
        ShowLuck("Battle/Columns/Loadout/Luck", Luck);
        LabelAt("Battle/Columns/Loadout/Experience").Text = $"{_experience}/{NextLevelCost}";
        var bar = GetNode<ProgressBar>("Battle/Columns/Loadout/ExperienceBar");
        bar.MaxValue = NextLevelCost;
        bar.Value = _experience;
    }

    private void ShowWaveSummary(int gold, int science, int[]? dice = null, int[]? researchDice = null, int bounty = 0)
    {
        _summary.Show();
        _choices.Hide();
        _expansion.Hide();
        int endless = Balance.EndlessNumber(_wave);
        _rewardTitle.Text = endless > 0 ? UiText.Format("Endless {0} cleared", endless)
            : UiText.Format("Wave {0} cleared", _wave + 1);
        _summary.GetNode<Label>("Kills").Text = _waveKills.ToString();
        _summary.GetNode<Label>("Experience").Text = $"+{_waveExperience}";
        _summary.GetNode<Label>("Gold").Text = $"+{gold}";
        var roll = _summary.GetNode<Control>("Dice");
        roll.Visible = dice != null && researchDice != null;
        if (dice != null && researchDice != null)
        {
            string breakdown = string.Join(" + ", dice);
            if (bounty > 0) breakdown += UiText.Format(" + {0} bounty", bounty);
            roll.GetNode<Label>("Ore").Text = $"{UiText.Ore}  {breakdown} = {gold}";
            roll.GetNode<Label>("Science").Text = $"{UiText.Research}  {string.Join(" + ", researchDice)} = {science}";
        }
        _summary.GetNode<Label>("Science").Text = $"+{science}";
        _summary.GetNode<Control>("SoulProgress").Visible = _druid;
        _summary.GetNode<Label>("SoulProgress/Souls").Text = $"{_souls}/{SoulsPerPoint}";
        _summary.GetNode<Label>("Health").Text = $"{_health}/{MaxHealth}";
        ShowGardenGrowthSummary();
        _continue.Text = _wave == Balance.Waves.Length - 1 ? "Continue" :
            _pendingRewards > 0 ? UiText.Format("Level up ({0})", _pendingRewards) : "Enter shop";
        ShowScreen("WaveRewards", "Summary/Continue");
    }

    private void ContinueSummary()
    {
        if (_phase != Phase.Settlement || InputLocked || !_summary.Visible) return;
        _summary.Hide();
        if (_wave == Balance.Waves.Length - 1)
            ShowRunResult(true);
        else
            NextRewardOrShop();
    }

    private void EnterEndless()
    {
        if (InputLocked || _phase != Phase.Ended || _screen.Name != "Results" ||
            _wave != Balance.Waves.Length - 1 || _health <= 0) return;
        _phase = Phase.Settlement;
        if (_history != null)
        {
            _history.Result = "unfinished";
            _history.Save();
        }
        NextRewardOrShop();
    }

    private void NextRewardOrShop()
    {
        RefreshEquipmentStats();
        _expansion.Hide();
        if (_pendingRewards == 0)
        {
            _choices.Hide();
            _wave++;
            _phase = Phase.Preparing;
            RestockShop();
            RefreshLoadout();
            ShowScreen("Shop", "StartWave");
            return;
        }

        _rewardTitle.Text = UiText.Format("Level {0} upgrade", _level - _pendingRewards + 1);
        var pool = Enum.GetValues<Upgrade>().Where(u => _gardener ? u is Upgrade.Damage or Upgrade.Speed or Upgrade.Multiplier or Upgrade.CritChance or Upgrade.Cell : _druid || u != Upgrade.SummonHealth).ToList();
        for (int i = 0; i < _offers.Length; i++)
        {
            int draw = _random.RandiRange(0, pool.Count - 1);
            _offers[i] = pool[draw];
            pool.RemoveAt(draw);
            string label = (_druid ? DruidUpgradeNames : UpgradeNames)[(int)_offers[i]];
            _picks[i].Text = _offers[i] is Upgrade.Speed or Upgrade.Multiplier
                ? UiText.Format(label, PercentUpgrade) : label;
            var symbol = _offers[i] switch
            {
                Upgrade.Damage => StatSymbol.Damage,
                Upgrade.Speed => _druid ? StatSymbol.SummonRate : StatSymbol.AttackSpeed,
                Upgrade.Multiplier => StatSymbol.Multiplier,
                Upgrade.CritChance => StatSymbol.CritChance,
                Upgrade.CritDamage => StatSymbol.CritDamage,
                Upgrade.SummonHealth => StatSymbol.SummonHealth,
                _ => null
            };
            _picks[i].GetNode<TextureRect>("StatIcon").Texture = symbol?.Icon;
            _picks[i].TooltipText = symbol?.Name(_druid) ?? "";
            GardenUpgradeButton(_picks[i], _offers[i]);
        }
        _choices.Show();
        if (_screen.Name == "WaveRewards") _picks[0].GrabFocus();
        else ShowScreen("WaveRewards", "Choices/" + _picks[0].Name);
    }

    private void ChooseUpgrade(int index)
    {
        if (InputLocked || _phase != Phase.Settlement || !_choices.Visible) return;
        _choices.Hide();
        var upgrade = _offers[index];
        if (upgrade == Upgrade.Cell)
        {
            _rewardTitle.Text = "Place a backpack cell";
            var slots = _expansion.Populate(_backpack, this, PlaceExpansion);
            RefreshSlots(slots, EquippedBoostLinks());
            _expansion.Show();
            _expansion.GetChildren().OfType<Button>().First().GrabFocus();
            return;
        }
        if (ChooseGardenUpgrade(upgrade)) return;
        var stats = _baseStats;
        _baseStats = upgrade switch
        {
            Upgrade.SummonHealth => stats with { SummonHealth = stats.SummonHealth + 8 },
            Upgrade.Damage => stats with { BonusDamage = stats.BonusDamage + (_druid ? 1 : 2) },
            Upgrade.Speed => stats with { AttackSpeedPercent = stats.AttackSpeedPercent + PercentUpgrade },
            Upgrade.Multiplier => stats with { DamagePercent = stats.DamagePercent + PercentUpgrade },
            Upgrade.CritChance => stats with { CritChancePercent = stats.CritChancePercent + 5 },
            Upgrade.CritDamage => stats with { CritDamagePercent = stats.CritDamagePercent + 20 },
            _ => throw new InvalidOperationException()
        };
        _pendingRewards--;
        NextRewardOrShop();
    }

    private void PlaceExpansion(Vector2I cell)
    {
        if (InputLocked || _phase != Phase.Settlement || !_expansion.Visible || !_backpack.TryExpand(cell)) return;
        RebuildBoards();
        _pendingRewards--;
        NextRewardOrShop();
    }
}
