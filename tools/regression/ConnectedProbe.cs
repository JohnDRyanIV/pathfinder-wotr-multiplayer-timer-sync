using System;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Threading;
using System.Collections;
using HarmonyLib;
using Kingmaker;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs;
using WotR.Testing.Offline;
using Xunit;

namespace WotR.Testing.BattleTests
{
 [Collection("battles")]
 public sealed class ConnectedProbe
 {
    readonly BattleGame fixture;
    public ConnectedProbe(BattleGame game) => fixture=game;
    static string Env(string name) => Environment.GetEnvironmentVariable("PAIR_"+name);
    static bool Host => Env("ROLE")=="Host";
    static string PathFor(string role) => Path.Combine(Env("OUT"),role+".trace");
    static void Log(string text) => File.AppendAllText(PathFor(Env("ROLE")),text+"\n");
    static readonly Assembly Mod=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="WOTRMultiplayer");
    static Type T(string name) => Mod.GetType("WOTRMultiplayer."+name,true);
    static object Get(object o,string name) => o==null ? null : AccessTools.Property(o.GetType(),name).GetValue(o);
    static void Set(object o,string name,object value) => AccessTools.Property(o.GetType(),name).SetValue(o,value);
    static object Call(object o,string name,params object[] args) => AccessTools.Method(o.GetType(),name).Invoke(o,args);
    static void Wait(Func<bool> ready,string phase)
    {
        if(!SpinWait.SpinUntil(ready,TimeSpan.FromSeconds(35))) throw new TimeoutException(phase);
    }
    static Buff tracked;
    static TimeSpan lastExit;
    static void AlignTail(BattleEnvironment world)
    {
        var end = lastExit + TimeSpan.FromMilliseconds(990);
        var before = Game.Instance.TimeController.GameTime;
        Assert.True(lastExit > TimeSpan.Zero && before >= lastExit && before <= end);
        File.AppendAllText(Path.Combine(Env("OUT"), Env("ROLE")+".combat"),
            $"unaligned-tail {(before-lastExit).Ticks} left={tracked.TimeLeft.Ticks}"+Environment.NewLine);
        for (int i = 0; i < 30 && Game.Instance.TimeController.GameTime < end; i++)
            world.Battle.Run(TimeSpan.FromMilliseconds(1));
        Assert.Equal(end, Game.Instance.TimeController.GameTime);
        Assert.False(Game.Instance.Player.IsInCombat);
    }
    static long adjustments;
    static int corrections;
    static void BeforeSync(Buff buff, out long __state) => __state = buff.EndTime.Ticks;
    static void AfterSync(Buff buff, object networkBuff, long __state)
    {
        if (!ReferenceEquals(buff, tracked)) return;
        var expected = (TimeSpan)Get(networkBuff, "TimeLeft");
        File.AppendAllText(Path.Combine(Env("OUT"), Env("ROLE")+".prebuff"),
            $"sync {__state} {buff.EndTime.Ticks} {expected.Ticks} {buff.TimeLeft.Ticks}"+Environment.NewLine);
        adjustments += buff.EndTime.Ticks - __state;
        corrections++;
        Assert.Equal(expected, buff.TimeLeft);
    }

