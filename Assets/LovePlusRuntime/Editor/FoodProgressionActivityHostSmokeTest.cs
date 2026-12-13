using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodProgressionActivityHostSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                var live = new ScenarioGameState();
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(live);
                new LovePlusLoverStatisticsState(live).InitializeNewSave();
                live.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, 7);
                var baseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
                var transaction = new LovePlusLoverQuizTransaction(live, progression.LoverMode);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(transaction.State, commands) { RejectGenericPortableCommands = true };
                LovePlusLoverQuizContext.ConfigureStandalone(commands, vm, transaction.Lover,
                    new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate,
                        lover: transaction.Lover, nativeDateContextPresent: false));
                using var activity = new LovePlusLoverQuizActivity(commands, vm, transaction.Lover,
                    LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 11, 15)),
                    m => m.CompleteInitialLoad(m.PendingTicket), m => m.CompleteFoodsetPresentation(m.PendingTicket), () => 0);
                Need(Query(vm, 901, 3, 0) == 2 && transaction.State.ReadU8Flag(0x04000137) == 3, ref checks,
                    "Standalone Quiz did not write its own cooking skills.");
                Need(Query(vm, 918, 4) == (girl == 0 ? 2u : 0u) && Query(vm, 920, 19) == 0, ref checks,
                    "Standalone Quiz did not bind the actual relationship/Master.");
                for (var item = 418; item <= 429; item++) transaction.Lover.Inventory.status[item] = 6;
                Need(Query(vm, 920, 19) == 1, ref checks, "Quiz pair dish did not read its private inventory.");
                for (var item = 418; item <= 429; item++) transaction.Lover.Inventory.status[item] = 0;
                Need(Query(vm, 880) == 0 && LovePlusFriendTimeFlags.IsEnabled(transaction.State, 0x04000013, 37, 5, 0),
                    ref checks, "Quiz dinner did not use its actual statistics counter.");
                var control = ScenarioGameState.FromSnapshot(transaction.State.CaptureSnapshot());
                var breakfast = LovePlusLoverFoodRecord.SelectBreakfast(control, uint.MaxValue, 11);
                Need(Query(vm, 930) == breakfast && control.CaptureRandomState().SequenceEqual(transaction.State.CaptureRandomState()),
                    ref checks, "Quiz breakfast lost its captured month/shared RNG.");
                Need(JsonConvert.SerializeObject(live.CaptureSnapshot()) == baseline, ref checks,
                    "Quiz cooking escaped its uncommitted transaction.");
                transaction.Commit(vm);
                Need(live.ReadU8Flag(0x04000137) == 3 && LovePlusFriendTimeFlags.IsEnabled(live, 0x04000013, 37, 5, 0),
                    ref checks, "Completed Quiz failed to publish cooking records.");
                activity.Dispose();
                Need(vm.Start(ScriptRandomAndFoodOffsetCommandSmokeTest.Program(
                    ScriptRandomAndFoodOffsetCommandSmokeTest.Call(901, 10, 3, 0))) == ScenarioRuntimeStatus.Faulted,
                    ref checks, "Disposed Quiz accepted a late cooking command.");
            }
            var travel = LoverTravelPublicationSmokeTest.Verify(Directory.GetCurrentDirectory());
            Debug.Log("LOVEPLUS_FOOD_PROGRESSION_ACTIVITY_HOST_PASS quizContexts=3 quizChecks=" + checks +
                " travelPublicationChecks=" + travel + " actual-public-Quiz/Travel-owners/private-U8-Master/Process-clock-RNG/commit-cancel/retired; natural=0 UI=existing device=0");
        }

        private static uint Query(ScenarioRuntime vm, int native, params uint[] args) =>
            LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(native, args));
        private static void Need(bool value, ref int checks, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
