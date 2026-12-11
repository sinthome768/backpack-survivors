using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class SettingsFeedbackTrial : Node
{
    public override async void _Ready()
    {
        var game = GetNode<Main>("Game");
        var tree = GetTree();
        int exit = 0;
        try
        {
            string path = OS.GetEnvironment("BACKPACK_SETTINGS_QA").Replace('\\', '/');
            if (DisplayServer.GetName() != "headless" || path.Length == 0 ||
                !OS.GetUserDataDir().Replace('\\', '/').StartsWith(path + "/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Use headless and isolated application data. Actual path: " + OS.GetUserDataDir());

            if (OS.GetCmdlineUserArgs().Contains("difficulty"))
            {
                await game.VerifyDifficultySelection();
                GD.Print("DIFFICULTY TRIAL PASSED");
            }
            else
            {
                await game.VerifySettingsFeedback();
                GD.Print("SETTINGS AND FEEDBACK TRIAL PASSED");
            }
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            exit = 1;
        }
        game.GetNode<AudioStreamPlayer>("Feedback/Confirm").Stop();
        await game.StopMusicForExit();
        game.QueueFree();
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        tree.Quit(exit);
    }
}

public partial class Main
{
    internal async Task VerifySettingsFeedback()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        static Label Delta(BalanceReadout readout) => readout.GetNode<Label>("DeltaSlot/Delta");
        static string Digits(BalanceReadout readout) =>
            string.Concat(readout.GetNode("Digits").GetChildren().Cast<Control>()
                .Where(slot => slot.Visible).Select(slot => slot.GetNode<Label>("Current").Text));
        string[] Popups() => _floatingText.GetChildren().Select(popup => popup.GetNode<Label>("Text").Text).ToArray();

        // Let startup finish before exercising controls without OS input.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetNode<Button>("MainMenu/Settings").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_screen == _settings && _settings.IsVisibleInTree(), "Main menu Settings navigation");
        var language = _settings.GetNode<Button>("Language");
        var options = _settings.GetNode<Panel>("LanguageOptions");
        var englishChoice = options.GetNode<Button>("English");
        var chineseChoice = options.GetNode<Button>("Chinese");
        Check(!options.Visible && language.Text == "English" && TranslationServer.GetLocale() == "en",
            "English must be the default for an existing settings file without a language");
        language.EmitSignal(BaseButton.SignalName.Pressed);
        Check(options.Visible && language.ButtonPressed && englishChoice.HasFocus() &&
            !options.GetGlobalRect().Intersects(_settings.GetNode<Button>("Back").GetGlobalRect()),
            "The custom language options open below the trigger, clear of Back");
        _settings._Input(new InputEventAction { Action = "ui_cancel", Pressed = true });
        Check(!options.Visible && language.HasFocus() && _screen == _settings,
            "Escape dismisses the options and restores trigger focus");
        language.EmitSignal(BaseButton.SignalName.Pressed);
        _settings._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(32, 32) });
        Check(!options.Visible && language.HasFocus(), "An outside click dismisses the options");
        language.EmitSignal(BaseButton.SignalName.Pressed);
        chineseChoice.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var title = LabelAt("MainMenu/Title");
        Check(!options.Visible && language.Text == "简体中文" && TranslationServer.GetLocale() == "zh_CN" &&
            chineseChoice.GetNode<ColorRect>("Selected").Visible &&
            !englishChoice.GetNode<ColorRect>("Selected").Visible &&
            title.GetTotalCharacterCount() == 5 && GetTree().Root.Title == "背包幸存者" &&
            LabelAt("CharacterSelect/Profile/StartingWeapon/Name").Text == "脉冲枪",
            "Choosing Simplified Chinese must update static and runtime text immediately");
        Check(language.GetCombinedMinimumSize().X <= language.Size.X &&
            _settings.GetNode<Label>("LanguageLabel").GetTotalCharacterCount() == 2,
            "The translated language row must fit its settings controls");
        var font = title.GetThemeFont("font") as FontVariation;
        Check(font?.BaseFont.ResourcePath.EndsWith("Tiny5.ttf") == true &&
            font.Fallbacks.Any(fallback => fallback.ResourcePath.EndsWith("ChillBitmap_16px.ttf")),
            "The interface must use Tiny5 and the bundled ChillBitmap fallback");

        var initialResolution = new Vector2I(1920, 1080);
        var appliedResolution = new Vector2I(1600, 900);
        var window = GetTree().Root;
        var initialWindowSize = window.Size;
        var openVideo = _settings.GetNode<Button>("Video");
        var video = GetNode<Control>("VideoSettings");
        var defaultChoice = video.GetNode<Button>("Resolution1920");
        var smallChoice = video.GetNode<Button>("Resolution1280");
        var mediumChoice = video.GetNode<Button>("Resolution1600");
        var apply = video.GetNode<Button>("Apply");
        Check(ProjectSettings.GetSetting("display/window/size/window_width_override").AsInt32() == initialResolution.X &&
            ProjectSettings.GetSetting("display/window/size/window_height_override").AsInt32() == initialResolution.Y,
            "The project must launch at 1920×1080");
        openVideo.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_screen == video && defaultChoice.ButtonPressed &&
            video.GetNode<Label>("ResolutionLabel").GetTotalCharacterCount() == 5 && apply.Tr(apply.Text) == "应用",
            "Video Settings must open on the default resolution and use the current language");
        var crt = video.GetNode<Button>("Crt");
        var filter = GetNode<CanvasLayer>("CrtFilter");
        Check(crt.ButtonPressed && filter.Visible && crt.GetNode<Panel>("OnTrack").Visible &&
            video.GetNode<Label>("CrtLabel").Tr("CRT Filter") == "CRT 滤镜" &&
            filter.GetNode<ColorRect>("Screen").MouseFilter == MouseFilterEnum.Ignore,
            "The default CRT filter must be enabled, localized and transparent to input");
        ChooseResolution(smallChoice);
        crt.ButtonPressed = false;
        Check(!filter.Visible && crt.GetNode<Panel>("OffTrack").Visible,
            "Disabling the CRT filter must take effect immediately");
        Check(window.Size == initialWindowSize && !defaultChoice.ButtonPressed,
            "Selecting a resolution must only change the selected button");
        var videoConfig = new ConfigFile();
        videoConfig.Load("user://settings.cfg");
        Check(!videoConfig.GetValue("video", "crt_filter", true).AsBool(),
            "The CRT setting must be saved without applying the pending resolution");
        Check(!videoConfig.HasSectionKey("video", "window_resolution"), "Unapplied resolution must not be saved");
        video.GetNode<Button>("Back").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_screen == _settings && openVideo.HasFocus(), "Video Settings must return to Settings");
        openVideo.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(defaultChoice.ButtonPressed && !smallChoice.ButtonPressed, "Leaving must discard unapplied resolution");
        Check(!crt.ButtonPressed && !filter.Visible, "Reopening video settings must retain the CRT choice");
        crt.ButtonPressed = true;
        Check(filter.Visible && videoConfig.Load("user://settings.cfg") == Error.Ok &&
            videoConfig.GetValue("video", "crt_filter", false).AsBool(), "Re-enabling CRT must save immediately");
        ChooseResolution(mediumChoice);
        apply.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(window.Size == appliedResolution && GetViewportRect().Size == new Vector2(1280, 720) &&
            videoConfig.Load("user://settings.cfg") == Error.Ok &&
            videoConfig.GetValue("video", "window_resolution", Vector2I.Zero).AsVector2I() == appliedResolution,
            $"Apply must resize the window, retain the logical viewport, and save the choice. Window: {window.Size}, viewport: {GetViewportRect().Size}");
        _UnhandledKeyInput(new InputEventAction { Action = "ui_cancel", Pressed = true });
        await WaitForPage();
        Check(_screen == _settings, "Escape must return from Video Settings to Settings");

        var damage = _settings.GetNode<Button>("Damage");
        var resources = _settings.GetNode<Button>("Resources");
        Check(!damage.HasNode("State") && !resources.HasNode("State") && damage.Text == "" && resources.Text == "",
            "Feedback switches do not display separate state labels");
        Check(damage.ButtonPressed && resources.ButtonPressed && damage.GetNode<Panel>("OnTrack").Visible &&
            !damage.GetNode<Panel>("OffTrack").Visible, "Default feedback switches have their thumb on the right");
        _settings.GetNode<HSlider>("Master").Value = 65;
        _settings.GetNode<HSlider>("Music").Value = 0;
        _settings.GetNode<HSlider>("Effects").Value = 42;
        resources.ButtonPressed = false;
        Check(resources.GetNode<Panel>("OffTrack").Visible && !resources.GetNode<Panel>("OnTrack").Visible,
            "Disabling a feedback switch displays the off track with its thumb on the left");
        Check(AudioServer.IsBusMute(AudioServer.GetBusIndex("Music")) &&
            Mathf.IsEqualApprox(AudioServer.GetBusVolumeDb(AudioServer.GetBusIndex("Master")), Mathf.LinearToDb(0.65f)) &&
            Mathf.IsEqualApprox(AudioServer.GetBusVolumeDb(AudioServer.GetBusIndex("SFX")), Mathf.LinearToDb(0.42f)),
            "Independent volume buses");
        var saved = new ConfigFile();
        Check(saved.Load("user://settings.cfg") == Error.Ok &&
            (double)saved.GetValue("audio", "music") == 0 &&
            !(bool)saved.GetValue("display", "resource_numbers") &&
            saved.GetValue("display", "language").AsString() == "zh_CN", "Settings did not persist");
        var restored = GD.Load<PackedScene>("res://scenes/SettingsMenu.tscn").Instantiate<SettingsMenu>();
        restored.Hide();
        window.Size = initialResolution;
        AddChild(restored);
        Check(restored.DamageNumbers && !restored.ResourceNumbers &&
            restored.GetNode<HSlider>("Master").Value == 65 && restored.GetNode<HSlider>("Effects").Value == 42 &&
            restored.GetNode<Button>("Language").Text == "简体中文" &&
            restored.GetNode<Panel>("Resources/OffTrack").Visible && TranslationServer.GetLocale() == "zh_CN" &&
            window.Size == appliedResolution,
            "Settings must reload in a new instance");
        restored.QueueFree();
        language.EmitSignal(BaseButton.SignalName.Pressed);
        Check(chineseChoice.HasFocus(), "Reopening the language options focuses the current language");
        englishChoice.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(language.Text == "English" && TranslationServer.GetLocale() == "en" && title.GetTotalCharacterCount() > 5 &&
            LabelAt("CharacterSelect/Profile/StartingWeapon/Name").Text == "Pulse Gun", "Switching back must restore English");
        _settings.GetNode<Button>("Back").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_screen.Name == "MainMenu", "Back from settings left the game on " + _screen.Name);

        var play = GetNode<Button>("MainMenu/Play");
        var baseChoice = GetNode<Button>("CharacterSelect/Roster/Choices/MiningBase");
        var deploy = GetNode<Button>("CharacterSelect/StatsPanel/Confirm");
        play.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_screen.Name == "CharacterSelect" && baseChoice.HasFocus() && !baseChoice.ButtonPressed && deploy.Disabled,
            "The only base choice receives focus, with difficulty selection disabled until selection");
        baseChoice.ButtonPressed = true;
        Check(!deploy.Disabled && _screen.Name == "CharacterSelect", "Selecting a base enables difficulty selection without starting the run");
        GetNode<Button>("CharacterSelect/Back").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_screen.Name == "MainMenu", "Back from character selection returns to the main menu");
        play.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(!baseChoice.ButtonPressed && deploy.Disabled, "Reopening character selection resets the choice");
        baseChoice.ButtonPressed = true;
        SetPhysicsProcess(false);
        deploy.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        var page = GetNode<DifficultySelect>("DifficultySelect");
        Check(_screen == page, "Confirming the character opens difficulty selection");
        page.GetNode<Button>("Choices/Row/Level3").ButtonPressed = true;
        page.GetNode<Button>("Rules/Start").EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForPage();
        Check(_screen.Name == "Battle" && _wave == 0, "Starting the selected difficulty enters wave one");
        var analyzer = new PlacedModule(Module.Catalog.Single(item => item.Science > 0), new Vector2I(0, 3));
        _backpack.Add(analyzer);
        _devices.Add(analyzer, _formation.Place(analyzer));
        _weapons.Clear();
        SpawnEnemy(NextEnemyKind(), new Vector2(366, 252));
        var enemy = _enemies.Single();
        enemy.IncomingMultiplier = 1.15m;
        // Keep the wave-one crawler alive for the timer check below.
        enemy.Hit(5, Vector2.Right);
        Check(Popups().SequenceEqual(new[] { "6" }), "Damage popup should match rounded hit");
        foreach (var popup in _floatingText.GetChildren()) popup.Free();
        damage.ButtonPressed = false;
        resources.ButtonPressed = true;
        _time = _activeWave.Seconds - 0.2f;
        UpdateSpawner();
        Check(_pendingDirections == 1 && _spawnWarnings[0].Visible, "Expected a pending entrance warning");
        _time = 0.001f;
        _PhysicsProcess(1.0 / 60);
        _PhysicsProcess(1.0 / 60);
        Check(_phase == Phase.Fighting && enemy.IsAlive && _spawnWarnings.All(warning => !warning.Visible) &&
            _spawned == 1 && _timer.Text == "1 left" && _gold == 16, "Timer must only stop spawning");
        TickMining(20 - 2.0 / 60);
        Check(_gold == 21 && Popups().Contains($"+5{UiText.Ore}"), "Combat ore must appear when mined");
        foreach (var popup in _floatingText.GetChildren()) popup.Free();
        enemy.Hit(100, Vector2.Right);
        _PhysicsProcess(1.0 / 60);
        Check(_phase == Phase.Cleared && Popups().SequenceEqual(new[] { "+1 XP" }) &&
            _gold == 21 && _research.Points == 0, "Kill XP before payout and damage off");
        var finish = LabelAt("Battle/Columns/Combat/Arena/WaveFinish");
        await ToSignal(GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);
        Check(!Popups().Contains($"+5{UiText.Ore}") && Popups().Contains("+2 RP") && _screen.Name == "Battle" &&
            _gold == 31 && _research.Points == 3 && !finish.Visible, "Device payouts should precede FINISH");
        int finishVisibilityChanges = 0;
        var finishDeadline = GetTree().CreateTimer(2);
        while (_phase == Phase.Cleared && finishDeadline.TimeLeft > 0)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (finish.Visible == (finishVisibilityChanges % 2 == 0)) finishVisibilityChanges++;
        }
        await WaitForPage();
        Check(finish.Text == "FINISH" && finishVisibilityChanges == 4 && _screen.Name == "WaveRewards",
            "FINISH should appear, blink once, and hide before settlement");

        ContinueSummary();
        await WaitForPage();
        Check(_screen.Name == "Shop", "Shop navigation from settlement");
        var researchBorder = _researchFlash.GetParent<Control>();
        Check(researchBorder.Visible && _researchFlash.IsPlaying(), "Available research should start the shop flash");
        _researchFlash.Seek(0.7, update: true);
        Check(Mathf.IsZeroApprox(researchBorder.SelfModulate.A), "The research border should fade out");
        _researchFlash.Advance(0.6);
        Check(researchBorder.SelfModulate.A > 0.9f && _researchFlash.IsPlaying(), "The research border should flash again");
        var offer = GetNode<ShopCard>("Shop/UpperShelf/Offer1");
        var offerTitle = offer.GetNode<Label>("Title");
        var offerDescription = offer.GetNode<Label>("Description");
        foreach (var module in Module.Expansion.Where(module => module.Passive != null))
            await VerifyOfferText(module);
        RefreshLoadout();
        _shopGold.SetBalance(50, false);
        _shopGold.SetBalance(45, true);
        Check(Delta(_shopGold).Text == "-5" && Delta(_shopGold).Modulate.R > Delta(_shopGold).Modulate.G &&
            Digits(_shopGold) == "50", "Balance must show loss before rolling");
        await ToSignal(GetTree().CreateTimer(0.22), SceneTreeTimer.SignalName.Timeout);
        Check(Digits(_shopGold) is "49" or "50", "Expected intermediate digits while rolling");
        await ToSignal(GetTree().CreateTimer(0.65), SceneTreeTimer.SignalName.Timeout);
        Check(Digits(_shopGold) == "45" && !Delta(_shopGold).Visible, "Rolling balance must settle at 45");
        foreach (Control slot in _shopGold.GetNode("Digits").GetChildren())
            Check(slot.GetNode<Label>("Current").GetMinimumSize().X <= slot.Size.X, "Digit is clipped horizontally");

        _gold = 50;
        RefreshHeader();
        int shopSlot = Enumerable.Range(0, ShopStock.SlotCount).First(slot => _stock[slot] != null);
        var purchase = _stock[shopSlot]!.Module;
        var purchaseButton = _shelves[shopSlot / ShopStock.PerShelf]
            .GetChild<ShopCard>(shopSlot % ShopStock.PerShelf).BuyButton;
        Check(purchaseButton.Text == $"{UiText.Ore} {purchase.Cost}" && !purchaseButton.Disabled,
            "The purchase button must show the ore icon and price");
        purchaseButton.EmitSignal(BaseButton.SignalName.Pressed);
        Check(_gold == 50 - purchase.Cost && Delta(_shopGold).Text == $"-{purchase.Cost}", "Purchase delta");
        _menuSlot = _slots.First(slot => !slot.InBackpack && GetItem(slot)?.Module == purchase);
        int sale = SalePrice(GetItem(_menuSlot)!);
        SellModule();
        Check(_gold == 50 - purchase.Cost + sale && Delta(_shopGold).Text == $"+{sale}", "Sale delta");
        _research.Add(2);
        RefreshHeader();
        int beforeGrant = _gold;

        _openResearch.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Check(_researchPanel.Visible, "The beaker button must open the research tree");
        Check(!researchBorder.Visible && !_researchFlash.IsPlaying(), "The shop flash should pause while the tree is open");
        Study(Tech.Grant);
        Check(_gold == beforeGrant + 18 && _research.Points == 3 &&
            Delta(_researchGold).Text == "+18" && Delta(_researchGold).Modulate.G > Delta(_researchGold).Modulate.R &&
            Delta(_researchScience).Text == "-2" && Delta(_researchScience).Visible, "Grant must show both currency deltas");
        resources.ButtonPressed = false;
        Study(Tech.Salvage);
        Check(Digits(_researchScience) == "1" && !Delta(_researchScience).Visible,
            "Disabled resource feedback should update immediately");

        chineseChoice.EmitSignal(BaseButton.SignalName.Pressed);
        RefreshLoadout();
        Check(LabelAt("Battle/Columns/Combat/Wave").Text == "第 2/15 波" &&
            LabelAt("Battle/Columns/Loadout/Experience").Atr("Experience") == "经验",
            "Chinese wave and experience HUD text");
        Check(_screen.GetNodeOrNull("Wave") is null && _screen.GetNodeOrNull("Payout") is null &&
            _shopGold.GetNode<Label>("Caption").Text == UiText.Ore &&
            _researchGold.GetNode<Label>("Caption").Text == UiText.Ore,
            "The shop must omit redundant wave and payout labels and use the ore icon for balances");
        const string beaker = "\uE002";
        Check(_shopScience.GetNode<Label>("Caption").Text == beaker &&
            _researchScience.GetNode<Label>("Caption").Text == beaker &&
            _openResearch.Text == beaker && _openResearch.Atr(_openResearch.TooltipText) == "科研",
            "Both research balances and the research button must use the beaker");
        var symbolFont = _refreshShop.GetThemeFont("font");
        Check(symbolFont.HasChar(UiText.Ore[0]) && symbolFont.HasChar(UiText.Refresh[0]) && symbolFont.HasChar(beaker[0]),
            "The shop font must render the ore, refresh and beaker glyphs");
        _shopScience.SetBalance(100, false);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(_shopScience.GetGlobalRect().End.X <= _openResearch.GetGlobalRect().Position.X,
            "The beaker and three-digit research balance must leave room for the research button");
        var shopStats = GetNode<GridContainer>("Shop/BaseStatsPanel/Stats");
        var startingStats = GetNode<GridContainer>("CharacterSelect/StatsPanel/Stats");
        var shopRange = shopStats.GetNode<TextureRect>("RangeIcon");
        var startingRange = startingStats.GetNode<TextureRect>("RangeIcon");
        Check(shopRange.Texture == StatSymbol.Range.Icon && shopRange.Atr(shopRange.TooltipText) == "射程" &&
            shopStats.Position.Y + shopStats.GetCombinedMinimumSize().Y <= shopStats.GetParent<Control>().Size.Y &&
            startingRange.Texture == shopRange.Texture && startingRange.Atr(startingRange.TooltipText) == "射程" &&
            startingStats.GetGlobalRect().End.Y <= deploy.GetGlobalRect().Position.Y,
            "The range row must fit in both base stat panels");
        foreach (var module in Module.Catalog.Concat(Module.Expansion).Concat(ResearchProgress.Equipment).Concat(DruidTotems.Modules).Concat(DruidTotems.Supports))
        {
            await VerifyOfferText(module);
            var upgraded = module;
            while (upgraded.CanUpgrade)
                upgraded = upgraded.Upgrade();
            if (upgraded != module)
                await VerifyOfferText(upgraded);
        }
        foreach (var tech in ResearchProgress.Tree.Keys)
        {
            InspectStudy(tech);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check(GetViewportRect().Encloses(_studyTip.GetGlobalRect()) &&
                _studyTip.GetNode<Label>("Content/Effect").GetVisibleLineCount() ==
                _studyTip.GetNode<Label>("Content/Effect").GetLineCount(),
                "Chinese research tooltip must fit for " + tech);
        }
        var gridSlot = _slots.First();
        var detail = gridSlot.GetNode<Label>("Content/Artwork/Detail");
        foreach (var text in new[] { "停火", "暴击", $"1{UiText.Ore}/4", "+6血", $"+5{UiText.Ore}", "+2研", "+35%" })
            Check(TextWidth(detail, text) <= gridSlot.Size.X - 2, "Chinese grid text must fit: " + text);
        await VerifyResearchDescriptions();
        Check(_research.Points == 0 && !researchBorder.Visible && !_researchFlash.IsPlaying() && !_openResearch.Disabled,
            "With no available research the border should stop flashing and leave the tree accessible");
        int beforeRefresh = _gold;
        _freeRefreshes = 1;
        RefreshLoadout();
        Check(_refreshShop.Text == $"{UiText.Refresh}  {UiText.Ore} 0" && _refreshShop.TooltipText == "免费刷新 ×1",
            "The refresh button must show zero price and the remaining voucher count");
        _refreshShop.EmitSignal(BaseButton.SignalName.Pressed);
        Check(_gold == beforeRefresh && _freeRefreshes == 0 &&
            _refreshShop.Text == $"{UiText.Refresh}  {UiText.Ore} {ShopStock.RefreshCost}",
            "A voucher refresh must be free and restore the usual price afterward");
        _refreshShop.EmitSignal(BaseButton.SignalName.Pressed);
        Check(_gold == beforeRefresh - ShopStock.RefreshCost, "A regular refresh must charge the displayed price");
        ShowWaveSummary(15, 3);
        Check(_rewardTitle.Text == "第 2 波已守住" && _summary.GetNode<Label>("Science").Text == "+3" &&
            _summary.GetNode<Label>("Gold").Text == "+15" && _summary.GetNode<Label>("Experience").Text == $"+{_waveExperience}" &&
            !_summary.GetNode<Control>("SoulProgress").Visible,
            "Chinese settlement must localize the title and display numeric rewards beside the icons");
        foreach (var (name, english, chinese) in new[]
        {
            ("KillsIcon", "Enemies defeated", "击杀数"),
            ("ExperienceIcon", "Experience", "经验"),
            ("GoldIcon", "Ore", "矿石"),
            ("ScienceIcon", "Research points", "科研点"),
            ("HealthIcon", "Hull integrity", "基地生命"),
        })
        {
            var icon = _summary.GetNode<TextureRect>(name);
            Check(icon.Texture.GetSize() == new Vector2(16, 16) && icon.MouseFilter != Control.MouseFilterEnum.Ignore &&
                icon.TooltipText == english && icon.Atr(icon.TooltipText) == chinese,
                "The reward icon must expose a localized tooltip: " + name);
        }
        await WaitForPage();

        async Task VerifyResearchDescriptions()
        {
            CloseResearch();
            await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
            _research.Reset();
            _research.Add(18);
            _stock.Reset();
            _stock.Refresh(_research, _wave);
            int slotIndex = Enumerable.Range(0, ShopStock.SlotCount)
                .First(index => _stock[index]?.Module.DeviceScene == "AmplifierCoil");
            var coil = _stock[slotIndex]!.Module;
            var storageCell = _storage.FindSpace(coil.Cells)!.Value;
            _storage.Add(new PlacedModule(coil, storageCell));
            var coilCard = _shelves[slotIndex / ShopStock.PerShelf].GetChild<ShopCard>(slotIndex % ShopStock.PerShelf);
            var coilSlot = _slots.First(slot => !slot.InBackpack && slot.Cell == storageCell);
            var mineSlot = _slots.First(slot => slot.InBackpack && GetItem(slot)?.IsFixed == true);
            var menuDescription = _menuPanel.GetNode<Label>("Description");
            RefreshLoadout();
            CheckDescriptions(5, 1);

            OpenResearch();
            await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
            Study(Tech.Mining);
            Study(Tech.BaseII);
            Study(Tech.BaseIII);
            Study(Tech.Coils);
            CloseResearch();
            await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
            CheckDescriptions(6, 2);

            void CheckDescriptions(int gold, int damage)
            {
                string mineText = $"每战斗 20 秒产出 {gold} {UiText.Ore}。";
                string coilText = $"每条接触边使武器伤害 +{damage}。";
                Check(DeviceIncome(GetItem(mineSlot)!) == gold && mineSlot.TooltipText.Contains(mineText) &&
                    mineSlot.GetNode<Label>("Content/Artwork/Detail").Text == $"+{gold}{UiText.Ore}",
                    "Mine tooltip and short label must match the actual income");
                Check(OpenModuleMenu(mineSlot) && menuDescription.Text == mineText, "Mine context menu description");
                CloseModuleMenu();
                Check(coilCard.GetNode<Label>("Description").Text == coilText && coilSlot.TooltipText.Contains(coilText) &&
                    coilSlot.GetNode<Label>("Content/Artwork/Detail").Text == $"+{damage}",
                    "Coil description and short label must track research in the shop and storage");
                Check(OpenModuleMenu(coilSlot) && menuDescription.Text == coilText, "Coil context menu description");
                CloseModuleMenu();
            }
        }

        async Task WaitForPage()
        {
            ulong deadline = Time.GetTicksMsec() + 2000;
            while (_changingPage && Time.GetTicksMsec() < deadline)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check(!_changingPage, "Page transition did not finish on " + _screen.Name);
        }

        static void ChooseResolution(Button choice)
        {
            choice.ButtonPressed = true;
            choice.EmitSignal(BaseButton.SignalName.Pressed);
        }

        async Task VerifyOfferText(Module module)
        {
            offer.ShowOffer(module, true, _baseStats);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            float titleWidth = TextWidth(offerTitle, offerTitle.Text);
            Check(titleWidth <= offerTitle.Size.X,
                $"Shop title width for {module.BaseName}: {titleWidth}/{offerTitle.Size.X}");
            Check(offerDescription.GetVisibleLineCount() == offerDescription.GetLineCount() &&
                offerDescription.GetRect().End.Y <= offer.BuyButton.Position.Y,
                $"Shop description for {module.BaseName}: {offerDescription.GetVisibleLineCount()}/{offerDescription.GetLineCount()} lines, " +
                $"bottom {offerDescription.GetRect().End.Y}, buy top {offer.BuyButton.Position.Y}");
            Check(offer.BuyButton.GetCombinedMinimumSize().X <= 120,
                $"Shop buy button width for {module.BaseName}: {offer.BuyButton.GetCombinedMinimumSize().X}/120");
            if (module.IsWeapon)
                Check(offer.TooltipText.Contains("射击间隔") && offer.TooltipText.Contains("射程"),
                    "Chinese weapon tooltip: " + module.BaseName);
        }

        static float TextWidth(Label label, string text) =>
            label.GetThemeFont("font").GetStringSize(text, fontSize: label.GetThemeFontSize("font_size")).X;
    }
}
