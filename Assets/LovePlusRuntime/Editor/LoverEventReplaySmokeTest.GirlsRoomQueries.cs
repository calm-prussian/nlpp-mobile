using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        /// <summary>Actual ordinary Session/reader/owner bindings, with a
        /// controlled command body. This tests archive dispatch and lifetime,
        /// not natural937 selection, graphical presentation or device input.</summary>
        public static void RunGirlsRoomQueriesFromCommandLine()
        {
            var cases = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                foreach (var prefetch in new byte[] { 0, 1 })
                foreach (var style in new sbyte[] { -1, 0, 3 })
                {
                    VerifyOrdinaryRoomQueries(girl, prefetch, style); cases++;
                }
                VerifyOrdinaryUnknownRoomMap(girl); cases++;
                foreach (var boundary in new[] { "foreign", "replaced", "disposed" })
                { VerifyOrdinaryRoomLifetime(girl, boundary); cases++; }
            }
            Debug.Log("LOVEPLUS_ORDINARY_GIRLSROOM_QUERY_OK cases=" + cases +
                " three-girl/current-map7/355-dispatch-before-typed-archive/prefetch0-two-words/prefetch1-live-query/372-applied-style-no-words/source-isolation/unknown-before-archive/foreign/replaced/disposed; controlled-command-body=1 natural-entry=0 UI=0 device=0");
        }

        private static LovePlusLoverDateArchive RoomQueryArchive(byte prefetch, out ushort root)
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
            //The actual RecordEnabled1 selection consumes eight initial words.
            //A normal query355 then keeps the native result; it does not read
            //the independent primary query words in that mode.
            if (prefetch != 0) foreach (var word in Enumerable.Range(10, 8)) archive.AppendWord((ushort)word);
            writer.RecordQuery(355, 0x12345678u);
            archive.AppendWord(0x99ab);
            return archive;
        }

        private static void PrepareOrdinaryRoomMap(Fixture fixture, int girl)
        {
            LovePlusSharedMapState.InitializeNewPlayer(fixture.Session.State);
            for (var count = 0; count < 7; count++)
                LovePlusFriendSpotCounts.RecordSpecialBackgroundVisit(fixture.Session.State, 6, girl + 3, false, false);
            Need(LovePlusFriendSpotCounts.ReadAggregate(fixture.Session.State, 0, girl + 3) == 7,
                "The actual current shared Map fixture did not retain seven visits.");
        }

        private static NativeCommandContext RoomQueryContext(ScenarioRuntime vm, uint native, uint girl) =>
            (NativeCommandContext)Activator.CreateInstance(typeof(NativeCommandContext), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { vm, Call((int)native, 0, girl), new uint[] { girl } }, null);

        private static void VerifyOrdinaryRoomQueries(int girl, byte prefetch, sbyte style)
        {
            var archive = RoomQueryArchive(prefetch, out var root);
            var source = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, archive, root, prefetch))
            {
                PrepareOrdinaryRoomMap(fixture, girl);
                fixture.Session.Progression.LoverMode.Appearance.style_263 = style;
                var state = fixture.Session.State;
                var before = Fingerprint(state, fixture.Session.Progression);
                var observed = new List<uint>();
                var commands = Commands();
                commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                //Call the real dispatcher through its bound owner, without
                //replacing355 or its Session archive wrapper in the registry.
                Need(LovePlusGirlsRoomQueryCommands.Execute355(RoomQueryContext(vm, 355, (uint)girl)).ReturnValue == 7,
                    "Ordinary native355 borrowed the archived result instead of reading its current Map first.");
                Need(vm.Start(Object(RootToken, new[] { Call(355, 0, (uint)girl), Observe(1, 0),
                    Call(372, 2, (uint)girl), Observe(3, 2) }, Result(2))) == ScenarioRuntimeStatus.Completed &&
                    observed.SequenceEqual(new[] { prefetch == 0 ? 0x12345678u : 7u, style == -1 || style == 3 ? 1u : 0u }),
                    "Actual ordinary355/372 lost typed-query overwrite or applied signed Style: " + vm.Error);
                var remaining = new List<ushort>();
                while (fixture.Reader.HasReadableWord)
                { ushort word = 0; fixture.Reader.ReadWord(ref word); remaining.Add(word); }
                Need(remaining.SequenceEqual(prefetch == 0 ? new ushort[] { 0x99ab } : new ushort[] { 0x5678, 0x1234, 0x99ab }),
                    "355 or the unrecorded372 consumed the wrong primary archive words.");
                fixture.Session.Complete(vm);
                Need(before == Fingerprint(state, fixture.Session.Progression), "Room replay queries changed private Map/Style/KVS/RNG.");
            }
            Need(source == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Room replay changed source archive cursors/pool.");
        }

        private static void VerifyOrdinaryUnknownRoomMap(int girl)
        {
            var archive = RoomQueryArchive(0, out var root);
            var source = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, archive, root, 0))
            {
                var state = fixture.Session.State;
                var before = Fingerprint(state, fixture.Session.Progression);
                var commands = Commands(); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(355, 0, (uint)girl) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is NotSupportedException, "An available archive result concealed the unknown current Map record.");
                ushort first = 0;
                Need(fixture.Reader.ReadWord(ref first) && first == 0x5678 && before == Fingerprint(state, fixture.Session.Progression),
                    "Failed native355 consumed its archive before dispatch or initialized missing history.");
            }
            Need(source == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Unknown Map test changed source archive.");
        }

        private static void VerifyOrdinaryRoomLifetime(int girl, string boundary)
        {
            var archive = RoomQueryArchive(0, out var root);
            using (var fixture = Fixture.Create(girl, archive, root, 0))
            {
                PrepareOrdinaryRoomMap(fixture, girl);
                var state = fixture.Session.State;
                var commands = Commands(); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                ScenarioRuntime caller;
                if (boundary == "foreign") caller = new ScenarioRuntime(state, commands) { LoverScriptProcess = fixture.Session.Process };
                else
                {
                    caller = vm;
                    if (boundary == "replaced") vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(1);
                    else fixture.Session.Dispose();
                }
                Need(caller.Start(Object(RootToken, new[] { Call(355, 0, (uint)girl), Call(372, 1, (uint)girl) }, Result(1))) ==
                    ScenarioRuntimeStatus.Faulted && caller.Error is InvalidOperationException,
                    "Ordinary room query accepted a " + boundary + " VM/Process.");
                Need(fixture.Reader.HasReadableWord, "Rejected ordinary callback consumed the archive.");
            }
        }
    }
}
