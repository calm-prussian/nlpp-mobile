using System;
using System.IO;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendBoundarySaveSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var path = Path.Combine(root, "build/friend-gallery-personality-forks-20260929-boundary-failure/day-79-after-61.json");
                var trials = new JArray();
                for (var i = 0; i < 2; i++)
                {
                    var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(path)));
                    var session = new LovePlusStoryModeSession(saved.Progression, saved.ScenarioState, saved.StoryMode,
                        LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources()));
                    session.SettleNormalResult();
                    if (session.AcknowledgeNormalResult() != null || saved.StoryMode.Phase != LovePlusStoryModePhase.DayComplete)
                        throw new InvalidOperationException("Unexpected source day completion");
                    LovePlusFriendModeDayEndMailResolver.Consume(saved.ScenarioState, saved.Progression);
                    session.SleepAndBuildNextDay();
                    var document = LovePlusSaveCodec.Capture(saved.Progression, saved.ScenarioState, 1,
                        DateTimeOffset.UnixEpoch, storyMode: saved.StoryMode);
                    string error = null;
                    try
                    {
                        var encoded = LovePlusSaveCodec.Serialize(document);
                        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(encoded));
                        if (LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState,
                            1, DateTimeOffset.UnixEpoch, storyMode: restored.StoryMode)) != encoded)
                            throw new InvalidOperationException("Boundary codec roundtrip changed state");
                        var resumed = new LovePlusStoryModeSession(restored.Progression, restored.ScenarioState, restored.StoryMode,
                            LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources()));
                        if (resumed.CurrentExecutingEvent.Token != session.CurrentExecutingEvent.Token)
                            throw new InvalidOperationException("Boundary restore changed selected root");
                    }
                    catch (FormatException e) { error = e.Message; }
                    trials.Add(JObject.FromObject(new { attempt = i, day = saved.Progression.Calendar.Day,
                        phase = saved.StoryMode.Phase.ToString(), has_schedule = saved.StoryMode.CurrentDaySchedule != null,
                        token = "0x" + session.CurrentExecutingEvent.Token.ToString("x16"),
                        source = session.CurrentExecutingEvent.StableEventId, error }));
                }
                Debug.Log("LOVEPLUS_BOUNDARY_SAVE_TRIALS " + trials.ToString(Newtonsoft.Json.Formatting.None));
                foreach (var trial in trials)
                    if (trial["error"].Type != JTokenType.Null) throw new InvalidOperationException("Natural boundary save rejected");
                // Accept only the explicit boundary shape, not every missing-schedule state.
                foreach (var phase in new[] { LovePlusStoryModePhase.ExecutingScenario, LovePlusStoryModePhase.ReadyToExecute,
                    LovePlusStoryModePhase.PresentingNormalResult, LovePlusStoryModePhase.DayComplete })
                {
                    var broken = LovePlusSaveCodec.Deserialize(File.ReadAllText(path));
                    broken.story_mode.phase = (int)phase;
                    broken.story_mode.current_day_schedule = null;
                    broken.story_mode.pending_followup_event = null;
                    var rejected = false;
                    try { LovePlusSaveCodec.Serialize(broken); }
                    catch (FormatException) { rejected = true; }
                    if (!rejected) throw new InvalidOperationException("Malformed missing-schedule save was accepted");
                }
                Debug.Log("LOVEPLUS_BOUNDARY_SAVE_OK trials=2 invalid=4");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }
}
