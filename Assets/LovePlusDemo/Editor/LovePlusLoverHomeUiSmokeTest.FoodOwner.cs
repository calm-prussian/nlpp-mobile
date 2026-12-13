using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static readonly HashSet<ScenarioRuntime> foodObserved = new HashSet<ScenarioRuntime>();
        private static readonly List<object> foodOwnerCommands = new List<object>();
        private static readonly List<object> foodGlobalTransitions = new List<object>();
        private static readonly HashSet<LovePlusLoverFoodManagerState> foodPresented = new HashSet<LovePlusLoverFoodManagerState>();
        private static readonly List<object> foodPresentations = new List<object>();
        private static bool? foodLastDate;
        private static int foodOwnerChecks;
        private static double foodNextFlush;

        //Passive observation only: never installs handlers, edits a script,
        //notifies an input result or changes a production clock/owner.
        private static void ObserveFoodOwnerQa()
        {
            if (Environment.GetEnvironmentVariable("LOVEPLUS_FOOD_OWNER_QA") != "1") return;
            var globals = Get<LovePlusScriptGlobalInputs>("scriptGlobalInputs");
            var date = Get<LovePlusLoverDateSession>("loverDateSession");
            var replayDate = Get<LovePlusLoverDateReplaySession>("loverArchiveDate");
            Require(globals.DatePresent == (date != null || replayDate != null), "Actual Date singleton observation differs from its whole activity owner.");
            if (foodLastDate != globals.DatePresent || foodGlobalTransitions.Count == 0)
            {
                foodLastDate = globals.DatePresent;
                foodGlobalTransitions.Add(new { date = globals.DatePresent, standby = globals.StandbyPhotography, stage });
            }
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            var scheduled = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
            var ordinary = Get<LovePlusLoverEventReplaySession>("loverArchiveEvent");
            var quiz = Get<LovePlusLoverQuizActivity>("loverQuizActivity");
            if (scheduled != null)
                Require(quiz != null ? scheduled.FoodInput == null && scheduled.FoodManager == null :
                    scheduled.FoodInput != null && scheduled.FoodManager != null,
                    "Scheduled task either lost its food consumers or duplicated the Quiz owner.");
            var input = quiz?.FoodInput ?? scheduled?.FoodInput ?? ordinary?.FoodInput;
            var manager = quiz?.FoodManager ?? scheduled?.FoodManager ?? ordinary?.FoodManager;
            var currentPresenter = scheduled != null && quiz == null ? Get<LovePlusLoverFoodPresenter>("scheduledFoodPresenter") :
                ordinary != null ? Get<LovePlusLoverFoodPresenter>("archiveFoodPresenter") : Get<LovePlusLoverFoodPresenter>("loverDateFoodPresenter");
            if (manager?.FoodsetPresentationReady == true && manager.FoodsetVisible && manager.Foodset != 0 &&
                currentPresenter?.PresentedPartCount > 0 && runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue && foodPresented.Add(manager))
            {
                foodPresentations.Add(new { foodset = manager.Foodset, parts = currentPresenter.PresentedPartCount, dishes = manager.Dishes });
                Capture("food-owner-models-" + foodPresentations.Count);
            }
            if (manager != null && scheduled != null && quiz == null)
            {
                var item = Get<LovePlusLoverItemSession>("loverItemSession");
                var inventory = typeof(LovePlusLoverFoodManagerState).GetField("inventory", Private).GetValue(manager);
                Require(ReferenceEquals(inventory, item?.Inventory ?? Get<LovePlusPersistentSession>("persistentSession").Progression.LoverMode.Inventory),
                    "Scheduled food captured a stale inventory before the final Item adapter.");
            }
            if (runtime != null && foodObserved.Add(runtime))
            {
                var localInput = input; var localManager = manager;
                var readiness = Get<LovePlusFoodInputReadinessPhase>("loverFoodReadinessPhase");
                var originalCache = new Dictionary<uint, uint?>();
                foreach (var id in new uint[] { 533, 534, 535, 569 })
                    originalCache[id] = runtime.GameState.TryReadNativeValue(unchecked(0xA5000000u + id * 65537u), out var value) ? (uint?)value : null;
                runtime.NativeCommandExecuted += (c, result) =>
                {
                    var id = c.Operation.function_id;
                    if (!(id >= 533 && id <= 557 || id >= 562 && id <= 572 || id == 660)) return;
                    foreach (var entry in originalCache)
                    {
                        uint? now = c.GameState.TryReadNativeValue(unchecked(0xA5000000u + entry.Key * 65537u), out var value) ? (uint?)value : null;
                        Require(now == entry.Value, "Actual food task wrote the retired native-value cache.");
                    }
                    if (id == 533 && c.Arguments.Count == 0)
                        Require(localInput?.HasOwner == true, "Actual533 completed without its FoodComu task.");
                    if (id == 534 && c.Arguments.Count == 1 && c.RequireLastArgument() == LovePlusFoodInputSession.Ready &&
                        !result.IsSuspended)
                        Require(localInput?.Read(LovePlusFoodInputSession.Ready) == 1, "Actual534 ready bypassed the task's real phase publication.");
                    if (id == 569 && !result.IsSuspended && localManager != null)
                        Require(localManager.FoodsetPresentationReady, "Actual569 completed before its models were ready.");
                    var presenter = scheduled != null && quiz == null ? Get<LovePlusLoverFoodPresenter>("scheduledFoodPresenter") :
                        ordinary != null ? Get<LovePlusLoverFoodPresenter>("archiveFoodPresenter") : Get<LovePlusLoverFoodPresenter>("loverDateFoodPresenter");
                    foodOwnerCommands.Add(new { id, arguments = c.Arguments, suspended = result.IsSuspended, result = result.ReturnValue,
                        task = localInput?.HasOwner, phase = readiness.Value, foodset = localManager?.Foodset,
                        ready = localManager?.FoodsetPresentationReady, dishes = localManager?.Dishes.Count,
                        parts = presenter?.PresentedPartCount, date = globals.DatePresent, standby = globals.StandbyPhotography,
                        kind = ordinary != null ? "ordinary-replay" : quiz != null ? "quiz" : scheduled != null ? "scheduled" : "other" });
                };
            }
            foodOwnerChecks++;
            if (EditorApplication.timeSinceStartup >= foodNextFlush)
            {
                foodNextFlush = EditorApplication.timeSinceStartup + 1;
                FlushFoodOwnerQa();
            }
        }

        private static void FlushFoodOwnerQa()
        {
            if (Environment.GetEnvironmentVariable("LOVEPLUS_FOOD_OWNER_QA") != "1" || string.IsNullOrEmpty(output)) return;
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "food-owner-qa.json"), JsonConvert.SerializeObject(new
            {
                checks = foodOwnerChecks, globals = foodGlobalTransitions, commands = foodOwnerCommands, presentations = foodPresentations,
                scope = "Passive actual scene owners, final inventory identity, whole Date lifecycle, original native calls and resource waits; no injected native660 or touch results."
            }, Formatting.Indented));
        }
    }
}
