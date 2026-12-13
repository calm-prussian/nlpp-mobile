using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original formal CFG with actual reward, receipt, ItemSprite and
    /// four state writers. Other actor/audio/camera/menu services and unrelated
    /// nested conversations are explicit boundaries. This is controlled event
    /// component execution, not natural activity or device UI qualification.</summary>
    public static class RelationshipRewardScriptFlowSmokeTest
    {
        private static int checks, cases;
        private static readonly string[] Girls = { "t", "k", "a" };
        private static readonly long[] Targets = { 93,289,308,309,313,314,318,319,325,401,620,966,995,996,1010,1011,1046 };
        private static readonly DateTime At = new DateTime(2026, 11, 14, 12, 34, 56, 123);
        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var raw = File.ReadAllBytes(Path.Combine(root, "tools/data/relationship_reward_formal_flow.json"));
            Need(Digest(raw) == "94261bd2d572a542b327267aae17e16c53347275616ed0f5ed7aa4fe554bf7bb", "Formal17 proof changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(raw));
            Need((string)proof["schema"] == "loveplus-relationship-reward-formal-flow-v1" && (int)proof["verified_scripts"] == 577 &&
                Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) == (string)proof["code_sha256"], "Original code/formal scope changed.");
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var content = string.IsNullOrWhiteSpace(configured) ? Path.Combine(root, "build/LovePlusContentFull/v1") : configured;
            var catalogRaw = File.ReadAllBytes(Path.Combine(content, "catalog.json"));
            Need(Digest(catalogRaw) == (string)proof["catalog_sha256"], "Original formal catalog changed.");
            var declarations = JObject.Parse(System.Text.Encoding.UTF8.GetString(catalogRaw))["packages"].SelectMany(package => package["files"]).ToDictionary(row => (string)row["path"]);
            var documents = new Dictionary<string, ScenarioIrDocument>();
            foreach (var source in proof["sources"])
            {
                var name = (string)source["script"];
                var original = Path.Combine(root, "extracted/partition0/romfs/script/bin/script", name);
                Need((bool)source["original_ir_equal"] && Digest(File.ReadAllBytes(original + ".sbin2")) == (string)source["sbin"] &&
                    Digest(File.ReadAllBytes(original + ".dbin2")) == (string)source["dbin"], "Original SBIN/DBIN changed: " + name);
                var relative = "scenarios/script/" + name + ".scenario.json.gz"; var bytes = File.ReadAllBytes(Path.Combine(content, relative));
                Need(Digest(bytes) == (string)source["ir"] && (string)declarations[relative]["sha256"] == (string)source["ir"] &&
                    bytes.Length == (int)declarations[relative]["size"], "Original verified IR changed: " + name);
                using var memory = new MemoryStream(bytes); using var gzip = new GZipStream(memory, CompressionMode.Decompress); using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + name + ".sbin2", StringComparison.Ordinal), "A non-retail source entered the formal test.");
                documents.Add(name, document);
            }
            foreach (var row in (JObject)proof["scene_data"])
                Need(Digest(File.ReadAllBytes(Path.Combine(content, row.Key))) == (string)row.Value, "Formal SceneData changed.");
            var scenes = new SceneDataPresentationCatalog();
            using (var pack = new SceneDataPackReader(File.ReadAllText(Path.Combine(content, "scene-data/scene_data_index_v1.json")), Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack")))
                foreach (var source in documents) scenes.Add(source.Value, pack.ReadScene("lp2:script:" + source.Key));
            Need(proof["sites"].Count() == 108 && proof["counts"].Count() == 17, "Original17/108 static target inventory changed.");
            foreach (var row in proof["sites"])
            {
                var obj = documents[(string)row["script"]].RequireObject((int)row["object"]);
                var op = obj.blocks.SelectMany(block => block.operations).Single(operation => operation.op == "call_native" && operation.source_offsets[0] == (int)row["offset"]);
                Need(op.function_id == (long)row["native"] && op.argument_count == row["arguments"].Count() &&
                    row["selectors"].All(selector => obj.entry_points.Any(entry => entry.selector == (int)selector)), "Original target opcode/selector inventory differs.");
            }
            var coverage = new HashSet<string>();
            var failures = new List<Exception>();
            void RunRoute(int girl, string suffix, int index, int input = 0, int selector = 0)
            {
                var route = (suffix == "p971" ? suffix : Girls[girl] + suffix) + "/" + index + " selector=" + selector + " input=" + input;
                try
                {
                    using var fixture = new Fixture(documents, scenes, proof, girl, suffix, index, input);
                    fixture.Run(selector, coverage);
                }
                catch (Exception error)
                {
                    var failure = new InvalidOperationException("Formal relationship/reward route failed: " + route, error);
                    failures.Add(failure); Debug.LogException(failure);
                }
            }
            for (var girl = 0; girl < 3; girl++)
            {
                foreach (var category in new[] { 0, 1, 2 }) RunRoute(girl, "118", 121, category);
                RunRoute(girl, "144", 25);
                foreach (var choice in new[] { 1, 4 }) RunRoute(girl, "936", 0, choice);
                foreach (var index in new[] { 13, 14, 15 }) RunRoute(girl, "030", index);
                foreach (var index in new[] { 4, 5, 6 }) RunRoute(girl, "970", index, selector: 12);
                RunRoute(girl, "144", 28);
                RunRoute(girl, "142", 209);
            }
            RunRoute(0, "p971", 25, selector: 33);
            if (failures.Count != 0)
            {
                Debug.Log("LOVEPLUS_RELATIONSHIP_REWARD_FORMAL_FLOW_FAILED passed_routes=" + cases + " failed_routes=" + failures.Count + " total_routes=43");
                throw new AggregateException("Formal relationship/reward route failures.", failures);
            }
            var natives = proof["sites"].Where(row => coverage.Contains(Site((string)row["script"], (int)row["object"], (int)row["offset"]))).Select(row => (long)row["native"]).ToHashSet();
            Need(new long[] {93,620,996,1046,319,966,1010,1011,995}.All(natives.Contains), "The actual original routes did not cover all nine real behaviors.");
            Debug.Log("LOVEPLUS_RELATIONSHIP_REWARD_FORMAL_FLOW_PASS checks=" + checks + " cases=" + cases + " executed_sites=" + coverage.Count +
                " static17/108/37-original-banks; actual-118-gift-and-player-reward/144-friend-item/936-receipt/030-choice3-reset/970sel12-p97027-28-food-evaluation-flag31/144-player-clear/142-date-history/p971sel33-three995; original-IR-SceneData-choice-timer-and-transaction=1 unrelated-terminal-services=1 natural_eligibility=0 pixels=0 device=0");
        }

        private sealed class Fixture : IDisposable, IScenarioScriptResolver, IScenarioPresentationSink
        {
            private readonly Dictionary<string, ScenarioIrDocument> documents;
            private readonly SceneDataPresentationCatalog scenes;
            private readonly ScenarioScriptCatalog scripts = new ScenarioScriptCatalog();
            private readonly Dictionary<ulong, string> names;
            private readonly string script, suffix;
            private readonly int index, girl, input;
            private readonly ScenarioGameState state = new ScenarioGameState();
            private readonly LovePlusProgressionState progression = new LovePlusProgressionState();
            private readonly LovePlusLoverItemInventory liveInventory = LovePlusLoverItemInventory.CreateNew();
            private readonly LovePlusLoverItemSession items;
            private readonly LovePlusItemSpriteProcess sprite = new LovePlusItemSpriteProcess();
            private readonly ScenarioRuntime runtime;
            private readonly List<(long Native, uint[] Arguments, uint Result)> trace = new List<(long, uint[], uint)>();
            private readonly List<string> dialogue = new List<string>(), expectedDialogue = new List<string>(), foodTrace = new List<string>();
            private readonly List<int> choices = new List<int>();
            private long elapsed;
            private int resumes, timers;
            private bool disposed;
            private string beforeSpriteInventory;

            public Fixture(Dictionary<string, ScenarioIrDocument> documents, SceneDataPresentationCatalog scenes, JObject proof, int girl, string suffix, int index, int input = 0)
            {
                this.documents = documents; this.scenes = scenes; this.girl = girl; this.suffix = suffix; this.index = index; this.input = input;
                script = suffix == "p971" ? suffix : Girls[girl] + suffix;
                names = documents.SelectMany(source => source.Value.objects.Select(obj => (obj.route.Key, Script: source.Key))).ToDictionary(row => row.Key, row => row.Script);
                foreach (var source in documents)
                foreach (var obj in source.Value.objects)
                    scripts.Add(source.Key == script && obj.index == index || source.Key == "p004" || source.Key == "p065" ||
                        suffix == "970" && source.Key == "p970" && obj.index == 0 ? obj : Terminal(obj));
                foreach (var group in proof["calls"].Where(row => (string)row["script"] == script && (int)row["object"] == index)
                    .GroupBy(row => ((ulong)(uint)row["high"] << 32) | (uint)row["low"]))
                {
                    var row = group.First(); var high = (uint)row["high"]; var low = (uint)row["low"];
                    if (scripts.TryResolve(high, low, out _)) continue;
                    var terminal = Terminal(new ScenarioObjectIr { index = (int)row["target_object"], route = new ScenarioDispatchRoute { dispatch_route_high = high, dispatch_route_low = low },
                        entry_points = group.Select(value => (int)value["selector"]).Distinct().Select(selector => new ScenarioEntryPoint { selector = selector, target = "terminal" }).ToArray() });
                    scripts.Add(terminal); names.Add(terminal.route.Key, "terminal:" + (string)row["target_script"]);
                }
                state.BindRandomStream(new ScenarioRandomStream(1010));
                LovePlusLoverSharedStock.InitializeNewPlayer(state); LovePlusLoverCouponInventory.InitializeNewPlayer(state);
                new LovePlusLoverStatisticsState(state).InitializeNewSave(); new LovePlusLoverDateParentReturn(state).InitializeNewSave();
                //Actual p970/0 selector28 publishes global22 to global0.
                //The meal-result/selected-foodset fields are controlled inputs,
                //not invented native results or a reproduced meal-selection UI.
                state.WriteGlobal(22, 1); state.WriteGlobal(46, 0); state.WriteU8Flag(67110937, (uint)input);
                foreach (var friend in Enumerable.Range(0,3).Select(value => progression.Relationship((uint)value).NativePersonality))
                { friend.first = 17; friend.second = 23; friend.previous_first = 5; friend.previous_second = 6; }
                typeof(LovePlusFriendMailCallbackState).GetMethod("RestorePersonality", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(progression.FriendMode.MailCallbacks, new object[] { (int?)3, (byte?)7 });
                if (suffix == "118") progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var commands = LovePlusNativeCommands.CreateDefault(this, sceneDataCatalog: scenes);
                runtime = new ScenarioRuntime(state, commands, new SceneDataPresentationDispatchHandler(scenes, this), this)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState(0), RejectGenericPortableCommands = true };
                runtime.BindScriptInputs(At, new LovePlusPlayerProfile("姓", "名", "せい", "めい", 3, 14));
                items = new LovePlusLoverItemSession(liveInventory); LovePlusLoverItemSession.Attach(runtime, items);
                if (suffix == "118") new LovePlusLoverGiftSession(state, progression.LoverMode, () => LovePlusLoverDateStageRules.Clock.FromDateTime(At), items.Inventory).Configure(commands);
                LovePlusRewardItemCommands.Configure(commands, runtime, new LovePlusRewardItemCommands.Inputs
                    { Inventory = items.Inventory, Clock = () => At, Validate = () => Need(!disposed, "Reward owner retired.") });
                LovePlusRelationshipStateWriteCommands.Bind(runtime, new LovePlusRelationshipStateWriteCommands.Inputs
                { Progression = progression, StatisticsState = state, Clock = () => LovePlusLoverDateStageRules.Clock.FromDateTime(At),
                    TelephonePresent = true, TelephoneRecordPresent = true, TelephoneRecordState = state, Validate = () => Need(!disposed, "Writer owner retired.") });
                sprite.Initialize(0, 0); sprite.SetBaseResourcesReady(true); sprite.SetGeometryReady(true); sprite.Tick(0);
                sprite.ResourceRequested += (_, generation) => sprite.CompleteItemResource(generation, true); //Explicit resource completion endpoint; rendering separately checked.
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                LovePlusItemSpriteCommands.Configure(commands, runtime, sprite, (category, item) =>
                {
                    var entry = LovePlusInventoryPresentationCatalog.Resolve(category,item);
                    return new LovePlusItemSpriteProcess.Request(category,item,entry.IconSelector,text.Resolve((ushort)entry.NameTable,entry.NameEntry),null);
                }, 0);
                //Unrelated graphics/audio/menu/actor services only. None of the
                //seventeen reviewed commands, receipt/status/gift business,
                //flags, RNG or waitTime is replaced.
                var keep = Targets.Concat(new long[] {5,76,77,78,79,80,82,317,351,894,913,610}).ToHashSet();
                foreach (var native in documents[script].RequireObject(index).blocks.SelectMany(block => block.operations)
                    .Where(op => op.op == "call_native").Select(op => op.function_id).Distinct().Where(native => !keep.Contains(native)))
                    commands.Register((uint)native, context => ScenarioCommandResult.Completed((uint)context.Arguments.Count), replace:true);
                commands.Register(56, _ => ScenarioCommandResult.Completed(102), replace:true); //Current shop renderer input.
                //970 selector54 uses612/740 and original p970 selector27's1083
                //after611. All these use the existing real food tables; an
                //arity placeholder for740 would falsely select failure code8.
                //Table-owner presence is an explicit component input. The meal
                //UI that produced global22/global46 is outside this test.
                LovePlusLoverFoodElementQueries.Configure(commands, () => true);
                commands.Register(90, _ => ScenarioCommandResult.Completed((uint)girl), replace:true); //p971 captured heroine input.
                commands.Register(399, _ => ScenarioCommandResult.Completed(0), replace:true);
                commands.Register(1009, _ => ScenarioCommandResult.Completed(0), replace:true); //p971's separate category3 gift-choice query, not this batch's reward selector.
                commands.CompatibilityFallbackApplied += (_,fallback) => throw new InvalidOperationException("Formal reward fallback:" + fallback.FunctionId);
                runtime.OperationExecuting += operation =>
                {
                    if (operation.op == "dispatch_id")
                    {
                        var obj = runtime.CurrentScenarioObject;
                        var line = scenes.RequirePresentationBinding(obj).RequireDialogueRecord(operation.dispatch_id);
                        expectedDialogue.Add(line.RecordId);
                    }
                };
                runtime.NativeCommandStarted += context => { if(context.Operation.function_id==995) beforeSpriteInventory=JsonConvert.SerializeObject(items.Inventory); };
                runtime.NativeCommandExecuted += (context,result) =>
                {
                    var native=context.Operation.function_id;
                    if(Targets.Contains(native)) executedSites.Add(Site(names[runtime.CurrentScenarioObject.route.Key],runtime.ObjectIndex,context.Operation.source_offsets[0]));
                    if(Targets.Contains(native) || native==913 || native==894 || native==351)
                        trace.Add((native,context.Arguments.ToArray(),result.ReturnValue));
                    if(new long[]{611,612,740,1083,620}.Contains(native)) foodTrace.Add(native+"("+string.Join(",",context.Arguments)+")="+result.ReturnValue+
                        " global0="+state.ReadGlobal(0)+" global17="+state.ReadGlobal(17)+" global22="+state.ReadGlobal(22)+" global46="+state.ReadGlobal(46));
                    if(native==995) Need(beforeSpriteInventory==JsonConvert.SerializeObject(items.Inventory),"995 acquired or changed an inventory item.");
                    if(native==1046)
                    {
                        var next=runtime.CurrentScenarioObject.blocks.SelectMany(block=>block.operations).Where(op=>op.source_offsets[0]>context.Operation.source_offsets[0]).OrderBy(op=>op.source_offsets[0]).First();
                        runtime.Debugger.AddSourceOffsetBreakpoint(next.source_offsets[0]);
                    }
                };
            }

            public void Run(int selector, HashSet<string> coverage)
            {
                scenes.ResetPresentationCursors(); var liveBefore=JsonConvert.SerializeObject(liveInventory);
                var status=runtime.Start(documents[script].RequireObject(index),selector);
                var steps=0;
                while(status==ScenarioRuntimeStatus.Suspended && steps++<600)
                {
                    var ticket=runtime.PendingTicket; Need(ticket!=null,"Formal reward wait lost its ticket.");
                    if(ticket.Kind==ScenarioTicketKind.Dialogue) {resumes++;status=runtime.Resume(ticket,0);}
                    else if(ticket.Kind==ScenarioTicketKind.Timer)
                    {
                        var target=checked(elapsed+ticket.Payload*1000000L);
                        while(elapsed<target) {elapsed=Math.Min(target,elapsed+16000000L);sprite.Tick(elapsed);} timers++;
                        status=runtime.Resume(ticket,0);
                    }
                    else if(ticket.Kind==ScenarioTicketKind.Choice)
                    {
                        var selection=suffix=="030"?3u:choices.Count==1?1u:(uint)input;
                        Need(selection>0 && selection<=ticket.Payload,"Controlled choice is outside the actual SceneData list.");status=runtime.Resume(ticket,selection);
                    }
                    else throw new InvalidOperationException("Unproved formal reward UI wait:"+ticket.Kind);
                }
                Need(suffix=="142"?status==ScenarioRuntimeStatus.DebugPaused:status==ScenarioRuntimeStatus.Completed,
                    "Original reward CFG did not reach its declared completion/boundary:"+script+"/"+index+" "+runtime.Error);
                Need(dialogue.SequenceEqual(expectedDialogue) && resumes==dialogue.Count,
                    "Original DBIN page order/resumes changed:"+script+"/"+index+" expected="+string.Join(",",expectedDialogue)+" actual="+string.Join(",",dialogue));
                Need(liveBefore==JsonConvert.SerializeObject(liveInventory),"An uncommitted original item transaction wrote the source inventory.");
                if(suffix=="118") VerifyBingo();
                else if(suffix=="144" && index==25)
                {
                    var selected=trace.Single(row=>row.Native==966).Result;
                    Need(selected<30 && trace.Any(row=>row.Native==913 && row.Arguments.TakeLast(2).SequenceEqual(new[]{selected,2u})) &&
                        new LovePlusLoverSharedStock(state,items.Inventory).IsOwned(2,(int)selected),"Actual966 result did not feed the original913 category2 receipt.");
                }
                else if(suffix=="936")
                {
                    Need(trace.Count(row=>row.Native==318)==1 && trace.Count(row=>row.Native==319)==1 && !trace.Any(row=>row.Native==325) &&
                        trace.Single(row=>row.Native==319).Arguments.SequenceEqual(new[]{(uint)input}) && items.Inventory.owned[input],"Original318/319/retail317 branch/receipt differs.");
                }
                else if(suffix=="030")
                {
                    var axes=progression.Relationship((uint)girl).NativePersonality;
                    Need(trace.Any(row=>row.Native==93 && row.Arguments.SequenceEqual(new[]{(uint)girl})) && axes.first==64 && axes.second==(girl==2?192:64) &&
                        axes.previous_first==17 && axes.previous_second==23 && choices.SequenceEqual(new[]{3}),"Original030 choice3 did not execute93 on its girl's real axes.");
                }
                else if(suffix=="970") Need(trace.Any(row=>row.Native==620 && row.Arguments.SequenceEqual(new[]{1u,31u})) &&
                    new LovePlusLoverDateParentReturn(state).TryReadFlag(31,out var flag31) && flag31,
                    "Original970 selector12 did not publish its real flag31: "+script+"/"+index+" food=["+string.Join(";",foodTrace)+"] targets=["+
                    string.Join(";",trace.Select(row=>row.Native+"("+string.Join(",",row.Arguments)+")="+row.Result))+"] final_global0="+state.ReadGlobal(0));
                else if(suffix=="144") Need(trace.Single(row=>row.Native==996).Arguments.Length==0 && progression.FriendMode.MailCallbacks.PersonalityChange==0,"Original144/28 did not clear the real Player change byte.");
                else if(suffix=="142")
                {
                    var stats=new LovePlusLoverStatisticsState(state);var map=girl==0?304:girl==1?101:3;
                    Need(trace.Single(row=>row.Native==1046).Arguments.SequenceEqual(new[]{(uint)map}) && stats.TryReadDateLocation(0,out var actual,out var clock) && actual==map &&
                        clock.year==At.Year && clock.month==At.Month && clock.day==At.Day && clock.hour==At.Hour,"Original142/209 did not record its raw map and captured Process clock.");
                }
                else Need(trace.Where(row=>row.Native==995).Select(row=>row.Arguments).Select(args=>string.Join(",",args)).SequenceEqual(new[]{"26,6","0,3","0,3"}),"Originalp971 selector33 did not execute all three exact995 operands.");
                foreach(var target in trace.Where(row=>Targets.Contains(row.Native)))
                {
                    //The matching real site was also verified during execution.
                    Need(target.Result==(target.Native==966 || target.Native==1010 || target.Native==1011?target.Result:(uint)target.Arguments.Length),"A non-query reviewed command changed arity.");
                }
                foreach(var key in executedSites)coverage.Add(key);
                if(status==ScenarioRuntimeStatus.Completed)
                {
                    items.Commit(runtime);
                    Need(JsonConvert.SerializeObject(liveInventory)==JsonConvert.SerializeObject(items.Inventory),"Full original END did not publish the exact item transaction.");
                    var restored=ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                    Need(JsonConvert.SerializeObject(restored.CaptureSnapshot())==JsonConvert.SerializeObject(state.CaptureSnapshot()),"Shared stock/telephone/stats failed snapshot roundtrip.");
                }
                cases++;
            }

            private readonly HashSet<string> executedSites=new HashSet<string>();
            private void VerifyBingo()
            {
                var gift=trace.Single(row=>row.Native==1011).Result;var player=trace.Single(row=>row.Native==1010).Result;var category=input==0?0u:input==1?1u:4u;
                var chain=trace.Where(row=>row.Native==1011 || row.Native==1010 || row.Native==913 || row.Native==351 || row.Native==894 || row.Native==995).ToArray();
                Need(chain.Select(row=>row.Native).SequenceEqual(new long[]{1011,913,351,894,1010,995,913,894}),"Original118 reward/receipt/display order changed.");
                Need(chain[1].Arguments.TakeLast(2).SequenceEqual(new[]{gift,6u}) && chain[2].Arguments.TakeLast(2).First()==gift &&
                    chain[3].Arguments.TakeLast(3).SequenceEqual(new[]{29u,gift,6u}) && chain[5].Arguments.SequenceEqual(new[]{player,category}) &&
                    chain[6].Arguments.TakeLast(2).SequenceEqual(new[]{player,category}) && chain[7].Arguments.TakeLast(3).SequenceEqual(new[]{30u,player,category}),
                    "Actual selected reward IDs did not flow through original local slots to995/913/351/894.");
                Need(items.Inventory.owned[gift] && items.Inventory.status[gift]==29 &&
                    (category==4?new LovePlusLoverCouponInventory(state).IsOwned((int)player):new LovePlusLoverSharedStock(state,items.Inventory).IsOwned((int)category,(int)player)) &&
                    sprite.Giving && !runtime.UniqueRandom.HasOwner,"Original reward receipt/status/Giving/unique-owner cleanup differs.");
                Need(timers>0 && choices.Count==0,"Original118 was replaced by a synthetic reward menu.");
            }
            public void ShowDialogue(SceneDialogueLine line) {Need(!string.IsNullOrWhiteSpace(line.Text),"Original reward SceneData page is empty.");dialogue.Add(line.RecordId);}
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> candidates) {Need(candidates.Count>0 && candidates.All(row=>!string.IsNullOrWhiteSpace(row.Text)),"Original reward choice records empty.");choices.Add(candidates.Count);}
            public bool TryResolve(uint high,uint low,out ScenarioObjectIr obj)=>scripts.TryResolve(high,low,out obj);
            public void PlayVoice(uint value){} public void PlayMotion(uint value,bool queued){} public void SetFace(uint value,bool queued){} public void SetBackground(uint value){}
            public void Dispose(){disposed=true;sprite.Dispose();if(runtime.Status==ScenarioRuntimeStatus.DebugPaused||runtime.Status==ScenarioRuntimeStatus.Suspended)runtime.ReportExternalFailure(new OperationCanceledException("Original bounded prefix completed."));}
        }
        private static ScenarioObjectIr Terminal(ScenarioObjectIr source)=>new ScenarioObjectIr{index=source.index,route=source.route,
            entry_points=source.entry_points.Select(entry=>new ScenarioEntryPoint{selector=entry.selector,target="terminal"}).ToArray(),
            blocks=new[]{new ScenarioBasicBlock{label="terminal",operations=Array.Empty<ScenarioOperation>(),state_out=new ScenarioBlockState{accumulator=Constant(0),condition_flag=Constant(0)},terminator=new ScenarioTerminator{op="return",value=Constant(0)}}}};
        private static ScenarioExpression Constant(uint value)=>new ScenarioExpression{kind="constant",value=value};
        private static string Site(string script,int index,int offset)=>script+":"+index+":"+offset;
        private static string Digest(byte[] bytes){using var sha=SHA256.Create();return string.Concat(sha.ComputeHash(bytes).Select(value=>value.ToString("x2")));}
        private static void Need(bool value,string message){checks++;if(!value)throw new InvalidOperationException(message);}
    }
}
