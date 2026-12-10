using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class CodexTrial : Node
{
    public override async void _Ready()
    {
        int exit = 0;
        var game = GetNode<Main>("Game");
        try
        {
            await game.VerifyCodex();
            GD.Print("CODEX TRIAL PASSED");
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            exit = 1;
        }
        await game.StopMusicForExit();
        game.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetTree().Quit(exit);
    }
}

public partial class Main
{
    internal async Task VerifyCodex()
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        var capture = OS.GetEnvironment("BACKPACK_CODEX_CAPTURE");
        async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        async Task Settle()
        {
            for (int i = 0; InputLocked && i < 500; i++) await Frame();
            Check(!InputLocked, "Transition timed out");
            await Frame();
            await Frame();
        }
        async Task Snap(string name)
        {
            if (capture.Length == 0 || DisplayServer.GetName() == "headless") return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            Check(image.SavePng($"{capture}/{name}.png") == Error.Ok, name);
        }
        void Press(string path) => GetNode<Button>(path).EmitSignal(BaseButton.SignalName.Pressed);
        var page = GetNode<CodexPage>("Codex");
        var body = page.GetNode<Control>("Detail/Body");
        await Settle();
        SetPhysicsProcess(false);
        TranslationServer.SetLocale("zh_CN");
        await Settle();
        await Snap("menu");
        Press("MainMenu/Codex");
        await Settle();
        Check(_screen == page && page.GetNode("Modules").GetChildCount() == 58 &&
            page.GetNode<Label>("Footer/Count").Text == "0 / 58" &&
            body.GetNode<Label>("Heading/Name").Text == "???", "Fresh collection");
        Press("Codex/Back");
        await Settle();
        Check(_screen.Name == "MainMenu", "Return to menu");

