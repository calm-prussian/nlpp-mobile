using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private bool scriptBankOpenedFromDebugMenu;
        private bool scriptBankDirectFromSelect;
        private DemoPlayMode scriptBankReturnPlayMode;
        private string scriptBankExpandedFastEntryId;
        private readonly Dictionary<string, Dictionary<int, int[]>> scriptBankFastObjectCache =
            new Dictionary<string, Dictionary<int, int[]>>(StringComparer.Ordinal);

        private readonly struct ScriptBankSearchSpec
        {
            public readonly string SbinQuery;
            public readonly bool HasObjectFilter;
            public readonly int ObjectIndex;
            public readonly bool HasEntryFilter;
            public readonly int EntrySelector;
            public readonly bool Invalid;

            public ScriptBankSearchSpec(
                string sbinQuery,
                bool hasObjectFilter,
                int objectIndex,
                bool hasEntryFilter,
                int entrySelector,
                bool invalid = false)
            {
                SbinQuery = sbinQuery ?? string.Empty;
                HasObjectFilter = hasObjectFilter;
                ObjectIndex = objectIndex;
                HasEntryFilter = hasEntryFilter;
                EntrySelector = entrySelector;
                Invalid = invalid;
            }
        }

        private readonly struct ScriptBankDisplayRow
        {
            public readonly string Label;
            public readonly string Meta;
            public readonly Action OnClick;

            public ScriptBankDisplayRow(string label, string meta, Action onClick)
            {
                Label = label;
                Meta = meta;
                OnClick = onClick;
            }
        }

        private void OpenDebugScriptBank()
        {
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(OpenDebugScriptBank)) return;
            settingsOverlay?.HideImmediately();
            if (gameDebugHost == LovePlusGameSettingsHost.Myroom) HideLoverHome();
            scriptBankReturnPlayMode = activePlayMode;
            scriptBankOpenedFromDebugMenu = true;
            scriptBankDirectFromSelect = false;
            ShowScriptBankSelect();
        }

        private void BackFromScriptBankSelect()
        {
            if (scriptBankOpenedFromDebugMenu)
            {
                StopOriginalScenario();
                scriptBankSelectRoot.SetActive(false);
                scriptBankDetailRoot.SetActive(false);
                scriptBankOpenedFromDebugMenu = false;
                scriptBankDirectFromSelect = false;
                activePlayMode = scriptBankReturnPlayMode;
                if (persistentSession?.Progression?.OpeningProfile != null)
                {
                    activeOpeningProfile = persistentSession.Progression.OpeningProfile;
                    RefreshDialogueTextResolver();
                }
                ReturnToGameDebugMenu();
                return;
            }
            ShowTitle();
        }

        private void ReturnAfterScriptBankReplay()
        {
            if (scriptBankDirectFromSelect)
            {
                ShowScriptBankSelect();
                return;
            }
            ShowScriptBankDetail();
        }

        private static ScriptBankSearchSpec ParseScriptBankSearchQuery(string rawQuery)
        {
            var trimmed = rawQuery?.Trim() ?? string.Empty;
            if (trimmed.Length == 0)
                return new ScriptBankSearchSpec(string.Empty, false, 0, false, 0);

            var tokens = trimmed.Split(new[] { ' ', '\t', '\u3000' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 1)
                return new ScriptBankSearchSpec(tokens[0], false, 0, false, 0);

            if (tokens.Length > 3)
                return new ScriptBankSearchSpec(tokens[0], true, 0, false, 0, invalid: true);

            if (!TryParseScriptBankTokenNumber(tokens[1], "object", "obj", out var objectIndex))
                return new ScriptBankSearchSpec(tokens[0], true, 0, false, 0, invalid: true);

            if (tokens.Length == 2)
                return new ScriptBankSearchSpec(tokens[0], true, objectIndex, false, 0);

            if (!TryParseScriptBankTokenNumber(tokens[2], "entry", "e", out var entrySelector))
                return new ScriptBankSearchSpec(tokens[0], true, objectIndex, true, 0, invalid: true);

            return new ScriptBankSearchSpec(tokens[0], true, objectIndex, true, entrySelector);
        }

        private static bool TryParseScriptBankTokenNumber(
            string token,
            string longPrefix,
            string shortPrefix,
            out int number)
        {
            number = 0;
            if (string.IsNullOrWhiteSpace(token)) return false;
            var candidate = token.Trim();
            if (candidate.StartsWith(longPrefix, StringComparison.OrdinalIgnoreCase))
                candidate = candidate.Substring(longPrefix.Length);
            else if (candidate.StartsWith(shortPrefix, StringComparison.OrdinalIgnoreCase))
                candidate = candidate.Substring(shortPrefix.Length);
            candidate = candidate.TrimStart(':', '#', '_', '-');
            return candidate.Length > 0 &&
                int.TryParse(candidate, NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
                number >= 0;
        }

        private bool TryGetScriptBankObjectEntries(
            LovePlusScenarioPlayerCatalogEntry entry,
            out Dictionary<int, int[]> objectEntries)
        {
            objectEntries = null;
            if (entry == null || string.IsNullOrEmpty(entry.id)) return false;
            if (scriptBankFastObjectCache.TryGetValue(entry.id, out objectEntries))
                return objectEntries != null;
            if (!LovePlusScenarioPlayerLoader.TryReadObjectEntrySelectors(scriptBankScan, entry, out objectEntries))
                return false;
            scriptBankFastObjectCache[entry.id] = objectEntries;
            return true;
        }

        private List<ScriptBankDisplayRow> BuildScriptBankDisplayRows(out int matchedFileCount)
        {
            var rows = new List<ScriptBankDisplayRow>();
            matchedFileCount = 0;
            var spec = ParseScriptBankSearchQuery(scriptBankSearchQuery);
            if (spec.Invalid) return rows;

            var sbinMatches = FilterScriptBankEntriesBySbin(spec.SbinQuery);
            if (!spec.HasObjectFilter)
            {
                matchedFileCount = sbinMatches.Count;
                for (var i = 0; i < sbinMatches.Count; i++)
                {
                    var entry = sbinMatches[i];
                    rows.Add(new ScriptBankDisplayRow(
                        $"{entry.script}.sbin2",
                        $"obj{entry.defaultObjectIndex} · e{entry.defaultEntrySelector}",
                        () => SelectScriptBankEntry(entry)));
                }
                return rows;
            }

            for (var i = 0; i < sbinMatches.Count; i++)
            {
                var entry = sbinMatches[i];
                if (!TryGetScriptBankObjectEntries(entry, out var objectMap) ||
                    !objectMap.TryGetValue(spec.ObjectIndex, out var selectors) ||
                    selectors == null || selectors.Length == 0)
                {
                    continue;
                }

                if (spec.HasEntryFilter)
                {
                    if (Array.IndexOf(selectors, spec.EntrySelector) < 0) continue;
                    matchedFileCount++;
                    var capturedEntry = entry;
                    var capturedObj = spec.ObjectIndex;
                    var capturedSel = spec.EntrySelector;
                    rows.Add(new ScriptBankDisplayRow(
                        $"{entry.script}.sbin2",
                        $"obj{capturedObj} · e{capturedSel} ▶",
                        () => LaunchScriptBankDirect(capturedEntry, capturedObj, capturedSel)));
                    continue;
                }

                matchedFileCount++;
                if (selectors.Length == 1)
                {
                    var capturedEntry = entry;
                    var capturedObj = spec.ObjectIndex;
                    var capturedSel = selectors[0];
                    rows.Add(new ScriptBankDisplayRow(
                        $"{entry.script}.sbin2",
                        $"obj{capturedObj} · e{capturedSel} ▶",
                        () => LaunchScriptBankDirect(capturedEntry, capturedObj, capturedSel)));
                }
                else
                {
                    var expanded = string.Equals(scriptBankExpandedFastEntryId, entry.id, StringComparison.Ordinal);
                    var capturedId = entry.id;
                    var capturedObj = spec.ObjectIndex;
                    rows.Add(new ScriptBankDisplayRow(
                        $"{entry.script}.sbin2",
                        $"obj{capturedObj} · {selectors.Length}入口 {(expanded ? "▴" : "▾")}",
                        () =>
                        {
                            scriptBankExpandedFastEntryId = expanded ? null : capturedId;
                            RefreshScriptBankList();
                        }));
                    if (expanded)
                    {
                        for (var s = 0; s < selectors.Length; s++)
                        {
                            var capturedEntry = entry;
                            var capturedSel = selectors[s];
                            rows.Add(new ScriptBankDisplayRow(
                                $"  ↳ Entry {capturedSel}",
                                $"obj{capturedObj} · 播放 ▶",
                                () => LaunchScriptBankDirect(capturedEntry, capturedObj, capturedSel)));
                        }
                    }
                }
            }
            return rows;
        }

        private IReadOnlyList<LovePlusScenarioPlayerCatalogEntry> FilterScriptBankEntriesBySbin(string sbinQuery)
        {
            var entries = scriptBankEntries ?? Array.Empty<LovePlusScenarioPlayerCatalogEntry>();
            var query = sbinQuery?.Trim() ?? string.Empty;
            return entries
                .Where(entry =>
                    entry != null &&
                    (scriptBankPrefixFilter == '\0' ||
                        (!string.IsNullOrEmpty(entry.script) &&
                            char.ToLowerInvariant(entry.script[0]) == scriptBankPrefixFilter)) &&
                    (query.Length == 0 ||
                        (entry.script?.IndexOf(query, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
                        ($"{entry.script}.sbin2").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
                .ToArray();
        }

        private void LaunchScriptBankDirect(
            LovePlusScenarioPlayerCatalogEntry entry,
            int objectIndex,
            int entrySelector)
        {
            selectedScriptBankEntry = entry ?? throw new ArgumentNullException(nameof(entry));
            selectedScriptBankLoaded = null;
            scriptBankObjectIndex = objectIndex;
            scriptBankEntrySelector = entrySelector;
            scriptBankDirectFromSelect = true;
            if (!TryLoadScriptBankSelection())
            {
                scriptBankDirectFromSelect = false;
                return;
            }
            StartScriptBankReplay();
        }
    }
}
