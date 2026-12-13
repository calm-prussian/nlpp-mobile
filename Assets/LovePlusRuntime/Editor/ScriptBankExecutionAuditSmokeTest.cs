using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScriptBankExecutionAuditSmokeTest
    {
        private const int MaximumSuspensions = 4096;
        private const int MaximumExecutedSteps = 500000;
        private const string AllEntriesScope = "all-entries";
        private const string DefaultEntriesScope = "default-entries";

        [MenuItem("LovePlus/Audit Complete Script Bank Execution")]
        public static void RunFromMenu()
        {
            var report = RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus",
                $"Script execution audit completed: {report.passed} passed, " +
                $"{report.faulted} faulted, {report.bounded} bounded.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            var report = RunAll();
            if (report.faulted > 0)
            {
                throw new InvalidOperationException(
                    $"Script-bank execution audit found {report.faulted} faulted entries. " +
                    $"See {report.outputPath}.");
            }
            Debug.Log(
                $"LOVEPLUS_SCRIPT_BANK_EXECUTION_AUDIT_OK: passed={report.passed}, " +
                $"bounded={report.bounded}, output={report.outputPath}");
        }

        private static ScriptBankExecutionAuditReport RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = Path.Combine(repository, "build", "LovePlusContent", "v1");
            var scan = LovePlusExternalContentScanner.Scan(contentRoot, false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "content scan");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var backgroundContracts = ValidateBackgroundContracts();
            var filters = ParseFilters(Environment.GetEnvironmentVariable(
                "LOVEPLUS_SCRIPT_AUDIT_FILTER"));
            var selected = catalog.entries
                .Where(entry => entry != null &&
                    (filters.Count == 0 || filters.Contains(entry.script)))
                .OrderBy(entry => entry.script, StringComparer.Ordinal)
                .ToArray();
            Require(selected.Length > 0, "selected scripts");
            var requestedScope = Environment.GetEnvironmentVariable(
                "LOVEPLUS_SCRIPT_AUDIT_SCOPE");
            var allEntries = !string.Equals(
                requestedScope,
                DefaultEntriesScope,
                StringComparison.OrdinalIgnoreCase);

            var results = new List<ScriptBankExecutionAuditResult>();
            foreach (var entry in selected)
            {
                LovePlusLoadedScenario loaded;
                try
                {
                    loaded = LovePlusScenarioPlayerLoader.Load(scan, catalog, entry);
                }
                catch (Exception exception)
                {
                    var loadFailure = CreateResult(
                        entry,
                        entry.defaultObjectIndex,
                        entry.defaultEntrySelector);
                    loadFailure.status = "faulted";
                    loadFailure.faultKind = "load";
                    loadFailure.error = exception.ToString();
                    results.Add(loadFailure);
                    LogFailure(loadFailure);
                    continue;
                }

                using (var session = new LovePlusScenarioPlayerSession(
                           loaded,
                           backgroundSink: new AuditBackgroundSink(backgroundContracts)))
                {
                    var cases = allEntries
                        ? loaded.Document.objects
                            .Where(value => value != null)
                            .OrderBy(value => value.index)
                            .SelectMany(value =>
                                (value.entry_points ?? Array.Empty<ScenarioEntryPoint>())
                                    .Where(candidate => candidate != null)
                                    .OrderBy(candidate => candidate.selector)
                                    .Select(candidate => new AuditCase(
                                        value.index, candidate.selector)))
                        : new[]
                        {
                            new AuditCase(
                                entry.defaultObjectIndex,
                                entry.defaultEntrySelector)
                        };
                    foreach (var auditCase in cases)
                    {
                        var result = AuditEntry(
                            entry,
                            session,
                            auditCase.ObjectIndex,
                            auditCase.EntrySelector);
                        results.Add(result);
                        if (result.status == "faulted")
                        {
                            LogFailure(result);
                        }
                    }
                }
            }

            var outputPath = Path.Combine(
                repository, "build", "script-bank-execution-audit", "report.json");
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            var report = new ScriptBankExecutionAuditReport
            {
                generatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                contentVersion = scan.ContentVersion,
                catalogVersion = catalog.catalogVersion,
                scope = allEntries ? AllEntriesScope : DefaultEntriesScope,
                selectedScripts = selected.Length,
                selected = results.Count,
                passed = results.Count(value => value.status == "completed"),
                faulted = results.Count(value => value.status == "faulted"),
                bounded = results.Count(value => value.status == "bounded"),
                results = results.ToArray(),
                outputPath = outputPath
            };
            File.WriteAllText(
                outputPath,
                JsonConvert.SerializeObject(report, Formatting.Indented) + "\n");
            return report;
        }

        private static ScriptBankExecutionAuditResult AuditEntry(
            LovePlusScenarioPlayerCatalogEntry entry,
            LovePlusScenarioPlayerSession session,
            int objectIndex,
            int entrySelector)
        {
            var result = CreateResult(entry, objectIndex, entrySelector);
            try
            {
                var status = session.Start(objectIndex, entrySelector);
                while (status == ScenarioRuntimeStatus.Suspended &&
                       result.suspensions < MaximumSuspensions &&
                       session.Runtime.ExecutedSteps < MaximumExecutedSteps)
                {
                    result.suspensions++;
                    status = session.CanChoose
                        ? session.Choose(0)
                        : session.Continue();
                }

                result.executedSteps = session.Runtime.ExecutedSteps;
                if (status == ScenarioRuntimeStatus.Completed)
                {
                    result.status = "completed";
                }
                else if (status == ScenarioRuntimeStatus.Faulted &&
                         IsStepBudgetExhaustion(session.Runtime.Error))
                {
                    result.status = "bounded";
                    result.boundKind = "synchronous_step_budget";
                    result.error = session.Runtime.Error.Message;
                }
                else if (status == ScenarioRuntimeStatus.Faulted)
                {
                    result.status = "faulted";
                    result.error = session.Runtime.Error?.ToString();
                    CopyFault(session.Fault, result);
                }
                else
                {
                    result.status = "bounded";
                    if (result.suspensions >= MaximumSuspensions)
                    {
                        result.boundKind = "suspension_limit";
                    }
                    else
                    {
                        result.boundKind = "total_step_limit";
                    }
                    result.error =
                        $"Audit bound reached at {session.Runtime.CurrentBlockLabel}; " +
                        $"ticket={session.Runtime.PendingTicket}.";
                }
            }
            catch (Exception exception)
            {
                result.status = "faulted";
                result.error = exception.ToString();
            }
            return result;
        }

        private static ScriptBankExecutionAuditResult CreateResult(
            LovePlusScenarioPlayerCatalogEntry entry,
            int objectIndex,
            int entrySelector) =>
            new ScriptBankExecutionAuditResult
            {
                script = entry.script,
                scenarioId = entry.id,
                objectIndex = objectIndex,
                entrySelector = entrySelector
            };

        private static bool IsStepBudgetExhaustion(Exception exception) =>
            exception is InvalidOperationException &&
            exception.Message.StartsWith(
                "Scenario step budget ", StringComparison.Ordinal);

        private static LovePlusBackgroundDocument ValidateBackgroundContracts()
        {
            var source = LovePlus.Content.LovePlusResources.Load<TextAsset>(
                "LovePlusDemo/Runtime/unity_backgrounds_v1");
            Require(source != null, "background contract");
            var document = LovePlusBackgroundDocument.FromJson(source.text);
            var backgroundIds = new HashSet<uint>(
                document.resource_rows.Select(value => value.background_id));
            for (var backgroundId = 11078u; backgroundId <= 11105u; backgroundId++)
            {
                backgroundIds.Add(backgroundId);
            }
            for (var backgroundId = 25000u; backgroundId <= 25005u; backgroundId++)
            {
                backgroundIds.Add(backgroundId);
            }
            backgroundIds.Add(30000u);

            var wind = new LovePlusNativeWindState();
            foreach (var backgroundId in backgroundIds.OrderBy(value => value))
            {
                wind.SetBackground(checked((int)backgroundId));
                for (var environment = 0; environment < 4; environment++)
                {
                    for (var clock = 0; clock < 4; clock++)
                    {
                        LovePlusNativeSceneLighting.ResolvePreset(
                            checked((int)backgroundId),
                            clock,
                            environment);
                    }
                }
            }
            Debug.Log(
                $"LOVEPLUS_SCRIPT_BANK_PRESENTATION_CONTRACTS_OK: " +
                $"backgrounds={backgroundIds.Count}");
            return document;
        }

        private static void LogFailure(ScriptBankExecutionAuditResult result)
        {
            Debug.LogError(
                $"LOVEPLUS_SCRIPT_BANK_EXECUTION_AUDIT_ENTRY: script={result.script}, " +
                $"status={result.status}, object={result.objectIndex}, " +
                $"entry={result.entrySelector}, steps={result.executedSteps}, " +
                $"suspensions={result.suspensions}, error={result.error}");
        }

        private static void CopyFault(
            LovePlusScenarioPlayerFault fault,
            ScriptBankExecutionAuditResult result)
        {
            if (fault == null)
            {
                return;
            }
            result.faultKind = fault.kind;
            result.faultObjectIndex = fault.objectIndex;
            result.faultBlock = fault.block;
            result.faultSourceOffset = fault.sourceOffset;
            result.faultFunctionId = fault.functionId;
            result.faultFunction = fault.function;
            result.faultArguments = fault.arguments;
        }

        private static HashSet<string> ParseFilters(string value) =>
            new HashSet<string>(
                (value ?? string.Empty)
                    .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(item => item.Trim()),
                StringComparer.OrdinalIgnoreCase);

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Script-bank execution audit setup failed: " + label);
            }
        }

        private readonly struct AuditCase
        {
            public AuditCase(int objectIndex, int entrySelector)
            {
                ObjectIndex = objectIndex;
                EntrySelector = entrySelector;
            }

            public int ObjectIndex { get; }
            public int EntrySelector { get; }
        }

        private sealed class AuditBackgroundSink : IScenarioBackgroundSink
        {
            private readonly LovePlusBackgroundDocument document;
            private readonly LovePlusBackgroundRuntimeState runtimeState =
                new LovePlusBackgroundRuntimeState(
                    roomStyle: 0,
                    state0: 0,
                    state1: 0,
                    state2: 0);
            private readonly LovePlusNativeWindState wind =
                new LovePlusNativeWindState();

            public AuditBackgroundSink(LovePlusBackgroundDocument document)
            {
                this.document = document ??
                    throw new ArgumentNullException(nameof(document));
            }

            public void SetBackground(
                uint selector,
                uint optionMask0,
                uint optionMask1)
            {
                if (selector == uint.MaxValue || selector == ushort.MaxValue)
                {
                    return;
                }
                if (!document.TryResolve(
                        selector,
                        optionMask0,
                        optionMask1,
                        document.default_context_mask,
                        runtimeState,
                        out var resolution))
                {
                    throw new InvalidDataException(
                        $"Background selector {selector} could not be resolved " +
                        $"for option masks 0x{optionMask0:x}/0x{optionMask1:x}.");
                }

                var backgroundId = checked((int)resolution.Resource.background_id);
                wind.SetBackground(backgroundId);
                LovePlusNativeSceneLighting.ResolvePreset(
                    backgroundId,
                    clockSlot: 0,
                    environmentState: 0);
            }
        }
    }

    [Serializable]
    public sealed class ScriptBankExecutionAuditReport
    {
        public string schema = "loveplus-script-bank-execution-audit-v2";
        public string generatedAtUtc;
        public string contentVersion;
        public string catalogVersion;
        public string scope;
        public int selectedScripts;
        public int selected;
        public int passed;
        public int faulted;
        public int bounded;
        public ScriptBankExecutionAuditResult[] results =
            Array.Empty<ScriptBankExecutionAuditResult>();
        [JsonIgnore]
        public string outputPath;
    }

    [Serializable]
    public sealed class ScriptBankExecutionAuditResult
    {
        public string script;
        public string scenarioId;
        public int objectIndex;
        public int entrySelector;
        public string status;
        public int executedSteps;
        public int suspensions;
        public string boundKind;
        public string faultKind;
        public int faultObjectIndex = -1;
        public string faultBlock;
        public int faultSourceOffset = -1;
        public long faultFunctionId;
        public string faultFunction;
        public uint[] faultArguments = Array.Empty<uint>();
        public string error;
    }
}
