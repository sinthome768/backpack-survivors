using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class GardenerTrial : Node
{
    public override async void _Ready()
    {
        try
        {
            if (DisplayServer.GetName() != "headless") throw new InvalidOperationException("Run headless.");
            Main.VerifyPlantGrowth();
            if (OS.GetCmdlineUserArgs().Contains("campaign"))
                await GetNode<Main>("Game").RunGardenCampaign();
            else await GetNode<Main>("Game").VerifyGardenIntegration();
            GD.Print("GARDENER TRIAL PASSED");
            var game=GetNode<Main>("Game");
            await game.StopMusicForExit();
            game.QueueFree();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            GetTree().Quit();
        }
        catch(Exception e) { GD.PushError(e.ToString()); GetTree().Quit(1); }
    }
}

public partial class Main
{
    internal async Task RunGardenCampaign()
    {
        await ToSignal(GetTree().CreateTimer(0.6),SceneTreeTimer.SignalName.Timeout);
        _gardener=true;_druid=false;
        _random.Seed=43251;_stock.RandomSource=new Random(43251);
        _difficulty=RunDifficulty.Levels[0];StartRun();
        int last=-1;
        for(int frame=0;frame<240000;frame++)
        {
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            if(InputLocked) continue;
            if(_phase==Phase.Ended)
            {
                GD.Print($"GARDEN_CAMPAIGN,finished,{_wave+1},{_health},{_level}");
                return;
            }
            if(_phase==Phase.Settlement)
            {
                if(last!=_wave) {GD.Print($"GARDEN_WAVE,{_wave+1},{_health},{_waveKills},{_level}");last=_wave;}
                if(_summary.Visible) ContinueSummary();
                else if(_choices.Visible)
                {
                    var target=_offers.Contains(Upgrade.Damage) ? Upgrade.Damage : _offers.Contains(Upgrade.Cell) ? Upgrade.Cell : _offers.Contains(Upgrade.Speed) ? Upgrade.Speed : _offers[0];
                    ChooseUpgrade(Array.IndexOf(_offers,target));
                }
                else if(_expansion.Visible) PlaceExpansion(_backpack.Frontier.First());
            }
            else if(_phase==Phase.Preparing && _screen.Name=="Shop")
            {
                foreach(var tech in new[]{Tech.BaseII,Tech.BaseIII,Tech.BaseIV,Tech.Vouchers,Tech.Grant})
                    if(_research.TryResearch(tech) && tech==Tech.Grant) _gold+=18;
                int Count(PlantKind kind) => _backpack.Items.Count(i=>GardenerPlants.Find(i.Module)?.Kind==kind);
                var shopItems=Enumerable.Range(0,ShopStock.SlotCount).Where(i=>_stock[i]!=null).OrderBy(i=>GardenerPlants.Find(_stock[i]!.Module)?.Kind switch
                {
                    PlantKind.Thorn => Count(PlantKind.Thorn)<4 ? 0:4,
                    PlantKind.Dew => Count(PlantKind.Dew)<2 ? 1:5,
                    PlantKind.Nut => Count(PlantKind.Nut)<3 ? 2:6,
                    PlantKind.Pod => Count(PlantKind.Pod)<1 ? 3:7,
                    _=>8
                }).ToArray();
                foreach(int i in shopItems)
                {
                    var module=_stock[i]!.Module;
                    if(!CanBuy(module))continue;
                    // Reserve the mature footprint so this simple pilot does not strand seedlings.
                    var future=GardenerPlants.Find(module)?.Mature.Cells ?? module.Cells;
                    var reserved=_backpack.Items.SelectMany(item=>(GardenerPlants.Find(item.Module)!=null && !GardenerPlants.IsMature(item.Module) ? GardenerPlants.MatureShape(item) : item.Shape).Select(c=>c+item.Origin)).ToHashSet();
                    var cells=_backpack.Cells.ToHashSet();
                    Vector2I? location=_backpack.Cells.Cast<Vector2I?>().FirstOrDefault(p=>future.All(c=>cells.Contains(p!.Value+c) && !reserved.Contains(p.Value+c)));
                    if(location is not {} place)continue;
                    Buy(i);
                    var bought=_storage.Items.Last();_storage.Remove(bought);bought.Origin=place;_backpack.Add(bought);
                }
                RefreshLoadout();StartWave();
            }
        }
        throw new InvalidOperationException("Garden campaign timed out; possible cleanup stall.");
    }
    private static void GardenCheck(bool value,string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
    internal static void VerifyPlantGrowth()
    {
        foreach (var plant in GardenerPlants.Catalog)
        for (int turns = 0; turns < 4; turns++)
        {
            foreach (bool obstructed in new[] { false, true })
            {
                var board = new ModuleGrid(5,5);
                var storage = new ModuleGrid(8,6);
                var seed = new PlacedModule(plant.Seed,new(1,1)) { MiningSeconds = 7 };
                for (int n=0;n<turns;n++) seed.ApplyRotation(seed.RotatedShape());
                board.Add(seed);
                var expected = GardenerPlants.MatureShape(seed);
                var young = seed.Shape.ToArray();
                var first = GardenerPlants.ClearWave(board,storage);
                GardenCheck(first.Matured==0 && !GardenerPlants.IsMature(seed.Module),"Early automatic growth");
                board.Remove(seed); storage.Add(seed);
                GardenerPlants.ClearWave(board,storage);
                GardenCheck(GardenerPlants.ProgressOf(seed)==1,"Storage advanced growth");
                storage.Remove(seed); board.Add(seed);
                if (obstructed)
                {
                    var cell = expected.First(c=>!young.Contains(c))+seed.Origin;
                    board.Add(new PlacedModule(GardenerPlants.Tonic,cell));
                }
                var result = GardenerPlants.ClearWave(board,storage);
                GardenCheck(result.Matured==1 && result.Stored==(obstructed?1:0),"Wrong automatic growth result");
                GardenCheck(seed.Module==plant.Mature && seed.Shape.ToHashSet().SetEquals(expected) && seed.QuarterTurns==turns,"Maturity or rotation lost");
                GardenCheck(seed.MiningSeconds==7,"Transfer lost per-instance state");
                GardenCheck(storage.Items.Contains(seed)==obstructed && board.Items.Contains(seed)!=obstructed,"Growth did not preserve unique ownership");
                foreach (var grid in new[]{board,storage})
                {
                    GardenCheck(grid.Items.SelectMany(i=>i.Cells).All(grid.Cells.Contains),"Growth escaped grid");
                    GardenCheck(!grid.Items.SelectMany(i=>i.Cells).GroupBy(c=>c).Any(g=>g.Count()>1),"Growth overlaps");
                }
                GardenCheck(GardenerPlants.ClearWave(board,storage).Matured==0,"Mature plant grew twice");
            }
        }
        var nursery = new ModuleGrid(5,5);
        var store = new ModuleGrid(8,6);
        var vine = new PlacedModule(GardenerPlants.Catalog[0].Seed,new(0,0));
        nursery.Add(vine);
        nursery.Add(new PlacedModule(GardenerPlants.Tonic,new(0,1)));
        nursery.Add(new PlacedModule(GardenerPlants.Tonic,new(1,1)));
        var tonicResult = GardenerPlants.ClearWave(nursery,store);
        GardenCheck(tonicResult.Matured==1 && GardenerPlants.IsMature(vine.Module),"Tonic did not mature a seed in one wave");

        // Both grids full, then only storage is freed: retain the seed until the next wave.
        var small = new ModuleGrid(1,1);
        var fullStore = new ModuleGrid(2,2);
        var nut = new PlacedModule(GardenerPlants.Catalog[1].Seed,Vector2I.Zero);
        small.Add(nut);
        foreach(var cell in fullStore.Cells) fullStore.Add(new PlacedModule(GardenerPlants.Tonic,cell));
        GardenerPlants.ClearWave(small,fullStore);
        var waiting = GardenerPlants.ClearWave(small,fullStore);
        GardenCheck(waiting.Waiting==1 && waiting.Matured==0 && nut.Shape.Length==1 && small.Items.Single()==nut && fullStore.Items.Count==4,"Full storage lost or overwrote an item");
        fullStore.Clear();
        GardenCheck(!GardenerPlants.IsMature(nut.Module),"Growth ran outside wave settlement");
        var retry = GardenerPlants.ClearWave(small,fullStore);
        GardenCheck(retry.Stored==1 && retry.Waiting==0 && fullStore.Items.Single()==nut && small.Items.Count==0 && nut.Shape.Length==4,"Storage retry failed");

        // Space count is insufficient evidence: a fragmented warehouse must not overlap.
        var fragmentBoard = new ModuleGrid(1,1);
        var fragmentStore = new ModuleGrid(3,3);
        var fragmentNut = new PlacedModule(GardenerPlants.Catalog[1].Seed,Vector2I.Zero);
        fragmentBoard.Add(fragmentNut);
        foreach(var cell in fragmentStore.Cells.Where(c=>(c.X+c.Y)%2==1)) fragmentStore.Add(new PlacedModule(GardenerPlants.Tonic,cell));
        GardenerPlants.ClearWave(fragmentBoard,fragmentStore);
        GardenCheck(GardenerPlants.ClearWave(fragmentBoard,fragmentStore).Waiting==1,"Fragmented storage accepted a 2x2 footprint");

        // Simultaneous growth: the first plant moves away, freeing the next plant's footprint.
        var shared = new ModuleGrid(5,1);
        var overflow = new ModuleGrid(8,6);
        var left = new PlacedModule(GardenerPlants.Catalog[0].Seed,new(0,0));
        var right = new PlacedModule(GardenerPlants.Catalog[0].Seed,new(1,0));
        shared.Add(right); shared.Add(left); // Settlement order is spatial, not purchase order.
        GardenerPlants.ClearWave(shared,overflow);
        var simultaneous = GardenerPlants.ClearWave(shared,overflow);
        GardenCheck(simultaneous.Matured==2 && simultaneous.Stored==1 && overflow.Items.Contains(left) && shared.Items.Contains(right),"Conflicting growth order is not deterministic");
        var research=new ResearchProgress();research.Reset(gardener:true);
        research.Add(100);
        foreach(var tech in new[]{Tech.Grant,Tech.BaseII,Tech.BaseIII,Tech.Locks,Tech.BaseIV}) GardenCheck(research.TryResearch(tech),"Greenhouse research blocked");
        var stock=new ShopStock {Gardener=true, RandomSource=new Random(42)};
        for(int n=0;n<100;n++)
        {
            stock.Refresh(research,15);
            GardenCheck(Enumerable.Range(0,6).All(i=>GardenerPlants.IsGarden(stock[i]!.Module) && !stock[i]!.Module.IsArmament && !stock[i]!.Module.CanUpgrade),"Active weapon entered garden shop");
        }
        stock.ToggleLock(0);var locked=stock[0];stock.Refresh(research,15);
        GardenCheck(ReferenceEquals(locked,stock[0]),"Locked seed replaced");
        stock.Gardener=false;stock.Reset();research.Reset();stock.Refresh(research,1);
        GardenCheck(Enumerable.Range(0,6).All(i=>!GardenerPlants.IsGarden(stock[i]!.Module)),"Garden stock leaked into engineer");
        stock.Druid=true;stock.Reset();research.Reset(druid:true);stock.Refresh(research,1);
        GardenCheck(Enumerable.Range(0,6).All(i=>!GardenerPlants.IsGarden(stock[i]!.Module)),"Garden stock leaked into druid");
    }
    internal async Task VerifyGardenIntegration()
    {
        await ToSignal(GetTree().CreateTimer(0.6),SceneTreeTimer.SignalName.Timeout);
        GetNode<Button>("CharacterSelect/Roster/Choices/Gardener").ButtonPressed=true;
        GardenCheck(_gardener && !_druid,"Character selection failed");
        _difficulty=RunDifficulty.Levels[0];_random.Seed=43251;
        StartRun();
        GardenCheck(_backpack.Items.Count==4 && _backpack.Items.SelectMany(i=>i.Cells).Distinct().Count()==11,"Starting layout overlaps");
        for(int frames=0;frames<18000 && _phase is Phase.Fighting or Phase.Cleared;frames++)
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        GardenCheck(_phase==Phase.Settlement && _waveKills>0 && _enemies.Count==0,"First wave did not clear normally");
        await ToSignal(GetTree().CreateTimer(0.5),SceneTreeTimer.SignalName.Timeout);
        _pendingRewards=0;NextRewardOrShop();
        await ToSignal(GetTree().CreateTimer(0.5),SceneTreeTimer.SignalName.Timeout);
        GardenCheck(_screen.Name=="Shop" && _stock[0]!=null,"Garden shop did not open");
        _gold=100;
        var before=_gold;Buy(0);
        GardenCheck(_storage.Items.Count==1 && _gold<before,"Seed purchase failed");
        // Exercise actual successful-wave settlement, with one in-place and one overflow plant.
        var seed = new PlacedModule(GardenerPlants.Catalog[2].Seed,new(3,2));
        var overflowSeed = new PlacedModule(GardenerPlants.Catalog[1].Seed,new(4,3));
        _backpack.Add(seed); _backpack.Add(overflowSeed);
        _backpack.Add(new PlacedModule(GardenerPlants.Tonic,new(3,3)));
        RefreshLoadout();
        _phase=Phase.Preparing;StartWave();
        await ToSignal(GetTree().CreateTimer(0.5),SceneTreeTimer.SignalName.Timeout);
        SetPhysicsProcess(false);
        GardenCheck(!GardenerPlants.IsMature(seed.Module),"Plant matured during combat");
        FinishWave(true);
        await ToSignal(GetTree().CreateTimer(0.5),SceneTreeTimer.SignalName.Timeout);
        GardenCheck(GardenerPlants.IsMature(seed.Module) && _backpack.Items.Contains(seed),"Wave end did not mature in place");
        GardenCheck(GardenerPlants.IsMature(overflowSeed.Module) && _storage.Items.Contains(overflowSeed),"Wave end did not transfer overflow plant");
        GardenCheck(_gardenGrowth.Matured==2 && _gardenGrowth.Stored==1 && _summary.GetNode<Label>("GardenGrowth").Visible,"Growth settlement feedback missing");
        GardenCheck(GardenerPlants.ProgressOf(_storage.Items.First())==0,"Stored seed received wave growth");
        _phase=Phase.Preparing;StartWave();
        await ToSignal(GetTree().CreateTimer(0.5),SceneTreeTimer.SignalName.Timeout);
        foreach(var enemy in _enemies) enemy.QueueFree();_enemies.Clear();
        var attack=SpawnEnemy(EnemyKind.Armored,new(200,200));
        int hp=attack.CurrentHealth;_shield=100;
        TakeContactDamage(3);GardenRetaliate(attack,3);
        GardenCheck(_shield==97 && attack.CurrentHealth<hp,"Shield absorption suppressed retaliation");
        _time=0;
        _wave=6;
        var support=SpawnEnemy(EnemyKind.Buffer,EnemyContact(new(200,200)));
        hp=support.CurrentHealth;TickGarden(1);
        GardenCheck(support.CurrentHealth==hp-3,"Passive contact did not damage support enemy");
        for(int second=0;second<200 && support.IsAlive;second++) TickGarden(1);
        GardenCheck(!support.IsAlive,"Last support enemy cannot be cleared");
        _wave=14;
        var queen=SpawnEncounter(SpecialEnemyWaves.BossEncounter(SpecialEnemyKind.BroodQueen,_wave,_difficulty),new(100,100));
        hp=queen.CurrentHealth;
        _health=MaxHealth;
        GardenRetaliate(queen,8);
        GardenCheck(queen.CurrentHealth<hp,"Remote boss attack did not receive retaliation");
        hp=queen.CurrentHealth;_health=0;GardenRetaliate(queen,8);
        GardenCheck(queen.CurrentHealth==hp,"Retaliation continued after defeat");
        _health=MaxHealth;
        var mine=_backpack.Items.Single(i=>i.Module==GardenerPlants.Root);
        double mining=mine.MiningSeconds;TickMining(100);
        GardenCheck(mine.MiningSeconds==mining,"Cleanup farming generated ore");
        // Switching characters resets all garden gates and restores original trees.
        _gardener=false;_druid=false;_phase=Phase.Preparing;StartRun();
        GardenCheck(!_stock.Gardener && _research.Catalog==ResearchProgress.Tree && _backpack.Items.Any(i=>i.Module.IsWeapon),"Engineer reset changed");
        _druid=true;_phase=Phase.Preparing;StartRun();
        GardenCheck(!_stock.Gardener && _research.Catalog==ResearchProgress.DruidTree && _backpack.Items.Count(i=>i.Module.Animal==AnimalKind.Wolf)==2,"Druid reset changed");
        _phase=Phase.Ended;
    }
}
