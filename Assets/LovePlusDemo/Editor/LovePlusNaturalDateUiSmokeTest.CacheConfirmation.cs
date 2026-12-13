using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static readonly List<object> cacheConfirmationWaits = new List<object>();
        private static readonly HashSet<long> cacheConfirmationCaptures = new HashSet<long>();
        private static ScenarioRuntime cacheRestoredRuntime;
        private static bool cacheRestoredWait;
        private static int cacheConfirmationCount;
        private static bool naturalDateQaActive, naturalDateQaPreviousHd, naturalDateQaSettingsRestored;
        private static string naturalDateQaCompany, naturalDateQaPreviousProduct, naturalDateQaProduct;
        private static byte[] naturalDateQaSettings;

        // Keep the existing entry available. This explicit entry also isolates
        // global preferences from the user's company/product namespace.
        public static void RunTelephoneIsolatedFromCommandLine()
        {
            telephoneOnly = true;
            RunIsolatedFromCommandLine();
        }

        public static void RunIsolatedFromCommandLine()
        {
            if (naturalDateQaActive) throw new InvalidOperationException("Natural Date QA is already active.");
            naturalDateQaSettings = File.ReadAllBytes("ProjectSettings/ProjectSettings.asset");
            naturalDateQaCompany = PlayerSettings.companyName;
            naturalDateQaPreviousProduct = PlayerSettings.productName;
            naturalDateQaPreviousHd = LovePlusHighDefinitionUi.Enabled;
            naturalDateQaProduct = "NaturalDate-" + Guid.NewGuid().ToString("N");
            naturalDateQaSettingsRestored = false;
            naturalDateQaActive = true;
            try
            {
                PlayerSettings.companyName = "LovePlusQA";
                PlayerSettings.productName = naturalDateQaProduct;
                RunFromCommandLine();
            }
            catch
            {
                RestoreNaturalDateQaEnvironment();
                throw;
            }
        }

        private static void RestoreNaturalDateQaEnvironment()
        {
            if (!naturalDateQaActive) return;
            naturalDateQaActive = false;
            LovePlusHighDefinitionUi.SetEnabled(naturalDateQaPreviousHd);
            PlayerSettings.companyName = naturalDateQaCompany;
            PlayerSettings.productName = naturalDateQaPreviousProduct;
            AssetDatabase.SaveAssets();
            File.WriteAllBytes("ProjectSettings/ProjectSettings.asset", naturalDateQaSettings);
            naturalDateQaSettingsRestored = File.ReadAllBytes("ProjectSettings/ProjectSettings.asset").SequenceEqual(naturalDateQaSettings);
            if (!naturalDateQaSettingsRestored) failure = "Natural Date QA did not restore ProjectSettings bytes.";
        }

        private static void ResetCacheConfirmationProof()
        {
            cacheConfirmationWaits.Clear(); cacheConfirmationCaptures.Clear();
            cacheRestoredRuntime = null; cacheRestoredWait = false; cacheConfirmationCount = 0;
        }

        private static void ObserveCacheConfirmation(NativeCommandContext context, ScenarioCommandResult result)
        {
            if (context.Operation.function_id == 517)
            {
                cacheRestoredRuntime = context.Runtime;
                cacheRestoredWait = Get<UnityScenarioPresentationSink>("scenarioPresentation").DialogueCache?.ReplayWaitPending == true;
            }
            else if (context.Operation.function_id == 1 && ReferenceEquals(cacheRestoredRuntime, context.Runtime))
            {
                var ids = context.Runtime.RegisteredAsyncCommands.ToArray();
                var expected = cacheRestoredWait && ids.Length == 0;
                if (expected)
                {
                    Require(result.IsSuspended && result.Ticket.Kind == ScenarioTicketKind.Dialogue,
                        "Natural517 -> empty cmdAllWait skipped restored dialogue confirmation.");
                    cacheConfirmationCount++;
                }
                cacheConfirmationWaits.Add(new { expected, registered = ids, kind = result.Ticket?.Kind.ToString(),
                    ticket = result.Ticket?.Id, cameraBusy = Get<LovePlusCameraPresentationController>("cameraPresentation").IsTransitioning });
                cacheRestoredRuntime = null; cacheRestoredWait = false;
            }
        }

        private static void CaptureCacheConfirmation(ScenarioRuntime runtime)
        {
            var ticket = runtime?.PendingTicket;
            if (ticket?.Kind == ScenarioTicketKind.Dialogue && ticket.Label == "Restored interaction dialogue" &&
                cacheConfirmationCaptures.Add(ticket.Id)) Capture("restored-cache-confirmation-" + ticket.Id);
        }
    }
}
