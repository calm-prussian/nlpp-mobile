using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverSkinshipHostSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_SKINSHIP_HOST_OK");
        }

        public static void RunAll()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_skinship_host_native.json")));
            Require(proof["rows"].Select(row => (int)row["mode"]).SequenceEqual(new[] { 1, 2, 3 }),
                "Original native1151/1134/1152 message transitions are absent.");
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.FriendMode.Complete(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), date);
            var state = new ScenarioGameState();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
            var background = (int)proof["background"];
            runtime.SpotVisitContext = new LovePlusFriendSpotVisitContext(date, 2, 0, false,
                progression.LoverMode, false) { CurrentBackground = background };
            string presented = null;
            var presentationCount = 0;
            var host = new LovePlusLoverSkinshipHost(state, progression.LoverMode,
                () => runtime.SpotVisitContext.CurrentBackground, id =>
                {
                    presented = id;
                    presentationCount++;
                });
            runtime.LoverSkinshipHost = host;
            StoryModeSpotVisitSmokeTest.Execute(runtime, 1151, new JArray());
            Require(Total(state) == 0 && !host.ProgressRequested, "Pre-scene must not produce interaction history.");
            StoryModeSpotVisitSmokeTest.Execute(runtime, 1134, new JArray());
            Require(Total(state) == 0 && host.ProgressRequested && !host.ProgressEntered,
                "Native request is not the first active interaction tick.");
            host.Close(presented);
            Require(Total(state) == 0, "Cancellation before presentation must not count.");
            StoryModeSpotVisitSmokeTest.Execute(runtime, 1134, new JArray());
            var activeId = presented;
            Require(host.RequestProgress() == activeId && presentationCount == 2,
                "Pending native request must not create a second presentation.");
            host.EnterProgress(activeId);
            host.EnterProgress(activeId);
            var nativeEntry = proof["rows"][1];
            Require(Total(state) == (ushort)nativeEntry["after"] && host.ProgressEntered,
                "Original first-tick statistic must be written exactly once.");
            for (var index = 0; index < 87; index++)
                Require(progression.LoverMode.TryReadCounter((uint)index, out var value) &&
                    value == (byte)nativeEntry["counters"][index], "Original interaction spot counter mismatch.");
            host.Close(activeId);
            Require(Total(state) == 1, "Closing after entry must retain original entry history.");

            var story = new LovePlusStoryModeState();
            story.BeginOpening(); story.CompleteOpening(); story.CompleteFriendMode();
            var json = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 0,
                DateTimeOffset.UnixEpoch, story));
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(json));
            Require(Total(restored.ScenarioState) == 1, "Original interaction count must survive full save codec.");
            for (var index = 0; index < 87; index++)
                Require(restored.Progression.LoverMode.TryReadCounter((uint)index, out var value) &&
                    value == (byte)nativeEntry["counters"][index], "Saved interaction location owner mismatch.");

            var failedPresentation = new LovePlusLoverSkinshipHost(state, progression.LoverMode,
                () => background, _ => throw new InvalidOperationException("fixture presenter failure"));
            try { failedPresentation.RequestProgress(); }
            catch (InvalidOperationException) { }
            Require(!failedPresentation.ProgressRequested && Total(state) == 1,
                "Failed presentation before entry must preserve history and allow retry.");

            runtime.LoverSkinshipHost = null;
            StoryModeSpotVisitSmokeTest.Execute(runtime, 1134, new JArray());
            Require(runtime.ReturnValue == 0 && Total(state) == 1,
                "The absent Renewal controller must preserve the native return without counting a start.");
        }

        private static ushort Total(ScenarioGameState state)
        {
            Require(LovePlusLoverActivityStatistics.TryReadSkinshipStarts(state, out var total),
                "Missing known original statistics owner.");
            return total;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Lover skinship host: " + message);
        }
    }
}