        string testFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"codex-{Guid.NewGuid():N}.json");
        try
        {
            _codex = new CodexProgress(testFile);
            _druid = true;
            StartRun();
            await Settle();
            Check(_codex["module/MiningCore"] == Discovery.Owned && _codex["module/WolfTotem"] == Discovery.Owned &&
                _codex["character/Druid"] == Discovery.Owned && _codex["study/Druid/BaseI"] == Discovery.Owned,
                "Starting collection");
            TickSummons(1.1f);
            foreach (var totem in _totems) totem.Motion.Advance(0.4);
            TickSummons(0);
            Check(_codex["animal/Wolf/1"] == Discovery.Owned, "First summon");
            var enemy = SpawnEnemy(EnemyKind.Crawler, SpawnPoints[0]);
            Check(_codex["enemy/Crawler"] == Discovery.Seen, "Encounter");
            enemy.Hit(1000, Vector2.Zero);
            RemoveDefeated();
            Check(_codex["enemy/Crawler"] == Discovery.Owned, "Defeat");
            _pendingRewards = 0;
            NextRewardOrShop();
            await Settle();
            int slot = Enumerable.Range(0, ShopStock.SlotCount).First(i => _stock[i]?.Module == DruidTotems.SoulCollector);
            Check(_codex["module/SoulCollector"] == Discovery.Seen && _codex["module/WolfTotem"] == Discovery.Owned,
                "Offers cannot downgrade an owned entry");
            Buy(slot);
            Check(_codex["module/SoulCollector"] == Discovery.Owned, "Purchase");
            _research.Add(10);
            OpenResearch();
            await Settle();
            Study(Tech.EvolutionPath);
            CloseResearch();
            await Settle();
            Check(_codex["study/Druid/EvolutionPath"] == Discovery.Owned, "Study");
            _stock.ToggleLock((slot + 1) % ShopStock.SlotCount);
            var offers = Enumerable.Range(0, ShopStock.SlotCount).Select(i => (_stock[i], _stock.Locked(i))).ToArray();
            var items = _backpack.Items.Concat(_storage.Items).ToArray();
            var resources = (_gold, _research.Points, _wave, _freeRefreshes);
            await Snap("shop");
            Press("Shop/Codex");
            await Settle();
            Check(_screen == page && !CanEditBackpack && !CanShop, "Shop opens codex");
            await Snap("early");
            Press("Codex/Back");
            await Settle();
            Check(_screen.Name == "Shop" && resources == (_gold, _research.Points, _wave, _freeRefreshes) &&
                items.SequenceEqual(_backpack.Items.Concat(_storage.Items)) &&
                offers.SequenceEqual(Enumerable.Range(0, ShopStock.SlotCount).Select(i => (_stock[i], _stock.Locked(i)))),
                "Shop state must survive browsing");
            var saved = new CodexProgress(testFile);
            Check(saved["module/SoulCollector"] == Discovery.Owned && saved["enemy/Crawler"] == Discovery.Owned &&
                saved["study/Druid/EvolutionPath"] == Discovery.Owned && saved["animal/Wolf/1"] == Discovery.Owned,
                "Progress survives reload");
        }
        finally { System.IO.File.Delete(testFile); }

        _codex = new CodexProgress();
        int[] unknown = [13, 16, 29, 38, 43, 47, 53, 56];
        int[] seen = [6, 20, 24, 34, 40, 48, 51, 55];
        var modules = CodexCatalog.Modules;
        Check(modules.Select(m => m.DeviceScene).Distinct().Count() == 58, "Module IDs");
        for (int i = 0; i < modules.Length; i++)
            if (!unknown.Contains(i + 1))
                _codex.Mark(CodexProgress.ModuleKey(modules[i]), seen.Contains(i + 1) ? Discovery.Seen : Discovery.Owned);
        Press("Shop/Codex");
        await Settle();
        page.GetNode("Modules").GetChild<Button>(24).EmitSignal(BaseButton.SignalName.Pressed);
        await Settle();
        Check(body.GetNode<Label>("Heading/Name").Text == "过载反应堆" &&
            page.GetNode<Label>("Footer/Count").Text == "42 / 58", "Localized module preview");
        await Snap("codex");
        foreach (var m in modules) _codex.Mark(CodexProgress.ModuleKey(m));
        foreach (var c in CodexCatalog.Characters) _codex.Mark(CodexProgress.Character(c.Role));
        foreach (var foe in CodexCatalog.Enemies) _codex.Mark("enemy/" + foe.Id);
        foreach (var kind in CodexCatalog.Forms.Keys)
            for (int i = 1; i <= 5; i++) _codex.Mark(CodexProgress.Animal(kind, i));

        int checkedEntries = 0;
        foreach (string locale in new[] { "zh_CN", "en" })
        {
            TranslationServer.SetLocale(locale);
            foreach (var (tab, grid, count) in new[] { ("Modules", "Modules", 58), ("Characters", "Characters", 3),
                ("Summons", "Summons", 4), ("Enemies", "Scroll/Rows", 14), ("Technology", "Scroll/Rows", 54) })
            {
                Press("Codex/Tabs/" + tab);
                await Settle();
                var list = page.GetNode<GridContainer>(grid);
                Check(list.GetChildCount() == count, tab + " size");
                foreach (Button button in list.GetChildren())
                {
                    button.EmitSignal(BaseButton.SignalName.Pressed);
                    await Settle();
                    var name = body.GetNode<Label>("Heading/Name").Text;
                    Check(name.Length > 0 && name != "???" && body.GetNode<Label>("Description").Text.Length > 0,
                        $"Empty {locale} {tab} {button.GetIndex()}");
                    var bottom = body.GetGlobalRect().End.Y;
                    Check(bottom <= 676, $"Overflow {locale} {tab} {name} at {bottom}");
                    if (tab == "Summons")
                        foreach (Button level in body.GetNode("Levels").GetChildren())
                        {
                            level.EmitSignal(BaseButton.SignalName.Pressed);
                            await Frame();
                            Check(!level.Disabled, "Unlocked evolution");
                        }
                    if (button.GetIndex() == 0) await Snap(locale + "-" + tab);
                    checkedEntries++;
                }
            }
        }
        GD.Print($"Codex: {checkedEntries} localized selections, shop round trip, collection and reload verified.");
    }
}
