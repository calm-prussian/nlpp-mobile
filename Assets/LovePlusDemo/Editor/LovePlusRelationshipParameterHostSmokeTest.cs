using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusRelationshipParameterHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-parameter-host-" + Guid.NewGuid().ToString("N"));
            var root = new GameObject("Actual parameter Bootstrap binding"); root.SetActive(false);
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory),
                    localNowProvider: () => new DateTime(2026, 7, 18, 12, 0, 0));
                Set(host, "persistentSession", persistent); Set(host, "scenarioDriver", driver);
                var progression = persistent.Progression;
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                //Explicit component seed: keep both axes away from the scalar
                //floor so a missing handler cannot pass through clamping at0.
                progression.FriendMode.MailCallbacks.Add10(128);
                progression.FriendMode.MailCallbacks.Add1C(128);
                foreach (var mode in new[] { "Story", "StoryOpening", "PostActionReaction", "ScheduledEvent", "LoverTravel", "Skip" })
                {
                    Mode(host, mode);
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var state = persistent.ScenarioState;
                    driver.Initialize(state, commands); var vm = driver.Runtime;
                    vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                    vm.BindScriptClock(new DateTime(2026, 7, 18, 12, 0, 0));
                    Set(host, "activeScenarioState", state);
                    if (mode is "Story" or "StoryOpening" or "PostActionReaction" or "ScheduledEvent")
                        Invoke(host, "ConfigurePlayerActiveRuntime", commands);
                    var first = progression.FriendMode.MailCallbacks.Value10;
                    var second = progression.FriendMode.MailCallbacks.Value1C;
                    var active = progression.PlayerActive.Current;
                    Action validate = () =>
                    {
                        if (!ReferenceEquals(driver.Runtime, vm)) throw new InvalidOperationException("Host VM retired.");
                    };
                    Invoke(host, "ConfigureRelationshipParameterOwners", commands, vm, progression, null,
                        progression.LoverMode, (byte)0, mode.StartsWith("Story") || mode == "PostActionReaction" ? 1 : 0, validate);
                    var result = Call(vm, 100, 10);
                    Need(result == 1 && progression.FriendMode.MailCallbacks.Value10 == Math.Max(0, first - 10) &&
                        progression.PlayerActive.Current == active, "Final " + mode + " native100 wrote consumable Active.");
                    Need(Call(vm, 101, 3) == 1 && progression.FriendMode.MailCallbacks.Value1C == Math.Min(255, second + 5),
                        "Final " + mode + " native101 did not use the original category table.");
                    driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
                    Need(vm.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(100, 1))) == ScenarioRuntimeStatus.Faulted,
                        "Replaced " + mode + " VM accepted a live parameter mutation.");
                }
                CheckQuiz(host, driver, persistent, false);
                CheckQuiz(host, driver, persistent, true);
                CheckTelephoneSource(host, driver, persistent);
                Need(!File.Exists(Path.Combine(directory, "autosave.json")), "Host QA published a gameplay save.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
            Debug.Log("LOVEPLUS_RELATIONSHIP_PARAMETER_HOST_OK checks=" + checks +
                " actual Bootstrap final bindings, six launch modes,100/101 versus Active,private Quiz commit/cancel and retired VM; natural_scene=0 UI=0 device=0");
        }

        private static void CheckTelephoneSource(LovePlusDemoBootstrap host, ScenarioRuntimeDriver driver,
            LovePlusPersistentSession persistent)
        {
            //The same nested-root distinction as Skip telephone: the owning
            //transaction's Player differs from the enclosing live Home Player.
            var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, 0, DateTimeOffset.UnixEpoch));
            var owned = copy.Progression;
            var slots = owned.LoverMode.Appointments.CaptureSnapshot();
            slots.records[0].date = new DateTime(2026, 7, 25, 12, 0, 0).ToString("O");
            slots.records[0].native_empty_date_known = false;
            slots.records[0].status = 1; slots.records[0].spot = 201;
            owned.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(slots));
            var call = new LovePlusLoverCancellationTransaction(copy.ScenarioState, owned,
                new DateTime(2026, 7, 18, 12, 0, 0), false);
            Set(host, "loverCancellationTransaction", call); Mode(host, "LoverTelephone");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            driver.Initialize(call.State, commands); var runtime = driver.Runtime;
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Set(host, "activeScenarioState", call.State);
            var parentBefore = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, 0, DateTimeOffset.UnixEpoch));
            var first = owned.FriendMode.MailCallbacks.Value10;
            Invoke(host, "ConfigureRelationshipParameterOwners", commands, runtime, persistent.Progression, null,
                owned.LoverMode, (byte)0, 0, (Action)(() => { }));
            Need(Call(runtime, 100, 10) == 1 && owned.FriendMode.MailCallbacks.Value10 == first,
                "Telephone native100 escaped its nested Player before completion.");
            Invoke(host, "ValidateRelationshipParameterCommit", runtime, call);
            call.Commit(runtime);
            Invoke(host, "CommitRelationshipParameters", runtime, call);
            Need(owned.FriendMode.MailCallbacks.Value10 == first - 10,
                "Telephone parameters did not publish to the transaction's own Player.");
            Need(parentBefore == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, 0, DateTimeOffset.UnixEpoch)),
                "Telephone parameters borrowed the enclosing Home root instead of its transaction root.");
            Set(host, "loverCancellationTransaction", null);
        }

        public static void RunRegressionsFromCommandLine()
        {
            var failures = new List<Exception>();
            foreach (var check in new Action[]
            {
                NativeRelationshipParameterSmokeTest.RunFromCommandLine,
                NativeRelationshipParameterSmokeTest.RunTransactionsFromCommandLine,
                RunFromCommandLine, PlayerActiveSessionSmokeTest.RunFromCommandLine,
                FriendModePortableCommandSmokeTest.RunAll,
                LoverDateFriendshipSmokeTest.RunFromCommandLine,
                LoverDateFeelingParameterSmokeTest.RunFromCommandLine,
                LoverDateGirlGetterSmokeTest.RunFromCommandLine,
                LoverRelationshipGetterSmokeTest.RunFromCommandLine,
                ScheduledSkinshipSessionSmokeTest.RunFromCommandLine,
                LoverEventReplaySmokeTest.RunFromCommandLine,
                LoverCallingDateSmokeTest.RunFromCommandLine,
                LoverTravelStartSmokeTest.RunFromCommandLine,
                NativeAudioProcessCommandSmokeTest.RunFromCommandLine,
                LovePlusFashionDisplayReplayHostSmokeTest.RunFromCommandLine,
                LoverDateMediaSmokeTest.RunFromCommandLine
            })
            {
                try { check(); }
                catch (Exception error)
                { failures.Add(new InvalidOperationException(check.Method.DeclaringType.Name + "." + check.Method.Name, error)); }
            }
            if (failures.Count != 0) throw new AggregateException("Parameter regression checks failed.", failures);
            Debug.Log("LOVEPLUS_RELATIONSHIP_PARAMETER_REGRESSIONS_OK");
        }

        private static void CheckQuiz(LovePlusDemoBootstrap host, ScenarioRuntimeDriver driver,
            LovePlusPersistentSession persistent, bool cancel)
        {
            var source = persistent.Progression; var live = persistent.ScenarioState;
            var transaction = new LovePlusLoverQuizTransaction(live, source.LoverMode);
            Set(host, "loverQuizTransaction", transaction); Mode(host, "LoverQuiz");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            driver.Initialize(transaction.State, commands); var runtime = driver.Runtime;
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Set(host, "activeScenarioState", transaction.State);
            var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(source, live, 0, DateTimeOffset.UnixEpoch));
            var previous = source.Relationship(1).PreviousFeeling;
            var first = source.FriendMode.MailCallbacks.Value10;
            var active = source.PlayerActive.Current;
            Action validate = () =>
            {
                if (!ReferenceEquals(driver.Runtime, runtime)) throw new InvalidOperationException("Quiz VM retired.");
            };
            Invoke(host, "ConfigureRelationshipParameterOwners", commands, runtime, source, null,
                transaction.Lover, (byte)0, 0, validate);
            Need(Call(runtime, 89, unchecked((uint)-5), 1) == 2, "Private Friend mutation lost arity.");
            Need(Call(runtime, 94, 10, 0) == 2, "Private Lover axis mutation lost arity.");
            Need(Call(runtime, 100, 10) == 1 && Call(runtime, 97, 8, 0) == 2,
                "Private Player mutation lost original scalar return.");
            Need(before == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(source, live, 0, DateTimeOffset.UnixEpoch)) &&
                source.Relationship(1).PreviousFeeling == previous, "Quiz parameter commands mutated the live root before commit.");
            if (!cancel)
            {
                Invoke(host, "ValidateRelationshipParameterCommit", runtime, transaction);
                transaction.Commit(runtime);
                Invoke(host, "CommitRelationshipParameters", runtime, transaction);
                Need(source.FriendMode.MailCallbacks.Value10 == first - 10 && source.PlayerActive.Current == active,
                    "Quiz parameter publication changed the wrong player owner.");
                Need(source.Relationship(1).PreviousFeeling.HasValue && source.Relationship(1).Feeling >= 81,
                    "Quiz publication lost the actual Friend scalar/previous.");
            }
            else
            {
                Invoke(host, "RetireRelationshipParameterWork");
                Need(before == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(source, live, 0, DateTimeOffset.UnixEpoch)),
                    "Cancelled Quiz published private parameter changes.");
            }
            Set(host, "loverQuizTransaction", null);
            Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(100, 1))) == ScenarioRuntimeStatus.Faulted,
                "Retired partial activity accepted an old parameter callback.");
        }

        private static uint Call(ScenarioRuntime runtime, int native, params uint[] args)
        {
            uint result = uint.MaxValue;
            void Observe(NativeCommandContext c, ScenarioCommandResult r) { if (c.Operation.function_id == native) result = r.ReturnValue; }
            runtime.NativeCommandExecuted += Observe;
            try
            {
                Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(native, args))) == ScenarioRuntimeStatus.Completed,
                    "Actual host native" + native + " failed: " + runtime.Error);
                return result;
            }
            finally { runtime.NativeCommandExecuted -= Observe; }
        }
        private static void Mode(LovePlusDemoBootstrap host, string value)
        {
            var field = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
            field.SetValue(host, Enum.Parse(field.FieldType, value));
        }
        private static void Set(LovePlusDemoBootstrap host, string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(host, value);
        private static object Invoke(LovePlusDemoBootstrap host, string name, params object[] args)
        {
            try { return typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args); }
            catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException ?? e).Throw(); throw; }
        }
        private static void Need(bool condition, string reason)
        { checks++; if (!condition) throw new InvalidOperationException(reason); }
    }
}
