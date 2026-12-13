using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunRecipeInputFromCommandLine()
        {
            VerifySharedFoodReadiness();
            VerifyFoodInputReplayConsumer();
            VerifyRecipeReplay();
            LoverFoodRecipeMenuSmokeTest.RunFromCommandLine();
            RunRelationshipFoodFromCommandLine();
        }

        private static void VerifySharedFoodReadiness()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/food-ready-global-phase-native.json"));
            foreach (var row in proof["rows"])
            {
                var phase = new LovePlusFoodInputReadinessPhase((uint)row["initial_phase"]);
                using (var input = new LovePlusFoodInputSession(() => 0))
                {
                    input.BindReadinessPhase(phase); input.Execute(533, Array.Empty<uint>());
                    foreach (var frame in row["frames"])
                    {
                        input.Advance(false, false);
                        Need(phase.Value == (uint)frame["phase"] && input.Read(LovePlusFoodInputSession.Ready) == (uint)frame["ready"] &&
                            input.IsCommandComplete(533) == ((uint)frame["complete533"] != 0), "Food readiness differs from the actual global native phase.");
                    }
                    Expect<InvalidOperationException>(() => input.BindReadinessPhase(new LovePlusFoodInputReadinessPhase()));
                    input.Execute(535, Array.Empty<uint>());
                    Need(phase.Value == (uint)row["after535"]["phase"] && input.IsCommandComplete(535), "535 reset global phase or waited.");
                    input.Dispose(); var before = phase.Value;
                    Need(!input.Advance(false, false) && phase.Value == before, "Disposed input advanced the app phase.");
                }
                using (var next = new LovePlusFoodInputSession(() => 0))
                {
                    next.BindReadinessPhase(phase); next.Execute(533, Array.Empty<uint>());
                    Need(next.Read(LovePlusFoodInputSession.Ready) == 0 && phase.Value == (uint)row["after533"]["phase"], "New session reset the phase or inherited Ready1.");
                    var required = 16 - (phase.Value & 15);
                    for (uint i = 1; i <= required; i++)
                    {
                        next.Advance(false, false);
                        Need(next.IsCommandComplete(533) == (i == required), "Cross-session task waited a fresh16 frames instead of retained phase.");
                    }
                }
            }
            Debug.Log("LOVEPLUS_SHARED_FOOD_READY_PHASE_OK native-phases=6 retained-across-session/535/dispose/late-frame");
        }

        private static void VerifyFoodInputReplayConsumer()
        {
            foreach (var girl in Enumerable.Range(0, 3))
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                writer.RecordQuery(544, 9); writer.RecordQuery(552, 8); writer.RecordQuery(557, 7);
                using (var fixture = Fixture.Create(girl, archive, root, 0))
                {
                    ulong now = 0; var observed = new List<uint>(); var commands = Commands();
                    commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                    var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { }, foodInputClock: () => now);
                    var input = fixture.Session.FoodInput;
                    input.BindReadinessPhase(new LovePlusFoodInputReadinessPhase(7));
                    Need(vm.Start(Object(RootToken, new[] { Call(533, 0), Call(544, 1), Observe(2, 1), Call(555, 3, 2000),
                        Call(552, 4), Observe(5, 4), Call(535, 6), Call(557, 7, 17, 19), Observe(8, 7) }, Result(7))) ==
                        ScenarioRuntimeStatus.Suspended && input.HasOwner && ReferenceEquals(input.PendingTicket, vm.PendingTicket), "Replay533 did not create its actual task/wait owner.");
                    var ready = vm.PendingTicket;
                    for (var i = 1; i <= 9; i++) Need(input.Advance(false, false) == (i == 9), "Replay ready was completed without its actual frame boundary.");
                    Need(vm.Resume(ready, input.ResumeValue) == ScenarioRuntimeStatus.Suspended && input.Deadline == 1000000000 &&
                        observed.SequenceEqual(new uint[] { 9 }), "Recorded544 or replay555 original1000ms cap differs.");
                    now = 999999999; Need(!input.Advance(false, false), "Replay deadline completed early.");
                    var wait = vm.PendingTicket; now = 1000000000;
                    Need(input.Advance(false, false) && vm.Resume(wait, input.ResumeValue) == ScenarioRuntimeStatus.Completed &&
                        observed.SequenceEqual(new uint[] { 9, 8, 7 }) && !input.HasOwner && input.CaptureValues().Count == 0,
                        "Replay input timeout/query archive/535 teardown used a different instance or false input result.");
                    fixture.Session.Complete(vm); fixture.Session.Dispose();
                    Need(!input.Advance(false, false), "Retired replay input accepted a late frame.");
                }
            }
            Debug.Log("LOVEPLUS_REPLAY_FOOD_INPUT_CONSUMER_OK girls=3 actual533/ready/555-clock/no-touch/queries/535/retired");
        }

        internal static void VerifySharedRecipeBank(int girl, LovePlusLoverRecipeMenuBank bank, uint[] menu)
        {
            foreach (var prefetch in new byte[] { 0, 1 })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                if (prefetch == 0) writer.RecordQuery(568, 0xdede1234);
                else for (var i = 0; i < 9; i++) archive.AppendWord((ushort)(i + 1));
                using (var fixture = Fixture.Create(girl, archive, root, prefetch))
                {
                    var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands);
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { },
                        loadFood: m => m.CompleteInitialLoad(m.PendingTicket), recipeMenuBank: bank);
                    fixture.Session.FoodManager.BeginInitialize();
                    var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                    Need(vm.Start(Object(RootToken, new[] { Call(568, 0, 0) }, Result(0))) == ScenarioRuntimeStatus.Completed &&
                        vm.ReturnValue == (prefetch == 0 ? 0xdede1234u : menu[0]) &&
                        fixture.Session.FoodManager.TryReadProcessValue(0xb13d7c9b, out var actual) && actual == menu[0] &&
                        fixture.Session.FoodManager.RecipeMenu.SequenceEqual(menu) &&
                        before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                        "Actual replay failed to read the Home bank before archived override, or regenerated it without567.");
                    fixture.Session.Complete(vm);
                }
            }
        }

        private static void VerifyRecipeReplay()
        {
            var text = LovePlusFriendMailTextCatalog.LoadFromResources(); var count = 0;
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var prefetch in new byte[] { 0, 1 })
            foreach (var learned in new[] { 0, 1, 7, 106 })
            foreach (var index in new uint[] { 0, 4, 0xffffffff })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                if (prefetch == 0) { writer.RecordQuery(567, 2); writer.RecordQuery(568, 0xdede1234); }
                else for (var i = 0; i < 9; i++) archive.AppendWord((ushort)(i + 1));
                using (var fixture = Fixture.Create(girl, archive, root, prefetch))
                {
                    var state = fixture.Session.State;
                    for (uint recipe = 1; recipe <= 106; recipe++) state.WriteBitFlag(0x0400004e + recipe, recipe <= learned ? 1u : 0u);
                    var expected = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                    var menu = LovePlusLoverFoodManagerState.CollectRecipeMenu(expected);
                    var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
                    using (var scope = new LovePlusLoverDateTextScope(resolver, text))
                    {
                        var calls = 0; var counts = new List<uint>(); var commands = Commands();
                        commands.Register(65001, c => { counts.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                        var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                        fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { }, loadFood: m => m.CompleteInitialLoad(m.PendingTicket));
                        fixture.Session.FoodManager.BeginInitialize();
                        fixture.Session.FoodManager.BindRecipeMenuText(recipes =>
                        {
                            calls++;
                            for (var i = 0; i < recipes.Count; i++) scope.SetNativeSlot(24 + i, text.Resolve(0x6300, (int)recipes[i]));
                        });
                        Need(vm.Start(Object(RootToken, new[] { Call(567, 0, 0xffffffff, 0x10000), Observe(1, 0), Call(568, 2, index) }, Result(2))) ==
                            ScenarioRuntimeStatus.Completed && counts.Single() == (prefetch == 0 ? 2u : (uint)menu.Length) &&
                            vm.ReturnValue == (prefetch == 0 ? 0xdede1234u : index < menu.Length ? menu[index] : 1u) &&
                            fixture.Session.FoodManager.HasGeneratedRecipeMenu && fixture.Session.FoodManager.RecipeMenu.SequenceEqual(menu) && calls == 1,
                            "Recipe body/menu generation was replaced by saved count/index or narrowed a fulluint selection.");
                        Need(JsonConvert.SerializeObject(expected.CaptureSnapshot()) == JsonConvert.SerializeObject(state.CaptureSnapshot()), "567 changed anything except its exact full-pool global RNG draws.");
                        for (var i = 0; i < menu.Length; i++) Need(resolver.Resolve(text.Resolve(0x200, 24 + i), false).Text == text.Resolve(0x6300, (int)menu[i]), "Actual recipe6300 was not bound to its original dynamic slot.");
                        fixture.Session.Complete(vm);
                        var late = new ScenarioRuntime(state, commands);
                        Need(late.Start(Object(RootToken, new[] { Call(567, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted && calls == 1,
                            "Retired recipe query wrote its old text scope.");
                    }
                }
                count++;
            }
            foreach (var native in new uint[] { 567, 568 })
            using (var fixture = QueryFixture(0, 0))
            {
                var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                Need(vm.Start(Object(RootToken, new[] { Call((int)native, 0, native == 568 ? new uint[] { 0 } : Array.Empty<uint>()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Faulted && before == Fingerprint(fixture.Session.State, fixture.Session.Progression), "Missing menu consumer/bank fabricated a result or advanced RNG.");
                ushort first = 0;
                Need(fixture.Reader.ReadWord(ref first) && first == 1, "Unavailable recipe query consumed saved words.");
            }
            Debug.Log("LOVEPLUS_RECIPE_REPLAY_BINDING_OK cases=" + count + " whole106/RNG/6300-slots/body-before-archive/fulluint/missing-bank/consumer/cursor/retired");
        }
    }
}