    static Action Prebuff(BattleEnvironment world)
    {
        var unit = world.Battle.Unit("c");
        Assert.False(unit.IsInCombat);
        var blueprint = OfflineGame.Blueprint<BlueprintBuff>("0e5ec4d781678234f83118df41fd27c3");
        var duration = TimeSpan.FromMinutes(30);
        RuleScope.Run("paired prebuff", () => unit.AddBuff(blueprint, unit, duration));
        var buff = Assert.Single(unit.Buffs.Enumerable, b => b.Blueprint == blueprint);
        tracked = buff;
        adjustments = 0;
        corrections = 0;
        var id = buff.UniqueId;
        var context = buff.Context;
        var deadline = buff.EndTime;
        void Record(string phase) => File.AppendAllText(Path.Combine(Env("OUT"), Env("ROLE")+".prebuff"),
            $"{phase} {buff.UniqueId} {Game.Instance.TimeController.GameTime.Ticks} {buff.EndTime.Ticks} {buff.TimeLeft.Ticks}"+Environment.NewLine);
        Record("before");
        return () =>
        {
            Record("after");
            Assert.Same(buff, Assert.Single(unit.Buffs.Enumerable, b => b.Blueprint == blueprint));
            Assert.Same(context, buff.Context);
            Assert.Same(unit, buff.Context.MaybeCaster);
            Assert.Equal(id, buff.UniqueId);
            if (Host) Assert.Equal(deadline, buff.EndTime);
            else Assert.True(corrections > 0);
            Assert.Equal(deadline.Ticks + adjustments, buff.EndTime.Ticks);
            tracked = null;
            Assert.True(buff.TimeLeft > TimeSpan.Zero && buff.TimeLeft < duration);
        };
    }

    static void Settings(object __result)
    {
        Set(__result,"Host","127.0.0.1");
        Set(__result,"UseIPv6",false);
        Set(__result,"PlayerName",Env("ROLE"));
        int port=int.Parse(Env("PORT"));
        Set(__result,"HostPortRangeStart",port);
        Set(__result,"HostPortRangeEnd",port+1);
    }
    static bool Characters(object __0,ref object __result)
    {
        var players=(IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(T("Entities.NetworkCharacter")));
        foreach(Kingmaker.EntitySystem.Entities.UnitEntityData unit in (IEnumerable)__0)
        {
            var entry=Activator.CreateInstance(T("Entities.NetworkCharacter"));
            Set(entry,"Name",unit.CharacterName);
            Set(entry,"UnitId",unit.UniqueId);
            Set(entry,"CustomPortraitId",unit.Portrait.CustomId);
            Set(entry,"Index",players.Count);
            Set(entry,"Portrait","offline");
            players.Add(entry);
        }
        __result=players;
        return false;
    }
    static bool SkipModal() => false;

    [ThreadStatic] static bool scheduling;
    static void BeginSchedule() => scheduling = true;
    static void EndSchedule() => scheduling = false;
    static void DelayExit(ref Action __0)
    {
        if (!scheduling) return;
        Action run = __0;
        __0 = () =>
        {
            int ms = int.Parse(Env("EXIT_STALL"));
            File.AppendAllText(Path.Combine(Env("OUT"), "Client.combat"), $"exit-stall {ms}"+Environment.NewLine);
            Thread.Sleep(ms);
            run();
        };
    }

    static void ObserveExit(object __instance)
    {
        lock (Get(__instance, "ActionLock"))
        {
            var combat = Get(Get(__instance, "Game"), "Combat");
            if (combat == null) return;
            var events = Get(combat, "Events");
            var pending = (IList)AccessTools.Field(events.GetType(), "_pending").GetValue(events);
            string path = Path.Combine(Env("OUT"), Env("ROLE") + ".combat");
            File.AppendAllText(path, "combat-exit pending=" + pending.Count + " stage=" + Get(Get(combat, "Turn"), "Stage") + "\n");
            lastExit = Game.Instance.TimeController.GameTime;
            if (tracked != null)
                File.AppendAllText(path, $"buff-exit {Get(combat, "Seed")} {tracked.UniqueId} {Game.Instance.TimeController.GameTime.Ticks} {tracked.EndTime.Ticks} {tracked.TimeLeft.Ticks}"+Environment.NewLine);
            foreach (var entry in pending)
            {
                var item = AccessTools.Field(entry.GetType(), "Item1").GetValue(entry);
                var targets = (IEnumerable)Get(item, "Targets");
                File.AppendAllText(path, $"pending {Get(item, "Sequence")} source={Get(item, "SourceId")} targets=" +
                    (targets == null ? "-" : string.Join(",", targets.Cast<string>())) + "\n");
            }
        }
    }

