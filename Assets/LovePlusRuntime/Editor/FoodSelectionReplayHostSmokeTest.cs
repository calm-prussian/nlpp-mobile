using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodSelectionReplayHostSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(LoverEventReplaySmokeTest.RunFoodSelectionHosts());
    }

    public static partial class LoverEventReplaySmokeTest
    {
        public static string RunFoodSelectionHosts()
        {
            foodHostChecks = 0;
            var contexts = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                foreach (var prefetch in new byte[] { 0, 1 }) { SelectionOrdinary(girl, prefetch); contexts++; }
                SelectionDateReplay(girl); contexts++;
            }
            var catalog = LovePlusEventGalleryCatalog.FromJson(File.ReadAllText("unity-assets/content/LovePlusDemo/Runtime/EventGallery/catalog.json"));
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            for (var girl = 0; girl < 3; girl++)
            foreach (var category in new[] { "memory", "minidrama" })
            {
                SelectionGallery(catalog.AllEntries.First(e => e.Girl == girl && e.category == category &&
                    e.Index == (category == "memory" ? 76 : 1)), text); contexts++;
            }
            return "LOVEPLUS_FOOD_SELECTION_REPLAY_HOST_PASS contexts=" + contexts + " checks=" + foodHostChecks +
                " ordinary14/prefetch0-1/actual-query-before-archive/Date-no-reader/Memory-Mini-private-replay2/" +
                "original-tables-and-RNG/shared-stream/unknown-FoodDraw-explicit/all18-retired; controlledBodies=1 naturalRoutes=0 UI=0 device=0";
        }

        private static FoodHostCase[] SelectionCases(int girl, int month)
        {
            var element = FoodHostProof("lover_food_element_native");
            var menus = FoodHostProof("food_menu_opcode_native");
            var choice = FoodHostProof("lover_food_choice_native");
            uint Menu(int native, params uint[] args) => (uint)menus["rows"].First(r =>
                (int)r["native"] == native && (int)r["raw_month"] == month &&
                r["args"].Values<uint>().SequenceEqual(args))["result"];
            uint Empty(int native) => (uint)choice["empty_commands"].First(r => (int)r["native"] == native &&
                (int)r["arity"] == 1 && !(bool)r["process_present"])["result"];
            return new[]
            {
                new FoodHostCase { Native=603, Arguments=new uint[]{26}, Expected=1 },
                new FoodHostCase { Native=604, Arguments=new uint[]{26}, Expected=1 },
                new FoodHostCase { Native=605, Arguments=new uint[]{316}, Expected=Empty(605) },
                new FoodHostCase { Native=606, Arguments=new uint[]{316}, Expected=Empty(606) },
                new FoodHostCase { Native=611, Arguments=new uint[]{0,1}, Expected=(uint)element["sets"][1][0] },
                new FoodHostCase { Native=612, Arguments=new uint[]{58}, Expected=(uint)element["elements"][58][0] },
                new FoodHostCase { Native=613, Arguments=new uint[]{58}, Expected=(uint)element["elements"][58][1] },
                new FoodHostCase { Native=740, Arguments=new uint[]{3}, Expected=(uint)element["elements"][3][3] },
                new FoodHostCase { Native=941, Arguments=new uint[]{20,1}, Expected=(uint)element["memberships"][1][20] },
                new FoodHostCase { Native=1083, Arguments=new uint[]{58,(uint)girl}, Expected=(uint)element["preferences"][58][girl] },
                new FoodHostCase { Native=1084, Arguments=new uint[]{0}, Expected=(uint)element["recipes"][0] },
                new FoodHostCase { Native=1179, Arguments=new uint[]{0}, Expected=(uint)element["portions"][0] },
                new FoodHostCase { Native=701, Arguments=new uint[]{26}, Expected=Menu(701,26) },
                new FoodHostCase { Native=702, Arguments=new uint[]{2,26}, Expected=Menu(702,2,26) }
            };
        }

        private static void SelectionOrdinary(int girl, byte prefetch)
        {
            var cases = SelectionCases(girl, 10);
            var recorded = cases.Where(c => LovePlusLoverEventArchiveQueries.Records((uint)c.Native)).Select(c => c.Native).ToArray();
            var archive = FoodHostArchive(prefetch, out var root, recorded);
            var original = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, archive, root, prefetch))
            {
                var commands = Commands(); var observed = new List<uint>(); var expected = new List<uint>();
                commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { }, globalInputs: new LovePlusScriptGlobalInputs());
                var calls = new List<ScenarioOperation>(); var offset = 0;
                foreach (var row in cases)
                    FoodHostEmit(calls, expected, ref offset, row.Native, row.Arguments,
                        prefetch == 0 && LovePlusLoverEventArchiveQueries.Records((uint)row.Native)
                            ? FoodHostArchived(row.Native) : row.Expected);
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                FoodHostNeed(vm.Start(Object(RootToken, calls.ToArray(), Result(offset-2))) == ScenarioRuntimeStatus.Completed &&
                    observed.SequenceEqual(expected), "Ordinary Food selection returned generic values or consumed the wrong archive word: " + vm.Error);
                FoodHostNeed(before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                    "Replay1 selection/table queries changed private flags, inventory or RNG.");
                var remaining = prefetch == 0 ? new ushort[] {0x5a5a} : recorded.SelectMany(n =>
                    new[] { unchecked((ushort)FoodHostArchived(n)), (ushort)0xd00d }).Concat(new ushort[]{0x5a5a}).ToArray();
                FoodHostNeed(FoodHostRemaining(fixture.Reader).SequenceEqual(remaining), "Ordinary Food query cursor differs.");
                FoodHostNoWait(vm); fixture.Session.Complete(vm);
                foreach (var row in cases) FoodHostRetired(vm, Call(row.Native,0,row.Arguments), "Late ordinary Food command escaped: " + row.Native);
                foreach (var native in new[] {570,571,660,661}) FoodHostRetired(vm,Call(native,0,0),"Late ordinary Food owner escaped: "+native);
            }
            FoodHostNeed(original == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Selection replay changed the source archive.");
        }

        private static void SelectionDateReplay(int girl)
        {
            var proof = FoodHostProof("lover_date_archive_replay_native");
            var row = proof["rows"].First(r => (int)r["girl"] == girl && (int)r["count"] == 1);
            var archive = LoverArchiveReplayDataSmokeTest.CreateArchive(row);
            var original = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            var state = new ScenarioGameState(); var progression = new LovePlusProgressionState();
            var stream = new ScenarioRandomStream(1); state.BindRandomStream(stream);
            var abilities = row["raw_abilities"].Values<short>().ToArray();
            for (var axis=0;axis<4;axis++) new LovePlusPlayerAbilityState(state).Set(axis,abilities[axis]);
            progression.LoverMode.CompleteConfession(girl,progression.Relationship((uint)girl),progression.Calendar.OriginalDate);
            var liveBefore = Fingerprint(state,progression,true);
            uint[] retainedRandom = null;
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                FoodHostNeed(reader.Select(0,0),"Date selection archive is unavailable.");
                var data = LovePlusLoverDateArchiveReplayData.Decode(archive,reader,new LovePlusLoverDateArchiveReplayData.Context(girl,
                    DateTime.Parse((string)row["seed_clock"]),abilities,new LovePlusPlayerProfile("姓","名","せい","めい",1,1)));
                using (var session = new LovePlusLoverDateReplaySession(state,progression,data,
                    LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")),1,2,stream))
                {
                    var commands=Commands(); var vm=new ScenarioRuntime(session.State,commands){RejectGenericPortableCommands=true};
                    var globals=new LovePlusScriptGlobalInputs();
                    using (globals.ObserveDateCreated(session,()=>session.Date.Hunger))
                    {
                        session.BindStage(commands,vm,(_,__)=>{},_=>{},globalInputs:globals);
                        FoodHostNeed(!GiftHasArchiveReader(session.CurrentStage.Process),"Date selection invented an ordinary query reader.");
                        var cases=SelectionCases(girl,vm.ScriptInputClock.Value.Month);
                        var before=Fingerprint(session.State,session.Progression);
                        foreach(var query in cases.Where(c=>!SelectionNeedsDraw(c.Native)))
                            FoodHostNeed(FoodHostQuery(vm,query.Native,query.Arguments)==query.Expected,"Date selection original body differs: "+query.Native);
                        foreach(var query in cases.Where(c=>SelectionNeedsDraw(c.Native))) SelectionUnknown(vm,query.Native,query.Arguments);
                        foreach(var native in new[]{570,571,661}) SelectionUnknown(vm,native,native==570?Array.Empty<uint>():new uint[]{0});
                        FoodHostNeed(before==Fingerprint(session.State,session.Progression),"Date Food queries changed private flags/RNG or invented UI completion.");
                        session.Progression.LoverMode.ApplyClockFeeling(0);
                        session.State.ReseedRandom(1);
                        var obento = FoodHostProof("obento660-native")["rows"].First(r =>
                            (bool)r["inputs"]["date_present"] && (int)r["inputs"]["feeling"] == 0 &&
                            (int)r["inputs"]["food_group"] == 0 && (int)r["replay"] == 1 && (bool)r["process"]);
                        FoodHostNeed(FoodHostQuery(vm,660)==(uint)obento["result"] &&
                            session.State.CaptureRandomState().SequenceEqual(obento["random_after"].Values<uint>()) &&
                            state.CaptureRandomState().SequenceEqual(session.State.CaptureRandomState()) && session.UsesSharedProcessRandom,
                            "Date replay660 detached from actual global RNG or used an ordinary archive override.");
                        retainedRandom = state.CaptureRandomState();
                        //The previous deliberate fault is a controlled command boundary; finish with an actual VM END.
                        FoodHostQuery(vm,605,316); session.CompleteStage(vm);
                        foreach(var query in cases) FoodHostRetired(vm,Call(query.Native,0,query.Arguments),"Retired Date Food escaped: "+query.Native);
                        foreach(var native in new[]{570,571,660,661}) FoodHostRetired(vm,Call(native,0,0),"Retired Date Food escaped: "+native);
                    }
                }
            }
            FoodHostNeed(original==JsonConvert.SerializeObject(archive.CaptureSnapshot())&&liveBefore==Fingerprint(state,progression,true)&&
                retainedRandom!=null&&state.CaptureRandomState().SequenceEqual(retainedRandom),
                "Date selection changed source save/archive or rolled back the actual global RNG on exit.");
        }

        private static bool SelectionNeedsDraw(int native)=>native is 611 or 612 or 613 or 740;
        private static void SelectionUnknown(ScenarioRuntime vm,int native,params uint[] args)
        {
            var before=JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
            FoodHostNeed(vm.Start(Object(RootToken,new[]{Call(native,0,args)},Result(0)))==ScenarioRuntimeStatus.Faulted&&
                vm.Error is NotSupportedException,"An unobserved global FoodDraw was guessed absent/ready: "+native);
            FoodHostNeed(before==JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot())&&vm.PendingTicket==null,
                "Unsupported FoodDraw changed flags/RNG or fabricated a UI result: "+native);
        }

        private static void SelectionGallery(LovePlusEventGalleryEntry entry,LovePlusFriendMailTextCatalog text)
        {
            var stream=new ScenarioRandomStream(99); var live=new ScenarioGameState(); live.BindRandomStream(stream);
            var liveFlags=SelectionWithoutRandom(live);
            using(var gallery=new LovePlusEventGalleryPlaybackContext(entry,new DateTime(2026,10,25,18,23,45),null,text,stream))
            {
                var commands=Commands();var vm=new ScenarioRuntime(gallery.State,commands){RejectGenericPortableCommands=true};
                gallery.BindRuntime(vm,commands,new LovePlusScriptGlobalInputs());
                var cases=SelectionCases(entry.Girl,10);
                var before=FoodHostGalleryCapture(gallery);
                foreach(var query in cases.Where(c=>!SelectionNeedsDraw(c.Native)&&c.Native!=603&&c.Native!=604))
                    FoodHostNeed(FoodHostQuery(vm,query.Native,query.Arguments)==query.Expected,"Private replay2 table body differs: "+query.Native);
                FoodHostNeed(before==FoodHostGalleryCapture(gallery),"Private table queries wrote banks/RNG/inventory.");
                foreach(var query in cases.Where(c=>SelectionNeedsDraw(c.Native))) SelectionUnknown(vm,query.Native,query.Arguments);
                var original=FoodHostProof("lover_food_choice_native")["rows"].First(r=>(int)r["menu"]==1&&
                    (int)r["month"]==10&&(int)r["hunger"]==-1&&(int)r["seed"]==1&&(int)r["eaten"]==0);
                for(var food=1u;food<=630;food++) gallery.State.WriteBitFlag(food+(food<=600?0x0400013cu:0x040003ebu),0);
                var privateFlags=SelectionWithoutRandom(gallery.State);
                foreach(var native in new[]{603,604})
                {
                    gallery.State.ReseedRandom(1);
                    FoodHostNeed(FoodHostQuery(vm,native,1)==(uint)original["result"]&&gallery.State.CaptureRandomState().SequenceEqual(original["random"].Values<uint>()),
                        "Private replay2 automatic selection skipped its real body/original RNG: "+native);
                    FoodHostNeed(live.CaptureRandomState().SequenceEqual(gallery.State.CaptureRandomState()),"Private selection detached from actual shared RNG.");
                }
                FoodHostNeed(privateFlags==SelectionWithoutRandom(gallery.State)&&liveFlags==SelectionWithoutRandom(live),"Private selection wrote eaten bits or live save data.");
                FoodHostNoWait(vm); gallery.Retire();
                foreach(var query in cases) FoodHostRetired(vm,Call(query.Native,0,query.Arguments),"Retired private Food escaped: "+query.Native);
                foreach(var native in new[]{570,571,660,661}) FoodHostRetired(vm,Call(native,0,0),"Retired private Food escaped: "+native);
            }
        }
        private static string SelectionWithoutRandom(ScenarioGameState state)
        {
            var snapshot=state.CaptureSnapshot();snapshot.random_state=0;snapshot.random_state_words=Array.Empty<uint>();
            return JsonConvert.SerializeObject(snapshot);
        }
    }
}
