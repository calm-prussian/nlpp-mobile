using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunRewardQueriesFromCommandLine()
        {
            var cases = 0;
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var prefetch in new byte[] { 0, 1 })
            foreach (var native in new[] { 966, 1010, 1011 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 1 }, new uint[] { 17, uint.MaxValue } })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                if (prefetch != 0) foreach (var word in Enumerable.Range(10, 8)) archive.AppendWord((ushort)word);
                var saved = native == 966 ? 28u : native == 1010 ? 8u : 446u;
                Need(LovePlusLoverEventArchiveQueries.Records((uint)native), "A real reward query lost its original archive classification.");
                writer.RecordQuery((uint)native, saved); archive.AppendWord(0x99ab);
                var source = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                using (var fixture = Fixture.Create(girl, archive, root, prefetch))
                {
                    var commands = Commands(); var state = fixture.Session.State;
                    var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    //Original replay1 gates precede every reward seed/stock/
                    //clock read; a pre-existing +17c owner must survive them.
                    vm.UniqueRandomSeed = () => throw new InvalidOperationException("Replay reward consulted a live seed.");
                    var seed = new ScenarioUniqueRandom.Seed(new DateTime(2012, 4, 9, 18, 0, 0), 5, 4);
                    var control = new ScenarioUniqueRandom(); control.Initialize(3, seed); vm.UniqueRandom.Initialize(3, seed);
                    Need(vm.UniqueRandom.Next(7) == control.Next(7), "The transient sequence fixture differs.");
                    var before = Fingerprint(state, fixture.Session.Progression);
                    Need(vm.Start(Object(RootToken, new[] { Call(native, 0, args) }, Result(0))) == ScenarioRuntimeStatus.Completed &&
                        vm.ReturnValue == (prefetch == 0 ? saved : (uint)args.Length),
                        "Actual ordinary reward dispatch/primary overwrite differs: native=" + native + " " + vm.Error);
                    Need(vm.UniqueRandom.HasOwner && Enumerable.Range(0, 5).All(_ => vm.UniqueRandom.Next(7) == control.Next(7)),
                        "A replay-gated reward cleared/reseeded/advanced the old unique owner.");
                    var remaining = new List<ushort>();
                    while (fixture.Reader.HasReadableWord)
                    { ushort word = 0; fixture.Reader.ReadWord(ref word); remaining.Add(word); }
                    Need(remaining.SequenceEqual(prefetch == 0 ? new ushort[] { 0x99ab } : new ushort[] { (ushort)saved, 0, 0x99ab }),
                        "Reward query used the wrong archive cursor or consumed prefetch query words.");
                    Need(Fingerprint(state, fixture.Session.Progression) == before && vm.RegisteredAsyncCommands.Count == 0,
                        "Ordinary reward query changed private stock, RNG, flags or wait state.");
                    fixture.Session.Complete(vm);
                }
                Need(JsonConvert.SerializeObject(archive.CaptureSnapshot()) == source, "Replay changed its source reward archive.");
                cases++;
            }
            Debug.Log("LOVEPLUS_REWARD_QUERY_ORDINARY_REPLAY_PASS cases=" + cases +
                " actual-Session/three-girl/prefetch0-overwrite-prefetch1-raw-arity/replay-gates-before-seed-stock/no-unique-owner-or-game-RNG-mutation/source-isolation; UI=0 natural_eligibility=0 device=0");
        }
    }
}
