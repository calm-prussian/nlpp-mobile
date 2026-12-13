using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunFashionDisplayFromCommandLine()
        {
            var root = new GameObject("Ordinary replay actual Fashion binding");
            var count = 0;
            try
            {
                var fashion = root.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(LovePlusFashionDocument.FromJson(File.ReadAllText(
                    "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json")));
                foreach (var girl in Enumerable.Range(0, 3))
                foreach (var distinctGirl in new[] { false, true })
                foreach (var descriptor in new[] { false, true })
                foreach (var exit in new[] { 0, 1, 2 })
                {
                    VerifyFashionReplay(fashion, girl, distinctGirl, descriptor, exit);
                    count++;
                }
                VerifyCasualScopeBoundaries(fashion); count++;
                VerifyMissingFashionManager(); count++;
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("LOVEPLUS_ORDINARY_REPLAY_FASHION_PASS cases=" + count +
                " actual dispatcher/private historical identity/Appearance/SceneClock/shared Home cache/global RNG/33 archived-or-FFFF/casual-only cleanup/end-cancel-fault/no-child/stale/source-isolation; natural_scene=0 device=0");
        }

        private static void VerifyFashionReplay(LovePlusFashionPresentationController fashion,
            int sourceGirl, bool distinctGirl, bool hasDescriptor, int exit)
        {
            for (uint girl = 0; girl < 3; girl++) fashion.ResetCharacter(girl);
            var currentGirl = distinctGirl ? (sourceGirl + 1) % 3 : sourceGirl;
            var archived = fashion.CaptureCoordinateAppearance((uint)currentGirl);
            var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 2, 17);
            if (hasDescriptor) writer.Show(archived.ToNativeDescriptor());
            var home = new LovePlusHomeStudioPresentationOwner();
            var processRandom = new ScenarioRandomStream((uint)(197 + sourceGirl));
            using (var fixture = Fixture.Create(sourceGirl, archive, root, 0,
                fashionManagerOwner: home.FashionManagerOwner, archivedGirl: currentGirl,
                initializeFashion: true, processRandom: processRandom))
            {
                var session = fixture.Session;
                Need(session.FashionDisplayContextGirlMode == 0, "Ordinary Home Context98 differs.");
                var entryCasual = new LovePlusCoordinateAppearance[3];
                for (uint girl = 0; girl < 3; girl++)
                {
                    entryCasual[girl] = fashion.CaptureCoordinateAppearance(girl);
                    FashionHistory(fashion, girl).Casual = entryCasual[girl].Copy();
                }
                var homeCurrent = true;
                using (var restore = fashion.CaptureOrdinaryReplayDescriptors((uint)sourceGirl, () => homeCurrent && !home.IsRetired))
                {
                    var cache = fashion.ShoppingSwimwearCache(home.FashionManagerOwner, (uint)currentGirl);
                    var commands = Commands(); var vm = new ScenarioRuntime(session.State, commands);
                    var shown = 0; var clothingWrites = 0; var hairWrites = 0;
                    var commits = 0; var changes = 0;
                    Action<LovePlusCommittedFashionState> committed = _ => commits++;
                    Action<LovePlusFashionAppearanceState> changed = _ => changes++;
                    fashion.FashionCommitted += committed; fashion.AppearanceChanged += changed;
                    try
                    {
                        commands.Register(33, c => { fashion.Commit(c.RequireLastArgument()); shown++; return ScenarioCommandResult.Completed((uint)c.Arguments.Count); }, replace: true);
                        session.Bind(commands, vm, fashion.ApplyArchivedDateAppearance, _ => { });
                        Need(session.UsesSharedProcessRandom && session.Process.Replay == 1 &&
                            vm.ScriptInputClock == fixture.Clock && session.ResolveFashionDisplayGirl() == (uint)currentGirl &&
                            session.Progression.LoverMode.Appearance.hair_210 == 0 &&
                            session.Progression.LoverMode.Appearance.hair_212 == 0,
                            "Replay replaced current Appearance, historical identity or SceneClock with a source/live selector.");
                        LovePlusFashionDisplayCommands.Bind(vm, new LovePlusFashionDisplayCommands.Inputs
                        {
                            CurrentGirl = session.ResolveFashionDisplayGirl,
                            Clock = () => vm.ScriptInputClock ?? throw new Exception("Missing actual SceneClock"),
                            AcquireOwner = girl => new LovePlusFashionDisplayCommands.Owner
                            {
                                Cache = fashion.ShoppingSwimwearCache(session.FashionDisplayManagerOwner, girl),
                                AcquireAppearance = () => LovePlusDramaHair.AcquireLover(girl, session.Progression.LoverMode),
                                ApplyClothing = (slot, selector, variant) => { clothingWrites++; fashion.ApplyFashionShowClothing(girl, slot, selector, variant); },
                                ApplyHair = (selector, family, style) => { hairWrites++; fashion.ApplyFashionShowHair(girl, selector, family, style); },
                                ApplySchoolFallback = _ => throw new Exception("Retail nonempty display pool took fallback")
                            },
                            Validate = () => { session.RequireFashionDisplayBinding(vm); if (!homeCurrent || home.IsRetired) throw new InvalidOperationException("Home retired"); }
                        });
                        var initialRandom = fixture.SourceState.CaptureRandomState();
                        LovePlusCoordinateAppearance generated = null;
                        commands.Register(65002, _ =>
                        {
                            Need(clothingWrites > 0 && hairWrites == 1 && cache.Read(1).Selector >= 0 && cache.LastHairShowStyle >= 0 && commits == 0,
                                "Replay gated490/491 or committed before33.");
                            Need(!initialRandom.SequenceEqual(fixture.SourceState.CaptureRandomState()) &&
                                session.State.CaptureRandomState().SequenceEqual(fixture.SourceState.CaptureRandomState()),
                                "Replay display did not share the actual process RNG.");
                            generated = fashion.CaptureCoordinateAppearance((uint)currentGirl);
                            return ScenarioCommandResult.Completed();
                        });
                        commands.Register(65003, _ =>
                        {
                            var visible = fashion.CaptureCoordinateAppearance((uint)currentGirl);
                            Need(shown == 1 && visible.ToNativeDescriptor().SequenceEqual((hasDescriptor ? archived : generated).ToNativeDescriptor()),
                                "Native33 skipped valid archived override or replaced FFFF normal preparation.");
                            for (uint girl = 0; girl < 3; girl++) FashionHistory(fashion, girl).Casual = visible.Copy();
                            FashionHistory(fashion, (uint)sourceGirl).Temporary = visible.Copy();
                            return ScenarioCommandResult.Completed();
                        });
                        var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 1);
                        commands.Register(65000, _ => exit == 2 ? throw new InvalidOperationException("Explicit replay fixture fault") : ScenarioCommandResult.Suspended(ticket));
                        var operations = new List<ScenarioOperation> { Call(490, 0, 19, 23), Call(491, 1), Call(65002, 2), Call(33, 3, (uint)currentGirl), Call(65003, 4) };
                        if (exit != 0) operations.Add(Call(65000, 5));
                        var status = vm.Start(Object(RootToken, operations.ToArray(), Constant(0)));
                        Need(status == (exit == 0 ? ScenarioRuntimeStatus.Completed : exit == 1 ? ScenarioRuntimeStatus.Suspended : ScenarioRuntimeStatus.Faulted),
                            "Ordinary Fashion fixture stopped at the wrong boundary.");
                        if (exit == 0) session.Complete(vm);
                        var visibleBeforeExit = fashion.CaptureCoordinateAppearance((uint)currentGirl).ToNativeDescriptor();
                        var pendingBeforeExit = JsonConvert.SerializeObject(fashion.CaptureState((uint)currentGirl));
                        var temporaryBeforeExit = FashionHistory(fashion, (uint)sourceGirl).Temporary.ToNativeDescriptor();
                        var cacheBeforeExit = cache.Capture(); var hairBeforeExit = cache.LastHairShowStyle;
                        var randomBeforeExit = fixture.SourceState.CaptureRandomState();
                        var counts = new[] { commits, changes };
                        session.Dispose(); restore.Dispose();
                        Need(visibleBeforeExit.SequenceEqual(fashion.CaptureCoordinateAppearance((uint)currentGirl).ToNativeDescriptor()) &&
                            pendingBeforeExit == JsonConvert.SerializeObject(fashion.CaptureState((uint)currentGirl)) &&
                            temporaryBeforeExit.SequenceEqual(FashionHistory(fashion, (uint)sourceGirl).Temporary.ToNativeDescriptor()) &&
                            counts.SequenceEqual(new[] { commits, changes }),
                            "Ordinary exit restored current/pending/temporary or published a new model/on event.");
                        Need(entryCasual[sourceGirl].ToNativeDescriptor().SequenceEqual(FashionHistory(fashion, (uint)sourceGirl).Casual.ToNativeDescriptor()),
                            "Ordinary exit did not restore the original Profile+34 child's casual3c.");
                        for (uint girl = 0; girl < 3; girl++) if (girl != sourceGirl)
                            Need(visibleBeforeExit.SequenceEqual(FashionHistory(fashion, girl).Casual.ToNativeDescriptor()), "Ordinary exit restored a different girl's casual.");
                        Need(cacheBeforeExit.SequenceEqual(cache.Capture()) && hairBeforeExit == cache.LastHairShowStyle &&
                            randomBeforeExit.SequenceEqual(fixture.SourceState.CaptureRandomState()), "Replay exit rewound manager caches or the global RNG.");
                        fashion.ResetCharacter((uint)currentGirl);
                        Need(ReferenceEquals(cache, fashion.ShoppingSwimwearCache(home.FashionManagerOwner, (uint)currentGirl)) &&
                            cacheBeforeExit.SequenceEqual(cache.Capture()) && hairBeforeExit == cache.LastHairShowStyle,
                            "Actor reset discarded Home Fashion show history.");
                        var newCache = fashion.ShoppingSwimwearCache(new object(), (uint)currentGirl);
                        Need(newCache.Read(1).Selector == -1 && newCache.LastHairShowStyle == -1, "New Home root inherited the retired manager's cache.");
                        Reject(() => session.RequireFashionDisplayBinding(vm), "Retired ordinary Fashion session accepted its old VM.");
                    }
                    finally { fashion.FashionCommitted -= committed; fashion.AppearanceChanged -= changed; }
                }
                home.Dispose();
            }
        }

        private static void VerifyCasualScopeBoundaries(LovePlusFashionPresentationController fashion)
        {
            var before = FashionHistory(fashion, 0); before.Casual = null;
            using (fashion.CaptureOrdinaryReplayDescriptors(0, () => true)) before.Casual = new LovePlusCoordinateAppearance { Hair = 123 };
            Need(before.Casual.Hair == 123, "Entry-absent casual backup was invented.");
            using (fashion.CaptureOrdinaryReplayDescriptors(uint.MaxValue, () => true)) before.Casual.Hair = 124;
            Need(before.Casual.Hair == 124, "Known FFFFFFFF selected an existing child.");
            using (fashion.CaptureOrdinaryReplayDescriptors(null, () => true)) before.Casual.Hair = 125;
            Need(before.Casual.Hair == 125, "Unknown Profile+34 guessed an existing child.");
            using (fashion.CaptureOrdinaryReplayDescriptors(0, () => false)) before.Casual.Hair = 126;
            Need(before.Casual.Hair == 126, "Retired Home backup overwrote the new owner.");
            using (fashion.CaptureOrdinaryReplayDescriptors(0, () => true)) before.Casual = null;
            Need(before.Casual == null, "Cleanup recreated a removed+44 child.");
        }

        private static void VerifyMissingFashionManager()
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
            new LovePlusLoverEventArchiveWriter(archive).Start(RootToken, 2, 17);
            using (var fixture = Fixture.Create(0, archive, root, 0))
            {
                var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands);
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                LovePlusFashionDisplayCommands.Bind(vm, new LovePlusFashionDisplayCommands.Inputs
                {
                    CurrentGirl = fixture.Session.ResolveFashionDisplayGirl,
                    Validate = () => fixture.Session.RequireFashionDisplayBinding(vm)
                });
                Need(vm.Start(Object(RootToken, new[] { Call(490, 0) }, Constant(0))) == ScenarioRuntimeStatus.Faulted,
                    "Ordinary replay created an inferred Fashion manager.");
            }
        }

        private static LovePlusCoordinateHistory FashionHistory(LovePlusFashionPresentationController fashion, uint girl)
        {
            var states = (Array)typeof(LovePlusFashionPresentationController).GetField("states", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fashion);
            var state = states.GetValue((int)girl);
            return (LovePlusCoordinateHistory)state.GetType().GetField("CoordinateHistory").GetValue(state);
        }

    }
}
