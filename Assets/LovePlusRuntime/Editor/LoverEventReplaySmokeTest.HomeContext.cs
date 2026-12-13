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
        public static void RunHomeContextFromCommandLine()
        {
            VerifyHomeMapCommands();
            RunSeasonalRegressionsFromCommandLine();
        }

        internal static void VerifyHomeMapCommands()
        {
            VerifyHomeMapProducer();
            VerifyHomeMapQuery();
            foreach (var girl in Enumerable.Range(0, 3)) VerifyHomeMapArchive(girl);
        }

        private static LovePlusLoverDayState HomeMapDay(DateTime date, int slot, byte category,
            ushort variant = 0, ushort extra = 0)
        {
            var snapshot = LovePlusLoverDayState.CreateFreshClock(date.AddHours(8)).CaptureSnapshot();
            snapshot.plan.active_slot = 0; //Deliberately differs from slot3.
            snapshot.plan.slots[slot].category = category;
            snapshot.plan.slots[slot].variant = variant;
            snapshot.plan.slots[slot].extra = extra;
            snapshot.categories[slot] = category;
            return LovePlusLoverDayState.Restore(snapshot);
        }

        private static void VerifyHomeMapProducer()
        {
            var date = new DateTime(2026, 11, 1);
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_replay_clock_place_native.json"));
            var snapshot = LovePlusLoverDayState.CreateFreshClock(date.AddHours(8)).CaptureSnapshot();
            foreach (var slot in Enumerable.Range(0, 4))
            {
                var category = new byte[] { 14, 13, 29, 0 }[slot];
                snapshot.plan.slots[slot].category = category;
                snapshot.plan.slots[slot].variant = 7; snapshot.plan.slots[slot].extra = 19;
                snapshot.categories[slot] = category;
            }
            var day = LovePlusLoverDayState.Restore(snapshot);
            var owner = new LovePlusLoverHomeActionMap();
            Need(owner.Value == -1, "Fresh Home Context did not retain original signed -1.");
            foreach (var row in proof["location_producer"])
                Need(owner.Observe(date.AddHours((int)row["hour"]), day) == (short)row["context96"],
                    "Original Home current-slot/retained-night/map conversion differs.");
            var locationProof = JObject.Parse(File.ReadAllText("tools/data/lover_action_location_native.json"));
            var count = 0;
            foreach (var row in locationProof["normal"].Concat(locationProof["outings"]).Where(r => (uint)r["category"] < 41))
            {
                day = HomeMapDay(date, 3, (byte)row["category"], (ushort)row["variant"], (ushort)row["extra"]);
                var before = JsonConvert.SerializeObject(day.CaptureSnapshot());
                owner = new LovePlusLoverHomeActionMap();
                Need(owner.Observe(date.AddHours(18), day) == (short)row["location"] &&
                    owner.Observe(date.AddHours(23), null) == (short)row["location"],
                    "Home location used ActiveSlot, raw variant, incomplete tuple or reset at night.");
                Need(before == JsonConvert.SerializeObject(day.CaptureSnapshot()), "Context observation changed the real plan."); count++;
            }
            owner = new LovePlusLoverHomeActionMap();
            Need(owner.Observe(date.AddHours(23), null) == -1 && owner.Observe(date.AddHours(12), null) == null &&
                owner.Observe(date.AddHours(23), null) == null, "Missing day fabricated constructor/map data.");
            day = HomeMapDay(date, 1, 13);
            Need(owner.Observe(date.AddHours(12), day) == 505 && owner.Observe(date.AddDays(1).AddHours(12), day) == null,
                "Missing current day borrowed a prior day's plan.");
            day = HomeMapDay(date, 1, 2, ushort.MaxValue, ushort.MaxValue);
            Need(owner.Observe(date.AddHours(12), day) == null, "Unrestored full tuple became known -1/0.");
            owner.Invalidate();
            Need(owner.Observe(date.AddHours(23), day) == null && new LovePlusLoverHomeActionMap().Value == -1,
                "Unknown lifetime was silently reinitialized.");
            Debug.Log("LOVEPLUS_HOME_MAP_PRODUCER_OK tuples=" + count + " current-slot/night/partial/constructor/no-plan-mutation");
        }

        private static void VerifyHomeMapQuery()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_replay_clock_place_native.json")); var count = 0;
            foreach (var row in proof["abi"].Where(r => (int)r["native"] == 921 && (bool)r["process"]))
            {
                var process = new LovePlusLoverScriptProcessState();
                process.CopyHomeActionMap((short)row["owner_value"]);
                var state = new ScenarioGameState(); state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(921), 12345);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var commands = Commands(); process.ConfigureHomeActionMapQuery(commands);
                var vm = new ScenarioRuntime(state, commands) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                Need(vm.Start(Object(RootToken, new[] { Call(921, 0, row["args"].Values<uint>().ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"],
                    "921 lost signed16/full return/arity independence or read the old persistent cache.");
                Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "921 changed state/RNG.");
                Expect<InvalidOperationException>(() => process.CopyHomeActionMap(0));
                var foreign = new ScenarioRuntime(state, commands);
                Need(foreign.Start(Object(RootToken, new[] { Call(921, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted,
                    "Home query accepted a different ScriptProcess."); count++;
            }
            Expect<InvalidOperationException>(() => new LovePlusLoverScriptProcessState().ConfigureHomeActionMapQuery(Commands()));
            Debug.Log("LOVEPLUS_HOME_MAP_NATIVE_QUERY_OK rows=" + count + " actual-process/signed16/immutable-copy/no-cache/no-RNG");
        }

        private static void VerifyHomeMapArchive(int girl)
        {
            var count = 0;
            foreach (var map in new short[] { short.MinValue, -1, 0, 505, short.MaxValue })
            foreach (var prefetch in new byte[] { 0, 1 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 7 }, new uint[] { 7, 19, 23 } })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                writer.RecordQuery(921, 0xeace1234);
                if (prefetch != 0) for (var i = 0; i < 9; i++) archive.AppendWord((ushort)i);
                var original = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                using (var fixture = Fixture.Create(girl, archive, root, prefetch, homeActionMap: map))
                {
                    var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    Need(fixture.Session.Process.HomeActionMapId == map, "Replay failed to copy the real Home context.");
                    var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                    Need(vm.Start(Object(RootToken, new[] { Call(921, 0, args) }, Result(0))) == ScenarioRuntimeStatus.Completed &&
                        vm.ReturnValue == (prefetch == 0 ? 0xeace1234u : unchecked((uint)(int)map)),
                        "Ordinary921 did not dispatch before the original saved-word override.");
                    fixture.Session.Complete(vm);
                    Need(before == Fingerprint(fixture.Session.State, fixture.Session.Progression), "Home query replay changed private history/RNG.");
                    var stale = new ScenarioRuntime(fixture.Session.State, commands) { LoverScriptProcess = fixture.Session.Process };
                    Need(stale.Start(Object(RootToken, new[] { Call(921, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted,
                        "Completed Home map replay accepted a late query.");
                }
                Need(original == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Home map replay changed the saved pool."); count++;
            }
            var unknownArchive = LovePlusLoverDateArchive.CreateNew(); var unknownRoot = unknownArchive.BeginRecord();
            var unknownWriter = new LovePlusLoverEventArchiveWriter(unknownArchive); unknownWriter.Start(RootToken, 0, 0);
            unknownWriter.RecordQuery(921, 0xeace1234);
            using (var fixture = Fixture.Create(girl, unknownArchive, unknownRoot, 0))
            {
                var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                Need(vm.Start(Object(RootToken, new[] { Call(921, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is NotSupportedException && before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                    "Unknown context was replaced by a saved result or mutated state.");
                ushort first = 0;
                Need(fixture.Reader.HasReadableWord && fixture.Reader.ReadWord(ref first) && first == 0x1234,
                    "Failed native921 consumed a query word before reporting unknown context.");
            }
            Debug.Log("LOVEPLUS_HOME_MAP_REPLAY_OK girl=" + girl + " cases=" + count + " stored/prefetch/unknown/cursor/retired/source-isolation");
        }
    }
}
