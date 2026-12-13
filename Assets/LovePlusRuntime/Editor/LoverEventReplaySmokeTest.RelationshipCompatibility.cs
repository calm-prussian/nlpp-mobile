using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunRelationshipCompatibilityFromCommandLine()
        {
            var cases = 0;
            foreach (var native in new uint[] { 289, 308, 309, 313, 314, 318, 325, 401 })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                var before = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                writer.RecordQuery(native, uint.MaxValue);
                Need(!LovePlusLoverEventArchiveQueries.Records(native) && JsonConvert.SerializeObject(archive.CaptureSnapshot()) == before,
                    "A retail compatibility return acquired a live archive word.");
            }
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var prefetch in new byte[] { 0, 1 })
            foreach (var native in new[] { 289, 308, 309, 313, 314, 318, 325, 401 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 3 }, new uint[] { uint.MaxValue, 2 },
                new uint[] { 0, 1, 2, 3, 4, 5, uint.MaxValue } })
            using (var fixture = QueryFixture(girl, prefetch))
            {
                var commands = Commands(); var state = fixture.Session.State;
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                var before = Fingerprint(state, fixture.Session.Progression);
                var expected = native == 308 || native == 325 ? 1u : native == 309 || native == 401 ? 0u : (uint)args.Length;
                Need(vm.Start(Object(RootToken, new[] { Call(native, 10, args) }, Result(10))) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == expected, "Ordinary replay substituted an unrelated word for a retail return.");
                ushort next = 0; fixture.Reader.ReadWord(ref next);
                Need(next == (prefetch == 0 ? 1 : 9), "A retail return consumed the ordinary replay query reader.");
                Need(Fingerprint(state, fixture.Session.Progression) == before, "A retail return changed private state or RNG.");
                fixture.Session.Complete(vm); cases++;
            }
            Debug.Log("LOVEPLUS_RELATIONSHIP_COMPATIBILITY_REPLAY_PASS cases=" + cases +
                " actual-ordinary-Session/three-girl/prefetch0-1/no-record-or-consume/no-state-RNG");
        }
    }
}
