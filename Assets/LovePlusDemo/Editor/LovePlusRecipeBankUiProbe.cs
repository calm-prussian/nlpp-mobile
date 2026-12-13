using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    //Passive production-object observations. No native handlers, bank contents,
    //qualification, RNG, clock or input results are changed by this probe.
    internal static class LovePlusRecipeBankUiProbe
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly Dictionary<LovePlusLoverRecipeMenuBank, int> banks = new Dictionary<LovePlusLoverRecipeMenuBank, int>();
        private static readonly HashSet<LovePlusLoverFoodManagerState> managers = new HashSet<LovePlusLoverFoodManagerState>();
        private static readonly HashSet<ScenarioRuntime> runtimes = new HashSet<ScenarioRuntime>();
        private static readonly List<object> bindings = new List<object>();
        private static readonly List<object> commands = new List<object>();
        private static LovePlusLoverRecipeMenuBank previous;
        private static int checks;
        private static double nextFlush;

        public static void Observe(LovePlusDemoBootstrap host, string output)
        {
            LovePlusScriptTextBankUiProbe.Observe(host, output);
            if (Environment.GetEnvironmentVariable("LOVEPLUS_RECIPE_BANK_QA") != "1" || host == null) return;
            T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(host);
            var bank = Get<LovePlusLoverRecipeMenuBank>("loverHomeRecipeMenu");
            if (!ReferenceEquals(previous, bank))
            {
                Require(previous == null || previous.IsRetired, "A Home recipe observation was replaced without retirement.");
                previous = bank;
            }
            if (bank != null && !banks.ContainsKey(bank)) banks.Add(bank, banks.Count + 1);
            var date = Get<LovePlusLoverDateSession>("loverDateSession");
            var scheduled = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
            var replay = Get<LovePlusLoverEventReplaySession>("loverArchiveEvent");
            var quiz = Get<LovePlusLoverQuizActivity>("loverQuizActivity");
            var travel = Get<LovePlusLoverTravelSession>("loverTravelSession");
            var manager = quiz?.FoodManager ?? date?.FoodManager ?? scheduled?.FoodManager ?? replay?.FoodManager ?? travel?.FoodManager;
            if (manager != null && manager.HasFoodOwner)
            {
                var actual = (LovePlusLoverRecipeMenuBank)typeof(LovePlusLoverFoodManagerState).GetField("recipeMenuBank", Private).GetValue(manager);
                var shared = quiz == null && (date != null || scheduled != null || replay != null);
                Require(shared ? bank != null && ReferenceEquals(actual, bank) : !ReferenceEquals(actual, bank),
                    "Actual Food owner borrowed a different or unproved parent bank.");
                if (managers.Add(manager))
                    bindings.Add(new { kind = quiz != null ? "quiz" : date != null ? "date" : scheduled != null ? "scheduled" :
                        replay != null ? "replay" : "travel", shared, bank = shared ? banks[bank] : 0, observedMenu = manager.HasGeneratedRecipeMenu });
                var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                if (vm != null && runtimes.Add(vm))
                {
                    var local = manager;
                    vm.NativeCommandExecuted += (context, result) =>
                    {
                        var id = context.Operation.function_id;
                        if (id < 566 || id > 568) return;
                        if (id == 567 || id == 568 && context.Arguments.Count == 1)
                            Require(local.HasGeneratedRecipeMenu, "Actual recipe command returned before observing its bank.");
                        commands.Add(new { id, argc = context.Arguments.Count, shared, result = result.ReturnValue });
                    };
                }
            }
            checks++;
            if (EditorApplication.timeSinceStartup >= nextFlush)
            { nextFlush = EditorApplication.timeSinceStartup + 1; Flush(output); }
        }

        public static void Flush(string output)
        {
            LovePlusScriptTextBankUiProbe.Flush(output);
            if (Environment.GetEnvironmentVariable("LOVEPLUS_RECIPE_BANK_QA") != "1" || string.IsNullOrEmpty(output)) return;
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "recipe-bank-qa.json"), JsonConvert.SerializeObject(new
            {
                checks, rootObservations = banks.Count, bindings, commands,
                scope = "Passive real production Manager/Home bank identities and actual566/567/568 calls; no generated menu or qualification injected. Route without567 does not prove natural recipe-menu acquisition."
            }, Formatting.Indented));
        }

        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
