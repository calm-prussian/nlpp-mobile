using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDreamConditionSmokeTest
    {
        [MenuItem("LovePlus/Verify Lover Dream Conditions")]
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_DREAM_CONDITIONS_OK");
        }

        public static void RunAll()
        {
            const string evidencePath = "docs/learning/dream-natural-owner-native-v1.json";
            JObject epoch = null;
            if (File.Exists(evidencePath))
            {
                var evidence = JObject.Parse(File.ReadAllText(evidencePath));
                Require((string)evidence["code_sha256"] == LovePlusFriendSpotCountTable.CodeSha256, "Wrong original code fixture");
                var tested = 0;
                foreach (var row in (JArray)evidence["predicate_cases"])
                {
                    var state = new ScenarioGameState();
                    for (uint group = 0; group < 7; group++) LovePlusFriendSpotCounts.Clear(state, group);
                    var input = new Input();
                    input.Set(LovePlusLoverDreamField.SpotCountsAvailable, 1);
                    var context = new LovePlusLoverDreamConditionContext(state, input);
                    var selector = (short)row["selector"];
                    foreach (var observation in (JArray)row["observations"])
                    {
                        Require(context.Evaluate(selector, (uint)row["argument"], (uint)row["auxiliary"],
                            (short)row["operand"]) == (bool)observation["eligible"], "Original predicate mismatch: " + row);
                        if (selector == 221)
                            LovePlusFriendSpotCounts.RecordSpecialBackgroundVisit(state, -1,
                                (int)row["argument"] + 3, false, false);
                        else LovePlusFriendSpotCounts.Increment(state, (uint)row["group"], (int)row["spot"]);
                    }
                    tested++;
                }
                Require(tested == 51, "All authored count predicates must run");
                foreach (var row in (JArray)evidence["aging_cases"])
                {
                    var state = new ScenarioGameState();
                    state.WriteNativeValue(0xa5f60100u, (uint)row["record"]);
                    state.WriteNativeValue(0xa5f61fffu, 118);
                    LovePlusFriendSpotCounts.AdvanceNativeOwner(state, (int)row["days"], false, true);
                    Require(LovePlusFriendSpotHistory.ReadRecord(state, 0) == (uint)row["expected"],
                        "Original aging mismatch: " + row);
                    Require(LovePlusFriendSpotCounts.ReadDateCooldown(state) == (byte)row["cooldown"], "Cooldown mismatch");
                }
                foreach (var row in (JArray)evidence["selector117_date_cases"])
                {
                    var input = new Input();
                    var anchor = new DateTime(2020, 1, 1);
                    input.Set(LovePlusLoverDreamField.Owner20Date38Ticks, anchor.Ticks);
                    input.Set(LovePlusLoverDreamField.CurrentDateTicks, anchor.AddDays((int)row["elapsed_days"]).Ticks);
                    input.Set(LovePlusLoverDreamField.Owner28Counter38, (int)row["floor"]);
                    Require(new LovePlusLoverDreamConditionContext(new ScenarioGameState(), input)
                        .Evaluate(117, 365, 0, 2) == (bool)row["eligible"], "Original date/floor mismatch");
                }
                epoch = (JObject)evidence["selector217_epoch"];
            }
            else
            {
                Debug.Log("LOVEPLUS_LOVER_DREAM_CONDITIONS_SKIP_FIXTURE: omitted " + evidencePath);
            }
            VerifyUnknownAndDateWrite();
            VerifyLiveInputs(epoch);
            VerifySkipCalendarAndScheduleMainSelectors();
        }

        private static void VerifySkipCalendarAndScheduleMainSelectors()
        {
            var state = new ScenarioGameState();
            state.WriteU8Flag(0x03000016u, 1);
            state.WriteBitFlag(0x940005c8u, 1);
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2026, 4, 10, LovePlusOriginalCalendarDateSeed.Id));
            progression.LoverMode.ApplyKnownDateAdvance(
                new LovePlusOriginalCalendarDate(2026, 4, 15, LovePlusOriginalCalendarDateSeed.Id));
            var holidayThursday = new DateTime(2026, 12, 31, 12, 0, 0);
            var day = LovePlusLoverDayState.CreateImportedClock(holidayThursday, holidayThursday, 520);
            var profile = LovePlusPlayerProfile.CreateDefault();

            // RTM live calendar context (Context+b9 = 1, Context+04 != NULL): Dec 31 is winter vacation holiday.
            var rtmInput = new LovePlusLoverDreamProgressionInput(progression, holidayThursday,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                scenarioState: state, playerProfile: profile, currentDay: day, calendarEnabled: true)
            {
                IsFriendContext = false,
                IgnoreFixedStudySessionCapacity = true
            };
            var rtmContext = new LovePlusLoverDreamConditionContext(state, rtmInput);
            Require(!rtmContext.Evaluate(44, 7, 0, 0) && rtmContext.Evaluate(44, 10, 0, 0),
                "RTM winter vacation Thursday must be treated as a school holiday by selector 44.");
            Require(rtmContext.Evaluate(120, 1, 0, 0) && !rtmContext.Evaluate(120, 0, 0, 0),
                "RTM context must report live calendar mode for selector 120.");
            Require(!rtmContext.Evaluate(222, 1, 0, 0),
                "Schedule RTM leaves Context+91 at 0 for selector 222.");

            // Skip context (4c17b4: Context+b9 = 0, Context+04 = NULL): simulated Mon-Fri are always non-holiday school days.
            var previousSlots = new[]
            {
                new LovePlusLoverSchedulePlanSlotSnapshot(),
                new LovePlusLoverSchedulePlanSlotSnapshot(),
                new LovePlusLoverSchedulePlanSlotSnapshot
                {
                    category = 12,
                    grade = 3,
                    event_state = new LovePlusLoverSchedulePlanEventSnapshot { type = 3, subtype = 13, token = 1 }
                },
                new LovePlusLoverSchedulePlanSlotSnapshot()
            };
            var skipInput = new LovePlusLoverDreamProgressionInput(progression, holidayThursday,
                dayKind: (int)DayOfWeek.Thursday,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                scenarioState: state, playerProfile: profile, currentDay: day, calendarEnabled: false)
            {
                PreviousActionOwner = previousSlots,
                NativeClockTime = holidayThursday,
                IsFriendContext = false,
                IgnoreFixedStudySessionCapacity = false
            };
            var skipContext = new LovePlusLoverDreamConditionContext(state, skipInput);
            Require(skipContext.Evaluate(44, 7, 0, 0) && !skipContext.Evaluate(44, 10, 0, 0),
                "Skip simulated Thursday must match weekday non-holiday (arg 7) even when EntryClock is Dec 31.");
            var skipSunday = new LovePlusLoverDreamConditionContext(state,
                new LovePlusLoverDreamProgressionInput(progression, holidayThursday,
                    dayKind: (int)DayOfWeek.Sunday,
                    bitFlagsAvailable: true, byteFlagsAvailable: true,
                    scenarioState: state, playerProfile: profile, currentDay: day, calendarEnabled: false)
                { IsFriendContext = false, IgnoreFixedStudySessionCapacity = false });
            Require(!skipSunday.Evaluate(44, 7, 0, 0) && skipSunday.Evaluate(44, 10, 0, 0),
                "Skip simulated Sunday must remain a holiday for selector 44.");
            Require(!skipContext.Evaluate(38, 38, 1, 0) && !skipContext.Evaluate(39, 50, 1, 0) &&
                !skipContext.Evaluate(40, 118, 0, 0) && !skipContext.Evaluate(40, 118, 0, 1) &&
                skipContext.Evaluate(41, 76, 0, 0) && skipContext.Evaluate(41, 76, 0, 1) &&
                !skipContext.Evaluate(42, 38, 7, 3) && !skipContext.Evaluate(52, 50, 1, 0),
                "Absent Context+04 Calendar in Skip must return 405f54/72ae30/72b4f0/72b824 NULL fallbacks.");
            Require(!skipContext.Evaluate(120, 1, 0, 0) && skipContext.Evaluate(120, 0, 0, 0),
                "Skip context must report Context+b9 == 0 for selector 120.");

            // Newly implemented schedule_main selectors: 100, 184, 222, 230, 254, 296.
            Require(!skipContext.Evaluate(100, 0, 0, 0) && !skipContext.Evaluate(100, 3, 0, 0),
                "Selector 100 must be false when Player personality change byte +28 is 0.");
            progression.FriendMode.MailCallbacks.Add1C(200);
            Require(progression.FriendMode.MailCallbacks.TryAdvancePersonality() &&
                progression.FriendMode.MailCallbacks.PersonalityChange > 0,
                "Player personality change fixture did not advance +28.");
            var changeCode = progression.FriendMode.MailCallbacks.PersonalityChange.Value;
            Require(skipContext.Evaluate(100, (uint)(changeCode - 1), 0, 0) &&
                !skipContext.Evaluate(100, (uint)(changeCode % 4), 0, 0),
                "Selector 100 must match Player personality change code 1..4 at *(Player+38)+28.");
            Require(skipContext.Evaluate(184, 5, 0, 0) && skipContext.Evaluate(184, 1, 0, 2),
                "Selector 184 must compare Lover DaysSinceCounterReset.");
            Require(skipContext.Evaluate(222, 1, 0, 0) && !skipContext.Evaluate(222, 0, 0, 0),
                "Selector 222 in Skip must detect subtype 13 on previous slot 2.");
            Require(skipContext.Evaluate(230, 1, 0, 0) && !skipContext.Evaluate(230, 0, 0, 0) &&
                !skipContext.Evaluate(230, 1, 0, 1),
                "Selector 230 must test byte flag 0x03000016 == 1 with argument/operand inversion.");
            Require(skipContext.Evaluate(254, 0, 0, 0) && skipContext.Evaluate(254, 4, 2, 0),
                "Selector 254 must evaluate 2616c8 cooking rating (including Manaka sweets baseline 2).");
            Require(skipContext.Evaluate(296, 0, 1, 0) && !skipContext.Evaluate(296, 1, 1, 0) &&
                skipContext.Evaluate(296, 4, 1, 0) && !skipContext.Evaluate(296, 3, 1, 0),
                "Selector 296 must evaluate DAT_007c8f38 obento tutorial SINF bitflag groups.");
        }

        private static void VerifyLiveInputs(JObject epoch)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(1, progression.Relationship(1), progression.Calendar.OriginalDate);
            var input = new LovePlusLoverDreamProgressionInput(progression, new DateTime(2020, 1, 1, 23, 0, 0));
            Require(input.TryRead(LovePlusLoverDreamField.SelectedGirl, 0, out var girl) && girl == 1,
                "Active owner must provide the selected girl.");
            Require(input.TryRead(LovePlusLoverDreamField.RelationshipFeeling, 1, out var feeling) && feeling == 128,
                "Selected Lover feeling must use the independent initialized record.");
            Require(input.TryRead(LovePlusLoverDreamField.TransientCounter, 0, out var counter) && counter == 0,
                "Native constructor counters should be available.");
            var context = new LovePlusLoverDreamConditionContext(new ScenarioGameState(), input);
            foreach (short selector in new short[] { 18, 55, 81, 117, 146, 150, 151, 186, 203, 204, 220, 229 })
                Require(!context.TryEvaluate(selector, 0, 0, 0, out _, out _),
                    "Live adapter manufactured missing owner for selector " + selector);
            if (epoch != null)
            {
                foreach (var row in (JArray)epoch["predicate_cases"])
                {
                    var date = DateTime.ParseExact((string)row["date"], "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture);
                    var dated = new LovePlusLoverDreamConditionContext(new ScenarioGameState(),
                        new LovePlusLoverDreamProgressionInput(progression, date));
                    Require(dated.Evaluate(217, (uint)row["argument"], (uint)row["auxiliary"],
                        (short)row["operand"]) == (bool)row["eligible"], "Original epoch boundary mismatch.");
                }
            }
            progression.LoverMode.SuspendForFriendReplay();
            Require(input.TryRead(LovePlusLoverDreamField.SelectedGirl, 0, out girl) && girl == -1,
                "Retained mode3 Lover record must not become an active partner.");
            Require(input.TryRead(LovePlusLoverDreamField.RelationshipFeeling, 1, out feeling) &&
                feeling == progression.Relationship(1).Feeling, "Mode3 must read the Friend relationship.");
        }

        private static void VerifyUnknownAndDateWrite()
        {
            var input = new Input();
            var context = new LovePlusLoverDreamConditionContext(new ScenarioGameState(), input);
            foreach (short selector in new short[] { 55, 81, 117, 150, 151, 185, 186, 203, 204, 217, 220 })
            {
                Require(!context.TryEvaluate(selector, 0, 0, 0, out var result, out var diagnostic), "Unknown owner silently evaluated");
                Require(!result && !string.IsNullOrWhiteSpace(diagnostic), "Missing original owner diagnostic");
            }
            input.Set(LovePlusLoverDreamField.CurrentDateTicks, new DateTime(2020, 1, 1).Ticks);
            input.Set(LovePlusLoverDreamField.Owner20Date38Ticks, new DateTime(2020, 1, 2).Ticks);
            input.Set(LovePlusLoverDreamField.Owner28Counter38, 0);
            Require(context.Evaluate(117, 7, 0, 0), "Negative original date must establish floor7");
            Require(input.TryRead(LovePlusLoverDreamField.Owner28Counter38, 0, out var floor) && floor == 7,
                "117 must write its real mutable floor");
            input.Set(LovePlusLoverDreamField.CurrentHour, 23);
            Require(context.Evaluate(35, 10, 0, 0), "Lover night checks hours21..23, not Friend slot+2");
            input.Set(LovePlusLoverDreamField.CurrentHour, 20);
            Require(!context.Evaluate(35, 10, 0, 0), "20h is outside original night range");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class Input : ILovePlusLoverDreamConditionInput
        {
            private readonly Dictionary<Tuple<LovePlusLoverDreamField, int>, long> fields =
                new Dictionary<Tuple<LovePlusLoverDreamField, int>, long>();
            public void Set(LovePlusLoverDreamField field, long value) => TryWrite(field, 0, value);
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value) =>
                fields.TryGetValue(Tuple.Create(field, index), out value);
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value)
            {
                fields[Tuple.Create(field, index)] = value;
                return true;
            }
        }
    }
}
