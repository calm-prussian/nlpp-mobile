using System;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateConditionContextSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var lover = progression.LoverMode;
            var profile = new LovePlusPlayerProfile("主", "公", "しゅ", "こう", 4, 14);
            var calendar = new LovePlusLoverCalendar(profile, new DateTime(2012, 4, 9), 0);
            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0);
            appointments.SelectDate(new DateTime(2012, 4, 15, 16, 0, 0));
            appointments.SelectSpot(201);
            appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments,
                new DateTime(2012, 4, 15, 22, 0, 0));
            var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
            snapshot.stage = 11; snapshot.main_map = 201; snapshot.remembered_map = 10704;
            snapshot.selected_skills = new[] { -1, -1, -1 };
            var date = LovePlusLoverDateScriptState.Restore(snapshot);
            var game = new ScenarioGameState();
            var runtime = new ScenarioRuntime(game, new NativeCommandRegistry());
            var stage = new LovePlusLoverDateStageContext(date, entry);
            var queried = 0;
            var context = new LovePlusLoverDateConditionContext(runtime, stage, date, lover, calendar,
                progression.Relationship, (background, clock) =>
                {
                    Require(clock.Hour == stage.Clock.hour && clock.Hour != entry.ExecutedAt.Hour,
                        "SpotMood received unadjusted appointment or platform time");
                    queried++;
                    return background == 2;
                });
            Require(context.ConditionDate.Hour == stage.Clock.hour && stage.Clock.hour != entry.ExecutedAt.Hour,
                "Event date did not use the current ScriptProcess clock");
            Require(context.Evaluate(161, 44, 0, 1) && !context.Evaluate(161, 5, 0, 0),
                "Location condition substituted main map for selected submap or inverted operand");
            Require(context.Evaluate(198, 43, 0, 0) && queried == 2,
                "Special-spot alias must query both original backgrounds");
            date.SetSelectedSkills(new[] { 20, 19, -1 });
            Require(!context.Evaluate(198, 43, 0, 0) && queried == 2,
                "Skill19 must win over20 without querying SpotMood");
            date.SetSelectedSkills(new[] { -1, -1, -1 });
            runtime.ScriptWeather = 2;
            game.NativeWeather.ChangeWeather(0);
            Require(context.Evaluate(55, 2, 0, 0) && !context.Evaluate(55, 0, 0, 0),
                "Date condition used global weather instead of ScriptProcess weather");
            runtime.ScriptWeather = null;
            Reject(() => context.Evaluate(55, 0, 0, 0));
            var abilities = new LovePlusPlayerAbilityState(game);
            abilities.Set(0, 255);
            Require(context.Evaluate(81, 6, 0, 0), "Initial ability grade");
            abilities.Set(0, 0);
            Require(context.Evaluate(81, 0, 0, 0), "Condition captured stale preallocation charm");
            var originalFeeling = lover.Feeling.Value;
            lover.ApplyDateFeelingDelta(10);
            Require(context.TryRead(LovePlusLoverDreamField.RelationshipFeeling, 0, out var feeling) &&
                feeling == lover.Feeling.Value && feeling != originalFeeling, "Condition captured stale relationship");
            var clone = ScenarioGameState.FromSnapshot(game.CaptureSnapshot());
            var roll = clone.NextRandom(100);
            Require(context.Evaluate(194, 0, 70, 1) == (roll < 70), "Random condition result");
            Require(JsonConvert.SerializeObject(game.CaptureSnapshot()) == JsonConvert.SerializeObject(clone.CaptureSnapshot()),
                "Date random condition must consume exactly one real transaction draw");
            Reject(() => context.Evaluate(194, 3, 0, 0));
            Reject(() => context.Evaluate(999, 0, 0, 0));
            var eventCommands = LovePlusNativeCommands.CreateDefault(null);
            var eventRuntime = new ScenarioRuntime(game, eventCommands);
            var eventContext = new LovePlusLoverDateConditionContext(eventRuntime, stage, date, lover, calendar);
            var resolver = new LovePlusLoverDateEventResolver(LovePlusFriendConditionDatabase.LoadFromResources());
            var beforeEvent = JsonConvert.SerializeObject(game.CaptureSnapshot());
            var beforeDate = JsonConvert.SerializeObject(date.CaptureSnapshot());
            LovePlusLoverDateEventCommands.Configure(eventCommands, eventRuntime, date, eventContext, resolver);
            Require(LoverDateScriptSmokeTest.Execute(eventRuntime, LoverDateScriptSmokeTest.Call(144, 0)) == 1,
                "144 must preserve arity with no Process.");
            LovePlusReviewedStateQueryCommands.Bind(eventRuntime, new LovePlusReviewedStateQueryCommands.Inputs { Replay = 1 });
            Require(LoverDateScriptSmokeTest.Execute(eventRuntime, LoverDateScriptSmokeTest.Call(144)) == 0 &&
                LoverDateScriptSmokeTest.Execute(eventRuntime, LoverDateScriptSmokeTest.Call(144, 0)) == 1 &&
                JsonConvert.SerializeObject(game.CaptureSnapshot()) == beforeEvent &&
                JsonConvert.SerializeObject(date.CaptureSnapshot()) == beforeDate,
                "144 replay without a reader must return arity without drawing RNG or changing the pending record.");
            Debug.Log("LOVEPLUS_LOVER_DATE_CONDITION_CONTEXT_OK: current clock/weather/ability/feeling, submap, skills, RNG, strict missing owners");
        }

        private static void Reject(Func<bool> action)
        {
            try { action(); }
            catch (NotSupportedException) { return; }
            throw new InvalidOperationException("Date condition silently manufactured an unavailable owner");
        }

        private static void Require(bool value, string label)
        {
            if (!value) throw new InvalidOperationException(label);
        }
    }
}
