using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunRetailProgressFromCommandLine()
        {
            var cases = 0;
            foreach (var native in new uint[] { 403, 404, 405, 488 })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                var before = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                Need(!LovePlusLoverEventArchiveQueries.Records(native), "Retail progress command became a recorded query.");
                writer.RecordQuery(native, uint.MaxValue);
                Need(JsonConvert.SerializeObject(archive.CaptureSnapshot()) == before, "Live writer recorded a retail no-op query.");
            }
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var prefetch in new byte[] { 0, 1 })
            foreach (var native in new[] { 403, 404, 405, 488 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 3 }, new uint[] { uint.MaxValue, 2 }, new uint[] { 0, 1, 2, 3, 4, 5, 6 } })
            using (var fixture = QueryFixture(girl, prefetch))
            {
                var commands = Commands(); var state = fixture.Session.State;
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                var before = Fingerprint(state, fixture.Session.Progression);
                Need(vm.Start(Object(RootToken, new[] { Call(native, 10, args) }, Result(10))) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == (native == 403 || native == 488 ? (uint)args.Length : 0u),
                    "Ordinary replay replaced a retail constant/arity return.");
                ushort next = 0; fixture.Reader.ReadWord(ref next);
                Need(next == (prefetch == 0 ? 1 : 9), "Retail progress query consumed the ordinary reader's first unconsumed word.");
                Need(Fingerprint(state, fixture.Session.Progression) == before, "Retail progress replay changed private state/RNG.");
                fixture.Session.Complete(vm); cases++;
            }
            Debug.Log("LOVEPLUS_RETAIL_PROGRESS_REPLAY_PASS cases=" + cases +
                " actual ordinary Session/primary-prefetch0-1/three-girl/no-query-record-or-consume/source-isolation");
        }
    }
}
