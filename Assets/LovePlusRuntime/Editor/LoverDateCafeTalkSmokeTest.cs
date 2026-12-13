using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateCafeTalkSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            foreach (var month in new[] { 1, 4, 7, 10 })
            foreach (var level in new[] { 2, 3, 4 })
            {
                var now = new DateTime(2026, month, 15, 12, 0, 0);
                var fresh = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(
                    Application.temporaryCachePath, "lover-cafe-binding-unused")), localNowProvider: () => now);
                var progress = fresh.Progression;
                progress.LoverMode.CompleteConfession(girl, progress.Relationship((uint)girl), progress.Calendar.OriginalDate);
                progress.LoverMode.ApplyDateFeelingLevel((uint)level);
                var snapshot = LovePlusSaveCodec.Capture(progress, fresh.ScenarioState, 0, storyMode: fresh.StoryMode);
                snapshot.progression.profile_confession_date = now.AddDays(-30).ToString("O");
                var restored = LovePlusSaveCodec.Restore(snapshot);
                progress = restored.Progression;
                var state = restored.ScenarioState;
                LovePlusKissSessionCounters.TryApplyDelta(state, 10);
                var day = LovePlusLoverDayState.CreateFreshClock(now);
                var input = new LovePlusLoverDreamProgressionInput(progress, now,
                    bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                    scenarioState: state, playerProfile: restored.StoryMode.Profile, weatherAvailable: true, currentDay: day)
                    { NativeClockTime = now, IsFriendContext = false };
                var conditions = new LovePlusLoverCallingConditionContext(state, input, () => 11079,
                    now, restored.StoryMode.Profile, progress.LoverMode);
                var date = new LovePlusLoverDateScriptState();
                var talk = new LovePlusLoverDateTalkSession(state, progress.LoverMode, date);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                talk.Configure(commands, conditions);
                var scripts = new ScenarioScriptCatalog();
                var vm = new ScenarioRuntime(state, commands, scriptResolver: scripts);
                Execute(vm, Call(203));
                Require(talk.CafeToken == 0 && state.ReadBitFlag(LovePlusKissSessionCounters.CafeThresholdFlag) == 0,
                    "Missing203 argument consumed the real Kiss threshold.");
                Execute(vm, Call(203, (uint)girl));
                Require(talk.CafeToken != 0 && state.ReadBitFlag(LovePlusKissSessionCounters.CafeThresholdFlag) == 1 &&
                    LovePlusKissSessionCounters.TryRead(state, out var total, out var pending) && total == 10 && pending == 0,
                    "Cafe203 did not select from actual owners after consuming the pending threshold.");
                var selected = talk.CafeToken;
                Require(Execute(vm, Call(205)) == (LovePlusLoverCallingTalkResolver.IsNameChange(selected) ? 1u : 0u),
                    "Cafe205 classified a different token.");
                //Only the nested script body is a fixture: verify actual204 dispatch
                //and recording independently of UI/scenario completion coverage.
                var zero = new ScenarioExpression { kind = "constant", value = 0 };
                scripts.Add(new ScenarioObjectIr
                {
                    route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(selected >> 32), dispatch_route_low = (uint)selected & 0xffff0000u },
                    entry_points = new[] { new ScenarioEntryPoint { selector = (ushort)selected, target = "return" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "return", operations = Array.Empty<ScenarioOperation>(),
                        state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                        terminator = new ScenarioTerminator { op = "return", value = zero } } }
                });
                var calls = 0; vm.ScriptCallStarted += (_, __) => calls++;
                var rng = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Execute(vm, Call(204));
                Require(calls == 1 && talk.CafeToken == selected && rng == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Cafe204 rerolled or failed to call the selected script.");
                var expected = new LovePlusLoverDateScriptState(); expected.RecordEvent(selected);
                Require(JsonConvert.SerializeObject(date.CaptureSnapshot().event_recording) == JsonConvert.SerializeObject(expected.CaptureSnapshot().event_recording),
                    "Cafe204 lost the original Date event record/exclusion.");
                //Rebind the same Talk owner for the next actual stage. Its
                //previous selection cannot be called/logged by an unprepared204.
                talk.Configure(commands, conditions);
                Require(talk.CafeToken == 0 && talk.MoveToken == 0, "A new stage retained the prior process tokens.");
                Execute(vm, Call(204));
                Require(calls == 1 && JsonConvert.SerializeObject(date.CaptureSnapshot().event_recording) ==
                    JsonConvert.SerializeObject(expected.CaptureSnapshot().event_recording),
                    "An unprepared next-stage204 replayed or recorded the previous cafe token.");
                checks++;
            }
            Debug.Log("LOVEPLUS_DATE_CAFE_TALK_OK: " + checks + " actual condition-owner selections, threshold, native dispatch and pending recording; nested body is a test fixture.");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
