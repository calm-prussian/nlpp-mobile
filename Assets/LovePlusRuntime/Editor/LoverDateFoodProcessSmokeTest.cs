using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateFoodProcessSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json"));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json"));
            var folder = Path.Combine(Path.GetTempPath(), "lover-food-process-" + Guid.NewGuid().ToString("N"));
            try
            {
                for (var girl = 0; girl < 3; girl++) Verify(folder, girl);
                LoverFoodManagerSmokeTest.RunFromCommandLine();
                ConditionResultFlagsSmokeTest.RunFromCommandLine();
                Debug.Log("LOVER_DATE_FOOD_PROCESS_OK girls=3 actual DateStage lifecycle + nested call/wait/repeat/rebind + original food/query regressions");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        internal static void Verify(string folder, int girl, LovePlusLoverRecipeMenuBank recipeMenuBank = null,
            uint[] retainedMenu = null)
        {
            var clock = new DateTime(2026, 10, 30, 12, 0, 0);
            var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(folder, girl.ToString())), localNowProvider: () => clock);
            persistent.StartNewGame(); persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(girl);
            persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl), persistent.Progression.Calendar.OriginalDate);
            persistent.StoryMode.CompleteFriendMode();
            var document = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode);
            document.progression.profile_confession_date = clock.AddDays(-7).ToString("O");
            var restored = LovePlusSaveCodec.Restore(document);
            var appointments = restored.Progression.LoverMode.Appointments;
            appointments.BeginDraft(0); appointments.SelectDate(clock); appointments.SelectSpot(201); appointments.CommitDraft(false);
            using (var session = new LovePlusLoverDateSession(restored.ScenarioState, restored.Progression, restored.StoryMode.Profile,
                LovePlusLoverDateEntryContext.FromMainDateTask(appointments, clock), LovePlusFriendConditionDatabase.LoadFromResources(),
                new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot { requests = Array.Empty<LovePlusLoverDateMailRequests.Request>() }),
                _ => false, (_, __) => false, recipeMenuBank: recipeMenuBank))
            using (var free = new LovePlusLoverFreeTimeSession((_, __) => { }, _ => { }))
            {
                session.Date.SetPart(2);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var wait = new ScenarioAsyncTicket(ScenarioTicketKind.Timer);
                const ulong token = 0x14006b02bc000000UL;
                var child = Script("child", new[] { Native(65500) });
                child.route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(token >> 32), dispatch_route_low = (uint)(token & 0xffff0000UL) };
                var runtime = new ScenarioRuntime(session.State, commands, scriptResolver: new ScenarioScriptCatalog().Add(child));
                session.BindStage(commands, runtime, _ => ScenarioCommandResult.Completed(), _ => { }, _ => { }, free,
                    loadFoodResources: manager => Need(manager.CompleteInitialLoad(manager.PendingTicket), "Actual initial ticket completion failed."),
                    showFoodset: manager => Need(manager.CompleteFoodsetPresentation(manager.PendingTicket), "Actual foodset ticket completion failed."));
                commands.Register(65500, _ => ScenarioCommandResult.Suspended(wait));
                commands.Register(65501, _ => ScenarioCommandResult.CallingScript(token));
                var released = 0;
                var managerOwner = session.FoodManager;
                //This fixture supplies the same observed Scene83 character
                //producer as the real Home. A borrowed bank alone cannot
                //prove its retained table height is zero.
                managerOwner.ReceiveTableOffsetGirl((uint)girl);
                if (retainedMenu != null)
                {
                    managerOwner.BeginInitialize();
                    var before = Newtonsoft.Json.JsonConvert.SerializeObject(session.State.CaptureSnapshot());
                    Need(managerOwner.RecipeMenu.SequenceEqual(retainedMenu) && managerOwner.MenuSelector == 17 &&
                        LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(568, 0)) == retainedMenu[0] &&
                        before == Newtonsoft.Json.JsonConvert.SerializeObject(session.State.CaptureSnapshot()),
                        "Actual Date entry lost the Home bank or consumed RNG without567.");
                }
                managerOwner.Released += () => released++;
                var outer = Script("outer", new[] { Native(564, (uint)girl), Native(569, 316), Native(566, 17), Native(65501) });
                Need(runtime.Start(outer) == ScenarioRuntimeStatus.Suspended && runtime.TokenCallDepth == 1 &&
                    released == 0 && managerOwner.FoodsetPresentationReady && managerOwner.Dishes.Count != 0,
                    "A nested room call released the parent process's food: status=" + runtime.Status +
                    " depth=" + runtime.TokenCallDepth + " released=" + released + " ready=" + managerOwner.FoodsetPresentationReady +
                    " dishes=" + managerOwner.Dishes.Count + " error=" + runtime.Error);
                Reject(() => session.CompleteStage(runtime));
                Need(released == 0 && managerOwner.FoodsetPresentationReady, "Suspended stage cleanup changed food.");
                Need(runtime.Resume(wait, 0) == ScenarioRuntimeStatus.Completed && runtime.TokenCallDepth == 0,
                    "Nested process fixture did not complete its actual VM wait/return: " + runtime.Error);
                session.CompleteStage(runtime);
                Need(managerOwner.TryReadProcessValue(LovePlusLoverFoodManagerState.InitializedHash, out var initialized) && initialized == 1 &&
                    managerOwner.TryReadProcessValue(LovePlusLoverFoodManagerState.FoodsetHash, out var foodReady) && foodReady == 1,
                    "Root END incorrectly applied565's Food KVS unregistration.");
                Need(released == 1 && managerOwner.State == 1 && managerOwner.Dishes.Count == 0 &&
                    !managerOwner.FoodsetPresentationReady && managerOwner.PendingTicket == null && managerOwner.MenuSelector == 17,
                    "Process completion did not release models while retaining global menu and Food KVS state.");
                Reject(() => session.CompleteStage(runtime));
                Need(released == 1, "Repeated completion released another process.");
                var nextCommands = LovePlusNativeCommands.CreateDefault(null);
                var next = new ScenarioRuntime(session.State, nextCommands);
                session.BindStage(nextCommands, next, _ => ScenarioCommandResult.Completed(), _ => { }, _ => { }, free);
                Need(ReferenceEquals(managerOwner, session.FoodManager), "Process cleanup replaced the persistent food manager.");
                Need(next.Start(Script("next", Array.Empty<ScenarioOperation>())) == ScenarioRuntimeStatus.Completed, "Next process could not start.");
                session.CompleteStage(next);
                Need(released == 2, "The next actual process omitted its original cleanup.");
            }
        }

        private static ScenarioOperation Native(int id, params uint[] values)
        {
            var arguments = new ScenarioArgument[values.Length];
            for (var i = 0; i < values.Length; i++) arguments[i] = new ScenarioArgument { push_index = i, value = Constant(values[i]) };
            return new ScenarioOperation { op = "call_native", function_id = id, argument_count = values.Length,
                arguments = arguments, source_offsets = new[] { id, id + 1 } };
        }
        private static ScenarioObjectIr Script(string name, ScenarioOperation[] operations)
        {
            var zero = Constant(0);
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = name } },
                blocks = new[] { new ScenarioBasicBlock { label = name, operations = operations,
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero } } } };
        }
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static void Reject(Action action)
        {
            var failed = false; try { action(); } catch (InvalidOperationException) { failed = true; }
            Need(failed, "Invalid process completion was accepted.");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
