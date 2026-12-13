using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateStageClockSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var count = LoverDateStageClockComparison.Verify(root);
            VerifyHunger(root);
            var tomorrow = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_tomorrow_holiday_native.json")));
            var calendar = new LovePlusLoverCalendar(null, null, 0);
            foreach (var row in tomorrow["rows"])
                Require(calendar.IsSchoolHoliday(DateTime.Parse((string)row[0], System.Globalization.CultureInfo.InvariantCulture).AddDays(1)) == ((int)row[1] != 0),
                    "Original tomorrow school calendar differs: " + row[0]);
            var mapDoc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/map_area_native.json")));
            foreach (var run in mapDoc["runs"])
                for (var map = (int)run[0]; map <= (int)run[1]; map++)
                    Require(LovePlusMapAreaRules.Area(unchecked((uint)map)) == (int)run[2], "Original map area differs: " + map);
            var mapVm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            foreach (var row in mapDoc["dispatch"])
                Require(LoverDateScriptSmokeTest.Execute(mapVm, LoverDateScriptSmokeTest.Call(59, row["arguments"].ToObject<uint[]>())) == (uint)row["result"],
                    "59 lost signed-short map or stack order.");

            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_stage_clock_native.json")));
            foreach (var row in doc["get_hour_dispatcher"]["cases"])
            {
                var vm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
                vm.ScriptClockHour = (bool)row["script_present"] ? (byte?)row["hour_byte"] : null;
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1067)) == (uint)row["result"],
                    "1067 failed signed ScriptProcess hour dispatch.");
            }
            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0);
            appointments.SelectDate(new DateTime(2012, 1, 1, 16, 15, 0));
            appointments.SelectSpot(201);
            appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, new DateTime(2026, 7, 25, 23, 43, 29, 987));
            var date = new LovePlusLoverDateScriptState();
            var context = new LovePlusLoverDateStageContext(date, entry);
            Require(context.Clock.hour == 18 && context.Clock.minute == 0 && context.Clock.second == 29 &&
                context.Clock.millisecond == 987 && context.Clock.day == 25 && entry.RequirementClock.Hour == 16,
                "Stage clock confused requirement/appointment time or lost sub-minute fields.");
            var sink = new ResolvedBackgroundSink();
            var commands = LovePlusNativeCommands.CreateDefault(null, background: sink);
            date.Configure(commands);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            context.Bind(runtime);
            Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1067)) == 18,
                "Date stage did not bind its actual process clock.");
            foreach (var background in new[] { 100, 139, -1, 410, 65536 + 100 })
            {
                sink.Resolved = background;
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(55, 999));
                Require(date.CurrentBackground == background && runtime.ScriptBackground == background &&
                    LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(132)) ==
                    LovePlusLoverDateStageRules.Warmth(background, 7, 16),
                    "132 did not follow55's resolved background or substituted map/selector.");
            }
            var copy = LovePlusLoverDateScriptState.Restore(JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(
                JsonConvert.SerializeObject(date.CaptureSnapshot())));
            var next = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            new LovePlusLoverDateStageContext(copy, entry).Bind(next);
            Require(copy.CurrentBackground == 65636 && next.ScriptBackground == -1 &&
                LoverDateScriptSmokeTest.Execute(next, LoverDateScriptSmokeTest.Call(132)) == context.Warmth &&
                LoverDateScriptSmokeTest.Execute(next, LoverDateScriptSmokeTest.Call(1067)) == 18,
                "Next process lost the DatePlay background or restored the wrong clock.");
            copy.SetResolvedBackground(139);
            Require(date.CurrentBackground == 65636 && LoverDateScriptSmokeTest.Execute(next, LoverDateScriptSmokeTest.Call(132)) == 0,
                "Restored background aliases the previous transaction.");
            var absent = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            Require(LoverDateScriptSmokeTest.Execute(absent, LoverDateScriptSmokeTest.Call(132)) == 0 &&
                LoverDateScriptSmokeTest.Execute(absent, LoverDateScriptSmokeTest.Call(1067)) == 0,
                "Missing stage clock or Date owner fabricated a result.");
            VerifyReplayBindings(entry);
            VerifyCookingRating(entry);
            Debug.Log("LOVEPLUS_LOVER_DATE_STAGE_CLOCK_OK nativeCases=" + count +
                ";65536 map areas +38 dispatcher cases;132 resolved background,1067 process clock, cross-stage JSON restore.");
        }

        private static void VerifyHunger(string root)
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_hunger_native.json")));
            foreach (var row in doc["rows"])
            {
                var appointments = new LovePlusLoverAppointmentState();
                appointments.BeginDraft(0);
                appointments.SelectDate(new DateTime(2026, 7, 25, (int)row[0], 0, 0));
                appointments.SelectSpot(201); appointments.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, new DateTime(2026, 7, 25, 23, 0, 0));
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.hunger = (short)row[1]; snapshot.flags[0] = (byte)row[2];
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                new LovePlusLoverDateStageContext(date, entry).ConfigureHunger(commands);
                var before = JsonConvert.SerializeObject(date.CaptureSnapshot());
                var actual = LoverDateScriptSmokeTest.Execute(new ScenarioRuntime(new ScenarioGameState(), commands),
                    LoverDateScriptSmokeTest.Call(141, row[3].ToObject<uint[]>()));
                Require(actual == (uint)row[4] && before == JsonConvert.SerializeObject(date.CaptureSnapshot()),
                    "Original141 hunger/appointment clock differs: " + row);
            }
        }

        private static void VerifyReplayBindings(LovePlusLoverDateEntryContext entry)
        {
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var lover = progression.LoverMode;
                var date = new LovePlusLoverDateScriptState();
                date.SetSelectedSkills(new[] { 28, 28, 28 }); date.StoreFeeling(0, 4);
                var snapshot = date.CaptureSnapshot(); snapshot.invite_to_eat_rest = 2;
                date = LovePlusLoverDateScriptState.Restore(snapshot);
                var game = new ScenarioGameState(); game.NativeWeather.date = new LovePlusNativeDateWeatherState();
                var background = new ResolvedBackgroundSink { Resolved = 474, Raw = 11085, BackgroundOverride = 474 };
                var commands = LovePlusNativeCommands.CreateDefault(null, background: background);
                var runtime = new ScenarioRuntime(game, commands);
                var evaluation = new LovePlusLoverDateEvaluationState();
                var calendar = new LovePlusLoverCalendar(null, new DateTime(2012, 4, 9), 0);
                var stage = LovePlusLoverDateStageCommands.Configure(commands, runtime, date, evaluation, entry, lover, calendar,
                    progression.FriendMode.MailCallbacks, progression.Relationship, replay);
                var liveLevel = (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value);
                Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(857, 0, 0)) ==
                    (replay == 1 ? 4u : liveLevel), "Aggregate bindings flattened857 replay==1 into nonzero.");
                Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1076)) ==
                    (replay == 1 ? 0u : 2u), "Aggregate bindings flattened1076 replay==1 into nonzero.");
                var feeling = lover.Feeling.Value;
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(89, 1, 0));
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(138, 10, 7));
                Require(lover.Feeling == feeling + (replay == 0 ? 1 : 0) && evaluation.Points == (replay == 0 ? 7 : 0),
                    "Aggregate relationship/evaluation binding lost replay!=0 guard.");
                Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1067)) == 18 &&
                    LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(836)) == (uint)entry.DateType,
                    "Aggregate binding lost per-stage inputs.");
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(55, 11085));
                Require(stage.Process.Situation == 1 && runtime.ScriptBackground == 474,
                    "55 confused original25c with resolved25e in situation refresh");
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(214, 3));
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(601, 3));
                date.SetPart(25);
                var nextCommands = LovePlusNativeCommands.CreateDefault(null);
                var nextRuntime = new ScenarioRuntime(game, nextCommands);
                using (var nextStage = LovePlusLoverDateStageCommands.Configure(nextCommands, nextRuntime, date,
                    evaluation, entry, lover, calendar, progression.FriendMode.MailCallbacks, progression.Relationship, replay))
                {
                    Require(ReferenceEquals(stage.Process, nextStage.Process) && nextStage.Process.Situation == 1 &&
                        LoverDateScriptSmokeTest.Execute(nextRuntime, LoverDateScriptSmokeTest.Call(56)) == 474,
                        "DatePlay start replaced its process, lost background, or failed3f3a54 refresh");
                    Require(nextStage.Process.UmbrellaMode == 1,
                        "Stage25 did not restore temporary umbrella mode before starting the script");
                    nextStage.Process.SetVisibleModel(13);
                    nextStage.Process.SetBackground(139, 139);
                    Require(nextStage.Process.Situation == 3, "Visible model situation was lost after background change");
                    nextStage.Process.SetVisibleModel(null);
                    Require(nextStage.Process.Situation == 0, "Absent visible owner retained its previous model situation");
                }
            }
        }

        private static void VerifyCookingRating(LovePlusLoverDateEntryContext entry)
        {
            foreach (var scriptReplay in new byte[] { 0, 1, 2, 255 })
            foreach (var dateReplay in new[] { false, true })
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = new LovePlusLoverDateScriptState(dateReplay).CaptureSnapshot();
                snapshot.byte_4ec = 5;
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var state = new ScenarioGameState();
                state.NativeWeather.date = new LovePlusNativeDateWeatherState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var calendar = new LovePlusLoverCalendar(null, new DateTime(2012, 4, 9), 0);
                using var stage = LovePlusLoverDateStageCommands.Configure(commands, runtime, date,
                    new LovePlusLoverDateEvaluationState(dateReplay), entry, progression.LoverMode, calendar,
                    progression.FriendMode.MailCallbacks, progression.Relationship, scriptReplay);
                Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1102)) == 0 &&
                    LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1102, 4, 0)) == 2 &&
                    date.CaptureSnapshot().byte_4ec == 5, "1102 must preserve arity and cache before a valid query.");
                Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1102, 4)) ==
                    (scriptReplay == 1 ? 5u : 2u), "1102 did not use the archived byte or Manaka's original genre-4 rating.");
                Require(date.CaptureSnapshot().byte_4ec == (scriptReplay == 1 || dateReplay ? 5 : 2),
                    "1102 did not preserve the independent Date context cache write gate.");
            }
        }

        private sealed class ResolvedBackgroundSink : IScenarioBackgroundSink, IScenarioBackgroundIdentitySource,
            IScenarioBackgroundSituationSource, IScenarioOriginalBackgroundIdentitySource
        {
            public int Resolved;
            //Explicit resource-resolution observations. The displayed mirror
            //alone cannot establish either original Process background field.
            public int Raw;
            public int BackgroundOverride;
            public int CurrentRawBackground => Raw;
            public int CurrentBackgroundOverride => BackgroundOverride;
            public int CurrentScriptBackground { get; private set; } = -1;
            public int CurrentSituationBackground { get; private set; } = -1;
            public void SetBackground(uint selector, uint option0, uint option1)
            { CurrentScriptBackground = Resolved; CurrentSituationBackground = unchecked((short)selector); }
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
