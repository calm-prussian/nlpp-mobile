using System;
using System.IO;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverLegacyMapClockSmokeTest
    {
        public static void RunRegressionsFromCommandLine()
        {
            RunCapturedSaveFromCommandLine();
            LoverClockCrossDaySmokeTest.RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            LoverClockSynchronizationTransactionSmokeTest.RunFromCommandLine();
            LoverRtcLifecycleSmokeTest.RunAll();
            NativeNameVoiceSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_LEGACY_MAP_CLOCK_REGRESSIONS_OK");
        }

        public static void RunCapturedSaveFromCommandLine()
        {
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_LEGACY_MAP_SAVE");
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("Provide an isolated captured save via LOVEPLUS_LEGACY_MAP_SAVE.");
            var original = File.ReadAllBytes(path);
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(path)));
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"));
            var host = new LovePlusStoryModeSession(loaded.Progression, loaded.ScenarioState, loaded.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
            host.EnterLoverHome();
            var target = new DateTime(2026, 10, 31, 9, 20, 0);
            host.ObserveLoverClock(target);
            Need(host.LoverCurrentDay.ObservedAt == target, "Captured legacy save clock did not reach observed time.");
            for (var index = 0; index < 112; index++)
                Need(!LovePlusFriendSpotHistory.TryReadRecord(loaded.ScenarioState, index, out _), "Unknown map history was fabricated.");
            var roundtrip = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, 1, DateTimeOffset.UnixEpoch, loaded.StoryMode))));
            var before = JsonConvert.SerializeObject(roundtrip.ScenarioState.CaptureSnapshot());
            new LovePlusStoryModeSession(roundtrip.Progression, roundtrip.ScenarioState, roundtrip.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database)).ObserveLoverClock(target);
            Need(before == JsonConvert.SerializeObject(roundtrip.ScenarioState.CaptureSnapshot()), "Same-time restored clock changed native state twice.");
            Need(Convert.ToBase64String(original) == Convert.ToBase64String(File.ReadAllBytes(path)), "Captured source save was modified.");
            Debug.Log("LOVEPLUS_CAPTURED_LEGACY_MAP_CLOCK_OK unknown-records=112 source-unchanged save-roundtrip same-time-idempotent");
        }

        private static void Need(bool success, string message)
        {
            if (!success) throw new InvalidOperationException(message);
        }
    }
}
