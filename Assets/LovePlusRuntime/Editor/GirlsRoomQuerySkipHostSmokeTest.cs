using System;
using System.IO;
using System.Reflection;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Real new-save, Home, Skip resolver and BindRuntime owners.
    /// Query bodies, prior visits, style and process replacement are explicit
    /// component inputs; this does not run the naturally selected full script,
    /// establish natural937 eligibility, render UI or exercise device input.</summary>
    public static class GirlsRoomQuerySkipHostSmokeTest
    {
        private static int checks, cases;

        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_REFERENCE_ROOT");
            if (string.IsNullOrWhiteSpace(root)) root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var resource = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime");
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(resource,
                "FriendMode/condition_database.bytes")));
            var resolver = new LovePlusLoverScheduleEventResolver(new LovePlusLoverSleepEventResolver(database,
                File.ReadAllBytes(Path.Combine(resource, "LoverMode/sleep_refine.bytes"))));
            for (var girl = 0; girl < 3; girl++) VerifyGirl(database, resolver, girl);
            Debug.Log("LOVEPLUS_GIRLSROOM_QUERY_SKIP_HOST_PASS checks=" + checks + " cases=" + cases +
                " three-girl/real-new-save-Home-Skip-resolver/actual-BindRuntime/355-working-Map/372-style-FF-2-3/" +
                "visit-projection-rebuild/foreign-VM/replaced-Session-Process/CompleteOriginalScript/retired-old-VM/source-isolation;" +
                " controlled-query-body-history-style-process=1 natural-selected-script=0 natural937=0 UI=0 device=0");
        }

        private static void VerifyGirl(LovePlusFriendConditionDatabase database,
            LovePlusLoverScheduleEventResolver resolver, int girl)
        {
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-room-query-skip-" + Guid.NewGuid().ToString("N"));
            try
            {
                var now = new DateTime(2026, 11, 11, 8, 0, 0);
                var confession = now.AddDays(-7);
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), localNowProvider: () => now);
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(girl);
                persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(confession.Year, confession.Month, confession.Day,
                        LovePlusOriginalCalendarDateSeed.Id));
                //This fixture enters after the confession coda. Its separate
                //Profile date is a controlled observation, not inferred by355/372.
                typeof(LovePlusProgressionState).GetMethod("RecordProfileConfessionDate", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(persistent.Progression, new object[] { (uint)girl, confession });
                persistent.StoryMode.CompleteFriendMode();
                var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                    LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                host.InitializeLoverHome(observedTime: now);
                var visits = 7 + girl;
                for (var count = 0; count < visits; count++)
                    LovePlusFriendSpotCounts.RecordSpecialBackgroundVisit(persistent.ScenarioState, 6, girl + 3, false, false);
                var baseline = persistent.Save();
                var source = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) +
                    JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 0, DateTimeOffset.UnixEpoch));
                var skip = new LovePlusSkipSession(baseline, now, resolver, () => now);
                skip.BeginAction();
                Need(skip.HasPendingScript && skip.Token != 0, "The actual Skip resolver did not produce a pending script: girl=" + girl);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(skip.State, commands) { RejectGenericPortableCommands = true };
                skip.BindRuntime(commands, vm);
                Need(skip.ScriptProcess != null, "Actual Skip BindRuntime did not create its Process.");

                //Work on the actual isolated Map. The live source must still
                //retain its prior count, so borrowing it cannot pass this test.
                LovePlusFriendSpotCounts.RecordSpecialBackgroundVisit(skip.State, 6, girl + 3, false, false);
                var lover = skip.Progression.LoverMode;
                lover.Appearance.style_263 = -1;
                var before = Fingerprint(skip);
                Need(Execute(vm, Call(355, (uint)girl)) == (uint)visits + 1 &&
                    Execute(vm, Call(372, (uint)girl)) == 1,
                    "Skip queries did not read their actual working Map and constructorFF style.");
                Need(Fingerprint(skip) == before, "Skip queries changed Map, relationship, KVS or RNG.");
                lover.Appearance.style_263 = 2;
                Need(Execute(vm, Call(372, (uint)girl)) == 0, "Actual Skip style2 did not return0.");
                lover.Appearance.style_263 = 3;
                Need(Execute(vm, Call(372, (uint)girl)) == 1, "Actual Skip style3 did not return1.");

                //The visit projection can be rebuilt independently from this
                //same Process/Map lifetime, including another date projection.
                var next = now.AddDays(1);
                vm.SpotVisitContext = new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(
                    next.Year, next.Month, next.Day, LovePlusOriginalCalendarDateSeed.Id),
                    lover: lover, nativeDateContextPresent: false);
                Need(Execute(vm, Call(355, (uint)girl)) == (uint)visits + 1 &&
                    Execute(vm, Call(372, (uint)girl)) == 1,
                    "A rebuilt visit/date projection incorrectly retired actual Skip queries.");

                var foreign = new ScenarioRuntime(skip.State, commands) { RejectGenericPortableCommands = true };
                NeedFault(foreign, 355, girl, "foreign VM");
                NeedFault(foreign, 372, girl, "foreign VM");

                var process = skip.ScriptProcess;
                //Explicit lifetime seam: simulate the Session's actual owner
                //being replaced. Runtime.LoverScriptProcess is not the owner
                //of this existing standalone Skip adapter.
                var processProperty = typeof(LovePlusSkipSession).GetProperty("ScriptProcess");
                processProperty.SetValue(skip, new LovePlusLoverScriptProcessState());
                NeedFault(vm, 355, girl, "replaced Session Process");
                NeedFault(vm, 372, girl, "replaced Session Process");
                processProperty.SetValue(skip, process);
                Need(Execute(vm, Call(355, (uint)girl)) == (uint)visits + 1 &&
                    Execute(vm, Call(372, (uint)girl)) == 1,
                    "Restoring the controlled Process fixture did not restore its real binding.");

                //The final component body has reached VM END. Settle through
                //the actual Skip session, without publishing to the live save.
                Need(vm.Status == ScenarioRuntimeStatus.Completed, "The query component body did not finish.");
                skip.CompleteOriginalScript();
                Need(!skip.HasPendingScript && skip.Plan.CurrentSlot == 1,
                    "Actual CompleteOriginalScript did not retire the pending Skip slot.");
                before = Fingerprint(skip);
                NeedFault(vm, 355, girl, "completed old VM");
                NeedFault(vm, 372, girl, "completed old VM");
                Need(Fingerprint(skip) == before, "Retired Skip queries changed the completed working roots.");
                Need(LovePlusFriendSpotCounts.ReadAggregate(persistent.ScenarioState, 0, girl + 3) == visits &&
                    source == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) +
                        JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 0, DateTimeOffset.UnixEpoch)),
                    "Skip room-query component leaked its working Map or relationship into live roots.");
                cases++;
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        private static string Fingerprint(LovePlusSkipSession skip) =>
            JsonConvert.SerializeObject(skip.State.CaptureSnapshot()) + JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(skip.Progression, skip.State, 0, DateTimeOffset.UnixEpoch));

        private static void NeedFault(ScenarioRuntime vm, int native, int girl, string boundary)
        {
            var status = vm.Start(NativeAsyncRegistrationSmokeTest.Program(Call(native, (uint)girl)));
            Need(status == ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException,
                "Skip query accepted " + boundary + ": native=" + native + " error=" + vm.Error);
        }

        private static void Need(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
