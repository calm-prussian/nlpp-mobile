using System;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScheduledQuizLifetimeSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            for (var girl = 0; girl < 3; girl++)
                foreach (var hasParent in new[] { false, true }) Verify(girl, hasParent);
            Debug.Log("LOVEPLUS_SCHEDULED_QUIZ_LIFETIME_OK checks=" + checks + " cases=6 parent-retirement/standalone-isolation/text-retention/idempotence/no-state-write");
        }

        private static void Verify(int girl, bool hasParent)
        {
            var root = new GameObject("Scheduled Quiz actual teardown"); root.SetActive(false);
            var demo = root.AddComponent<LovePlusDemoBootstrap>();
            var state = new ScenarioGameState(); var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var clock = new DateTime(2026, 10, 30, 9, 0, 0);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands);
            using var bank = new LovePlusScriptTextBank();
            bank.Write(5, "actual observed proposal"); bank.Write(24, "actual observed menu"); bank.Write(43, string.Empty);
            var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
            using var text = new LovePlusLoverDateTextScope(resolver, LovePlusFriendMailTextCatalog.LoadFromResources(), bank);
            using var activity = new LovePlusLoverQuizActivity(commands, runtime, progression.LoverMode,
                LovePlusLoverDayState.CreateFreshClock(clock), _ => { }, _ => { }, () => 0, setTextSlot: text.SetNativeSlot);
            using var parent = hasParent ? new LovePlusLoverScheduledSkinshipSession(state, progression, null, clock,
                new LovePlusLoverCalendar(LovePlusPlayerProfile.CreateDefault(), null, girl), () => 1, () => 0, _ => false) : null;
            try
            {
                Set(demo, "loverQuizActivity", activity);
                if (hasParent) { Set(demo, "scheduledInteraction", parent); Set(demo, "scheduledItemText", text); }
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Invoke(demo, "DisposeLoverRenewalSkinship");
                Need(activity.IsDisposed == hasParent,
                    hasParent ? "Completed scheduled Process retained its Quiz activity." : "Unrelated scheduled cleanup retired standalone Quiz.");
                Need(text.IsDisposed == hasParent && !bank.IsRetired,
                    "Quiz teardown cleared its parent bank or kept its retired scope.");
                Need(bank.TryRead(5, out var candidate) && candidate == "actual observed proposal" &&
                    bank.TryRead(24, out var menu) && menu == "actual observed menu" &&
                    bank.TryRead(43, out var empty) && empty == string.Empty,
                    "Quiz teardown erased retained text observations.");
                if (hasParent)
                {
                    Need(typeof(LovePlusDemoBootstrap).GetField("loverQuizActivity", Private).GetValue(demo) == null,
                        "Retired Quiz remains reachable by the update loop.");
                    var rejected = false;
                    try { activity.Costume.Start(); } catch (ObjectDisposedException) { rejected = true; }
                    Need(rejected && !activity.Costume.Advance(), "Retired Quiz timer still accepts work.");
                    rejected = false;
                    try { text.SetNativeSlot(24, "late write"); } catch (ObjectDisposedException) { rejected = true; }
                    Need(rejected, "Retired Quiz retained its text writer.");
                }
                Invoke(demo, "DisposeLoverRenewalSkinship");
                Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Quiz retirement changed state or RNG.");
            }
            finally { Invoke(demo, "StopLoverQuizUi"); UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Set(object target, string name, object value) =>
            target.GetType().GetField(name, Private).SetValue(target, value);
        private static void Invoke(object target, string name)
        {
            try { target.GetType().GetMethod(name, Private).Invoke(target, null); }
            catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); }
        }
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
