using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Captured saves, real sleep/VM/ending binding, isolated persistence.</summary>
    public static class LovePlusFriendGraduationStateSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            FriendModePortableCommandSmokeTest.RunAll();
            StoryModeScheduledEventSmokeTest.RunFromCommandLine();
            var checks = FriendEndingQuerySmokeTest.Verify();
            Debug.Log("LOVEPLUS_FRIEND_GRADUATION_REGRESSION_OK ending-query-checks=" + checks);
        }

        public static void RunFromCommandLine()
        {
            var evidence = Environment.GetEnvironmentVariable("LOVEPLUS_GRADUATION_EVIDENCE") ??
                Path.GetFullPath("build/friend-graduation-investigation/evidence");
            var scan = LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            foreach (var input in new[] { "day100-night-backup/save01.json",
                "day101-error-save/save01.bak", "day101-error-save/save01.json" })
                Verify(evidence, input, scan, catalog);
            Debug.Log("LOVEPLUS_FRIEND_GRADUATION_STATE_OK cases=3 actual-host-binding,original-vm,sleep,codec");
        }

        private static void Verify(string evidence, string input, LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var scratch = Path.Combine(Path.GetTempPath(), "loveplus-graduation-" + Guid.NewGuid().ToString("N"));
            var holder = new GameObject("Inactive Graduation Binding Fixture");
            holder.SetActive(false);
            try
            {
                var bytes = File.ReadAllBytes(Path.Combine(evidence, input));
                Directory.CreateDirectory(scratch);
                File.WriteAllBytes(Path.Combine(scratch, "fixture.json"), bytes);
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(scratch), "fixture");
                Need(persistent.TryLoad(), input + " load");
                var session = Session(persistent);
                if (persistent.StoryMode.Phase == LovePlusStoryModePhase.DayComplete)
                {
                    Need(persistent.Progression.Calendar.Day == 99, "captured hundredth night");
                    Need(session.SleepAndBuildNextDay() == null, "graduation must not build another schedule");
                }
                Need(persistent.StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario &&
                    persistent.Progression.Calendar.Day == 100 && persistent.StoryMode.CurrentDaySchedule == null,
                    input + " actual graduation boundary");
                Need(persistent.Progression.FriendMode.IsActive && !persistent.Progression.LoverMode.IsActive,
                    "a saved pending ending must not already be completed");
                var ev = session.CurrentExecutingEvent;
                Need(ev.Token == 0x10000a0000000000ul, "real day-end producer selects p010 object0");
                persistent.BeginScheduledEventCheckpoint();
                persistent.BeginEvent(ev.StableEventId);
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                typeof(LovePlusDemoBootstrap).GetField("persistentSession", Private).SetValue(host, persistent);
                var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                mode.SetValue(host, Enum.Parse(mode.FieldType, "ScheduledEvent"));
                var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, ev.Token);
                var requests = 0;
                var neneLines = 0;
                using (var player = new LovePlusScenarioPlayerSession(route))
                {
                    var commands = player.CreateCommandRegistry();
                    // Use the production non-opening binding. The old headless
                    // helper registered extra Friend commands for every script.
                    typeof(LovePlusDemoBootstrap).GetMethod("ConfigureFriendEndingRuntime", Private)
                        .Invoke(host, new object[] { commands });
                    var runtime = new ScenarioRuntime(persistent.ScenarioState, commands,
                        new SceneDataPresentationDispatchHandler(route.Presentations, player.Presentation), route.Scripts);
                    runtime.NativeCommandExecuted += (context, result) =>
                    {
                        if (context.Operation.function_id != 301) return;
                        requests++;
                        Need(persistent.Progression.FriendMode.IsEnding &&
                            !persistent.Progression.FriendMode.IsCompleted &&
                            persistent.Progression.FriendMode.RawGameOverValue == uint.MaxValue,
                            "native301 must request ending on the same live owner and defer completion until END");
                        Need(result.ReturnValue == (uint)context.Arguments.Count, "native301 arity return");
                    };
                    player.Presentation.DialoguePresented += line =>
                    {
                        if (line.ObjectId == "lp2:script:a050:object:0017") neneLines++;
                    };
                    var status = runtime.Start(route.ScenarioObject, 0);
                    for (var steps = 0; status == ScenarioRuntimeStatus.Suspended && steps < 2048; steps++)
                    {
                        var ticket = runtime.PendingTicket;
                        status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice ? ticket.EncodeChoiceIndex(0) : 0);
                    }
                    Need(status == ScenarioRuntimeStatus.Completed, "actual p010 VM failed: " + runtime.Error);
                }
                Need(requests == 1 && neneLines > 0, "Nene farewell must play before the root's ending request");
                persistent.CompleteEvent(recordCompletion: true);
                session.CompleteScheduledEvent();
                persistent.CommitScheduledEventCheckpoint();
                Need(persistent.Progression.FriendMode.IsCompleted &&
                    persistent.StoryMode.Phase == LovePlusStoryModePhase.FriendModeCompleted &&
                    persistent.StoryMode.PendingFollowupEvent == null && persistent.StoryMode.CurrentDaySchedule == null &&
                    persistent.Progression.Calendar.Day == 100 && !persistent.Progression.LoverMode.IsActive,
                    "completion must retire graduation instead of requeueing it");
                persistent.Save();
                Need(persistent.TryLoad() && persistent.StoryMode.Phase == LovePlusStoryModePhase.FriendModeCompleted &&
                    !persistent.HasScheduledEventCheckpoint, "completed outcome must survive disk reload");
                Need(bytes.SequenceEqual(File.ReadAllBytes(Path.Combine(evidence, input))), "source evidence changed");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
                if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
            }
        }

        private static LovePlusStoryModeSession Session(LovePlusPersistentSession persistent) =>
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(
                    LovePlusFriendConditionDatabase.LoadFromResources()));

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Graduation regression: " + message);
        }
    }
}
