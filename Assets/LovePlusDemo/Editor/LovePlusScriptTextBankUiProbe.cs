using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    //Opt-in read-only observations of real hosts, text bindings and commands.
    //This neither supplies text nor invokes native commands or input handlers.
    internal static class LovePlusScriptTextBankUiProbe
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly Dictionary<LovePlusScriptTextBank, int> banks = new Dictionary<LovePlusScriptTextBank, int>();
        private static readonly HashSet<LovePlusLoverDateTextScope> scopes = new HashSet<LovePlusLoverDateTextScope>();
        private static readonly HashSet<ScenarioRuntime> runtimes = new HashSet<ScenarioRuntime>();
        private static readonly List<object> bindings = new List<object>();
        private static readonly List<object> commands = new List<object>();
        private static LovePlusScriptTextBank previous;
        private static int checks;
        private static int resolvedChecks;
        private static double nextFlush;
        private sealed class QuizObservation
        {
            public LovePlusLoverQuizActivity Activity;
            public LovePlusLoverScheduledSkinshipSession Parent;
            public LovePlusLoverDateTextScope Text;
            public LovePlusScriptTextBank Bank;
        }
        private static readonly List<QuizObservation> quizObservations = new List<QuizObservation>();
        private static int quizLifetimeChecks;

        public static void Observe(LovePlusDemoBootstrap host, string output)
        {
            if (Environment.GetEnvironmentVariable("LOVEPLUS_SCRIPT_TEXT_BANK_QA") != "1" || host == null) return;
            T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(host);
            var bank = Get<LovePlusScriptTextBank>("loverHomeScriptText");
            if (!ReferenceEquals(previous, bank))
            {
                Require(previous == null || previous.IsRetired, "Home text observations changed without retirement.");
                previous = bank;
            }
            if (bank != null && !banks.ContainsKey(bank)) banks.Add(bank, banks.Count + 1);
            var scheduled = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
            var quiz = Get<LovePlusLoverQuizActivity>("loverQuizActivity");
            if (scheduled != null && quiz != null)
            {
                var embedded = Get<LovePlusLoverDateTextScope>("scheduledItemText");
                Require(embedded != null && embedded.UsesSharedNativeBank &&
                    typeof(LovePlusLoverDateTextScope).GetField("scope", Private).GetValue(embedded) != null,
                    "Embedded Quiz retired its still-live scheduled text owner.");
                if (!quizObservations.Any(value => ReferenceEquals(value.Activity, quiz)))
                    quizObservations.Add(new QuizObservation { Activity = quiz, Parent = scheduled, Text = embedded, Bank = bank });
            }
            foreach (var observation in quizObservations)
            {
                Require(ReferenceEquals(observation.Parent, scheduled) ? !observation.Text.IsDisposed : observation.Text.IsDisposed,
                    "Scheduled Quiz text lifetime differs from its actual parent Process.");
                Require(observation.Activity.IsDisposed || ReferenceEquals(observation.Activity, quiz),
                    "A replaced scheduled Quiz activity remained alive.");
                Require(ReferenceEquals(observation.Parent, scheduled) || observation.Activity.IsDisposed,
                    "A completed scheduled Process retained its Quiz child after text retirement.");
                quizLifetimeChecks++;
            }
            LovePlusLoverDateTextScope active = null;
            foreach (var field in new[] { "loverDateText", "scheduledItemText", "loverArchiveText", "loverQuizText",
                "loverTravelText", "skipText", "lplusScriptText", "loverTelephoneText", "callingDateText", "loverShopScriptText" })
            {
                var scope = Get<LovePlusLoverDateTextScope>(field);
                if (scope == null || typeof(LovePlusLoverDateTextScope).GetField("scope", Private).GetValue(scope) == null) continue;
                var actual = (LovePlusScriptTextBank)typeof(LovePlusLoverDateTextScope).GetField("bank", Private).GetValue(scope);
                Require(scope.UsesSharedNativeBank ? bank != null && ReferenceEquals(actual, bank) : !ReferenceEquals(actual, bank),
                    "An actual text scope inherited a different or unproved owner.");
                if (scopes.Add(scope)) bindings.Add(new { field, shared = scope.UsesSharedNativeBank,
                    bank = scope.UsesSharedNativeBank ? banks[bank] : 0 });
                var resolver = (LovePlusDialogueTextResolver)typeof(LovePlusLoverDateTextScope).GetField("resolver", Private).GetValue(scope);
                var catalog = (LovePlusFriendMailTextCatalog)typeof(LovePlusLoverDateTextScope).GetField("text", Private).GetValue(scope);
                for (var slot = 0; slot < LovePlusScriptTextBank.SlotCount; slot++)
                    if (actual.TryRead(slot, out var value))
                    {
                        var token = catalog.Resolve(0x200, slot);
                        var result = resolver.Resolve(token, false);
                        //Native length0 skips replacement but remains known.
                        Require(result.IsFullyResolved && result.Text == (value.Length == 0 ? token : value),
                            "Live resolver differs from its observed slot: " + slot);
                        resolvedChecks++;
                    }
                active = scope;
            }
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (vm != null && active != null && runtimes.Add(vm))
            {
                var actual = (LovePlusScriptTextBank)typeof(LovePlusLoverDateTextScope).GetField("bank", Private).GetValue(active);
                var shared = active.UsesSharedNativeBank;
                vm.NativeCommandExecuted += (context, result) =>
                {
                    var id = context.Operation.function_id;
                    if (id != 567 && id != 762 && id != 763 && id != 800 && id != 783 && id != 784 && id != 785) return;
                    var slots = new Dictionary<int, string>();
                    for (var slot = 24; slot < LovePlusScriptTextBank.SlotCount; slot++)
                        if (actual.TryRead(slot, out var value)) slots.Add(slot, value);
                    commands.Add(new { id, argc = context.Arguments.Count, shared, slots });
                };
            }
            checks++;
            if (EditorApplication.timeSinceStartup >= nextFlush)
            { nextFlush = EditorApplication.timeSinceStartup + 1; Flush(output); }
        }

        public static void Flush(string output)
        {
            if (Environment.GetEnvironmentVariable("LOVEPLUS_SCRIPT_TEXT_BANK_QA") != "1" || string.IsNullOrEmpty(output)) return;
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "script-text-bank-qa.json"), JsonConvert.SerializeObject(new
            {
                checks, resolvedChecks, quizLifetimeChecks, homeObservations = banks.Count, bindings, commands,
                quizScopes = quizObservations.Select(value => new { bank = banks[value.Bank],
                    shared = value.Text.UsesSharedNativeBank, scopeRetired = value.Text.IsDisposed,
                    activityRetired = value.Activity.IsDisposed }).ToArray(),
                scope = "Passive actual host/bank/resolver identities and original567/762/763/800 executions. No slot, state, RNG, qualification or input injected. Unicode display adapter; not native byte replacement or unobserved global lifetime."
            }, Formatting.Indented));
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
