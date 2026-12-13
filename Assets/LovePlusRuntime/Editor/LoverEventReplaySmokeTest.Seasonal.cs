using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunSeasonalRegressionsFromCommandLine()
        {
            VerifyAdditionalQueryBindings();
            VerifyGiftScoreQuery();
            VerifyCourtRtcDayRead();
            foreach (var girl in Enumerable.Range(0, 3)) VerifyRecordedGiftScore(girl);
            LoverGiftSessionSmokeTest.RunRelatedFromCommandLine();
            RunRegressionsFromCommandLine(); //Existing Movie parity exits last.
        }

        //Bounded component test: explicit private owner and query stream.
        //No natural qualification/capture claim; source fixture stays unchanged.
        private static void VerifyCourtRtcDayRead()
        {
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var prefetch in new byte[] { 0, 1 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 7 }, new uint[] { 7, 19, 23 } })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                archive.WriteCurrentToken(RootToken); archive.WriteCurrentEnvironment(0, 0, wind: 2);
                archive.AppendWord(0xcdef); archive.AppendWord(0x89ab);
                using (var fixture = Fixture.Create(girl, archive, root, prefetch))
                {
                    var counter = fixture.Session.Progression.LoginDayCounter;
                    Need(counter.IsAvailable && counter.LastObservedDate.HasValue &&
                        counter.TryObserveDate(counter.LastObservedDate.Value.AddDays(17)) && counter.Value == 17,
                        "Private cumulative RTC-day test owner is unavailable.");
                    var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands)
                        { RejectGenericPortableCommands = true };
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                    Need(vm.Start(Object(RootToken, new[] { Call(587, 10), Call(402, 0, args) }, Result(0))) == ScenarioRuntimeStatus.Completed &&
                        vm.ReturnValue == (prefetch == 0 ? 0x89abcdefu : 17u),
                        "Ordinary402 lost its real cumulative owner, arity independence or archived-query overwrite.");
                    Need(fixture.Session.Process.SceneWind == 2, "Ordinary replay borrowed an ambient wind instead of the saved wind.");
                    Need(before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                        "402 read mutated private State/Progression/RNG or counter owner.");
                    fixture.Session.Complete(vm);
                    var stale = new ScenarioRuntime(fixture.Session.State, commands);
                    Need(stale.Start(Object(RootToken, new[] { Call(402, 0, args) }, Result(0))) == ScenarioRuntimeStatus.Faulted,
                        "Retired402 accepted a foreign VM.");
                }
            }
        }

        private static void VerifyGiftScoreQuery()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_gift_score_query_native.json"));
            var state = new ScenarioGameState();
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var gift = new LovePlusLoverGiftSession(state, progression.LoverMode,
                () => new LovePlusLoverDateStageRules.Clock { year = 2026, month = 12, day = 24, hour = 21 },
                progression.LoverMode.Inventory);
            var commands = new NativeCommandRegistry();
            var baseline = Fingerprint(state, progression);
            var fixedItems = proof["fixed_score_items"].Values<int>().ToArray();
            var count = 0;
            foreach (var row in proof["rows"].Concat(proof["width_inputs"]).Concat(proof["invalid_inputs"]))
            {
                if (row["result"] == null || !(bool)row["process"] || !(bool)row["master"] || !(bool)row["child"]) continue;
                var args = row["args"].Values<uint>().ToArray();
                var item = args.Length < 3 ? -1 : unchecked((short)args[args.Length - 1]);
                var supported = args.Length < 3 || item < 0 || item > 512 || fixedItems.Contains(item) ||
                    args[args.Length - 2] < 3 && args[args.Length - 3] < 4;
                gift.Configure(commands, (byte)row["replay"]);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                if (supported)
                {
                    Need(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(972, args)) == (uint)row["result"],
                        "Actual972 arity/item-SXTH/metadata/replay differs from original opcode87.");
                    count++;
                }
                else
                {
                    //Original unchecked neighbouring-table reads are not
                    //manufactured as portable records or a normal zero.
                    Need(vm.Start(Object(RootToken, new[] { Call(972, 0, args) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                        vm.Error is NotSupportedException, "Unrestored gift score indexing silently fabricated an answer.");
                }
                Need(baseline == Fingerprint(state, progression), "Pure972 changed inventory, native history, money or RNG.");
            }
            Debug.Log("LOVEPLUS_GIFT_SCORE_QUERY_NATIVE_OK supported=" + count + " real-VM/arity/SXTH/full32/fixed9/no-business/no-RNG");
        }

        private static void VerifyRecordedGiftScore(int girl)
        {
            var archive = LovePlusLoverDateArchive.CreateNew();
            var root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive);
            writer.Start(RootToken, 1, 0);
            writer.RecordQuery(972, 0); //Deliberately differs from fixed9's actual2.
            var before = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, archive, root, 0))
            {
                var commands = Commands();
                var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                var actualCalls = 0; uint actualResult = uint.MaxValue;
                vm.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 972) { actualCalls++; actualResult = result.ReturnValue; }
                };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(972, 0, 0, (uint)girl, 464) }, Result(0))) == ScenarioRuntimeStatus.Completed &&
                    actualCalls == 1 && actualResult == 0 && vm.ReturnValue == 0 && !fixture.Reader.HasReadableWord,
                    "Replay lost its recorded972 result, used a generic handler or did not consume the actual stream.");
                //NativeCommandExecuted observes the completed replay wrapper,
                //after its archived-result callback. Raw scoring is verified
                //above; a failing real dispatcher must leave this stream unread.
                fixture.Session.Complete(vm);
                var stale = new ScenarioRuntime(fixture.Session.State, commands);
                Need(stale.Start(Object(RootToken, new[] { Call(972, 0, 0, (uint)girl, 464) }, Result(0))) == ScenarioRuntimeStatus.Faulted,
                    "Retired replay score handler accepted a foreign/late VM.");
            }
            using (var fixture = Fixture.Create(girl, archive, root, 0))
            {
                var commands = Commands();
                var vm = new ScenarioRuntime(fixture.Session.State, commands);
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(972, 0, 0, uint.MaxValue, 10) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is NotSupportedException && fixture.Reader.HasReadableWord,
                    "Recorded result masked an unrestored dispatcher input or consumed its stream before the failure.");
            }
            Need(before == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Gift replay query changed its source pools.");
            Debug.Log("LOVEPLUS_RECORDED_GIFT_SCORE_OK girl=" + girl + " dispatcher-before-record/source/retired");
        }
    }
}
