using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverDateMediaSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var rows = JObject.Parse(File.ReadAllText("tools/data/lover_date_media_native.json"))["rows"];
            var count = 0;
            foreach (var row in rows)
            {
                if ((int)row["depth"] != 4) continue;
                var inventory = LovePlusLoverItemInventory.CreateNew();
                foreach (var item in row["owned"].Values<int>()) inventory.mediaOwned[item] = true;
                var initial = new LovePlusLoverDateScriptState().CaptureSnapshot();
                initial.dvd_candidates = Enumerable.Repeat(unchecked((int)0xaaaaaaaa),6).ToArray();
                initial.cd_candidates = Enumerable.Repeat((byte)170,30).ToArray();
                var date = LovePlusLoverDateScriptState.Restore(initial);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                date.ConfigureMediaCommands(commands, inventory);
                var result = Execute(new ScenarioGameState(), commands, (uint)row["native"], row["arguments"].Values<uint>().ToArray());
                var snapshot = date.CaptureSnapshot();
                Need(result == (uint)row["result"] && snapshot.dvd_candidates.SequenceEqual(row["dvd"].Values<int>()) &&
                    snapshot.cd_candidates.SequenceEqual(row["cd"].Values<byte>()), "Original media count/list differs: " + row);
                var restored = LovePlusLoverDateScriptState.Restore(snapshot).CaptureSnapshot();
                Need(restored.dvd_candidates.SequenceEqual(snapshot.dvd_candidates) && restored.cd_candidates.SequenceEqual(snapshot.cd_candidates), "Media lists lost during Date copy.");
                count++;
            }
            var unknown = new LovePlusLoverItemInventory();
            var absent = new LovePlusLoverDateScriptState();
            var before = absent.CaptureSnapshot();
            try { absent.RefreshMediaCandidates(true, unknown); throw new Exception("Unknown media owner accepted."); }
            catch (InvalidOperationException) { }
            Need(absent.CaptureSnapshot().dvd_candidates.SequenceEqual(before.dvd_candidates), "Failed media read changed cache.");
            VerifyReadsAndMenus();
            VerifyDefaultHomeCommands();
            VerifyChoiceBindings();
            ScenarioRuntimeSmokeTest.RunExternalFailureFromCommandLine();
            ScenarioRuntimeSmokeTest.RunNativeScriptCallFromCommandLine();
            Debug.Log("LoverDateMediaSmokeTest PASS " + count + " original VM acquired-bank/count/list cases and unknown owner boundary.");
        }
        private static void VerifyReadsAndMenus()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_media_read_native.json"));
            var count = 0;
            foreach (var row in proof["reads"])
            {
                var inventory = LovePlusLoverItemInventory.CreateNew();
                foreach (var item in row["owned"].Values<int>()) inventory.mediaOwned[item] = true;
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.dvd_candidates = proof["dvd"].Values<int>().ToArray();
                snapshot.cd_candidates = proof["cd"].Values<byte>().ToArray();
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                date.ConfigureMediaCommands(commands, inventory);
                Need(Execute(new ScenarioGameState(), commands, (uint)row["native"], row["arguments"].Values<uint>().ToArray()) == (uint)row["result"],
                    "Original selected-media read differs: " + row);
                Need(date.CaptureSnapshot().dvd_candidates.SequenceEqual(snapshot.dvd_candidates) &&
                    date.CaptureSnapshot().cd_candidates.SequenceEqual(snapshot.cd_candidates), "Read rebuilt the original cache.");
                count++;
            }
            var blank = LovePlusLoverItemInventory.CreateNew();
            var emptyDate = new LovePlusLoverDateScriptState();
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState();
            LovePlusLoverDateMediaCommands.Configure(registry, emptyDate, blank, _ => 0);
            foreach (var row in proof["genres"])
                Need(Execute(state, registry, 832, row["arguments"].Values<uint>().ToArray()) == (uint)row["result"], "Original832 differs: " + row);
            foreach (var row in proof["cd_taste"])
                Need(Execute(state, registry, 833, row["arguments"].Values<uint>().ToArray()) == (uint)row["result"], "Original833 differs: " + row);
            foreach (var row in proof["movies"])
            {
                var selected = (uint)row["selected"]; var character = (uint)row["character"];
                LovePlusLoverDateMediaCommands.Configure(registry, emptyDate, blank,
                    girl => (int)row["mode"] == 2 && girl == selected ? character : girl);
                Need(Execute(state, registry, 831, new[] { (uint)row["genre"], (uint)row["girl"] }) == (uint)row["result"],
                    "Original831 relationship routing differs: " + row);
            }
            var selections = 0; var music = new System.Collections.Generic.List<uint>();
            blank.mediaOwned[0] = blank.mediaOwned[1] = blank.mediaOwned[30] = blank.mediaOwned[31] = true;
            LovePlusLoverDateMediaCommands.Configure(registry, emptyDate, blank, _ => 0, showSelection: (dvd, items) =>
            {
                Need(items.SequenceEqual(new[] { 0, 1 }), "Original media list order differs."); selections++;
                return ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Choice, (uint)items.Count,
                    "actual-media-menu", ScenarioResumeValueBinding.ArgumentSlot0,
                    choiceListKind: ScenarioChoiceListKind.NativeMenu));
            }, playMusic: selector => music.Add(selector));
            emptyDate.ConfigureMediaCommands(registry, blank);
            foreach (var native in new uint[] { 805, 807 })
            {
                var runtime = Start(state, registry, native, Array.Empty<uint>());
                Need(runtime.Status == ScenarioRuntimeStatus.Suspended && runtime.PendingTicket.Kind == ScenarioTicketKind.Choice,
                    "Multiple owned media did not suspend for a real selection.");
                Need(runtime.Resume(runtime.PendingTicket, 2) == ScenarioRuntimeStatus.Completed, "Media choice did not resume the VM.");
                Need(runtime.ReturnValue == 0 && runtime.CaptureDebugSnapshot().arguments.Any(slot => slot.slot == 0 && slot.value == 2),
                    "Void media menu replaced the native return with its selection.");
                Need(Execute(state, registry, native == 805 ? 806u : 808u, new uint[] { 2 }) == 1, "Chosen media index changed.");
            }
            Need(selections == 2, "Media selectors were not independent.");
            foreach (var item in new uint[] { 0, 29, 30, 255, 256 }) Execute(state, registry, 939, new[] { item });
            Need(music.SequenceEqual(new uint[] { 0x010001d6, 0x010001d5, 0x010001d6 }), "Original939 byte narrowing/music selector differs.");
            LovePlusLoverDateMediaCommands.Configure(registry, emptyDate, blank, _ => 0, replay: 2,
                showSelection: (_, __) => throw new Exception("Replay opened media menu."));
            Need(Execute(state, registry, 805, Array.Empty<uint>()) == 0 && selections == 2, "Nonzero process replay did not suppress the selector.");
            Debug.Log("LOVER_DATE_MEDIA_READS_OK original=" + count + "/48/480/840 + menu-ticket/audio/replay");
        }

        private static void VerifyDefaultHomeCommands()
        {
            var state = new ScenarioGameState();
            var before = state.CaptureSnapshot().native_values.Length;
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var cases = new (uint native, uint expected)[]
            {
                (802, 2), (803, 2), (805, 2), (806, 0), (807, 2), (808, 0), (819, 1), (822, 2),
                (823, 0), (829, 0), (830, 0), (831, 0), (832, 1), (833, LovePlusLoverDateMediaCommands.CdTaste(0, 1)),
                (860, 1), (861, 2)
            };
            foreach (var item in cases)
                Need(Execute(state, commands, item.native, new uint[] { 0, 1 }) == item.expected,
                    "An unbound home command returned stale compatibility state: " + item.native);
            Need(state.CaptureSnapshot().native_values.Length == before, "An unbound command wrote save keys.");

            var statistics = new LovePlusLoverStatisticsState(state);
            foreach (byte mode in new byte[] { 0, 1, 2, 255 })
            {
                statistics.ObservePlayerRoomCounter(7, 4);
                void Bind(ScenarioRuntime runtime)
                {
                    runtime.RejectGenericPortableCommands = true;
                    LovePlusRelationshipStateWriteCommands.Bind(runtime, new LovePlusRelationshipStateWriteCommands.Inputs
                        { Replay = mode, StatisticsState = state });
                }
                var writer = Start(state, commands, 822, new uint[] { 0, 0 }, Bind);
                var reader = Start(state, commands, 823, Array.Empty<uint>(), Bind);
                var count = mode == 0 ? 8u : 7u;
                Need(writer.Status == ScenarioRuntimeStatus.Completed && writer.ReturnValue == 2 &&
                    reader.Status == ScenarioRuntimeStatus.Completed && reader.ReturnValue == (mode == 1 ? 0u : count) &&
                    statistics.ReadPlayerRoomCounter() == count, "Player-room mode gate changed the actual statistics owner.");
            }
            var taste = Start(state, commands, 831, new uint[] { 0, 0 }, runtime =>
            {
                var progression = new LovePlusProgressionState();
                LovePlusRelationshipParameterCommands.Bind(runtime, new LovePlusRelationshipParameterCommands.Inputs
                    { Friends = progression.Relationship });
            });
            Need(taste.Status == ScenarioRuntimeStatus.Completed && taste.ReturnValue ==
                LovePlusLoverDateMediaCommands.MovieTaste(0, 0, _ => (uint)new LovePlusProgressionState().Relationship(0).CharacterType),
                "Movie taste did not use the bound relationship outside a Date.");
            Debug.Log("LOVEPLUS_DATE_HOME_DEFAULTS_OK commands=16 statistics-replay=0/1/2/255");
        }

        private static void VerifyChoiceBindings()
        {
            foreach (var binding in new[] { ScenarioResumeValueBinding.OperationResult,
                ScenarioResumeValueBinding.ArgumentSlot0AndOperationResult, ScenarioResumeValueBinding.ArgumentSlot0 })
            foreach (var nativeReturn in new uint[] { 0, 3 })
            {
                var registry = LovePlusNativeCommands.CreateDefault(null);
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 2, "return-binding", binding);
                registry.Register(65500, _ => ScenarioCommandResult.Suspended(ticket, nativeReturn));
                var runtime = Start(new ScenarioGameState(), registry, 65500, Array.Empty<uint>());
                try { runtime.Resume(ticket, 0); throw new Exception("Invalid choice consumed a ticket."); }
                catch (ArgumentOutOfRangeException) { }
                Need(runtime.PendingTicket == ticket && runtime.Status == ScenarioRuntimeStatus.Suspended,
                    "Invalid choice changed the suspended command.");
                var unrelated = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 2);
                try { runtime.Resume(unrelated, 2); throw new Exception("Unrelated ticket resumed a command."); }
                catch (InvalidOperationException) { }
                Need(runtime.Resume(ticket, 2) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue ==
                    (binding == ScenarioResumeValueBinding.ArgumentSlot0 ? nativeReturn : 2), "Native return binding differs.");
                if (binding != ScenarioResumeValueBinding.OperationResult)
                    Need(runtime.CaptureDebugSnapshot().arguments.Any(slot => slot.slot == 0 && slot.value == 2),
                        "Argument[0] writeback was lost.");
                //A host failure during resume must retain the first exception
                //and invalidate the pending native return with its ticket.
                runtime = Start(new ScenarioGameState(), registry, 65500, Array.Empty<uint>());
                var fault = new FormatException("media callback failure");
                runtime.ExecutionResumed += (_, __) => runtime.ReportExternalFailure(fault);
                Need(runtime.Resume(ticket, 1) == ScenarioRuntimeStatus.Faulted && runtime.PendingTicket == null &&
                    ReferenceEquals(runtime.Error, fault), "Callback fault resumed the native stack.");
            }
            try { new ScenarioAsyncTicket(ScenarioTicketKind.Dialogue, resumeValueBinding: ScenarioResumeValueBinding.ArgumentSlot0);
                throw new Exception("Non-choice accepted argument binding."); }
            catch (ArgumentException) { }
            try { new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 2, resumeValueBinding: ScenarioResumeValueBinding.ArgumentSlot0,
                    choiceResultEncoding: ScenarioChoiceResultEncoding.ZeroBased);
                throw new Exception("Zero-based argument binding accepted."); }
            catch (ArgumentException) { }
            Debug.Log("LOVER_VOID_MENU_BINDING_OK 6 binding/return combinations + range/stale/fault/encoding boundaries");
        }

        private static uint Execute(ScenarioGameState state, NativeCommandRegistry commands, uint native, uint[] args)
        {
            var runtime = Start(state, commands, native, args);
            Need(runtime.Status==ScenarioRuntimeStatus.Completed,"Media query VM: "+runtime.Error);
            return runtime.ReturnValue;
        }
        private static ScenarioRuntime Start(ScenarioGameState state, NativeCommandRegistry commands, uint native, uint[] args,
            Action<ScenarioRuntime> bind = null)
        {
            var runtime = new ScenarioRuntime(state, commands);
            bind?.Invoke(runtime);
            var result = new ScenarioExpression {kind="operation_result",operation="call_native",source_offset=0};
            runtime.Start(new ScenarioObjectIr { entry_points = new[] {new ScenarioEntryPoint {selector=0,target="main"}},
                blocks=new[] {new ScenarioBasicBlock {label="main", operations=new[] {new ScenarioOperation {
                    op="call_native",function_id=native,argument_count=args.Length,source_offsets=new[]{0,1},
                    arguments=args.Select((v,i)=>new ScenarioArgument {push_index=i,value=new ScenarioExpression {kind="constant",value=v}}).ToArray()}},
                    state_out=new ScenarioBlockState {accumulator=result,condition_flag=new ScenarioExpression {kind="constant",value=0}},
                    terminator=new ScenarioTerminator {op="return",value=result}}}});
            return runtime;
        }
        private static void Need(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    }
}