    static string AllocateView(Kingmaker.View.MapObjects.AreaEffectView view,
        Kingmaker.UnitLogic.Abilities.Blueprints.BlueprintAbilityAreaEffect blueprint)
    {
        // The detached view has no Unity name. Give Acture a fixture-local
        // name derived from its blueprint, without assuming a live asset name.
        var names = typeof(BattleEnvironment).Assembly.GetType("WotR.Testing.Offline.AssetNames", true);
        AccessTools.Method(names, "Record").Invoke(null, new object[] { view, "fixture-" + blueprint.AssetGuid });
        var allocator = AccessTools.Method(T("HarmonyPatches.RandomIdGeneration.EntitiesIdsPatches"), "GetNewAreaEffectUniqueId");
        return (string)allocator.Invoke(null, new object[] { view });
    }

    // Acture substitutes BattleAreaEffects.Spawn for the native view factory.
    // Use the mod's own area ID allocator on the view at that alternate call site.
    static System.Collections.Generic.IEnumerable<CodeInstruction> AreaIds(
        System.Collections.Generic.IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var allocator = AccessTools.Method(typeof(ConnectedProbe), nameof(AllocateView));
        var old = AccessTools.Method(typeof(Player), nameof(Player.GetNewUniqueId));
        int i = Enumerable.Range(0, code.Count).Single(j => code[j].Calls(old));
        if (i < 2 || !code[i-1].Calls(AccessTools.PropertyGetter(typeof(Game), "Player")) ||
            !code[i-2].Calls(AccessTools.PropertyGetter(typeof(Game), "Instance")) ||
            code[i+1].opcode != System.Reflection.Emit.OpCodes.Stfld ||
            !(code[i+1].operand is FieldInfo field) || field.Name != "UniqueId" || field.DeclaringType.Name != "EntityViewBase")
            throw new InvalidOperationException("Offline area view factory changed");
        code[i-2].opcode = System.Reflection.Emit.OpCodes.Dup;
        code[i-2].operand = null;
        code[i-1].opcode = System.Reflection.Emit.OpCodes.Ldarg_1;
        code[i-1].operand = null;
        code[i].opcode = System.Reflection.Emit.OpCodes.Call;
        code[i].operand = allocator;
        return code;
    }
    static void Replay(object game)
    {
        // Captured inputs only, after the connected area protocol has completed.
        var area=Get(game,"CurrentArea");
        var session=Get(game,"SessionSeed");
        var save=Get(game,"LoadedSaveSeed");
        var seed=Get(area,"Seed");
        var previous=Get(game,"Combat");
        try
        {
            Set(game,"SessionSeed",-959525619);
            Set(game,"LoadedSaveSeed",-1060436779);
            Set(area,"Seed",-1622873857);
            var combat=Activator.CreateInstance(T("Entities.Combat.NetworkCombat"));
            var turn=Activator.CreateInstance(T("Entities.Combat.NetworkCombatTurn"));
            Set(turn,"Seed",Host?1941462157:-1509790946);
            Set(combat,"Seed",879889828);
            Set(combat,"Turn",turn);
            Set(game,"Combat",combat);
            var roll=Activator.CreateInstance(T("Entities.Rolls.SavingThrowRoll"),"UN_-1513681920_1","RuleSavingThrow",
                Enum.Parse(T("Entities.Rolls.NetworkDiceRollType"),"Hit"),0);
            Set(roll,"StatType","SaveReflex");
            Set(roll,"ReasonAbilityName","SpikedPit");
            Set(roll,"ReasonCasterId","3080312c-f217-4340-8c4c-4c4a8da45f98");
            Set(roll,"DifficultyClass",23);
            var dice=new Kingmaker.RuleSystem.DiceFormula(1,Kingmaker.RuleSystem.DiceType.D20);
            var rolls=T("Main").GetProperty("Rolls").GetValue(null);
            var method=AccessTools.Method(rolls.GetType(),"RollDice");
            var context=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Kingmaker.UnitLogic.Abilities.AbilityExecutionContext));
            var scope=Mod.GetType("WOTRMultiplayer.Services.Random.EffectRollScope");
            Assert.Equal(Env("BUILD")=="current",scope!=null);
            using(scope==null || Env("FAULT")=="scope" ? null : (IDisposable)Activator.CreateInstance(scope,
                BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{context,"AE_1701132073_1","entry",null},null))
            {
                Log("rng "+method.Invoke(rolls,method.GetParameters().Length==2?new object[]{roll,dice}:new object[]{roll,dice,context}));
            }
        }
        finally
        {
            Set(game,"Combat",previous);
            Set(game,"SessionSeed",session);
            Set(game,"LoadedSaveSeed",save);
            Set(area,"Seed",seed);
        }
    }
    // Opt-in reproducible host entropy. No override of client seeds or rule results.
    static System.Random seedSource;
    static bool Seed(ref int __result)
    {
        lock(seedSource) __result=seedSource.Next(int.MinValue,int.MaxValue);
        return false;
    }

    [Fact]
    public void Run()
    {
        fixture.RequireGame();
        var combatRun=Env("COMBAT")=="1";
        var scenario=new BattleScenario("paired") { TurnBased=true, MainCharacter="mage", Area=Guids.KenabresBurning,
            ControlledSides={"party"}, StartTime=TimeSpan.FromHours(12)+TimeSpan.FromMilliseconds(Host?0:int.Parse(Env("OFFSET"))) };
        if(!combatRun) scenario.ControlledSides.Add("enemies");
        scenario.Unit("mage","party",Guids.Fighter).WithAbility("093ed1d67a539ad4c939d9d05cfe192c").At(47.2f,40,-65.2f);
        scenario.Unit("a","enemies",Guids.Cultist).At(52,40,-68);
        scenario.Unit("b","enemies",Guids.Cultist).At(52.5f,40,-69);
        scenario.Unit("c","enemies",Guids.Cultist).At(62,40,-75);
        using var world=BattleEnvironment.Start(scenario,seed:int.Parse(Env("SEED")??"3"),new BattleEnvironmentOptions{MaxSteps=90,
            DecisionInterval=TimeSpan.FromSeconds(int.Parse(Env("INTERVAL")))});
        var provider=(IServiceProvider)T("Main").GetProperty("ServiceProvider").GetValue(null);
        var actors=provider.GetService(T("Abstractions.IMultiplayerActorAccessor"));
        var actor=Get(actors,Env("ROLE"));
        var patch=new Harmony("dev.paired");
        if (combatRun && !Host && int.Parse(Env("EXIT_STALL")) > 0)
        {
            patch.Patch(AccessTools.Method(T("Services.MultiplayerClient"), "ScheduleExitRounds"),
                prefix:new HarmonyMethod(typeof(ConnectedProbe), nameof(BeginSchedule)),
                postfix:new HarmonyMethod(typeof(ConnectedProbe), nameof(EndSchedule)));
            patch.Patch(AccessTools.Method(T("Services.GameInteraction.CombatInteractionService"), "PostTurnCheck"),
                prefix:new HarmonyMethod(typeof(ConnectedProbe), nameof(DelayExit)));
        }
        if (combatRun && Env("TIMELINE") == "1")
        {
            CombatTimeline.Install(patch, world);
            WorldClockTrace.Install(patch, Mod, world);
        }
        // The offline player has no UI.Common sound emitter. Only suppress
        // this presentation-only overload, never rule or settlement errors.
        if (combatRun)
            patch.Patch(AccessTools.Method(typeof(Kingmaker.UI.UISoundController), "Play",
                new[] { typeof(Kingmaker.UI.UISoundType) }), prefix:new HarmonyMethod(typeof(ConnectedProbe),"SkipModal"));
        if (combatRun)
            patch.Patch(AccessTools.Method(T("Services.MultiplayerActorBase"), "CombatEnded"),
                prefix:new HarmonyMethod(typeof(ConnectedProbe), nameof(ObserveExit)));
        if (combatRun && Env("PREBUFF") == "1")
            patch.Patch(AccessTools.Method(T("Services.GameInteraction.BuffInteractionService"), "UpdateExistingUnitBuff"),
                prefix:new HarmonyMethod(typeof(ConnectedProbe), nameof(BeforeSync)),
                postfix:new HarmonyMethod(typeof(ConnectedProbe), nameof(AfterSync)));
        if (combatRun && Env("DIRECT_CAST") == "1")
            patch.Patch(AccessTools.Method(typeof(BattleEnvironment).Assembly.GetType("WotR.Testing.Offline.BattleAreaEffects", true), "Spawn"),
                transpiler:new HarmonyMethod(typeof(ConnectedProbe), nameof(AreaIds)));
        if (combatRun && Host && Env("DIRECT_CAST") == "1")
            patch.Patch(AccessTools.Method(typeof(BattleEnvironment), "IssueAbility"),
                prefix:new HarmonyMethod(typeof(OfflineCombat), nameof(OfflineCombat.CastSirocco)));
        patch.Patch(AccessTools.Method(T("Services.Settings.MultiplayerSettingsProvider"),"GetSettings"),
            postfix:new HarmonyMethod(typeof(ConnectedProbe),"Settings"));
        patch.Patch(AccessTools.Method(T("Services.GameInteraction.GameInteractionService"),"ToNetworkCharacters"),prefix:new HarmonyMethod(typeof(ConnectedProbe),"Characters"));
        patch.Patch(AccessTools.Method(T("Services.GameInteraction.GlobalMapInteractionService"),"EnableInteractions"),prefix:new HarmonyMethod(typeof(ConnectedProbe),"SkipModal"));
        try
        {
            using(var sha=System.Security.Cryptography.SHA256.Create())
                foreach(var name in new[]{"WOTRMultiplayer","WOTRMultiplayer.Networking"})
                {
                    var loaded=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name==name);
                    var hash=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(loaded.Location))).Replace("-","");
                    Assert.Equal(Env(name),hash);
                }
            if(combatRun && Host && int.TryParse(Env("SEED"),out int seed))
            {
                seedSource=new System.Random(seed);
                patch.Patch(AccessTools.DeclaredMethod(T("Services.MultiplayerActorBase"),"CreateRandomSeed"),
                    prefix:new HarmonyMethod(typeof(ConnectedProbe),"Seed"));
            }
            Log("assembly "+Mod.ManifestModule.ModuleVersionId);
            Log("pid "+System.Diagnostics.Process.GetCurrentProcess().Id);
            if(Host)
            {
                var start=Activator.CreateInstance(T("Entities.NetworkGameStartUp"));
                Set(start,"Title","paired");
                Call(actor,"Create","audit",null,null,start);
                Wait(()=>Get(Get(actor,"Game"),"Connectivity")!=null,"listen");
                Log("listen "+Get(Get(Get(actor,"Game"),"Connectivity"),"Endpoint"));
            }
            else
            {
                Wait(()=>File.Exists(Path.Combine(Env("OUT"),"ready")),"host");
                AccessTools.Method(actor.GetType(),"Connect",new[]{typeof(string),typeof(int)}).Invoke(actor,new object[]{"127.0.0.1",int.Parse(Env("CONNECT"))});
            }
            Wait(()=> {
                lock(Get(actor,"ActionLock"))
                {
                    var lobby=Get(actor,"Game");
                    // The host sends players, characters, then advanced controls in TCP order.
                    if(lobby==null || (int)Get(Get(lobby,"FeatureControllers"),"Count")==0) return false;
                    var list=(IList)Get(lobby,"Players");
                    return list!=null && list.Count==2 && (string)Get(list[0],"Name")=="Host"
                        && (string)Get(list[1],"Name")=="Client";
                }
            },"lobby");
            Assert.Same(actor,Get(actors,"Current"));
            var game=Get(actor,"Game");
            Log("session "+Get(game,"SessionSeed")+" "+Get(game,"LocalPlayerId"));
            Log("clock "+Game.Instance.TimeController.GameTime.Ticks);
            // This scenario starts from an existing world, without a save transfer.
            lock(Get(actor,"ActionLock"))
            foreach(var player in (IList)Get(game,"Players"))
                Set(player,"LobbySyncStatus",Enum.Parse(Get(player,"LobbySyncStatus").GetType(),"Succeed"));
            Call(actor,"OnAreaLoadingComplete");
            if(combatRun) OfflineCombat.EnterPause();
            Log("stage "+Get(game,"Stage"));
            Call(actor,"OnAreaLoaded");
            Wait(()=>{
                lock(Get(actor,"ActionLock"))
                    return Get(game,"ForcedPause")==null && Convert.ToInt64(Get(game,"AreaInstance"))!=0;
            },"area");
            Log("area "+Get(game,"AreaInstance")+" "+Get(actor,"AreaSeed"));
            for(int cycle=1;cycle<=3;cycle++)
            {
                object run=new object();
                // A wrong client stream must never consume a real host completion.
                if(!Host && cycle==2 && Env("FAULT")=="timer")
                {
                    Assert.False((bool)Call(actor,"TickEnvironmentalDelay","wrong",run,false,0d,true));
                    Assert.False((bool)Call(actor,"TickEnvironmentalDelay","wrong",run,false,0d,false));
                    Assert.True((bool)Call(actor,"TickEnvironmentalDelay","wrong",run,true,5d,false));
                    Log("fallback 2");
                    run=new object();
                }
                bool Tick(bool start) => (bool)Call(actor,"TickEnvironmentalDelay","fixture",run,Host,0d,start);
                Assert.False(Tick(true));
                Wait(()=>Tick(false),"timer");
                Assert.True(Tick(false));
                Thread.Sleep(int.Parse(Env("INTERVAL"))*10);
                Log("timer "+cycle);
            }
            if (Env("STEP") != null)
            {
                string Membership()
                {
                    lock (Get(actor,"ActionLock"))
                    {
                        Assert.Same(game, Get(actor,"Game"));
                        var synced = ((IList)Call(actor,"GetSyncedPlayers")).Cast<object>().Select(p => (long)Get(p,"Id")).OrderBy(x=>x).ToArray();
                        Assert.Equal(2, synced.Length);
                        return Get(game,"SessionSeed") + "/" + Get(game,"AreaInstance") + "/" + string.Join(",", synced);
                    }
                }
                var hazard = new object();
                bool Hazard(bool start) => (bool)Call(actor, "TickEnvironmentalDelay", "tick-hazard", hazard, Host, 0d, start);
                TickProbe.Run(world.Battle, Membership, Hazard);
            }
            var checkBuff = combatRun && Env("PREBUFF") == "1" ? Prebuff(world) : null;
            if(combatRun) OfflineCombat.Run(world,actor,game);
            if (combatRun && Env("ALIGN_TAIL") == "1") AlignTail(world);
            checkBuff?.Invoke();
            var obs=world.Observe();
            Log("ready "+string.Join(",",obs.Ready));
            foreach(var u in obs.Units.OrderBy(u=>u.Id,StringComparer.Ordinal))
                Log("unit "+u.Id+" "+u.HitPoints+" "+string.Join(",",u.Buffs.Select(b=>b.Guid+"="+b.Rank).OrderBy(x=>x,StringComparer.Ordinal)));
            lock(Get(actor,"ActionLock")) Replay(game);
            Log("done");
            Wait(()=>File.Exists(Path.Combine(Env("OUT"),"release")),"release");
        }
        catch(Exception e){ Log(e.ToString()); throw; }
        finally
        {
            // Avoid delivering a host-disconnected modal into the headless
            // client dispatcher during simultaneous successful teardown.
            var retired = Path.Combine(Env("OUT"), "client-retired");
            if (Env("ROLE") == "Host" &&
                File.Exists(Path.Combine(Env("OUT"), "release")))
                SpinWait.SpinUntil(() => File.Exists(retired), 2500);
            Call(actor,"Reset");
            if (Env("ROLE") == "Client") File.WriteAllText(retired, "done");
            patch.UnpatchAll(patch.Id);
        }
    }
 }
}
