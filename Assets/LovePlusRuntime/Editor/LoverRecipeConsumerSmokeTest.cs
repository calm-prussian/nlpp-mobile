using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverRecipeConsumerSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunFoodRecipeChecksFromCommandLine();
            //The retained broad movie/archive chain runs only on this entry.
            LoverEventReplaySmokeTest.RunRecipeInputFromCommandLine();
        }

        public static void RunFoodRecipeChecksFromCommandLine()
        {
            for (var girl = 0; girl < 3; girl++)
            {
                VerifyManager(girl);
                VerifyQuiz(girl);
            }
            Require(LoverTravelSessionSmokeTest.Verify(Directory.GetCurrentDirectory(), verifyRecipes: true) == 9,
                "Travel recipe components did not cover all girls/kinds.");
            LoverFoodRecipeMenuSmokeTest.RunFromCommandLine();
            ScheduledFoodSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_RECIPE_CONSUMERS_OK girls=3 travel=9 TRB6300/slots/RNG/unknown-bank/VM-generation/dispose/partial-output");
        }

        private static void VerifyManager(int girl)
        {
            var state = new ScenarioGameState(); Learned(state, 7);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var slots = new Dictionary<int, string>();
            using (var manager = new LovePlusLoverFoodManagerState(null, (uint)girl,
                m => m.CompleteInitialLoad(m.PendingTicket), _ => { }, () => { }))
            {
                manager.Configure(commands, vm); manager.BeginInitialize();
                Require(Execute(vm, Call(568, 7, 0)) == 2, "Non-query arity required an unobserved bank.");
                var before = Fingerprint(state); var rejected = false;
                try { manager.ReadRecipeMenu(0); } catch (NotSupportedException) { rejected = true; }
                Require(rejected && before == Fingerprint(state), "Unobserved menu became a fresh empty bank.");
                manager.BindRecipeMenuTextSlots((slot, text) => slots[slot] = text);
                Execute(vm, Call(566, 17));
                VerifyMenu(manager, vm, slots);
                NativeCommandContext oldContext = null;
                commands.Register(65001, c => { oldContext = c; return ScenarioCommandResult.Completed(); });
                Execute(vm, Call(65001, 0));
                var retained = new Dictionary<uint, NativeCommandHandler>();
                foreach (var id in new uint[] { 566, 567, 568 })
                { Require(commands.TryGetHandler(id, out var h), "Missing recipe handler."); retained.Add(id, h); }
                var menu = manager.RecipeMenu.ToArray(); manager.Release(); manager.BeginInitialize();
                var nextCommands = LovePlusNativeCommands.CreateDefault(null);
                var next = new ScenarioRuntime(state, nextCommands) { RejectGenericPortableCommands = true };
                manager.Configure(nextCommands, next);
                Require(Execute(next, Call(568, 0)) == 0 && !next.ProcessKvs.ContainsKey(0xb13d7c9b),
                    "A new Process inherited a result slot registered before binding.");
                manager.BeginInitialize(); //Register this new Process, not its predecessor.
                Require(manager.MenuSelector == 17 && menu.SequenceEqual(manager.RecipeMenu) &&
                    Execute(next, Call(568, 0)) == menu[0], "Same DrawProcess lost its bank/selector across process binding.");
                before = Fingerprint(state);
                foreach (var h in retained.Values) Reject(() => h(oldContext));
                var foreign = new ScenarioRuntime(state, nextCommands);
                Require(foreign.Start(Script(567)) == ScenarioRuntimeStatus.Faulted && before == Fingerprint(state),
                    "Foreign/old VM changed the menu or RNG.");
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Timer);
                nextCommands.Register(65002, _ => ScenarioCommandResult.Suspended(ticket));
                Require(next.Start(Script(65002)) == ScenarioRuntimeStatus.Suspended, "Pending fixture did not suspend.");
                Reject(() => manager.Configure(new NativeCommandRegistry(), new ScenarioRuntime(state, new NativeCommandRegistry())));
                Require(next.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed && Execute(next, Call(568, 0)) == menu[0],
                    "Rejected rebinding retired the current handler.");
                Learned(state, 2);
                var expected = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                var expectedMenu = LovePlusLoverFoodManagerState.CollectRecipeMenu(expected);
                var error = new InvalidOperationException("actual recipe slot failure");
                manager.BindRecipeMenuTextSlots((_, __) => throw error);
                Require(next.Start(Script(567)) == ScenarioRuntimeStatus.Faulted && ReferenceEquals(next.Error, error) &&
                    next.PendingTicket == null && manager.RecipeMenu.SequenceEqual(expectedMenu) &&
                    Fingerprint(state) == Fingerprint(expected), "Output failure rolled back original bank/RNG ordering or left a ticket.");
                manager.Dispose(); before = Fingerprint(state);
                foreach (var h in retained.Values) Reject(() => h(oldContext));
                Reject(() => manager.BindRecipeMenuTextSlots((_, __) => { }));
                Require(before == Fingerprint(state), "Retired recipe input changed state.");
            }
        }

        private static void VerifyQuiz(int girl)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var state = new ScenarioGameState(); Learned(state, 106);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            LovePlusLoverQuizContext.ConfigureStandalone(commands, vm, progression.LoverMode,
                new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate, lover: progression.LoverMode,
                    nativeDateContextPresent: false));
            var slots = new Dictionary<int, string>();
            using (var activity = new LovePlusLoverQuizActivity(commands, vm, progression.LoverMode,
                LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 11, 1, 12, 0, 0)),
                m => m.CompleteInitialLoad(m.PendingTicket), _ => { }, () => 0,
                setTextSlot: (slot, text) => slots[slot] = text))
            {
                activity.FoodManager.BeginInitialize(); VerifyMenu(activity.FoodManager, vm, slots);
                activity.Dispose(); var before = Fingerprint(state);
                Require(vm.Start(Script(567)) == ScenarioRuntimeStatus.Faulted && before == Fingerprint(state),
                    "Disposed Quiz recipe handler remained active.");
            }
        }

        public static void VerifyTravel(LovePlusLoverTravelSession session)
        {
            Learned(session.State, 7);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
            var slots = new Dictionary<int, string>();
            session.ConfigureFood(commands, vm, session.Departure, null,
                m => m.CompleteInitialLoad(m.PendingTicket), _ => { }, _ => { }, () => 0,
                setTextSlot: (slot, text) => slots[slot] = text);
            session.FoodManager.BeginInitialize(); VerifyMenu(session.FoodManager, vm, slots);
            var menu = session.FoodManager.RecipeMenu.ToArray();
            var nextCommands = LovePlusNativeCommands.CreateDefault(null);
            var next = new ScenarioRuntime(session.State, nextCommands) { RejectGenericPortableCommands = true };
            session.ConfigureFood(nextCommands, next, session.Departure.AddHours(1), null,
                _ => { }, _ => { }, _ => { }, () => 0, setTextSlot: (slot, text) => slots[slot] = text);
            session.FoodManager.BeginInitialize(); //This isolated new VM has its own KVS.
            var before = Fingerprint(session.State);
            Require(menu.SequenceEqual(session.FoodManager.RecipeMenu) && Execute(next, Call(568, 0)) == menu[0] &&
                before == Fingerprint(session.State), "Travel stage rebinding lost actual menu without567.");
            Require(vm.Start(Script(567)) == ScenarioRuntimeStatus.Faulted && before == Fingerprint(session.State),
                "Travel accepted an old-stage recipe command.");
        }

        private static void VerifyMenu(LovePlusLoverFoodManagerState manager, ScenarioRuntime vm, Dictionary<int, string> slots)
        {
            var expected = ScenarioGameState.FromSnapshot(vm.GameState.CaptureSnapshot());
            var menu = LovePlusLoverFoodManagerState.CollectRecipeMenu(expected);
            Require(Execute(vm, Call(567)) == menu.Length && menu.SequenceEqual(manager.RecipeMenu) &&
                Fingerprint(vm.GameState) == Fingerprint(expected), "Recipe generation or full-pool RNG differs.");
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            for (var i = 0; i < menu.Length; i++)
                Require(slots.TryGetValue(24 + i, out var label) && label == text.Resolve(0x6300, (int)menu[i]),
                    "Actual activity did not write its TRB6300/slot24 recipe labels.");
            Require(Execute(vm, Call(568, uint.MaxValue)) == 1, "Full-width recipe index was narrowed.");
        }
        private static void Learned(ScenarioGameState state, uint count)
        { for (uint i = 1; i <= 106; i++) state.WriteBitFlag(0x0400004e + i, i <= count ? 1u : 0u); }
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static ScenarioObjectIr Script(int id)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { Call(id) },
                    state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
        }
        private static void Reject(Action action)
        { var rejected = false; try { action(); } catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Expired recipe binding was accepted."); }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
