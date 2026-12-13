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
    public static class LovePlusSharedStateCompletionSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            var failures = new List<Exception>();
            foreach (var check in new Action[]
            {
                SharedFlagCommandSmokeTest.RunFromCommandLine,
                ProcessKvsSmokeTest.RunFromCommandLine,
                UniqueRandomCommandSmokeTest.RunFromCommandLine,
                () => Debug.Log(SharedProcessHostSmokeTest.RunChecks()),
                CheckBootstrapAndCounter,
                ScriptRandomAndFoodOffsetCommandSmokeTest.RunFromCommandLine,
                LoverFoodManagerSmokeTest.RunFromCommandLine,
                FoodInputDispatchSmokeTest.RunFromCommandLine,
                FoodCommandCompletionSmokeTest.RunFromCommandLine,
                LoverFoodCookingRecordSmokeTest.RunFromCommandLine,
                TimeFlagPartialRecordsSmokeTest.RunFromCommandLine,
                RetrospectSessionSmokeTest.RunFromCommandLine,
                LovePlusRelationshipParameterHostSmokeTest.RunRegressionsFromCommandLine
            })
            {
                try { check(); }
                catch (Exception e) { Debug.LogError(check.Method.DeclaringType.Name + "." + check.Method.Name + ": " + e); failures.Add(new InvalidOperationException(check.Method.Name, e)); }
            }
            if (failures.Count != 0) throw new AggregateException("Shared-state completion regression failed.", failures);
            Debug.Log("LOVEPLUS_SHARED_STATE_COMPLETION_OK Date139/837/838/1174 pending; UI=existing device=0");
        }
        private static void CheckBootstrapAndCounter()
        {
            checks = 0;
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-shared-state-" + Guid.NewGuid().ToString("N"));
            var go = new GameObject("Shared state actual Bootstrap adapter"); go.SetActive(false);
            try
            {
                var host = go.AddComponent<LovePlusDemoBootstrap>();
                var driver = go.AddComponent<ScenarioRuntimeDriver>();
                var save = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory),
                    localNowProvider: () => new DateTime(2026, 7, 18, 12, 0, 0));
                var state = save.ScenarioState; var progression = save.Progression;
                var counter = new LovePlusProgressDayCounterState(state);
                Need(counter.ReadNullable() == 1, "New save did not initialize native statistics1.");
                LovePlusFriendModeDayKindResolver.AdvanceDay(progression.Calendar, state);
                Need(counter.ReadNullable() == 2, "Real Friend day-end did not advance statistics.");
                var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                    JsonConvert.SerializeObject(state.CaptureSnapshot())));
                Need(new LovePlusProgressDayCounterState(restored).ReadNullable() == 2, "Counter did not survive actual state codec.");
                new LovePlusLoverStatisticsState(restored).TryAdvanceClockCounters(3);
                Need(new LovePlusProgressDayCounterState(restored).ReadNullable() == 5 && counter.ReadNullable() == 2,
                    "Private daily transaction leaked counter or ignored effective days.");
                var commands = LovePlusNativeCommands.CreateDefault(null); driver.Initialize(state, commands);
                var vm = driver.Runtime; vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                vm.BindScriptClock(new DateTime(2026, 7, 18, 12, 0, 0));
                var f = BindingFlags.Instance | BindingFlags.NonPublic;
                void Bind(int mode, byte replay)
                {
                    try
                    {
                        typeof(LovePlusDemoBootstrap).GetMethod("ConfigureSharedStateOwners", f).Invoke(host,
                            new object[] { vm, progression, null, mode, replay, (Action)(() =>
                            { if (!ReferenceEquals(driver.Runtime, vm)) throw new InvalidOperationException("Old Bootstrap VM."); }) });
                    }
                    catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException ?? e).Throw(); }
                }
                Bind(1, 0);
                //Poison the obsolete shared clock; the native command must use
                //actual statistics2 plus5, not either date/elapsed/clock key.
                LovePlusFriendTimeFlags.SetClock(state, 9999, 22, 0);
                Need(Call(vm, 81, 5, 0x04000001) == 2, "81 did not preserve original arity.");
                Need(LovePlusFriendTimeFlags.IsEnabled(state, 0x04000001, 7, 23, 1) &&
                    !LovePlusFriendTimeFlags.IsEnabled(state, 0x04000001, 8, 0, 1), "81 borrowed stored clock instead of statistics.");
                Need(Call(vm, 76, 1, 0x04000001) == 2 && Call(vm, 77, 0x04000001) == 1, "Actual Bootstrap flag owner was not bound.");
                Bind(0, 2);
                Need(Call(vm, 76, 0, 0x04000001) == 2 && state.ReadBitFlag(0x04000001) == 1,
                    "Replay gate changed flag or lost return arity.");
                Need(Call(vm, 78, 257, 0x04000001) == 2 && Call(vm, 79, 0x04000001) == 1,
                    "Replay2 incorrectly blocked byte SET.");
                vm.UniqueRandomSeed = () => new ScenarioUniqueRandom.Seed(new DateTime(2026, 7, 18), 1, 1);
                Need(Call(vm, 747, 1) == 1 && Call(vm, 849) == 0, "Bootstrap unique-random ABI regressed.");
                var bank = vm.ProcessKvs; bank.Register(123); bank.Publish(123, uint.MaxValue);
                Need(Call(vm, 563, 123) == uint.MaxValue, "Bootstrap KVS failed uint result.");
                driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
                Need(vm.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(77, 0x04000001))) == ScenarioRuntimeStatus.Faulted,
                    "Retired Bootstrap shared-state VM remained callable.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
            Debug.Log("LOVEPLUS_SHARED_STATE_BOOTSTRAP_OK checks=" + checks + " real-new-save/Friend-producer/private-daily/codec/actual-binding/replay/retirement");
        }
        private static uint Call(ScenarioRuntime vm, int id, params uint[] args)
        {
            uint result = uint.MaxValue;
            void Observe(NativeCommandContext c, ScenarioCommandResult r) { if (c.Operation.function_id == id) result = r.ReturnValue; }
            vm.NativeCommandExecuted += Observe;
            try
            {
                Need(vm.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(id, args))) == ScenarioRuntimeStatus.Completed,
                    "Actual native" + id + " failed: " + vm.Error);
                return result;
            }
            finally { vm.NativeCommandExecuted -= Observe; }
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
