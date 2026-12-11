using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class Main : Control
{
    private FloatingModule _floating = null!;
    [Export] public PackedScene EnemyScene { get; set; } = null!;
    [Export] public PackedScene SpecialEnemyScene { get; set; } = null!;
    [Export] public Godot.Collections.Dictionary<string, PackedScene> EnemyVariantScenes { get; set; } = new();
    [Export] public PackedScene? BuffReceiveScene { get; set; }
    [Export] public PackedScene ShotScene { get; set; } = null!;
    [Export] public PackedScene PulseBoltScene { get; set; } = null!;
    [Export] public PackedScene MortarShellScene { get; set; } = null!;

    private enum Phase { Menu, Preparing, Fighting, LastChance, Cleared, Settlement, Ended }
    private int MaxHealth => 50 + (_level - 1) * 5 + _loadoutStats.BonusHealth;
    private const float WarningSeconds = 0.48f;
    private const float ClearPause = 0.3f;
    private const float SpawnSpacing = 34f;
    private static readonly Vector2 SpawnCenter = new(616, 303);
    private static readonly Vector2[] SpawnPoints =
    {
        new(320, 140), new(470, 102), new(616, 79), new(762, 102),
        new(912, 140), new(942, 303), new(912, 466), new(762, 504),
        new(616, 527), new(470, 504), new(320, 466), new(290, 303)
    };

    private readonly ModuleGrid _backpack = new(5, 5);
    private readonly ModuleGrid _storage = new(8, 6);
    private readonly List<Enemy> _enemies = new();
    private readonly List<PulseBolt> _pulseBolts = new();
    private readonly List<MortarShell> _mortarShells = new();
    private BattleFormation _formation = null!;
    private readonly Dictionary<PlacedModule, Node2D> _devices = new();
    private Weapon? _previewWeapon;
    private PixelGuide _rangeRing = null!, _aimLine = null!;
    private readonly List<Weapon> _weapons = new();
    private readonly RandomNumberGenerator _random = new();
    private readonly ResearchProgress _research = new();
    private RunDifficulty _difficulty = RunDifficulty.Levels[3];
    private readonly ShopStock _stock = new();
    private ModuleSlot[] _battleSlots = null!;
    private ModuleSlot[] _slots = null!;
    private Control _moduleMenu = null!;
    private Panel _menuPanel = null!;
    private Button _transfer = null!;
    private Button _rotate = null!;
    private Button _sell = null!;
    private ModuleSlot? _menuSlot;
    private ModuleSlot? _dropPreview;
    private ModuleSlot? _hoveredSlot;
    private ShopShelf[] _shelves = null!;
    private readonly Dictionary<Tech, Button> _engineerStudies = new(), _druidStudies = new(), _gamblerStudies = new();
    private Dictionary<Tech, Button> _studies => _gardener ? _gardenStudies : _research.Catalog == ResearchProgress.GamblerTree
        ? _gamblerStudies : _research.Catalog == ResearchProgress.DruidTree ? _druidStudies : _engineerStudies;
    private PanelContainer _studyTip = null!;
    private Tech? _inspectedStudy;
    private int _freeRefreshes;
    private Module? _armoryOffer;
    private Button _refreshShop = null!;
    private Button _openResearch = null!;
    private Button _closeResearch = null!;
    private Control _researchPanel = null!;
    private BalanceReadout _shopGold = null!, _shopScience = null!, _researchGold = null!, _researchScience = null!;
    private Button _action = null!;
    private Node2D _actors = null!;
    private Sprite2D[] _spawnWarnings = null!;
    private Control[] _screens = null!;
    private Control _screen = null!;
    private SettingsMenu _settings = null!;
    private Control _shutter = null!;
    private AnimationPlayer _doorMotion = null!;
    private AnimationPlayer _researchMotion = null!;
    private AnimationPlayer _researchFlash = null!;
    private AudioStreamPlayer _confirmSound = null!;
    private AudioStreamPlayer _placeSound = null!;
    private AudioStreamPlayer _pulseFire = null!, _mortarFire = null!, _mortarBlast = null!;
    private AudioStreamPlayer _crawlerHit = null!, _armorHit = null!;
    private bool _changingPage;
    private bool _quitting;
    internal bool InputLocked => _changingPage || _quitting || _researchMotion.IsPlaying();
    private Label _timer = null!;
    private int _lastBatchStart = -1;
    private int _batchesSpawned;
    private float _nextWarningAt, _arrivalAt;
    private int _pendingDirections;
    private bool _eliteWarning, _escortWarning;
    private readonly int[] _groupSizes = new int[4];
    private Phase _phase;
    private RunHistory? _history;
    private HistoryWave? RecordedWave => _history?.Waves.LastOrDefault();
    private int _wave;
    private Wave _activeWave;
    private int _gold;
    private int _waveMinedOre;
    private int _health;
    private static readonly BaseCombatStats StartingStats = new();
    private bool _druid, _gambler;
    private Module StartingEquipment => _gardener ? GardenerPlants.Catalog[0].Mature : _druid ? DruidTotems.Modules[0] : _gambler ? GamblerKit.Cards : StartingWeapon;
    private static Module StartingWeapon => Module.Catalog[0];
    private BaseCombatStats _baseStats = StartingStats;
    private BaseCombatStats _loadoutStats = StartingStats;
    private int _spawned, _generatedEnemies;
    private float _time;

    private sealed class Weapon(Module module, int adjacentDamage, BaseCombatStats stats, Node2D device)
    {
        public Node2D Device { get; } = device;
        public Enemy? Target { get; set; }
        public Module Module { get; } = module;
        public BaseCombatStats Stats { get; } = stats;
        public float Range => Stats.WeaponRange(Module);
        public int AdjacentDamage { get; } = adjacentDamage;
        public Node2D Aim { get; } = device.GetNode<Node2D>("Aim");
        public Marker2D Muzzle { get; } = device.GetNode<Marker2D>("Aim/Muzzle");
        public AnimationPlayer Motion { get; } = device.GetNode<AnimationPlayer>("AnimationPlayer");
        public float Cooldown { get; set; }
        public GamblerModule[] Links { get; init; } = [];
        public GamblerRevolver? Cylinder { get; } = module.DeviceScene == "DiceRevolver" ? new() : null;
    }

    internal bool IsPreparing => _phase == Phase.Preparing && !_researchPanel.Visible;
    internal bool CanEditBackpack => !InputLocked && CanShop && _screen.Name == "Shop";
    private Label LabelAt(string path) => GetNode<Label>(path);

    public override void _Ready()
    {
        _screens = GetChildren().OfType<Control>().ToArray();
        _settings = GetNode<SettingsMenu>("Settings");
        _shutter = GetNode<Control>("Feedback/Shutter");
        _doorMotion = _shutter.GetNode<AnimationPlayer>("Motion");
        _researchMotion = GetNode<AnimationPlayer>("Shop/ResearchPanel/Motion");
        _confirmSound = GetNode<AudioStreamPlayer>("Feedback/Confirm");
        _placeSound = GetNode<AudioStreamPlayer>("Feedback/Place");
        _pulseFire = GetNode<AudioStreamPlayer>("Feedback/PulseFire");
        _mortarFire = GetNode<AudioStreamPlayer>("Feedback/MortarFire");
        _mortarBlast = GetNode<AudioStreamPlayer>("Feedback/MortarBlast");
        _crawlerHit = GetNode<AudioStreamPlayer>("Feedback/CrawlerHit");
        _armorHit = GetNode<AudioStreamPlayer>("Feedback/ArmorHit");
        var hoverSound = GetNode<AudioStreamPlayer>("Feedback/Hover");
        var menu = GetNode<PackMenu>("MainMenu");
        menu.Hovered += () =>
        {
            if (!InputLocked && !hoverSound.Playing) hoverSound.Play();
        };
        menu.Confirmed += () => { if (!InputLocked) _confirmSound.Play(); };
        foreach (var button in FindChildren("*", "Button").OfType<FeedbackButton>())
        {
            button.Hovered += () =>
            {
                if (!InputLocked && !hoverSound.Playing) hoverSound.Play();
            };
            button.Pressed += () =>
            {
                if (!InputLocked && !button.Disabled) _confirmSound.Play();
            };
        }
        var field = GetNode<Control>("Battle/Columns/Combat/Arena/Field");
        _rangeRing = field.GetNode<PixelGuide>("RangeRing");
        _summonProgress = field.GetNode<ProgressBar>("SummonProgress");
        _animalExperience = field.GetNode<AnimalBattlePreview>("AnimalExperience");
        _elitePreviewsLayer = field.GetNode<Control>("EliteAnimalPreviews");
        _aimLine = field.GetNode<PixelGuide>("AimLine");
        _actors = field.GetNode<Node2D>("Actors");
        _floatingText = field.GetNode<Node2D>("FloatingText");
        _waveFinishMotion = GetNode<AnimationPlayer>("Battle/Columns/Combat/Arena/WaveFinishMotion");
        _formation = field.GetNode<BattleFormation>("Deployment");
        _spawnWarnings = field.GetNode<Node2D>("SpawnWarnings").GetChildren().OfType<Sprite2D>().ToArray();
        _timer = LabelAt("Battle/Columns/Combat/Timer");
        _action = GetNode<Button>("Shop/StartWave");
        _action.Pressed += StartWave;
        var baseChoice = GetNode<Button>("CharacterSelect/Roster/Choices/MiningBase");
        var druidChoice = GetNode<Button>("CharacterSelect/Roster/Choices/Druid");
        var gardenChoice = GetNode<Button>("CharacterSelect/Roster/Choices/Gardener");
        var gamblerChoice = GetNode<Button>("CharacterSelect/Roster/Choices/Gambler");
        Button SelectedCharacter() => _gardener ? gardenChoice : _gambler ? gamblerChoice : _druid ? druidChoice : baseChoice;
        var deploy = GetNode<Button>("CharacterSelect/StatsPanel/Confirm");
        var version = GetNode<Button>("MainMenu/Version");
        version.Text = $"v{ProjectSettings.GetSetting("application/config/version").AsString()}";
        var notes = GetNode<PatchNotes>("PatchNotes");
        version.Pressed += () =>
        {
            notes.OpenLatest();
            ShowScreen("PatchNotes", "Back");
        };
        notes.GetNode<Button>("Back").Pressed += ClosePatchNotes;
        GetNode<Button>("MainMenu/Play").Pressed += () =>
        {
            baseChoice.ButtonPressed = false;
            druidChoice.ButtonPressed = false;
            gamblerChoice.ButtonPressed = false;
            _druid = _gambler = false;
            _gardener = false;
            gardenChoice.ButtonPressed = false;
            RefreshProfile();
            ShowScreen("CharacterSelect", "Roster/Choices/MiningBase");
        };
        GetNode<Button>("MainMenu/Settings").Pressed += () => ShowScreen("Settings", "Back");
        var historyPage = GetNode<HistoryPage>("History");
        GetNode<Button>("MainMenu/History").Pressed += () =>
        {
            historyPage.Reload();
            ShowScreen("History", "Back");
        };
        historyPage.GetNode<Button>("Back").Pressed += CloseHistory;
        _settings.GetNode<Button>("Back").Pressed += CloseSettings;
        _settings.GetNode<Button>("Video").Pressed += () => ShowScreen("VideoSettings", "Back");
        var videoSettings = GetNode<Control>("VideoSettings");
        _settings.BindVideoPage(videoSettings, GetNode<CanvasLayer>("CrtFilter"));
        videoSettings.GetNode<Button>("Back").Pressed += CloseVideoSettings;
        GetNode<Button>("MainMenu/Quit").Pressed += () =>
        {
            if (!InputLocked) QuitGame();
        };
        GetTree().AutoAcceptQuit = false;
        GetTree().Root.CloseRequested += QuitGame;
        GetNode<Button>("CharacterSelect/Back").Pressed += ShowMenu;
        void SelectCharacter(bool selected)
        {
            _druid = druidChoice.ButtonPressed;
            _gambler = gamblerChoice.ButtonPressed;
            _gardener = gardenChoice.ButtonPressed;
            RefreshProfile();
            bool chosen = baseChoice.ButtonPressed || _druid || _gambler || _gardener;
            deploy.Disabled = !chosen;
            deploy.FocusMode = chosen ? FocusModeEnum.All : FocusModeEnum.None;
        }
        baseChoice.Toggled += SelectCharacter;
        druidChoice.Toggled += SelectCharacter;
        gardenChoice.Toggled += SelectCharacter;
        gamblerChoice.Toggled += SelectCharacter;
        var difficultyPage = GetNode<DifficultySelect>("DifficultySelect");
        deploy.Pressed += () =>
        {
            var chosen = SelectedCharacter();
            difficultyPage.SetCharacter(chosen.Text, chosen.Icon);
            difficultyPage.RefreshRules();
            ShowScreen("DifficultySelect", difficultyPage.SelectedButtonPath);
        };
        difficultyPage.GetNode<Button>("Back").Pressed += BackToCharacter;
        difficultyPage.GetNode<Button>("Rules/Start").Pressed += () =>
        {
            _difficulty = RunDifficulty.Levels[difficultyPage.SelectedLevel];
            _history = new RunHistory();
            StartRun();
        };
        void RefreshProfile()
        {
            var profile = GetNode<Control>("CharacterSelect/Profile");
            var chosen = SelectedCharacter();
            profile.GetNode<TextureRect>("Portrait").Texture = chosen.Icon;
            profile.GetNode<Label>("Character").Text = chosen.Text;
            ShowLuck("CharacterSelect/StatsPanel/Luck", GamblerKit.LuckAt(1));
            profile.GetNode<Label>("Description").Text = _gardener ? "Grow seeds into larger plants. Defend through shields and retaliation." : _gambler ? "Roll 5D6 for ore and 2D4 for RP. No mining."
                : _druid ? "Totems summon animals throughout each wave."
                : "A standard engineering site that can upgrade weapons.\nStarts with one immovable mining device.";
            var row = profile.GetNode<Control>("StartingWeapon");
            row.GetNode<TextureRect>("Icon").Texture = StartingEquipment.Icon;
            row.GetNode<Label>("Name").Text = _gardener ? UiText.Translate("2 mature vines + 1 mature nut") : _druid ? $"{StartingEquipment.Name} ×2"
                : _gambler ? $"{StartingEquipment.Name} + {GamblerKit.StartingCoil.Name}" : StartingEquipment.Name;
            row.TooltipText = _gardener ? UiText.Translate("2 mature vines + 1 mature nut") : _druid ? DruidTotems.Tooltip(StartingEquipment, StartingStats)
                : StartingStats.WeaponTooltip(StartingEquipment, _gambler ? GamblerKit.StartingCoil.AdjacentDamage : 0);
            ShowBaseStats(GetNode<GridContainer>("CharacterSelect/StatsPanel/Stats"), StartingStats);
        }
        RefreshProfile();
        _settings.LanguageChanged += RefreshProfile;
        GetNode<Button>("Results/Menu").Pressed += ShowMenu;
        GetNode<Button>("Results/Endless").Pressed += EnterEndless;
        _floating = GetNode<FloatingModule>("Shop/Inventory/FloatingModule");
        _floating.Settled += () => RefreshSlots(_slots, EquippedBoostLinks());
        BindWaveRewards();
        BindCellTrade();
        RebuildBoards();

        _moduleMenu = GetNode<Control>("Shop/Inventory/ModuleMenu");
        _menuPanel = _moduleMenu.GetNode<Panel>("Panel");
        _transfer = _menuPanel.GetNode<Button>("Transfer");
        _rotate = _menuPanel.GetNode<Button>("Rotate");
        _sell = _menuPanel.GetNode<Button>("Sell");
        _transfer.Pressed += TransferModule;
        _rotate.Pressed += RotateModule;
        _sell.Pressed += SellModule;
        _menuPanel.GetNode<Button>("Upgrade").Pressed += UpgradeWeapon;
        _moduleMenu.GetNode<Control>("Dismiss").GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true })
                CloseModuleMenu();
        };

        _shelves = new[] { GetNode<ShopShelf>("Shop/UpperShelf"), GetNode<ShopShelf>("Shop/LowerShelf") };
        for (int i = 0; i < _shelves.Length; i++)
        {
            int first = i * ShopStock.PerShelf;
            _shelves[i].PurchaseRequested += slot => Buy(first + slot);
            _shelves[i].LockRequested += slot =>
            {
                if (!CanShop || !_research.Has(Tech.Locks)) return;
                _stock.ToggleLock(first + slot);
                RefreshLoadout();
            };
        }

        _refreshShop = GetNode<Button>("Shop/RefreshShop");
        _refreshShop.Pressed += RefreshShop;
        _researchPanel = GetNode<Control>("Shop/ResearchPanel");
        _shopGold = GetNode<BalanceReadout>("Shop/Gold");
        _shopScience = GetNode<BalanceReadout>("Shop/Science");
        _researchGold = _researchPanel.GetNode<BalanceReadout>("Gold");
        _researchScience = _researchPanel.GetNode<BalanceReadout>("Points");
        _openResearch = GetNode<Button>("Shop/Research");
        _openResearch.Pressed += OpenResearch;
        _researchPanel.GetNode<Button>("GamblerStudies/Ore").Pressed += () => UpgradeDie(_research.OreDice);
        _researchPanel.GetNode<Button>("GamblerStudies/Science").Pressed += () => UpgradeDie(_research.ResearchDice);
        _researchFlash = _openResearch.GetNode<AnimationPlayer>("AvailableBorder/Motion");
        _openResearch.VisibilityChanged += UpdateResearchIndicator;
        _closeResearch = GetNode<Button>("Shop/ResearchPanel/Close");
        _closeResearch.Pressed += CloseResearch;
        _studyTip = _researchPanel.GetNode<PanelContainer>("Tip");
        _studyTip.MinimumSizeChanged += () => Callable.From(PositionStudyTip).CallDeferred();
        BindStudies("Studies", ResearchProgress.Tree.Keys, _engineerStudies);
        BindStudies("DruidStudies", ResearchProgress.DruidTree.Keys, _druidStudies);
        BindStudies("GamblerStudies", ResearchProgress.GamblerTree.Keys, _gamblerStudies);
        BindCodex();
        BindStudies("GardenerStudies", GardenerPlants.Research.Keys, _gardenStudies);
        GetNode<GardenGrowthPreview>("Shop/GardenGrowthPreview").Game = this;
        ShowMenu();
        if (DisplayServer.GetName() == "headless")
        {
            var args = OS.GetCmdlineUserArgs();
            if (args.Contains("--release-smoke"))
                VerifyReleaseVersion();
            else if (args.Contains("--release-update-smoke"))
                VerifyReleaseUpdate();
        }
    }

    private async void VerifyReleaseUpdate()
    {
        var panel = GetNode<MenuUpdateStatus>("MainMenu/UpdateStatus");
        var play = GetNode<Button>("MainMenu/Play");
        var percentage = panel.GetNode<Label>("%UpdatePercentage");
        string last = "";
        ulong deadline = Time.GetTicksMsec() + 180_000;
        while (Time.GetTicksMsec() < deadline)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!panel.IsVisibleInTree()) continue;

            var progress = percentage.IsVisibleInTree() ? $" {percentage.Text}" : "";
            var state = panel.Message + progress;
            if (state != last)
                GD.Print($"Release update state: {state}");
            last = state;

            if (panel.Message == "Patch Notes")
            {
                var version = panel.GetNode<Label>("%UpdateNotesVersion").Text;
                var sections = panel.GetNode<Control>("%UpdateNotes/Inset/Sections");
                if (!play.Disabled || version != GetNode<Button>("MainMenu/Version").Text ||
                    sections.GetChildCount() != 3)
                    break;
                panel.GetNode<Button>("%UpdateContinue").EmitSignal(Button.SignalName.Pressed);
                if (panel.Visible || play.Disabled)
                    break;
                GD.Print($"Release update passed: {version} patch notes, Start enabled after Continue");
                QuitGame();
                return;
            }
            if (panel.Message == "Update failed") break;
        }
        GD.PushError("Release update did not reach and dismiss the version's patch notes.");
        GetTree().Quit(1);
    }

    private async void VerifyReleaseVersion()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var version = GetNode<Button>("MainMenu/Version");
        var bounds = version.GetGlobalRect();
        var viewport = GetViewportRect();
        if (!version.IsVisibleInTree() || !viewport.Encloses(bounds) || bounds.GetCenter().X <= viewport.GetCenter().X ||
            bounds.GetCenter().Y <= viewport.GetCenter().Y)
        {
            GD.PushError($"Version button is outside the main menu's bottom-right corner: {bounds} in {viewport}");
            GetTree().Quit(1);
            return;
        }
        GD.Print($"Release main menu: {version.Text}, language: {TranslationServer.GetLocale()}, bounds: {bounds}");
        var updatePanel = GetNode<MenuUpdateStatus>("MainMenu/UpdateStatus");
        if (updatePanel.IsVisibleInTree())
        {
            bool canPlay = !GetNode<Button>("MainMenu/Play").Disabled;
            GD.Print($"Release update panel: {updatePanel.Message}, Start enabled: {canPlay}");
        }
        await StopMusicForExit();
        GetTree().Quit();
    }

    private void BindStudies(string group, IEnumerable<Tech> technologies, Dictionary<Tech, Button> buttons)
    {
        foreach (var tech in technologies)
        {
            var button = _researchPanel.GetNode<Button>($"{group}/{tech}");
            buttons.Add(tech, button);
            button.MouseEntered += () => InspectStudy(tech);
            button.MouseExited += () => DismissStudy(tech);
            button.FocusEntered += () => InspectStudy(tech);
            button.FocusExited += () => DismissStudy(tech);
            button.Pressed += () => Study(tech);
        }
    }

    internal void QuitForUpdate(System.Action scheduleUpdate)
    {
        if (_quitting) return;
        scheduleUpdate();
        QuitGame();
    }

    internal async void QuitGame()
    {
        if (_quitting) return;
        _quitting = true;
        await StopMusicForExit();
        if (_confirmSound.Playing)
            await ToSignal(_confirmSound, AudioStreamPlayer.SignalName.Finished);
        GetTree().Quit();
    }

    internal async Task StopMusicForExit()
    {
        GetNode<AudioStreamPlayer>("Feedback/Music").Stop();
        var tree = GetTree();
        ulong stoppedAt = Time.GetTicksUsec();

        // Stop queues removal on the mixer. Keep the tree alive through a mix and the following audio update.
        ulong elapsed;
        do
        {
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed = Time.GetTicksUsec() - stoppedAt;
        }
        while (elapsed < 250_000 && AudioServer.GetTimeSinceLastMix() * 1_000_000 >= elapsed);
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    public override void _Input(InputEvent input)
    {
        if (InputLocked)
            GetViewport().SetInputAsHandled();
        else if (_cellTrade != CellTrade.None && (input.IsActionPressed("ui_cancel") ||
            input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }))
        {
            FinishCellTrade(false);
            GetViewport().SetInputAsHandled();
        }
    }

    private async void ShowScreen(string name, string? focus = null)
    {
        if (_changingPage) return;
        bool animate = _screen != null;
        if (animate)
        {
            _changingPage = true;
            GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
            _shutter.Show();
            _doorMotion.Play("seal");
            await ToSignal(_doorMotion, AnimationMixer.SignalName.AnimationFinished);
        }
        CloseModuleMenu();
        _screen = GetNode<Control>(name);
        if (_screen is DiceDemo lastChance) lastChance.RollCampaign([20]);
        if (_screen is PayoutDice trays) trays.StartRoll(_research.OreDice, _research.ResearchDice);
        foreach (var screen in _screens)
            screen.Visible = screen == _screen;
        if (animate)
        {
            _doorMotion.PlayBackwards("seal");
            await ToSignal(_doorMotion, AnimationMixer.SignalName.AnimationFinished);
            _changingPage = false;
            _shutter.Hide();
        }
        if (focus != null)
            _screen.GetNode<Button>(focus).GrabFocus(hideFocus: name is "MainMenu" or "Codex");
        if (name == "Battle" && _shield > 0)
            PlayDeviceActivation("BufferArmor");
    }

    private void ShowMenu()
    {
        _phase = Phase.Menu;
        ShowScreen("MainMenu", "Play");
    }

    private void BackToCharacter() => ShowScreen("CharacterSelect", "StatsPanel/Confirm");

    private void CloseSettings() => ShowScreen("MainMenu", "Settings");
    private void CloseHistory() => ShowScreen("MainMenu", "History");
    private void ClosePatchNotes() => ShowScreen("MainMenu", "Version");
    private void CloseVideoSettings() => ShowScreen("Settings", "Video");

    private ModuleGrid Grid(bool equipped) => equipped ? _backpack : _storage;
    internal PlacedModule? GetItem(ModuleSlot slot) => Grid(slot.InBackpack).At(slot.Cell);

    internal void HoverSlot(ModuleSlot slot, bool entered)
    {
        if (!entered && _hoveredSlot != slot) return;
        var previous = _hoveredSlot;
        _hoveredSlot = entered ? slot : null;
        if (previous != null && previous.GetParent() != slot.GetParent())
            foreach (var cell in previous.GetParent().GetChildren().OfType<ModuleSlot>())
                cell.ShowEquipmentHover(false);
        foreach (var cell in slot.GetParent().GetChildren().OfType<ModuleSlot>())
            cell.ShowEquipmentHover(IsEquipmentHovered(cell));
        SelectBattlePreview(entered && _phase == Phase.Fighting && _battleSlots.Contains(slot)
            ? slot.DisplayedItem : null);
    }

    private void SelectBattlePreview(PlacedModule? item)
    {
        var device = item == null ? null : _devices.GetValueOrDefault(item);
        _formation.Highlight(device);
        _previewTotem = device == null ? null : _totems.Find(t => t.Device == device);
        UpdateSummonPreview();
        UpdateEliteAnimalPreviews();
        if (_previewTotem != null) _animalExperience.Hide();
        _previewWeapon = device == null ? null : _weapons.Find(weapon => weapon.Device == device);
        _rangeRing.Visible = _previewWeapon != null;
        if (_previewWeapon is { } weapon)
        {
            _rangeRing.Position = _actors.ToLocal(weapon.Aim.GlobalPosition);
            _rangeRing.SetCircle(weapon.Range);
        }
        UpdateAimPreview();
    }

    private void UpdateAimPreview()
    {
        if (_previewWeapon is not { Target: { IsTargetable: true } target } weapon)
        {
            _aimLine.Hide();
            return;
        }
        var muzzle = _actors.ToLocal(weapon.Muzzle.GlobalPosition);
        MortarFlight? flight = weapon.Module.BlastRadius > 0
            ? MortarFlight.Predict(muzzle, target, weapon.Range) : null;
        _aimLine.SetAim(muzzle, target.Position, flight);
        _aimLine.Show();
    }

    internal bool IsEquipmentHovered(ModuleSlot slot) =>
        _hoveredSlot?.DisplayedItem is { } item && slot.DisplayedItem == item &&
        _hoveredSlot.GetParent() == slot.GetParent();

    private PlacedModule? DraggedItem(int source) =>
        source >= 0 && source < _slots.Length ? GetItem(_slots[source]) : null;

    internal bool BeginModuleDrag(ModuleSlot source, Vector2 position)
    {
        if (!CanEditBackpack || GetItem(source) is not { CanMove: true } item) return false;
        _floating.Lift(source, item, position);
        RefreshSlots(_slots, EquippedBoostLinks());
        return true;
    }

    private Vector2I DropOrigin(int source, ModuleSlot target, PlacedModule item)
    {
        var origin = target.Cell - (_slots[source].Cell - item.Origin);
        if (!_floating.Following) return origin;
        var pointerFraction = _floating.PointerIn(target) / target.Size;
        return origin + (Vector2I)(pointerFraction - _floating.GrabFraction).Round();
    }

    internal bool PreviewDrop(int source, ModuleSlot target)
    {
        if (!CanEditBackpack || DraggedItem(source) is not { CanMove: true } item)
            return false;

        var origin = DropOrigin(source, target, item);
        if (_floating.Following) _floating.MatchCellSize(target);
        var shape = item.Shape;
        bool fits = Grid(target.InBackpack).CanPlace(shape, origin, item);
        _dropPreview = target;
        foreach (var slot in _slots)
            slot.ShowDropPreview(slot.InBackpack == target.InBackpack && shape.Contains(slot.Cell - origin)
                ? fits ? new Color("#a6f0bb") : new Color("#ff8b7d")
                : Colors.White);
        return fits;
    }

    internal void ClearDropPreview(ModuleSlot? target = null)
    {
        if (_dropPreview is null || (target is not null && target != _dropPreview))
            return;
        _dropPreview = null;
        foreach (var slot in _slots)
            slot.ShowDropPreview(Colors.White);
    }

    internal void MoveModule(int source, ModuleSlot target)
    {
        if (!PreviewDrop(source, target))
            return;

        var origin = _slots[source];
        var item = GetItem(origin)!;
        var dropCell = DropOrigin(source, target, item);
        if (_floating.Following) _floating.SetLanding(target, dropCell);
        Relocate(item, origin.InBackpack, target.InBackpack, dropCell);
        _placeSound.Play();
        ClearDropPreview();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationDragEnd || _floating?.Following != true) return;
        ClearDropPreview();
        _floating.Land();
    }

    private void Relocate(PlacedModule item, bool fromEquipped, bool toEquipped, Vector2I cell)
    {
        if (fromEquipped != toEquipped)
        {
            Grid(fromEquipped).Remove(item);
            Grid(toEquipped).Add(item);
        }
        item.Origin = cell;
        CloseModuleMenu();
        RefreshLoadout();
    }

    internal bool OpenModuleMenu(ModuleSlot slot)
    {
        if (!CanEditBackpack || GetItem(slot) is not { } item)
            return false;

        _menuSlot = slot;
        _menuPanel.GetNode<Label>("ModuleName").Text = item.Module.Name;
        _menuPanel.GetNode<Label>("Description").Text = item.IsUpgrading ? "Upgrading during the next wave." :
            EffectiveDevice(item.Module).Describe(item.PassiveWaveClears);
        _transfer.Text = slot.InBackpack ? "Unequip" : "Equip";
        _transfer.Disabled = !item.CanMove || Grid(!slot.InBackpack).FindSpace(item.Shape) is null;
        _rotate.Disabled = !item.CanMove || !Grid(slot.InBackpack).CanPlace(item.RotatedShape(), item.Origin, item);
        _sell.Disabled = !item.CanMove;
        var price = _sell.GetNode<Label>("Price");
        price.Text = $"+{SalePrice(item)}{UiText.Ore}";
        price.AddThemeColorOverride("font_color",
            _sell.GetThemeColor(!item.CanMove ? "font_disabled_color" : "font_color"));
        var upgrade = _menuPanel.GetNode<Button>("Upgrade");
        upgrade.Visible = CanOrderUpgrade(slot, item);
        if (upgrade.Visible)
        {
            upgrade.Text = UiText.Format("Upgrade +{0}   {1} [ore]   ·   1 wave", item.Module.UpgradeLevel + 1, item.Module.NextUpgradeCost);
            upgrade.TooltipText = UiText.Format("{0}. Offline next wave.", UiText.Translate(item.Module.NextUpgradeEffect));
            upgrade.Disabled = _gold < item.Module.NextUpgradeCost;
        }
        _menuPanel.Size = new Vector2(_menuPanel.Size.X, upgrade.Visible ? 238 : 201);
        SetPlantMenuDescription(item);
        _menuPanel.Position = _moduleMenu.GetLocalMousePosition().Clamp(Vector2.Zero, _moduleMenu.Size - _menuPanel.Size);
        _moduleMenu.Show();
        return true;
    }

    private void CloseModuleMenu()
    {
        _menuSlot = null;
        _moduleMenu.Hide();
    }

    private void TransferModule()
    {
        if (_menuSlot is { } slot && GetItem(slot) is { } item)
            TryTransferModule(slot, item);
    }

    internal bool QuickTransferModule(ModuleSlot slot)
    {
        if (!CanEditBackpack || _floating.Following || slot.DisplayedItem is not { } item)
            return false;

        if (!TryTransferModule(slot, item)) FlashShortcutRejection(slot, item);
        return true;
    }

    private bool TryTransferModule(ModuleSlot slot, PlacedModule item)
    {
        if (!item.CanMove || Grid(!slot.InBackpack).FindSpace(item.Shape) is not { } cell)
            return false;

        Relocate(item, slot.InBackpack, !slot.InBackpack, cell);
        return true;
    }

    private void RotateModule()
    {
        if (_menuSlot is { } slot && GetItem(slot) is { } item)
            TryRotateModule(slot, item);
    }

    private bool TryRotateModule(ModuleSlot slot, PlacedModule item)
    {
        if (!item.CanMove) return false;
        var rotated = item.RotatedShape();
        if (!Grid(slot.InBackpack).CanPlace(rotated, item.Origin, item))
            return false;

        item.ApplyRotation(rotated);
        CloseModuleMenu();
        RefreshLoadout();
        return true;
    }

    private void FlashShortcutRejection(ModuleSlot source, PlacedModule item)
    {
        foreach (var slot in _slots)
            if (slot.InBackpack == source.InBackpack && slot.DisplayedItem == item)
                slot.FlashShortcutRejection();
    }

    private bool CanOrderUpgrade(ModuleSlot slot, PlacedModule item) =>
        !_druid && !_gardener && IsPreparing && slot.InBackpack && _research.Has(Tech.Workshop) &&
        item.Module.CanUpgrade && !item.IsUpgrading;

    private void UpgradeWeapon()
    {
        if (_menuSlot is not { } slot || GetItem(slot) is not { } item ||
            !CanOrderUpgrade(slot, item) || _gold < item.Module.NextUpgradeCost) return;
        _gold -= item.Module.NextUpgradeCost;
        item.IsUpgrading = true;
        CloseModuleMenu();
        RefreshLoadout();
    }

    private int SalePrice(PlacedModule item) =>
        item.Module.Cost * 4 / 5 + (_research.Has(Tech.Salvage) ? 3 : 0);

    private void SellModule()
    {
        if (_menuSlot is not { } slot || GetItem(slot) is not { CanMove: true } item)
            return;

        Grid(slot.InBackpack).Remove(item);
        _gold += SalePrice(item);
        CloseModuleMenu();
        RefreshLoadout();
    }

    private void Buy(int slot)
    {
        var module = _stock[slot]?.Module;
        if (!CanShop || module is null) return;

        int price = _difficulty.ShelfPrice(module);
        if (_gold < price || _storage.FindSpace(module.Cells) is not { } cell)
            return;

        _stock.Take(slot);
        _gold -= price;
        _storage.Add(new PlacedModule(module, cell));
        RecordPurchase(module, price);
        RefreshLoadout();
    }

    private int DamageBonus(PlacedModule item, BoostLink[] links) =>
        links.Where(link => link.Weapon == item).Sum(link =>
            EffectiveDevice(link.Booster.Module).AdjacentDamage *
            (link.Booster.Module.DeviceScene == "AmplifierCoil" ? link.Contacts.Length : 1));
    private int DeviceIncome(PlacedModule item) => EffectiveDevice(item.Module).Income;
    private int ScienceIncome() => _druid || _gambler ? 0 : 1 + _backpack.Items.Sum(item => item.Module.Science);
    private bool HasWeapon() => _backpack.Items.Any(item => item.Module.IsArmament || (_gardener && GardenerPlants.Find(item.Module)?.Kind is PlantKind.Thorn or PlantKind.Pod));

    private bool CanShop => IsPreparing && _screen.Name != "Codex" && !_moduleMenu.Visible && _cellTrade == CellTrade.None;
    private bool CanRefreshShop => CanShop && (_freeRefreshes > 0 || _gold >= ShopStock.RefreshCost) &&
        Enumerable.Range(0, ShopStock.SlotCount).Any(i => !_stock.Locked(i));
    private bool CanBuy(Module module) => CanShop && _gold >= _difficulty.ShelfPrice(module) && _storage.FindSpace(module.Cells) is not null;

    private void RefreshShop()
    {
        if (!CanRefreshShop) return;

        if (_freeRefreshes > 0) _freeRefreshes--;
        else _gold -= ShopStock.RefreshCost;
        RestockShop();
        RefreshLoadout();
    }

    private void InspectStudy(Tech tech)
    {
        if (!_researchPanel.IsVisibleInTree()) return;
        _inspectedStudy = tech;
        var study = _research.Catalog[tech];
        string status;
        if (tech == Tech.Armory && _armoryOffer is { } offer)
            status = UiText.Format("{0}  /  {1} [ore]", offer.Name, offer.PurchasePrice);
        else if (_research.Has(tech))
            status = UiText.Translate("Researched");
        else if (_research.ExcludedBy(tech) is Tech other)
            status = UiText.Format("Excluded by {0}", UiText.Translate(_research.Catalog[other].Name));
        else
        {
            int requiredTier = study.Headquarters ? study.Tier - 1 : study.Tier;
            status = UiText.Format("{0} RP", study.Cost);
            if (_research.Tier < requiredTier)
                status += UiText.Format(_gardener ? "  /  Requires Greenhouse {0}" : _druid ? "  /  Requires Grove {0}" : "  /  Requires Base {0}",
                    new[] { "I", "II", "III", "IV" }[requiredTier - 1]);
            else if (tech == Tech.LastChance && !_research.MeetsPrerequisite(tech))
                status += UiText.Translate("  /  Requires either branch");
            else if (study.Prerequisite is Tech prerequisite && !_research.Has(prerequisite))
                status += UiText.Format("  /  Requires {0}", UiText.Translate(_research.Catalog[prerequisite].Name));
            else if (_research.Points < study.Cost)
                status += UiText.Format("  /  Need {0} more", study.Cost - _research.Points);
            if (study.Alternative is Tech alternative)
                status += "\n" + UiText.Format("Alternative to {0}", UiText.Translate(_research.Catalog[alternative].Name));
        }
        _studyTip.GetNode<Label>("Content/Name").Text = study.Name;
        _studyTip.GetNode<Label>("Content/Effect").Text = UiText.Translate(study.Description);
        _studyTip.GetNode<Label>("Content/State").Text = status;
        _studyTip.Show();
        PositionStudyTip();
    }

    private void PositionStudyTip()
    {
        if (_inspectedStudy is not Tech tech || !_studyTip.IsVisibleInTree()) return;
        _studyTip.ResetSize();

        var node = _studies[tech];
        var pos = node.GlobalPosition - _researchPanel.GlobalPosition;
        float x = pos.X + node.Size.X + 12;
        if (pos.X > _researchPanel.Size.X / 2) x = pos.X - _studyTip.Size.X - 12;
        _studyTip.Position = new Vector2(x, Mathf.Clamp(pos.Y, 12, _researchPanel.Size.Y - _studyTip.Size.Y - 12));
    }

    private void DismissStudy(Tech tech)
    {
        if (_inspectedStudy != tech) return;
        _inspectedStudy = null;
        _studyTip.Hide();
    }

    private async void OpenResearch()
    {
        if (InputLocked || !CanShop)
            return;

        _inspectedStudy = null;
        _studyTip.Hide();
        _researchPanel.Show();
        _researchMotion.Play("unfold");
        _researchMotion.Seek(0, update: true);
        RefreshLoadout();
        await ToSignal(_researchMotion, AnimationMixer.SignalName.AnimationFinished);
        _closeResearch.GrabFocus();
    }

    private async void CloseResearch()
    {
        if (InputLocked || !_researchPanel.Visible)
            return;

        _researchMotion.PlayBackwards("unfold");
        await ToSignal(_researchMotion, AnimationMixer.SignalName.AnimationFinished);
        _researchPanel.Hide();
        RefreshLoadout();
        _openResearch.GrabFocus();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is InputEventKey { Keycode: Key.R, Pressed: true, Echo: false } &&
            CanEditBackpack && !_floating.Following && _hoveredSlot is { DisplayedItem: { } item } slot)
        {
            if (!TryRotateModule(slot, item)) FlashShortcutRejection(slot, item);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!input.IsActionPressed("ui_cancel"))
            return;
        if (_moduleMenu.Visible)
            CloseModuleMenu();
        else if (_researchPanel.IsVisibleInTree())
            CloseResearch();
        else if (_screen.Name == "DifficultySelect")
            BackToCharacter();
        else if (_screen.Name == "CharacterSelect")
            ShowMenu();
        else if (_screen.Name == "Settings")
            CloseSettings();
        else if (_screen.Name == "VideoSettings")
            CloseVideoSettings();
        else if (_screen.Name == "History")
            CloseHistory();
        else if (_screen.Name == "PatchNotes")
            ClosePatchNotes();
        else if (_screen.Name == "Codex")
            CloseCodex();
        else
            return;
        GetViewport().SetInputAsHandled();
    }

    private bool IsStudyAvailable(Tech tech) =>
        tech == Tech.Armory && _armoryOffer is { } offer
            ? _gold >= offer.PurchasePrice && _storage.FindSpace(offer.Cells) is not null
            : _research.CanBuy(tech);

    private void UpdateResearchIndicator()
    {
        bool shouldFlash = _openResearch.IsVisibleInTree() && CanShop &&
            (_studies.Keys.Any(IsStudyAvailable) || _research.CanUpgrade(_research.OreDice) || _research.CanUpgrade(_research.ResearchDice));
        if (shouldFlash == _researchFlash.IsPlaying()) return;

        _researchFlash.GetParent<Control>().Visible = shouldFlash;
        if (shouldFlash)
        {
            _researchFlash.Play("flash");
            _researchFlash.Seek(0, update: true);
        }
        else
            _researchFlash.Stop();
    }

    private void UpgradeDie(DiceTrack track)
    {
        if (_phase != Phase.Preparing || !_researchPanel.Visible || InputLocked || !_research.TryUpgrade(track)) return;
        RefreshLoadout();
    }

    private void RefreshDiceStudy(string name, DiceTrack track)
    {
        var button = _researchPanel.GetNode<Button>($"GamblerStudies/{name}");
        button.Disabled = !_researchPanel.Visible || !_research.CanUpgrade(track);
        button.GetNode<Label>("Pool").Text = track.Composition;
        button.GetNode<Label>("Step").Text = track.Maxed ? $"D{track.Lowest}" : $"D{track.Lowest} → D{track.Next}";
        button.GetNode<Label>("Price").Text = track.Maxed ? UiText.Translate("Max level") : $"{UiText.Research} {track.Cost}";
        button.GetNode<Label>("Price").SelfModulate = button.Disabled && !track.Maxed
            ? new Color("#e18d79") : Colors.White;
    }

    private void Study(Tech tech)
    {
        if (_phase != Phase.Preparing || !_researchPanel.Visible || InputLocked) return;
        if (tech == Tech.Armory && _armoryOffer is { } offer)
        {
            int price = offer.PurchasePrice;
            if (_gold < price || _storage.FindSpace(offer.Cells) is not { } cell) return;
            _gold -= price;
            _storage.Add(new PlacedModule(offer, cell));
            RecordPurchase(offer, price);
            _armoryOffer = null;
        }
        else
        {
            if (!_research.TryResearch(tech)) return;
            _codex.Mark(CodexProgress.Study(CurrentRole, tech));
            switch (tech)
            {
                case Tech.SoulGathering: RedeemSouls(); break;
                case Tech.Grant: _gold += 18; break;
                case Tech.Armory:
                    _armoryOffer = _stock.RandomUpgrade();
                    _codex.Mark(CodexProgress.ModuleKey(_armoryOffer), Discovery.Seen);
                    break;
                case Tech.Compact:
                    var offers = Enumerable.Range(0, ShopStock.SlotCount).Select(i => _stock[i]).OfType<PlacedModule>();
                    foreach (var item in _backpack.Items.Concat(_storage.Items).Concat(offers))
                    {
                        if (item.Module.DeviceScene != "SampleAnalyzer") continue;
                        item.Module = item.Module with { Footprint = "##" };
                        item.Shape = item.Shape.OrderBy(cell => cell.X + cell.Y).Take(2).ToArray();
                    }
                    break;
            }
        }
        RefreshLoadout();
    }

    private void RefreshSlots(ModuleSlot[] slots, BoostLink[] links)
    {
        var edges = new HashSet<(Vector2I Cell, Vector2I Direction)>();
        foreach (var link in links.Where(link => link.Weapon != _floating.Item && link.Booster != _floating.Item))
            foreach (var contact in link.Contacts)
            {
                var direction = (contact.WeaponCell - contact.BoosterCell).Sign();
                edges.Add((contact.BoosterCell, direction));
                edges.Add((contact.WeaponCell, -direction));
            }
        foreach (var slot in slots)
        {
            var item = GetItem(slot);
            if (item != null && item == _floating.Item) item = null;
            if (slot.InBackpack) slot.ShowBoostEdges(edges);
            if (item is null)
            {
                slot.ShowModule(null, "", "");
                continue;
            }

            var module = item.Module.IsWeapon ? EffectiveWeapon(item.Module) : EffectiveDevice(item.Module);
            var stats = slot.InBackpack && module.IsArmament ? LinkedStats(item, links) : _loadoutStats;
            int bonus = slot.InBackpack && (module.Damage > 0 || module.Animal.HasValue) ? DamageBonus(item, links) : 0;
            string detail = module switch
            {
                { Passive: { } passive } => passive.ShortLabel(item.PassiveWaveClears),
                { Damage: > 0 } => BaseCombatStats.HealthLoss(stats.NormalDamage(module, bonus)).ToString(),
                { AdjacentDamage: > 0 } => $"+{module.AdjacentDamage}",
                { Science: > 0 } => UiText.Format("+{0}RP", module.Science),
                { Income: > 0 } => $"+{module.Income}{UiText.Ore}",
                _ => module.DeviceScene switch
                {
                    "RepairStation" => "+6HP", "CoolingFan" => "+20%", "StasisLauncher" => "-35%",
                    "BufferArmor" => "+18", "FireControl" => "CRIT",
                    "OverloadReactor" => "+35%", _ => ""
                }
            };
            string tooltip = module.Animal.HasValue ? DruidTotems.Tooltip(module, stats, bonus) : module.IsWeapon
                ? stats.WeaponTooltip(module, bonus)
                : $"{module.Name}\n{module.Describe(item.PassiveWaveClears)}";
            if (module.Effect is { } effect) tooltip += "\n" + EffectHint(effect);
            if (GardenerPlants.IsGarden(module)) { tooltip = GardenerPlants.Tooltip(item); detail = GardenerPlants.Find(module) == null ? detail : GardenerPlants.IsMature(module) ? UiText.Translate("Mature") : $"{GardenerPlants.ProgressOf(item)}/2"; }
            if (module.Passive is { Growth: > 0 } growth) tooltip += "\n" + growth.GrowthDescription;
            if (!item.IsFixed) tooltip += $"\n{module.TierName}";
            slot.ShowModule(item, item.IsUpgrading ? "OFF" : detail,
                item.IsUpgrading ? $"{module.Name}\n{UiText.Translate("Upgrading · offline for one wave")}" : tooltip);
        }
        // Re-evaluate after all slots have the new layout, even if the pointer stayed still.
        foreach (var slot in slots)
            slot.ShowEquipmentHover(IsEquipmentHovered(slot));
    }

    private void ShowBaseStats(GridContainer grid, BaseCombatStats stats)
    {
        if (_gardener) { ShowGardenStats(grid, stats); return; }
        void SetStat(string node, StatSymbol symbol, string amount)
        {
            var icon = grid.GetNode<TextureRect>(node + "Icon");
            var value = grid.GetNode<Label>(node);
            icon.Texture = symbol.Icon;
            icon.TooltipText = value.TooltipText = symbol.Name(_druid);
            value.Text = amount;
        }
        SetStat("BonusDamage", StatSymbol.Damage, stats.BonusDamage.ToString());
        SetStat("AttackSpeed", _druid ? StatSymbol.SummonRate : StatSymbol.AttackSpeed, $"{stats.AttackSpeedPercent}%");
        SetStat("DamageBonus", StatSymbol.Multiplier, $"{stats.DamagePercent}%");
        SetStat("CritChance", StatSymbol.CritChance, $"{stats.CritChancePercent}%");
        SetStat("CritDamage", StatSymbol.CritDamage, $"{stats.CritDamagePercent}%");
        SetStat("Range", _druid ? StatSymbol.SummonHealth : StatSymbol.Range,
            $"+{(_druid ? stats.SummonHealth + stats.BonusHealth : stats.BonusRange)}");
    }

    private void RefreshLoadout()
    {
        RefreshEquipmentStats();
        ShowBaseStats(GetNode<GridContainer>("Shop/BaseStatsPanel/Stats"), _loadoutStats);
        LabelAt("Shop/BaseStatsPanel/Title").Text = _gardener ? "Garden stats" : _druid ? "Summon stats" : "Base stats";
        RefreshSlots(_slots, EquippedBoostLinks());
        for (int i = 0; i < _shelves.Length; i++)
            _shelves[i].ShowStock(_stock, i * ShopStock.PerShelf, CanBuy, EffectiveDevice, _difficulty,
                _loadoutStats, _research.Has(Tech.Locks), CanShop, EffectHint);
        int refreshCost = _freeRefreshes > 0 ? 0 : ShopStock.RefreshCost;
        _refreshShop.Text = $"{UiText.Refresh}  {UiText.Ore} {refreshCost}";
        _refreshShop.TooltipText = _freeRefreshes > 0 ? UiText.Format("Free roll x{0}", _freeRefreshes) : UiText.Translate("Refresh");
        _refreshShop.Disabled = !CanRefreshShop;
        RefreshCellTrade();

        ShowLuck("Shop/Luck", Luck);
        _openResearch.Disabled = !CanShop;
        GetNode<Button>("Shop/Codex").Disabled = !CanShop;
        UpdateResearchIndicator();
        if (_gambler)
        {
            RefreshDiceStudy("Ore", _research.OreDice);
            RefreshDiceStudy("Science", _research.ResearchDice);
        }
        foreach (var (tech, button) in _studies)
        {
            var study = _research.Catalog[tech];
            bool owned = _research.Has(tech);
            bool excluded = _research.ExcludedBy(tech).HasValue;
            bool reachable = _research.Tier >= study.Tier - (study.Headquarters ? 1 : 0) &&
                _research.MeetsPrerequisite(tech);
            button.Disabled = !_researchPanel.Visible || !IsStudyAvailable(tech);

            button.ThemeTypeVariation = owned ? "ResearchActive" : "ResearchIdle";
            if (tech == Tech.Locks && button.GetNodeOrNull<Node2D>("Padlock") is { } padlock)
                padlock.Modulate = button.GetThemeColor(button.Disabled ? "icon_disabled_color" : "icon_normal_color");
            button.Modulate = excluded ? new Color(0.40f, 0.39f, 0.38f) :
                !reachable ? new Color(0.72f, 0.71f, 0.69f) : Colors.White;
        }
        for (int tier = 2; tier <= 4; tier++)
            _researchPanel.GetNode<Line2D>($"Branches/Tier{tier}").SelfModulate =
                tier <= _research.Tier ? new Color(1.8f, 1.55f, 1.15f) : Colors.White;
        if (_researchPanel.Visible && _inspectedStudy is Tech inspected) InspectStudy(inspected);

        _action.Disabled = !CanShop || !HasWeapon();
        _action.TooltipText = CanShop && _action.Disabled ? UiText.Translate(_gardener ? "Equip a retaliation plant." : "Equip a weapon.") : "";
        RefreshHeader();
    }

    private string WaveLabel()
    {
        int n = Balance.EndlessNumber(_wave);
        return n > 0 ? UiText.Format("Endless {0}", n)
            : UiText.Format("Wave {0}/{1}", _wave + 1, Balance.Waves.Length);
    }

    private void RefreshHeader()
    {
        LabelAt("Battle/Columns/Combat/Wave").Text = WaveLabel();
        string health = $"{_health}/{MaxHealth}";
        LabelAt("Battle/Columns/Combat/Health").Text = TotalShield > 0
            ? health + "\n" + UiText.Format("+{0} SH", TotalShield) : health;
        var bar = GetNode<ProgressBar>("Battle/Columns/Combat/HealthBar");
        bar.MaxValue = MaxHealth;
        bar.Value = _health;
        bool animate = _screen.Name == "Shop" && _settings.ResourceNumbers;
        bool inResearch = _researchPanel.Visible;
        _shopGold.SetBalance(_gold, animate && !inResearch);
        _shopScience.SetBalance(_research.Points, animate && !inResearch);
        _researchGold.SetBalance(_gold, animate && inResearch);
        _researchScience.SetBalance(_research.Points, animate && inResearch);
    }

    private void StartRun()
    {
        _cellTrade = CellTrade.None;
        _cellsBought = 0;
        _lastCellSaleWave = -1;
        _backpack.Clear();
        _storage.Clear();
        _level = 1;
        _runLuck = 0;
        _revivalGrace = 0;
        _experience = _pendingRewards = 0;
        RebuildBoards();
        if (!_gambler)
        {
            var mine = _druid ? Module.MiningCore with { Cost = 5 } : Module.MiningCore;
            _backpack.Add(new PlacedModule(mine, new Vector2I(2, 2), isFixed: !_druid));
        }
        _backpack.Add(new PlacedModule(StartingEquipment, new Vector2I(2, 1)));
        if (_druid) _backpack.Add(new PlacedModule(StartingEquipment, new Vector2I(1, 3)));
        if (_gambler) _backpack.Add(new PlacedModule(GamblerKit.StartingCoil, new Vector2I(1, 1)));
        if (_gardener) StartGarden();
        _wave = 0;
        _previousElite = null;
        _gold = 16;
        _baseStats = StartingStats with { SpeedAffectsSummonsOnly = _druid };
        _loadoutStats = _baseStats;
        _health = MaxHealth;
        _research.Reset(_druid, _gambler, _gardener);
        RecordCodexStart();
        _souls = 0;
        _inspectedStudy = null;
        _researchPanel.GetNode<Control>("Studies").Visible = !_druid && !_gambler && !_gardener;
        _researchPanel.GetNode<Control>("GamblerStudies").Visible = _gambler;
        _researchPanel.GetNode<Control>("DruidStudies").Visible = _druid;
        _researchPanel.GetNode<Node2D>("Branches").Visible = !_druid && !_gambler && !_gardener;
        _freeRefreshes = 0;
        _armoryOffer = null;
        _stock.Druid = _druid;
        _stock.Gambler = _gambler;
        _researchPanel.GetNode<Control>("GardenerStudies").Visible = _gardener;
        _stock.Gardener = _gardener;
        _stock.Reset();
        _researchPanel.Hide();
        _phase = Phase.Preparing;
        StartWave();
    }

    private void StartWave()
    {
        if (!CanShop || !HasWeapon())
            return;

        RefreshEquipmentStats();
        _health = _wave == 0 ? MaxHealth : _difficulty.Recover(_health, MaxHealth);
        _armoryOffer = null;
        _shield = EquippedCount("BufferArmor") * 18;
        _repairPerTick = EquippedCount("RepairStation") * 6;
        _repairElapsed = 0;
        _revivalGrace = 0;
        PrepareGardenCombat();
        _waveKills = _waveExperience = _waveSoulResearch = _waveMinedOre = 0;
        _collectors.Clear();
        if (_history != null)
        {
            _history.Waves.Add(new HistoryWave
            {
                Number = _wave + 1, StartHealth = _health, LowestHealth = _health,
                LastHealth = _health, MaxHealth = MaxHealth
            });
            _history.Save();
        }
        _nextHitOffset = 0;
        RefreshExperience();
        SelectBattlePreview(null);
        _devices.Clear();
        _weapons.Clear();
        _totems.Clear();
        _vanguardAvailable = _research.Has(Tech.WolfVanguard);
        _animals.Clear();
        _formation.Clear();
        _formation.FitBackpack(_backpack.Cells);
        if (_gambler) StartGamblerCombat();
        var links = EquippedBoostLinks();
        foreach (var item in _backpack.Items)
        {
            var device = _formation.Place(item);
            _devices.Add(item, device);
            if (_druid && item.Module == DruidTotems.SoulCollector)
                _collectors.Add(device.GetNode<Marker2D>("Intake"));
            if (item.IsUpgrading) continue;
            if (item.Module.Animal is { } kind)
                _totems.Add(new Totem(item, kind, device, LinkedStats(item, links), DamageBonus(item, links)));
            else if (item.Module.IsWeapon)
            {
                var weapon = new Weapon(EffectiveWeapon(item.Module), DamageBonus(item, links), LinkedStats(item, links), device)
                {
                    Links = _gambler ? EffectLinks(item, links) : []
                };
                _weapons.Add(weapon);
                if (weapon.Cylinder != null) Reload(weapon);
            }
            else if (item.Module.IsBooster && links.Any(link => link.Booster == item))
                device.GetNodeOrNull<AnimationPlayer>("AnimationPlayer")?.Play("work");
        }
        foreach (var link in links)
            if (!_gardener) _formation.ConnectDevices(_devices[link.Booster], _devices[link.Weapon]);

        _phase = Phase.Fighting;
        _activeWave = Balance.ForWave(_wave);
        _time = _activeWave.Seconds;
        HideSpawnWarnings();
        _lastBatchStart = -1;
        _batchesSpawned = 0;
        _nextWarningAt = _activeWave.FirstWarning;
        _spawned = _generatedEnemies = 0;
        PrepareEncounter();
        RefreshSlots(_battleSlots, links);
        GetNode<TextureRect>("Battle/Columns/Loadout/EngineerBackdrop").Visible = !_druid && !_gambler && !_gardener;
        GetNode<TextureRect>("Battle/Columns/Loadout/GamblerBackdrop").Visible = _gambler;
        GetNode<TextureRect>("Battle/Columns/Loadout/DruidBackdrop").Visible = _druid || _gardener;
        ShowScreen("Battle");
        RefreshHeader();
        RefreshBattleStatus();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_changingPage || _phase != Phase.Fighting)
            return;

        float dt = (float)delta;
        if (_revivalGrace > 0) _revivalGrace -= delta;
        int previousSeconds = Mathf.CeilToInt(_time);
        int previousHealth = _health;
        int previousShield = TotalShield;
        _gamblerEffects?.Advance(delta);
        int previousEnemies = _enemies.Count;
        if (!_gambler) TickMining(delta);
        TickRepairs(dt);
        _time = Mathf.Max(0, _time - dt);

        if (_time > 0)
            UpdateSpawner();
        else if (previousSeconds > 0)
            HideSpawnWarnings();
        TickSummons(dt);
        TickGarden(dt);
        UpdateEnemyResonance();
        // A queen can append newborns during this tick. They move on the next one.
        for (int i = 0, count = _enemies.Count; i < count; i++)
        {
            var enemy = _enemies[i];
            if (_totems.Count > 0) enemy.ChoosePrey(NearestGuard(enemy.Position), EnemyContact);
            if (enemy.Special != null)
            {
                if (enemy.AdvanceSpecial(dt) is { } strike)
                {
                    if (enemy.TargetGuard is { } recipient)
                    {
                        if (recipient.Position.DistanceTo(strike.Target) <= 30) recipient.TakeHit(strike.Damage);
                    }
                    else { TakeContactDamage(strike.Damage, strike.IsContact); GardenRetaliate(enemy, strike.Damage); }
                }
            }
            else
            {
                if (_time == 0 && enemy.IsPatrolling) enemy.EndPatrol(EnemyContact(enemy.Position));
                int contactDamage = enemy.Advance(dt);
                TakeContactDamage(contactDamage);
                GardenRetaliate(enemy, contactDamage);
            }
        }

        ResolveAnimalDeaths();
        if (_health == 0)
        {
            RefreshHeader();
            if (_gambler && _research.Has(Tech.LastChance)) RollLastChance();
            else FinishWave(false);
            return;
        }

        for (int i = _pulseBolts.Count - 1; i >= 0; i--)
        {
            var bolt = _pulseBolts[i];
            if (!bolt.Advance(dt, _enemies, out var hit)) continue;
            if (hit != null)
            {
                if (bolt.CardShot is { } card)
                    _gamblerEffects!.Hit(card, hit, bolt.Position, Vector2.FromAngle(bolt.Rotation));
                if (bolt.IsPellet)
                    Effect("pellet_hit", bolt.Position, bolt.Rotation);
                else
                    ImpactOn(hit, bolt.Position, bolt.Rotation);
                (hit.IsArmored ? _armorHit : _crawlerHit).Play();
            }
            bolt.QueueFree();
            _pulseBolts.RemoveAt(i);
        }
        // Resolve hits together so one pellet's push does not move a target during collision checks for this tick.
        foreach (var enemy in _enemies) enemy.ResolveKnockback();

        for (int i = _mortarShells.Count - 1; i >= 0; i--)
        {
            var shell = _mortarShells[i];
            if (!shell.Advance(dt)) continue;
            Detonate(shell);
            shell.QueueFree();
            _mortarShells.RemoveAt(i);
        }

        foreach (var weapon in _weapons)
        {
            weapon.Cooldown -= dt * (_druid ? 1f : FireRateMultiplier(_time, _activeWave.Seconds));
            var pivot = _actors.ToLocal(weapon.Aim.GlobalPosition);
            if (weapon.Cylinder is { IsLoading: true } cylinder)
            {
                cylinder.Advance(dt);
                if (!cylinder.IsLoading) RefreshCylinder(weapon);
            }
            var target = weapon.Cylinder != null ? HighestHealthEnemy(pivot, weapon.Range)
                : weapon.Module.DeviceScene == "Railgun" ? NearestEnemy(pivot, weapon.Range, armoredOnly: true) : null;
            target ??= NearestEnemy(pivot, weapon.Range);
            weapon.Target = target;
            if (target == null) continue;
            if (weapon.Module.DeviceScene is not ("Mortar" or "HeavyMortar"))
                weapon.Aim.LookAt(target.GlobalPosition);
            if (weapon.Cooldown <= 0 && weapon.Cylinder is not { IsLoading: true })
                Fire(weapon, target, pivot);
        }
        UpdateAimPreview();
        RemoveDefeated();
        AdvanceEnemyAbilities(dt);
        if (_previewTotem != null)
        {
            UpdateSummonPreview();
            UpdateEliteAnimalPreviews();
        }
        UpdateAnimalExperience();
        if (previousSeconds != Mathf.CeilToInt(_time) || (_time == 0 && previousEnemies != _enemies.Count))
            RefreshBattleStatus();
        if (_gamblerEffects != null) _gamblerArt!.Update(_gamblerEffects);
        if (previousHealth != _health || previousShield != TotalShield)
            RefreshHeader();
        if (_time == 0 && _enemies.Count == 0)
            BeginWavePayout();
    }

    private void UpdateSpawner()
    {
        var wave = _activeWave;
        float elapsed = wave.Seconds - _time;
        if (_pendingDirections > 0)
        {
            if (elapsed < _arrivalAt)
            {
                float alpha = Mathf.FloorToInt((_arrivalAt - elapsed) * 15) % 2 == 0 ? 1f : 0.4f;
                for (int i = 0; i < _pendingDirections; i++)
                    _spawnWarnings[i].Modulate = new Color(1, 1, 1, alpha);
                return;
            }
            SpawnBatch();
            HideSpawnWarnings();
        }

        const float eliteWarningAt = SpecialEnemyWaves.EliteArrival - WarningSeconds;
        bool awaitingElite = wave.TimedElite && _eliteActor == null;
        _eliteWarning = awaitingElite && elapsed >= eliteWarningAt;
        if (!_eliteWarning && (elapsed < _nextWarningAt || _time <= WarningSeconds ||
            (awaitingElite && elapsed + WarningSeconds >= eliteWarningAt))) return;

        _escortWarning = _elite?.Kind == SpecialEnemyKind.Resonator &&
            (_eliteWarning || (_boss.HasValue && _batchesSpawned == 0));
        if (_eliteWarning || _escortWarning)
        {
            _pendingDirections = 1;
            _groupSizes[0] = _escortWarning ? SpecialEnemyWaves.CrawlerEscort : 0;
            _arrivalAt = _eliteWarning ? SpecialEnemyWaves.EliteArrival : elapsed + WarningSeconds;
            _nextWarningAt = _arrivalAt;
        }
        else
        {
            PlanOrdinarySpawn(wave, elapsed);
        }

        int start = _lastBatchStart < 0
            ? _random.RandiRange(0, SpawnPoints.Length - 1)
            : _random.RandiRange(0, SpawnPoints.Length - 2);
        if (_lastBatchStart >= 0 && start >= _lastBatchStart)
            start++;
        if (_batchesSpawned == 0 && _boss.HasValue && _elite?.Kind == SpecialEnemyKind.Resonator)
            start = System.Array.IndexOf(SpawnPoints, _eliteEntrance);
        _lastBatchStart = start;

        int directionSpacing = SpawnPoints.Length / _pendingDirections;
        for (int i = 0; i < _pendingDirections; i++)
        {
            var warning = _spawnWarnings[i];
            warning.Position = SpawnPoints[(start + i * directionSpacing) % SpawnPoints.Length];
            warning.Modulate = Colors.White;
            warning.Show();
        }
    }

    private void PlanOrdinarySpawn(Wave wave, float elapsed)
    {
        int peak = _wave == 8 && elapsed < SpecialEnemyWaves.EliteArrival ? 3 : wave.PeakDirections;
        _pendingDirections = _random.RandiRange(1, peak);
        // Each entrance averages 1.85 enemies per warning. Dense endless waves share a warning across larger packs.
        float meanSize = 1.85f * (1 + peak) / 2;
        float interval = Mathf.Max(0.68f, meanSize / wave.EnemiesPerSecond);
        float scale = Mathf.Max(1, interval * wave.EnemiesPerSecond / meanSize);
        for (int i = 0; i < _pendingDirections; i++)
        {
            int roll = _random.RandiRange(0, 99);
            int pack = roll < 50 ? 1 : roll < 70 ? 2 : roll < 95 ? 3 : 4;
            float size = pack * scale;
            _groupSizes[i] = Mathf.FloorToInt(size);
            if (_random.Randf() < size - _groupSizes[i]) _groupSizes[i]++;
        }
        _arrivalAt = elapsed + WarningSeconds;
        _nextWarningAt = elapsed + interval * _random.RandfRange(0.8f, 1.2f);
    }

    private void SpawnBatch()
    {
        if (_eliteWarning)
        {
            _eliteEntrance = _spawnWarnings[0].Position;
            _eliteActor = SpawnEncounter(_elite!.Value, _eliteEntrance + _eliteEntrance.DirectionTo(SpawnCenter) * 16);
        }
        for (int direction = 0; direction < _pendingDirections; direction++)
        {
            var origin = _spawnWarnings[direction].Position;
            var tangent = (origin - SpawnCenter).Orthogonal().Normalized();
            int size = _groupSizes[direction];
            for (int i = 0; i < size; i++)
            {
                if (_escortWarning)
                {
                    SpawnResonatorCompanion(i);
                    _spawned++;
                    continue;
                }
                // Keep denser endless packs in short rows around the warned entrance.
                int row = i / 4;
                int width = Mathf.Min(4, size - row * 4);
                float offset = (i % 4 - (width - 1) * 0.5f) * 17f;
                var position = origin + tangent * offset + SpawnCenter.DirectionTo(origin) * (row * 16);
                SpawnEnemy(NextEnemyKind(), position.Round());
            }
        }
        _batchesSpawned++;
    }

    private void HideSpawnWarnings()
    {
        _pendingDirections = 0;
        foreach (var warning in _spawnWarnings)
            warning.Hide();
    }

    private EnemyKind NextEnemyKind() => EnemyRoster.KindAt(_wave, ++_spawned,
        _difficulty.HasDoubleBoss(_wave) ? SpecialEnemyKind.FaultDrill : _boss?.Kind);

    private Enemy? NearestEnemy(Vector2 pivot, float range, bool armoredOnly = false, HashSet<Enemy>? excluded = null)
    {
        Enemy? target = null;
        float nearest = range * range;
        foreach (var enemy in _enemies)
        {
            float distance = enemy.Position.DistanceSquaredTo(pivot);
            if (enemy.IsTargetable && (!armoredOnly || enemy.IsArmored) && excluded?.Contains(enemy) != true && distance <= nearest)
            {
                target = enemy;
                nearest = distance;
            }
        }

        return target;
    }

    private void Fire(Weapon weapon, Enemy target, Vector2 pivot)
    {
        var module = weapon.Module;
        Vector2 impact = target.Position;
        weapon.Cooldown = weapon.Stats.ShotInterval(module);
        decimal damage = weapon.Stats.ShotDamage(module, weapon.AdjacentDamage, _random.RandiRange(1, 100));
        Vector2 direction = pivot.DirectionTo(impact);
        weapon.Motion.Play("fire");
        weapon.Motion.Seek(0, update: true);
        Vector2 muzzle = _actors.ToLocal(weapon.Muzzle.GlobalPosition);
        bool extra = module.HasExtraShot && _random.RandiRange(0, 1) == 1;
        Vector2 secondMuzzle = muzzle + direction.Orthogonal() * 4;
        if (module.DeviceScene == "ArcTower")
        {
            FireArc(target, muzzle, damage);
            if (extra) FireArc(target, secondMuzzle, damage);
            return;
        }
        if (module.DeviceScene == "Railgun")
        {
            FireRail(pivot, muzzle, direction, weapon.Range, damage);
            if (extra) FireRail(pivot, secondMuzzle, direction, weapon.Range, damage);
            return;
        }
        if (module.DeviceScene == "ScatterGun")
        {
            var start = pivot.DistanceSquaredTo(impact) < pivot.DistanceSquaredTo(muzzle) ? impact : muzzle;
            int pellets = extra ? 4 : 3;
            var volleyHits = new HashSet<Enemy>();
            for (int i = 0; i < pellets; i++)
            {
                float angle = Mathf.Lerp(-0.18f, 0.18f, (float)i / (pellets - 1));
                LaunchBolt(start, direction.Rotated(angle), damage / 3, weapon.Range - pivot.DistanceTo(start),
                    module.Knockback, volleyHits);
            }
            _pulseFire.Play();
            return;
        }
        if (weapon.Cylinder != null)
        {
            FireRevolver(weapon, target, muzzle, direction, damage);
            return;
        }
        if (module.FiresPulseBolt)
        {
            weapon.Muzzle.GetNode<CpuParticles2D>("Flash").Restart();
            _pulseFire.Play();
            // An attacker alongside the mount can already be inside the barrel's length.
            var start = pivot.DistanceSquaredTo(impact) < pivot.DistanceSquaredTo(muzzle) ? impact : muzzle;
            LaunchBolt(start, direction, damage, weapon.Range - pivot.DistanceTo(start), module.Knockback,
                shot: module.DeviceScene == "CardShooter" ? RollShot(weapon, damage) : null);
            if (extra)
                LaunchBolt(start + secondMuzzle - muzzle, direction, damage, weapon.Range - pivot.DistanceTo(start),
                    module.Knockback);
            return;
        }
        for (int i = 0; i < (extra ? 2 : 1); i++)
        {
            var shell = MortarShellScene.Instantiate<MortarShell>();
            _actors.AddChild(shell);
            shell.Launch(i == 0 ? muzzle : secondMuzzle, target, module, weapon.Range, damage);
            _mortarShells.Add(shell);
        }
        if (module.StasisDuration == 0)
            Effect("mortar_muzzle", muzzle, Vector2.Up.Angle());
        _mortarFire.Play();
    }

    private void Detonate(MortarShell shell)
    {
        Vector2 impact = shell.Landing;
        Effect(shell.BlastEffect, impact, 0, shell.BlastRadius / 25f);
        _mortarBlast.Play();
        foreach (var enemy in _enemies)
        {
            if (!enemy.IsTargetable || enemy.Position.DistanceTo(impact) > shell.BlastRadius) continue;
            if (shell.IsStasis)
            {
                enemy.ApplyStasis(shell.StasisDuration);
                continue;
            }
            Vector2 outward = impact.IsEqualApprox(enemy.Position)
                ? shell.Position.DirectionTo(impact) : impact.DirectionTo(enemy.Position);
            enemy.Hit(shell.Damage, outward);
            if (!enemy.IsAlive)
                ImpactOn(enemy, enemy.Position - outward * enemy.HitRadius, outward.Angle());
        }
    }

    private void ImpactOn(Enemy enemy, Vector2 point, float angle) =>
        Effect(enemy.IsArmored ? "armor_impact" : "crawler_impact", point, angle);

    private void Effect(string animation, Vector2 point, float angle, float scale = 2, float delay = 0)
    {
        var effect = ShotScene.Instantiate<Shot>();
        _actors.AddChild(effect);
        if (delay <= 0)
            effect.ShowEffect(animation, point, angle, scale);
        else
        {
            effect.Hide();
            effect.CreateTween().TweenCallback(Callable.From(() =>
            {
                effect.Show();
                effect.ShowEffect(animation, point, angle, scale);
            })).SetDelay(delay);
        }
    }

    private void RemoveDefeated()
    {
        int priorLuck = Luck;
        int gained = 0;
        for (int i = _enemies.Count - 1; i >= 0; i--)
        {
            var enemy = _enemies[i];
            if (!enemy.CanResolveDefeat) continue;
            _codex.Mark(CodexProgress.Foe(enemy));
            _waveKills++;
            if (_gambler) RollKillLuck();
            _enemies.RemoveAt(i);
            if (enemy.GrantsRewards)
            {
                ReleaseSoul(enemy.GlobalPosition);
                int experience = enemy.Experience;
                gained += experience;
                ShowKillExperience(enemy, experience);
            }
            if (enemy.Kind == EnemyKind.Splitter)
                SpawnLarvae(enemy);
        }
        if (gained > 0) GainExperience(gained);
        if (priorLuck != Luck)
        {
            ShowLuck("Battle/Columns/Loadout/Luck", Luck);
            RefreshSlots(_battleSlots, EquippedBoostLinks());
        }
    }

    private void RefreshBattleStatus() => _timer.Text = _time > 0
        ? UiText.Format("{0:00}s", Mathf.CeilToInt(_time))
        : _enemies.Count > 0 ? UiText.Format("{0} left", _enemies.Count) : "Cleared";

    private async void BeginWavePayout()
    {
        _phase = Phase.Cleared;
        SelectBattlePreview(null);
        await ToSignal(GetTree().CreateTimer(ClearPause), SceneTreeTimer.SignalName.Timeout);
        FinishWave(true, showPayout: true);
    }

    private async void FinishWave(bool survived, bool showPayout = false)
    {
        _phase = survived ? Phase.Cleared : Phase.Ended;
        if (survived) StoreSurvivingAnimals();
        while (_soulFlights.Count > 0)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        int payout = 0, science = 0;
        int[]? dice = null, researchDice = null;
        if (survived && _gambler)
        {
            if (showPayout) await PlayClearFeedback();
            var trays = GetNode<PayoutDice>("PayoutDice");
            ShowScreen("PayoutDice");
            await ToSignal(trays, PayoutDice.SignalName.Settled);
            dice = trays.Ore.PayoutFaces;
            researchDice = trays.Science.PayoutFaces;
        }
        if (survived)
        {
            foreach (var item in _backpack.Items.Where(item => item.IsUpgrading))
            {
                item.Module = item.Module.Upgrade();
                item.IsUpgrading = false;
            }
            foreach (var item in _backpack.Items)
            {
                if (item.Module.Passive is { Growth: > 0 })
                    item.PassiveWaveClears++;
                if (_gambler && item.Module.DeviceScene == "Evergreen")
                {
                    item.PassiveWaveClears++;
                    if (item.PassiveWaveClears % 2 == 0) _runLuck++;
                }
            }
            if (_gardener) _gardenGrowth = GardenerPlants.ClearWave(_backpack, _storage);
            payout = dice?.Sum() ?? Balance.BaseGold(_wave);
            science = researchDice?.Sum() ?? ScienceIncome();
            _gold += payout;
            _research.Add(science);
        }
        science += _waveSoulResearch;
        if (_history != null && RecordedWave is { } wave)
        {
            SnapshotWave(wave);
            wave.Result = survived ? "cleared" : "failed";
            wave.BaseOre = dice == null ? payout : 0;
            wave.Dice = dice;
            wave.ResearchDice = researchDice;
            wave.ResearchEarned = science;
            if (!survived) _history.Result = "failed";
            else if (_wave == Balance.Waves.Length - 1) _history.Result = "evacuated";
            _history.Save();
        }
        if (survived)
        {
            if (_research.Has(Tech.Vouchers)) _freeRefreshes = 2;
            if (dice != null)
                await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
            else if (showPayout) await PlayClearFeedback();
        }

        SelectBattlePreview(null);
        _animalExperience.Hide();
        HideSpawnWarnings();
        int bounty = WaveBounty;
        _gamblerArt?.Clear();
        _gamblerEffects = null;
        foreach (var actor in _actors.GetChildren())
            actor.QueueFree();
        foreach (var popup in _floatingText.GetChildren())
            popup.QueueFree();
        _enemies.Clear();
        _pulseBolts.Clear();
        _mortarShells.Clear();
        _shield = 0;

        if (survived)
        {
            _phase = Phase.Settlement;
            ShowWaveSummary(payout + _waveMinedOre + bounty, science, dice, researchDice, bounty);
        }
        else
            ShowRunResult(false);
    }

    private async Task PlayClearFeedback()
    {
        if (ShowScienceIncome())
            await ToSignal(GetTree().CreateTimer(0.8), SceneTreeTimer.SignalName.Timeout);
        _waveFinishMotion.Play("flash");
        await ToSignal(_waveFinishMotion, AnimationMixer.SignalName.AnimationFinished);
    }

    private void ShowRunResult(bool survived)
    {
        _phase = Phase.Ended;
        LabelAt("Results/Title").Text = survived ? "Victory" : "Failed";
        LabelAt("Results/Detail").Text = WaveLabel();
        GetNode<Button>("Results/Endless").Visible = survived;
        GetNode<Button>("Results/Menu").Text = survived ? "End run" : "Main Menu";
        ShowScreen("Results", survived ? "Endless" : "Menu");
    }

    private void RecordPurchase(Module module, int paid)
    {
        _codex.Mark(CodexProgress.ModuleKey(module));
        if (RecordedWave is not { Result: "cleared" } wave) return;
        wave.PurchasesAfterWave.Add(new HistoryPurchase(module.BaseName, module.UpgradeLevel, paid));
        _history!.Save();
    }

    private void SnapshotWave(HistoryWave wave)
    {
        wave.DeviceOre = _waveMinedOre;
        wave.BountyOre = WaveBounty;
        wave.LastHealth = _health;
        wave.MaxHealth = MaxHealth;
        wave.ExperienceEarned = _waveExperience;
        wave.Kills = _waveKills;
        if (_druid) wave.ResearchEarned = _waveSoulResearch;
    }

    public override void _ExitTree()
    {
        if (RecordedWave is { Result: "unfinished" } wave)
        {
            SnapshotWave(wave);
            _history!.Save();
        }
    }
}

