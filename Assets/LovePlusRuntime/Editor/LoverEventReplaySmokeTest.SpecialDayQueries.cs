using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunSpecialDayQueriesFromCommandLine()
        {
            var cases = 0;
            foreach (var native in new uint[] { 109, 317, 388, 494 })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                var before = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                writer.RecordQuery(native, uint.MaxValue);
                Need(!LovePlusLoverEventArchiveQueries.Records(native) &&
                    JsonConvert.SerializeObject(archive.CaptureSnapshot()) == before,
                    "Special-day query was added to live query recording.");
            }
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var prefetch in new byte[] { 0, 1 })
            foreach (var native in new[] { 109, 317, 388, 494 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 3 }, new uint[] { uint.MaxValue, 2 } })
            using (var fixture = QueryFixture(girl, prefetch))
            {
                var commands = Commands(); var state = fixture.Session.State;
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                vm.RealTimeClock = () => new DateTime(2026, 12, 31, 23, 59, 49, 500);
                vm.BindScriptClock(new DateTime(2001, 1, 1));
                var before = Fingerprint(state, fixture.Session.Progression);
                var expected = native == 494 ? 10u : native == 388 ? 0u : (uint)args.Length;
                Need(vm.Start(Object(RootToken, new[] { Call(native, 10, args) }, Result(10))) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == expected, "Ordinary replay replaced a special-day query or borrowed its historical clock.");
                ushort next = 0; fixture.Reader.ReadWord(ref next);
                Need(next == (prefetch == 0 ? 1 : 9), "Special-day query consumed an ordinary replay word.");
                Need(Fingerprint(state, fixture.Session.Progression) == before, "Special-day replay changed private state/RNG.");
                fixture.Session.Complete(vm); cases++;
            }
            Debug.Log("LOVEPLUS_SPECIAL_DAY_QUERY_REPLAY_PASS cases=" + cases +
                " actual-ordinary-Session/three-girl/primary-prefetch0-1/unrecorded/live-RTC/absent-Telephone-arity/no-state-RNG");
        }
    }
}
