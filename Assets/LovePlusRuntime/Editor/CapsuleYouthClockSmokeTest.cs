using System;
using System.IO;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class CapsuleYouthClockSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            LoverHomeYouthCacheSmokeTest.RunFromCommandLine();
            LoverHomeSecondarySmokeTest.RunFromCommandLine();
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-youth-clock-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                for (var girl = 0; girl < 3; girl++) VerifyBoundary(root, directory, girl);
            }
            finally { Directory.Delete(directory, true); }
            Debug.Log("LOVEPLUS_CAPSULE_YOUTH_CLOCK_OK: " + checks + " Event-clock/immutable-cache/checkpoint/legacy checks");
        }

        private static void VerifyBoundary(string root, string directory, int girl)
        {
            var now = new DateTime(2027, 5, 17, 12, 0, 0);
            var store = new LovePlusJsonSaveStore(directory);
            var name = $"save{girl + 1:00}";
            var persistent = CapsuleAssociationSmokeTest.BuildNormalSource(root, store, name, girl);
            var state = persistent.ScenarioState;
            var input = new LovePlusLoverDreamProgressionInput(persistent.Progression, now,
                bitFlagsAvailable: true, scenarioState: state) { NativeClockTime = now };
            var context = new LovePlusLoverDreamConditionContext(state, input);
            var candidates = LovePlusLoverSleepEventResolver.LoadFromResources().CollectRefine("refine_condition_youthful", context.Evaluate);
            Need(candidates.Count > 0, "actual refine has Youth metadata");
            var cache = new LovePlusLoverHomeYouthCache(); var draws = 0;
            var pool = new[] { candidates[0], candidates[0] }; //explicit two-item selection component.
            var source = cache.Refresh(now.AddMilliseconds(123), girl, pool, n => { draws++; return 0; }, true);
            var chosenClock = LovePlusCapsuleHistory.EncodeClock(now.AddMilliseconds(123));
            Need(source.NativeClock == chosenClock && source.Copy().NativeClock == chosenClock, "native descriptor copies actual clock including milliseconds");
            var refreshed = cache.Refresh(now.AddMilliseconds(456), girl, pool, n => { draws++; return 0; }, false);
            Need(draws == 1 && refreshed.Token == source.Token && refreshed.NativeClock == chosenClock + 333 && source.NativeClock == chosenClock,
                "same cached token refreshes clock without rerolling/mutating prior descriptor");
            var staged = cache.Copy(); staged.Refresh(now.AddMilliseconds(999), girl, pool, n => { draws++; return 0; }, false);
            Need(refreshed.NativeClock == chosenClock + 333, "discarded staged refresh cannot mutate committed descriptor");
            var host = Host(persistent);
            host.BeginLoverHomeSecondary(source);
            persistent.BeginLoverHomeSecondaryCheckpoint(); persistent.Save();
            Need(persistent.StoryMode.PendingFollowupEvent.NativeClock == chosenClock, "actual pending owner has frozen menu selection clock");
            //The visible menu refreshed after a failed/suspended save. Retrying
            //the same token must retain the existing descriptor, not this clock.
            host.BeginLoverHomeSecondary(refreshed);
            Need(persistent.StoryMode.PendingFollowupEvent.NativeClock == chosenClock, "same-token Begin retry keeps actual pending descriptor");
            Need(persistent.RollbackScheduledEventCheckpoint(), "actual restart checkpoint rollback");
            Need(persistent.StoryMode.PendingFollowupEvent.NativeClock == chosenClock, "rollback keeps raw selected Event clock, not later Home observation");
            persistent.BeginLoverHomeSecondaryCheckpoint(); persistent.Save();
            Need(persistent.TryLoad() && persistent.StoryMode.PendingFollowupEvent.NativeClock == chosenClock, "saved restart restores Event clock independently");
            host = Host(persistent); host.BeginLoverHomeSecondary(refreshed);
            Need(persistent.StoryMode.PendingFollowupEvent.NativeClock == chosenClock, "reloaded retry does not replace saved descriptor");

            var document = persistent.Save();
            //Real old pending records lack this field. Both explicit null and
            //absence stay unknown; real zero is the SDK epoch, not absence.
            var token = JObject.FromObject(document);
            //Restore correctly prefers the independent restart checkpoint.
            //Its missing byte cannot inherit the top-level live document.
            var restoring = token["scheduled_event_checkpoint"] as JObject ?? token;
            var pending = (JObject)restoring["story_mode"]["pending_followup_event"];
            Need(pending != null, "saved pending descriptor path");
            pending.Remove("native_clock");
            var legacy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(token.ToString()));
            Need(legacy.StoryMode.PendingFollowupEvent.NativeClock == null, "missing legacy clock does not inherit current Home/date");
            foreach (var value in new long?[] { null, 0, -1, chosenClock, long.MinValue, long.MaxValue })
            {
                pending["native_clock"] = value.HasValue ? new JValue(value.Value) : JValue.CreateNull();
                var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(token.ToString()));
                Need(loaded.StoryMode.PendingFollowupEvent.NativeClock == value && loaded.StoryMode.PendingFollowupEvent.Copy().NativeClock == value,
                    "raw nullable Event clock survives JSON/Copy without date normalization");
            }
        }

        private static LovePlusStoryModeSession Host(LovePlusPersistentSession session) =>
            new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode, LovePlusStoryModeDemoContent.Create());
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
