using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusP2PerformanceSmokeTest
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunTier1UnitAndRegressionFromCommandLine()
        {
            var exitCode = 1;
            try
            {
                VerifyStartupCopyrightOneSecondConstants();
                VerifyPr2TitleOrnamentFilterAndLruSimulation();
                VerifyPr2LoosePrewarmDiagnosticsAndOverloads();
                VerifyPr3PhysicsControllerZeroClosureMultiGroupBehavior();
                VerifyPr3MotionRegionPlayerScratchAndRetirement();
                VerifyPr4RandomAudioOffThreadParseAndBindingRefresh();
                VerifyFastMountSnapshotCacheAndInvalidation();
                VerifyFontsCatalogZeroEagerOptionalFontLoads();
                VerifyTitleDeferredBgmLoopAndBenchmarkCap();
                Debug.Log("LOVEPLUS_P2_TIER1_REGRESSION_OK");
                exitCode = 0;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                LovePlusResources.UnmountForTests();
                EditorApplication.Exit(exitCode);
            }
        }

        private static void VerifyStartupCopyrightOneSecondConstants()
        {
            Require(Mathf.Approximately(LovePlusStartupSequenceController.KonamiDuration, 1.0f),
                "Expected KonamiDuration == 1.0f, got " + LovePlusStartupSequenceController.KonamiDuration);
            Require(Mathf.Approximately(LovePlusStartupSequenceController.ProductionDuration, 1.0f),
                "Expected ProductionDuration == 1.0f, got " + LovePlusStartupSequenceController.ProductionDuration);
            Require(Mathf.Approximately(LovePlusStartupSequenceController.PatchNoticeDuration, 1.0f),
                "Expected PatchNoticeDuration == 1.0f, got " + LovePlusStartupSequenceController.PatchNoticeDuration);
        }

        private static void VerifyPr2TitleOrnamentFilterAndLruSimulation()
        {
            const string catalogPath = "unity-assets/bootstrap/LovePlusDemo/UI/TitleOrnamentRedraw/catalog.json";
            Require(File.Exists(catalogPath), "Missing TitleOrnamentRedraw catalog.json: " + catalogPath);
            var rawJson = File.ReadAllText(catalogPath, Encoding.UTF8);
            var parsed = JObject.Parse(rawJson);
            var sources = (JArray)parsed["sources"];
            var outputs = (JArray)parsed["outputs"];
            Require(sources.Count == 55 && outputs.Count == 48, "Unexpected TitleOrnamentRedraw source/output counts.");

            var allOrnamentIds = outputs
                .Select(o => "LovePlusDemo/UI/TitleOrnamentRedraw/" + Path.GetFileNameWithoutExtension((string)o["file"]))
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();

            // 1. Copyright common-only filter (variant = null)
            Require(LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(rawJson, null, out var commonFilter) &&
                    commonFilter != null,
                "Failed to build common-only Title ornament prewarm filter.");
            var commonKept = allOrnamentIds.Where(commonFilter).ToArray();
            Require(commonKept.Length == 5 &&
                    commonKept.All(id => id.Contains("Title_back_H_mark_0", StringComparison.Ordinal)),
                "Common-only filter should keep exactly the 5 Title_back_H_mark ornaments, got " + commonKept.Length);
            Require(commonFilter("LovePlusDemo/UI/Title/Title_Logo01") &&
                    commonFilter("LovePlusDemo/UI/TitleMenuRedraw/btn00") &&
                    commonFilter("LovePlusDemo/UI/TitleGridRedraw/grid"),
                "Non-ornament Title UI resources must always pass the filter.");

            // 2. All 8 production variants + reversed sources[] order invariance + shared drawing preservation
            var reversedDoc = (JObject)parsed.DeepClone();
            var reversedSources = new JArray(((JArray)reversedDoc["sources"]).Reverse());
            reversedDoc["sources"] = reversedSources;
            var reversedJson = reversedDoc.ToString();

            var variants = new[] { 0, 2, 5, 7, 9, 10, 11, 12 };
            foreach (var v in variants)
            {
                var ok1 = LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(rawJson, v, out var f1);
                var ok2 = LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(reversedJson, v, out var f2);
                Require(ok1 && ok2,
                    "Failed to build variant filter for BG" + v.ToString("00"));

                var set1 = new HashSet<string>(allOrnamentIds.Where(f1), StringComparer.Ordinal);
                var set2 = new HashSet<string>(allOrnamentIds.Where(f2), StringComparer.Ordinal);
                Require(set1.SetEquals(set2), "Reversed sources order changed selected set for BG" + v.ToString("00"));

                var expectedPrefix = $"LovePlusDemo/UI/Title/Backgrounds/BG{v:00}/";
                var expected = new HashSet<string>(StringComparer.Ordinal);
                foreach (var row in sources)
                {
                    var res = (string)row["resource"];
                    var drawing = "LovePlusDemo/UI/TitleOrnamentRedraw/" + (string)row["drawing"];
                    if (res.StartsWith("LovePlusDemo/UI/Title/Backgrounds/Common/", StringComparison.Ordinal) ||
                        res.StartsWith(expectedPrefix, StringComparison.Ordinal))
                    {
                        expected.Add(drawing);
                    }
                }
                Require(set1.SetEquals(expected),
                    $"Variant BG{v:00} mismatch: expected {expected.Count}, got {set1.Count}");
            }

            // Shared drawing check: C_com_bg_00_02 is shared across BG00, BG05, BG07
            LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(rawJson, 5, out var bg05Filter);
            Require(bg05Filter("LovePlusDemo/UI/TitleOrnamentRedraw/C_com_bg_00_02") &&
                    !bg05Filter("LovePlusDemo/UI/TitleOrnamentRedraw/C_com_bg_00_05"),
                "Shared drawing C_com_bg_00_02 should be kept in BG05 while BG00/BG07-only C_com_bg_00_05 is excluded.");

            // 3. Partial pack with 0 rows for BG07 -> returns valid filter (Common + non-ornaments), does NOT fall back to full
            var partialJson = @"{
                ""schema"": ""loveplus-title-ornament-redraw-v1"",
                ""sources"": [
                    { ""resource"": ""LovePlusDemo/UI/Title/Backgrounds/Common/Title_back_H_mark_00"", ""drawing"": ""Title_back_H_mark_00"" },
                    { ""resource"": ""LovePlusDemo/UI/Title/Backgrounds/BG02/C_com_bg_02_01"", ""drawing"": ""C_com_bg_02_01"" },
                    { ""resource"": ""LovePlusDemo/UI/Title/Custom/special_badge"", ""drawing"": ""special_badge"" }
                ]
            }";
            Require(LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(partialJson, 7, out var partialBg07) &&
                    partialBg07 != null,
                "0-row valid theme in partial pack must still return a valid filter.");
            Require(partialBg07("LovePlusDemo/UI/TitleOrnamentRedraw/Title_back_H_mark_00") &&
                    partialBg07("LovePlusDemo/UI/TitleOrnamentRedraw/special_badge") &&
                    !partialBg07("LovePlusDemo/UI/TitleOrnamentRedraw/C_com_bg_02_01"),
                "Partial 0-row theme filter did not keep Common + unknown source while excluding BG02.");

            // 4. Invalid / missing / duplicate-resource catalogs fall back cleanly (return false, include == null)
            Require(!LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(null, 7, out var nullFilter) && nullFilter == null,
                "Null catalog JSON must return false.");
            Require(!LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(@"{""schema"":""wrong"",""sources"":[]}", 7, out var badSchema) && badSchema == null,
                "Wrong schema must return false.");
            var dupJson = @"{
                ""schema"": ""loveplus-title-ornament-redraw-v1"",
                ""sources"": [
                    { ""resource"": ""LovePlusDemo/UI/Title/Backgrounds/Common/a"", ""drawing"": ""a1"" },
                    { ""resource"": ""LovePlusDemo/UI/Title/Backgrounds/Common/a"", ""drawing"": ""a2"" }
                ]
            }";
            Require(!LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(dupJson, 7, out var dupFilter) && dupFilter == null,
                "Duplicate source resource must return false.");

            // 5. Dual-limit (96 items / 96 MiB) LRU simulation on local extra/ when available
            if (Directory.Exists("resource/extra"))
            {
                using var realLoose = LovePlusLooseExtraStore.TryMount("resource");
                if (realLoose != null)
                {
                    VerifyDualLimitLruZeroDuplicateDecodes(realLoose, rawJson, variants);
                }
            }
        }

        private static void VerifyDualLimitLruZeroDuplicateDecodes(
            LovePlusLooseExtraStore store,
            string ornamentCatalogJson,
            int[] variants)
        {
            const int maxEntries = 96;
            const long maxBytes = 96L * 1024L * 1024L;

            var allPrefixes = new[]
            {
                "LovePlusDemo/HighDefinition/UI/Title/",
                "LovePlusDemo/UI/Title",
                "LovePlusDemo/HighDefinition/UI/FileSelect/",
                "LovePlusDemo/UI/FileSelect",
                "LovePlusDemo/UI/Schedule",
                "LovePlusDemo/UI/StoryFooterRedraw",
                "LovePlusDemo/UI/StoryWindowRedraw",
                "LovePlusDemo/UI/RoomIconRedraw",
                "LovePlusDemo/UI/Myroom",
            };

            // Measure decoded RGBA32 byte sizes from PNG IHDR headers without GPU allocations
            var sizeById = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var p in allPrefixes)
            {
                foreach (var id in store.GetTextureResourcesWithPrefix(p))
                {
                    if (sizeById.ContainsKey(id)) continue;
                    if (store.TryReadBytes(id, out var png) && TryReadPngDimensions(png, out var w, out var h))
                        sizeById[id] = Math.Max(4096L, 4L * w * h);
                }
            }
            if (sizeById.Count < 80)
                return;

            LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(ornamentCatalogJson, null, out var commonFilter);

            int SimulateWorstDuplicateDecodes(bool filterTitleOrnaments, bool trimCopyrightTail)
            {
                var worstDuplicates = 0;
                foreach (var v in variants)
                {
                    LovePlusTitleOrnamentArt.TryBuildPrewarmFilterFromCatalogJson(ornamentCatalogJson, v, out var variantFilter);
                    var lru = new LinkedList<string>();
                    var map = new Dictionary<string, (LinkedListNode<string> Node, long Bytes)>(StringComparer.Ordinal);
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    var hdUiCatalogCached = new HashSet<string>(StringComparer.Ordinal);
                    long usedBytes = 0;
                    var duplicateDecodes = 0;

                    void AccessLoose(string id)
                    {
                        if (!sizeById.TryGetValue(id, out var est)) return;
                        if (map.TryGetValue(id, out var hit))
                        {
                            lru.Remove(hit.Node);
                            lru.AddFirst(hit.Node);
                            return;
                        }
                        if (!seen.Add(id))
                            duplicateDecodes++;
                        var node = lru.AddFirst(id);
                        map[id] = (node, est);
                        usedBytes += est;
                        while ((map.Count > maxEntries || usedBytes > maxBytes) && lru.Last != null && lru.Count > 1)
                        {
                            var victim = lru.Last.Value;
                            lru.RemoveLast();
                            usedBytes -= map[victim].Bytes;
                            map.Remove(victim);
                        }
                    }

                    // Matches LovePlusHighDefinitionUi.PrewarmCatalogTexturesCoroutine (caches entry.Texture once)
                    void PrewarmHdCatalog(string prefix)
                    {
                        foreach (var id in store.GetTextureResourcesWithPrefix(prefix))
                        {
                            if (!hdUiCatalogCached.Add(id)) continue;
                            AccessLoose(id);
                        }
                    }

                    void PrewarmLoose(string prefix, Func<string, bool> filter = null)
                    {
                        foreach (var id in store.GetTextureResourcesWithPrefix(prefix))
                        {
                            if (filter != null && !filter(id)) continue;
                            AccessLoose(id);
                        }
                    }

                    var cFilter = filterTitleOrnaments ? commonFilter : null;
                    var iFilter = filterTitleOrnaments ? variantFilter : null;

                    // Phase 1: PrewarmVisualsDuringCopyrightCoroutine
                    PrewarmHdCatalog("LovePlusDemo/HighDefinition/UI/Title/");
                    PrewarmLoose("LovePlusDemo/UI/Title", cFilter);
                    PrewarmHdCatalog("LovePlusDemo/HighDefinition/UI/FileSelect/");
                    PrewarmLoose("LovePlusDemo/UI/FileSelect");
                    PrewarmLoose("LovePlusDemo/UI/Schedule");
                    PrewarmLoose("LovePlusDemo/UI/StoryFooterRedraw");
                    if (!trimCopyrightTail)
                    {
                        PrewarmLoose("LovePlusDemo/UI/StoryWindowRedraw");
                        PrewarmLoose("LovePlusDemo/UI/RoomIconRedraw");
                        PrewarmLoose("LovePlusDemo/UI/Myroom");
                    }

                    // Phase 2: InitializeDemoCoroutine
                    PrewarmHdCatalog("LovePlusDemo/HighDefinition/UI/Title/");
                    PrewarmLoose("LovePlusDemo/UI/Title", iFilter);
                    PrewarmHdCatalog("LovePlusDemo/HighDefinition/UI/FileSelect/");
                    PrewarmLoose("LovePlusDemo/UI/FileSelect");
                    PrewarmLoose("LovePlusDemo/UI/Schedule");
                    PrewarmLoose("LovePlusDemo/UI/StoryFooterRedraw");
                    PrewarmLoose("LovePlusDemo/UI/StoryWindowRedraw");
                    PrewarmLoose("LovePlusDemo/UI/RoomIconRedraw");
                    PrewarmLoose("LovePlusDemo/UI/Myroom");

                    if (duplicateDecodes > worstDuplicates)
                        worstDuplicates = duplicateDecodes;
                }
                return worstDuplicates;
            }

            var baselineDuplicates = SimulateWorstDuplicateDecodes(filterTitleOrnaments: false, trimCopyrightTail: false);
            var filterOnlyDuplicates = SimulateWorstDuplicateDecodes(filterTitleOrnaments: true, trimCopyrightTail: false);
            var pr2Duplicates = SimulateWorstDuplicateDecodes(filterTitleOrnaments: true, trimCopyrightTail: true);

            Require(baselineDuplicates > 100 && filterOnlyDuplicates > 50 && pr2Duplicates == 0,
                $"Unexpected dual-limit LRU duplicate decode trajectory: baseline={baselineDuplicates}, filterOnly={filterOnlyDuplicates}, pr2={pr2Duplicates}");
        }

        private static bool TryReadPngDimensions(byte[] bytes, out int width, out int height)
        {
            width = height = 0;
            if (bytes == null || bytes.Length < 24 ||
                bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47)
            {
                return false;
            }
            width = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
            height = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
            return width > 0 && height > 0;
        }

        private static void VerifyPr2LoosePrewarmDiagnosticsAndOverloads()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "loveplus-p2-loose-smoke-" + Guid.NewGuid().ToString("N"));
            try
            {
                var ornamentDir = Path.Combine(tempRoot, "extra", "HighDefinition", "UI", "TitleOrnamentRedraw");
                var barDir = Path.Combine(tempRoot, "extra", "HighDefinition", "UI", "TitleBarRedraw");
                Directory.CreateDirectory(ornamentDir);
                Directory.CreateDirectory(barDir);

                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var pngBytes = tex.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(tex);

                File.WriteAllBytes(Path.Combine(ornamentDir, "Title_back_H_mark_00.png"), pngBytes);
                File.WriteAllBytes(Path.Combine(ornamentDir, "C_com_bg_02_01.png"), pngBytes);
                File.WriteAllBytes(Path.Combine(ornamentDir, "C_com_bg_07_02.png"), pngBytes);
                File.WriteAllBytes(Path.Combine(barDir, "bar_bg.png"), pngBytes);
                File.WriteAllText(Path.Combine(ornamentDir, "catalog.json"), @"{
                    ""schema"": ""loveplus-title-ornament-redraw-v1"",
                    ""sources"": [
                        { ""resource"": ""LovePlusDemo/UI/Title/Backgrounds/Common/Title_back_H_mark_00"", ""drawing"": ""Title_back_H_mark_00"" },
                        { ""resource"": ""LovePlusDemo/UI/Title/Backgrounds/BG02/C_com_bg_02_01"", ""drawing"": ""C_com_bg_02_01"" },
                        { ""resource"": ""LovePlusDemo/UI/Title/Backgrounds/BG07/C_com_bg_07_02"", ""drawing"": ""C_com_bg_07_02"" }
                    ]
                }", Encoding.UTF8);

                // Minimal rom-index so Mount(tempRoot) activates looseExtraStore cleanly
                var romDir = Path.Combine(tempRoot, "rom");
                Directory.CreateDirectory(romDir);
                File.WriteAllText(Path.Combine(romDir, "rom-index.json"),
                    @"{""schema"":""loveplus-rom-index-v1"",""packs"":[],""entries"":[]}", Encoding.UTF8);

                LovePlusResources.UnmountForTests();
                var mount = LovePlusResources.Mount(tempRoot);
                while (mount.MoveNext()) { }

                Require(LovePlusTitleOrnamentArt.TryBuildPrewarmFilter(null, out var commonFilter),
                    "TryBuildPrewarmFilter(null) failed on mounted loose catalog.");
                var budget = System.Diagnostics.Stopwatch.StartNew();
                // Test 5-arg overload (common-only)
                var prewarm1 = LovePlusResources.PrewarmLooseSpritesCoroutine(
                    "LovePlusDemo/UI/Title", budget, 10, null, commonFilter);
                while (prewarm1.MoveNext()) { }

                Require(LovePlusResources.TryGetLooseExtraDiagnostics(out var diag1), "Missing loose extra diagnostics.");
                Require(diag1.PrewarmCandidates == 4 && diag1.PrewarmFilteredOut == 2 &&
                        diag1.FirstDecodes == 2 && diag1.DuplicateDecodes == 0,
                    $"Unexpected Phase-1 diagnostics: cand={diag1.PrewarmCandidates}, filt={diag1.PrewarmFilteredOut}, first={diag1.FirstDecodes}");

                // Test 5-arg overload (variant 7) -> 2 cache hits + 1 new decode, 0 duplicate decodes!
                Require(LovePlusTitleOrnamentArt.TryBuildPrewarmFilter(7, out var bg07Filter),
                    "TryBuildPrewarmFilter(7) failed.");
                var prewarm2 = LovePlusResources.PrewarmLooseSpritesCoroutine(
                    "LovePlusDemo/UI/Title", budget, 10, null, bg07Filter);
                while (prewarm2.MoveNext()) { }

                Require(LovePlusResources.TryGetLooseExtraDiagnostics(out var diag2), "Missing Phase-2 diagnostics.");
                Require(diag2.FirstDecodes == 3 && diag2.DuplicateDecodes == 0 && diag2.CacheHits >= 2,
                    $"Unexpected Phase-2 diagnostics: first={diag2.FirstDecodes}, dup={diag2.DuplicateDecodes}, hits={diag2.CacheHits}");
            }
            finally
            {
                LovePlusResources.UnmountForTests();
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private static void VerifyPr3PhysicsControllerZeroClosureMultiGroupBehavior()
        {
            var host = new GameObject("PR3 Physics Test Host");
            try
            {
                var controller = host.AddComponent<LovePlusNativePhysicsController>();
                var groupsField = typeof(LovePlusNativePhysicsController).GetField("groups", PrivateInstance);
                var groupList = (IList)groupsField.GetValue(controller);
                var groupType = groupsField.FieldType.GetGenericArguments()[0];
                var defField = groupType.GetField("Definition");
                var defType = defField.FieldType;
                var partField = defType.GetField("part");
                var animDrivenField = groupType.GetField("AnimationDriven");
                var pendingResetField = groupType.GetField("PendingReset");

                object MakeGroup(int part)
                {
                    var g = Activator.CreateInstance(groupType, nonPublic: true);
                    var d = Activator.CreateInstance(defType, nonPublic: true);
                    partField.SetValue(d, part);
                    defField.SetValue(g, d);
                    return g;
                }

                var gSkirtA = MakeGroup(4);
                var gHair = MakeGroup(1);
                var gSkirtB = MakeGroup(4);
                groupList.Add(gSkirtA);
                groupList.Add(gHair);
                groupList.Add(gSkirtB);

                Require(controller.HasPart(4) && controller.HasPart(1) && !controller.HasPart(9),
                    "HasPart returned wrong result.");
                Require(!controller.IsPartAnimationDriven(4), "Initial IsPartAnimationDriven should be false.");

                controller.SetPartAnimationDriven(4, driven: true);
                Require(controller.IsPartAnimationDriven(4) && !controller.IsPartAnimationDriven(1),
                    "SetPartAnimationDriven(4, true) did not mark part 4 driven.");
                Require((bool)animDrivenField.GetValue(gSkirtA) &&
                        (bool)animDrivenField.GetValue(gSkirtB) &&
                        !(bool)animDrivenField.GetValue(gHair),
                    "Both matching part=4 groups must be updated without touching part=1.");
                Require(!(bool)pendingResetField.GetValue(gSkirtA) && !(bool)pendingResetField.GetValue(gSkirtB),
                    "Enabling AnimationDriven must not set PendingReset.");

                controller.SetPartAnimationDriven(4, driven: false);
                Require(!controller.IsPartAnimationDriven(4), "Part 4 should no longer be animation driven.");
                Require((bool)pendingResetField.GetValue(gSkirtA) &&
                        (bool)pendingResetField.GetValue(gSkirtB) &&
                        !(bool)pendingResetField.GetValue(gHair),
                    "Transitioning driven true->false must set PendingReset on ALL matching groups.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void VerifyPr3MotionRegionPlayerScratchAndRetirement()
        {
            if (Directory.Exists("resource"))
            {
                LovePlusResources.UnmountForTests();
                var mount = LovePlusResources.Mount("resource");
                while (mount.MoveNext()) { }
            }

            var player = new LovePlusNativeMotionRegionPlayer();
            try
            {
                var scratchField = typeof(LovePlusNativeMotionRegionPlayer)
                    .GetField("skirtBodyDescriptorScratch", PrivateInstance);
                var scratch = (LovePlusNativeMotionRegionState.Descriptor)scratchField.GetValue(player);
                Require(scratch != null && scratch.First != null && scratch.Second != null,
                    "skirtBodyDescriptorScratch must pre-allocate First and Second Clock instances.");
                var initialFirstRef = scratch.First;
                var initialSecondRef = scratch.Second;

                var host = new GameObject("PR3 Motion Region Host");
                try
                {
                    player.Bind(host, _ => null, nativeSkirt: true);
                    player.Tick(0.016f, null, 3.5f, false, null, 1.25f, 0.4f, 1, synchronizeSkirt: false);
                    Require(ReferenceEquals(scratch.First, initialFirstRef) &&
                            ReferenceEquals(scratch.Second, initialSecondRef),
                        "MotionRegionPlayer.Tick allocated a new Clock instead of reusing pre-allocated Clock instances.");
                    Require(scratch.First.Flags == 2 && scratch.Second.Flags == 2 &&
                            Mathf.Approximately(scratch.First.Frame, 3.5f) &&
                            Mathf.Approximately(scratch.Second.Frame, 1.25f) &&
                            Mathf.Approximately(scratch.Weight, 0.4f),
                        "skirtBodyDescriptorScratch Clock fields were not updated accurately.");
                }
                finally
                {
                    player.Unbind();
                    UnityEngine.Object.DestroyImmediate(host);
                }
            }
            finally
            {
                player.Dispose();
                LovePlusResources.UnmountForTests();
            }
        }

        private static void VerifyPr4RandomAudioOffThreadParseAndBindingRefresh()
        {
            // 1. Verify BuildSoundFontBindingIndex & CachedSoundFont BindingSource refresh contract via reflection
            var buildIndexMethod = typeof(UnityScenarioAudioSink).GetMethod(
                "BuildSoundFontBindingIndex",
                BindingFlags.Static | BindingFlags.NonPublic);
            Require(buildIndexMethod != null, "Missing BuildSoundFontBindingIndex helper on UnityScenarioAudioSink.");

            var sfOld = new LovePlusRandomSoundFontData
            {
                source = "s",
                runtime_path = "p",
                sha256 = "h1",
                sample_pcm_sha256 = "h2",
                bindings = new[]
                {
                    new LovePlusRandomSampleBindingData { encoded_program = 10, key = 60, velocity = 100, samples = Array.Empty<LovePlusRandomResolvedSampleData>() },
                },
            };
            var sfNew = new LovePlusRandomSoundFontData
            {
                source = "s",
                runtime_path = "p",
                sha256 = "h1",
                sample_pcm_sha256 = "h2",
                bindings = new[]
                {
                    new LovePlusRandomSampleBindingData { encoded_program = 22, key = 64, velocity = 127, samples = Array.Empty<LovePlusRandomResolvedSampleData>() },
                },
            };

            var args1 = new object[] { sfOld, null, null };
            buildIndexMethod.Invoke(null, args1);
            var bindings1 = (Dictionary<(int, int, int), LovePlusRandomSampleBindingData>)args1[1];
            var programs1 = (HashSet<int>)args1[2];
            Require(bindings1.ContainsKey((10, 60, 100)) && programs1.Contains(10),
                "Initial SoundFont binding index failed.");

            var args2 = new object[] { sfNew, null, null };
            buildIndexMethod.Invoke(null, args2);
            var bindings2 = (Dictionary<(int, int, int), LovePlusRandomSampleBindingData>)args2[1];
            var programs2 = (HashSet<int>)args2[2];
            Require(!ReferenceEquals(sfOld, sfNew) &&
                    bindings2.ContainsKey((22, 64, 127)) &&
                    !bindings2.ContainsKey((10, 60, 100)) &&
                    programs2.Contains(22),
                "Refreshed SoundFont binding index did not update to new LovePlusRandomSoundFontData instance.");

            // 2. Verify ParseRandomContractText error classification & Initialize generation reset
            var parseMethod = typeof(UnityScenarioAudioSink).GetMethod(
                "ParseRandomContractText",
                BindingFlags.Static | BindingFlags.NonPublic);
            Require(parseMethod != null, "Missing ParseRandomContractText on UnityScenarioAudioSink.");
            var badResult = parseMethod.Invoke(null, new object[] { "{ not valid json" });
            var failureKindField = badResult.GetType().GetField("FailureKind");
            Require(failureKindField.GetValue(badResult).ToString() == "InvalidContract",
                "Corrupt JSON must classify as InvalidContract.");

            var host = new GameObject("PR4 Audio Sink Smoke Host");
            try
            {
                var voice = host.AddComponent<AudioSource>();
                var sink = host.AddComponent<UnityScenarioAudioSink>();
                var emptyDoc = new LovePlusAudioDocument
                {
                    schema = "loveplus-unity-audio-v1",
                    entries = Array.Empty<LovePlusAudioEntryData>(),
                };
                sink.Initialize(emptyDoc, voice);
                var genField = typeof(UnityScenarioAudioSink).GetField("audioGeneration", PrivateInstance);
                var taskField = typeof(UnityScenarioAudioSink).GetField("randomRuntimeDocumentTask", PrivateInstance);
                var gen1 = (int)genField.GetValue(sink);
                Require(taskField.GetValue(sink) == null, "Initial randomRuntimeDocumentTask must be null.");

                // Re-initializing increments audioGeneration and clears any shared contract task reference
                sink.Initialize(emptyDoc, voice);
                var gen2 = (int)genField.GetValue(sink);
                Require(gen2 == gen1 + 1 && taskField.GetValue(sink) == null,
                    "Initialize() must increment audioGeneration and reset randomRuntimeDocumentTask.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // PlayMode end-to-end smoke test for the Automated LiveHouse Date FPS Benchmark
        private static bool liveHousePlayModeStopping;
        private static string liveHousePlayModeFailure;
        private static string liveHouseCapturedBenchmarkReport;
        private static double liveHousePlayModeDeadline;
        private static bool liveHouseStartedBenchmark;
        private static string liveHouseOldSaveRoot;
        private static string liveHouseOldActionInterval;
        private static string liveHouseTempSaveDir;
        private static string liveHousePreBenchmarkSaveSnapshot;
        private static bool liveHouseOldSkipStartup;
        private static bool liveHouseOldEnterPlayOptionsEnabled;
        private static EnterPlayModeOptions liveHouseOldEnterPlayOptions;

        public static void RunLiveHouseDateBenchmarkPlayModeSmokeFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("LiveHouse Date Benchmark PlayMode smoke requires graphics (omit -nographics and -quit).");

            liveHouseOldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            liveHouseOldActionInterval = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_BENCHMARK_ACTION_INTERVAL");
            liveHouseTempSaveDir = Path.GetFullPath("Builds/tmp/date-benchmark-smoke/" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(liveHouseTempSaveDir);
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", liveHouseTempSaveDir);
            Environment.SetEnvironmentVariable("LOVEPLUS_DATE_BENCHMARK_ACTION_INTERVAL", "0.03");

            liveHouseOldSkipStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = true;
            liveHouseOldEnterPlayOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            liveHouseOldEnterPlayOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

            liveHousePlayModeStopping = false;
            liveHousePlayModeFailure = null;
            liveHouseCapturedBenchmarkReport = null;
            liveHousePreBenchmarkSaveSnapshot = null;
            liveHouseStartedBenchmark = false;
            Application.logMessageReceived += OnLiveHouseBenchmarkLog;
            EditorApplication.playModeStateChanged += OnLiveHouseBenchmarkPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void OnLiveHouseBenchmarkLog(string condition, string stackTrace, LogType type)
        {
            if (condition != null && condition.StartsWith("LOVEPLUS_DATE_BENCHMARK_RESULT:\n", StringComparison.Ordinal))
            {
                liveHouseCapturedBenchmarkReport = condition;
            }
            if ((type == LogType.Exception || type == LogType.Error) && liveHousePlayModeFailure == null)
            {
                liveHousePlayModeFailure = condition + "\n" + stackTrace;
            }
        }

        private static void OnLiveHouseBenchmarkPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                liveHousePlayModeDeadline = EditorApplication.timeSinceStartup + 480.0;
                EditorApplication.update += TickLiveHouseBenchmarkSmoke;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && liveHousePlayModeStopping)
            {
                EditorApplication.playModeStateChanged -= OnLiveHouseBenchmarkPlayModeChanged;
                Application.logMessageReceived -= OnLiveHouseBenchmarkLog;
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", liveHouseOldSaveRoot);
                Environment.SetEnvironmentVariable("LOVEPLUS_DATE_BENCHMARK_ACTION_INTERVAL", liveHouseOldActionInterval);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = liveHouseOldSkipStartup;
                EditorSettings.enterPlayModeOptionsEnabled = liveHouseOldEnterPlayOptionsEnabled;
                EditorSettings.enterPlayModeOptions = liveHouseOldEnterPlayOptions;
                try { if (Directory.Exists(liveHouseTempSaveDir)) Directory.Delete(liveHouseTempSaveDir, true); } catch { }

                if (liveHousePlayModeFailure != null)
                {
                    Debug.LogError("LOVEPLUS_LIVEHOUSE_DATE_BENCHMARK_SMOKE_FAILED: " + liveHousePlayModeFailure);
                    EditorApplication.Exit(1);
                }
                else
                {
                    Debug.Log("LOVEPLUS_LIVEHOUSE_DATE_BENCHMARK_SMOKE_OK");
                    EditorApplication.Exit(0);
                }
            }
        }

        private static void TickLiveHouseBenchmarkSmoke()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup < liveHousePlayModeDeadline,
                    "Automated LiveHouse Date Benchmark timed out in PlayMode.");
                var demo = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (demo == null) return;
                var initField = typeof(LovePlusDemoBootstrap).GetField("demoInitialized", PrivateInstance);
                if (!(bool)initField.GetValue(demo)) return;

                if (!liveHouseStartedBenchmark)
                {
                    var titlePrepField = typeof(LovePlusDemoBootstrap).GetField("titleSavePreparation", PrivateInstance);
                    if (titlePrepField?.GetValue(demo) is System.Threading.Tasks.Task prepTask && !prepTask.IsCompleted)
                        return;

                    var bindSnapshots = typeof(LovePlusDemoBootstrap).GetMethod("BindFileSelectSnapshots", PrivateInstance);
                    bindSnapshots?.Invoke(demo, new object[] { false });

                    liveHouseStartedBenchmark = true;
                    liveHousePreBenchmarkSaveSnapshot = CaptureDirectorySnapshot(liveHouseTempSaveDir);
                    Require(demo.StartAutomatedLiveHouseDateBenchmark(0, openedFromDebugMenu: true, LovePlusGameSettingsHost.Title),
                        "StartAutomatedLiveHouseDateBenchmark(0) returned false.");
                    return;
                }

                var quickStop = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_BENCHMARK_SMOKE_QUICK_STOP") == "1";
                var allPhasesStop = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_BENCHMARK_SMOKE_ALL_PHASES_STOP") == "1";
                if (quickStop && demo.IsAutomatedDateBenchmarkRunning)
                {
                    var sampleCountField = typeof(LovePlusDemoBootstrap).GetField("dateBenchmarkSampleCount", PrivateInstance);
                    if ((int)sampleCountField.GetValue(demo) >= 20)
                    {
                        var finishMethod = typeof(LovePlusDemoBootstrap).GetMethod("FinishDateBenchmarkCore", PrivateInstance);
                        finishMethod.Invoke(demo, new object[] { true, null });
                    }
                }
                else if (allPhasesStop && demo.IsAutomatedDateBenchmarkRunning)
                {
                    var sampleCountField = typeof(LovePlusDemoBootstrap).GetField("dateBenchmarkSampleCount", PrivateInstance);
                    var phasesField = typeof(LovePlusDemoBootstrap).GetField("dateBenchmarkFramePhases", PrivateInstance);
                    var sampleCount = (int)sampleCountField.GetValue(demo);
                    var phases = (byte[])phasesField.GetValue(demo);
                    if (phases != null && HasMinimumSamplesPerPhase(phases, sampleCount, 5, 50))
                    {
                        var finishMethod = typeof(LovePlusDemoBootstrap).GetMethod("FinishDateBenchmarkCore", PrivateInstance);
                        finishMethod.Invoke(demo, new object[] { true, null });
                    }
                }

                if (!demo.IsAutomatedDateBenchmarkRunning)
                {
                    var postTitlePrepField = typeof(LovePlusDemoBootstrap).GetField("titleSavePreparation", PrivateInstance);
                    if (postTitlePrepField?.GetValue(demo) is System.Threading.Tasks.Task postPrepTask && !postPrepTask.IsCompleted)
                        return;

                    Require(!string.IsNullOrEmpty(liveHouseCapturedBenchmarkReport),
                        "Automated LiveHouse Date Benchmark finished without emitting LOVEPLUS_DATE_BENCHMARK_RESULT.");
                    if (!quickStop)
                    {
                        Require(liveHouseCapturedBenchmarkReport.Contains("6/6/6/6 心", StringComparison.Ordinal),
                            "Benchmark report did not record maxed 6/6/6/6 Boyfriend Power:\n" + liveHouseCapturedBenchmarkReport);
                        Require(
                            liveHouseCapturedBenchmarkReport.Contains("1. 准备与碰面(满男友力)", StringComparison.Ordinal) &&
                            liveHouseCapturedBenchmarkReport.Contains("2. LiveHouse 主场景", StringComparison.Ordinal) &&
                            liveHouseCapturedBenchmarkReport.Contains("3. 逛街与街区移动", StringComparison.Ordinal) &&
                            liveHouseCapturedBenchmarkReport.Contains("4. 餐厅点餐与进食", StringComparison.Ordinal) &&
                            liveHouseCapturedBenchmarkReport.Contains("5. 返程与告别", StringComparison.Ordinal),
                            "Benchmark report missing one or more expected LiveHouse date phases:\n" + liveHouseCapturedBenchmarkReport);
                    }
                    Require(liveHouseCapturedBenchmarkReport.Contains("LiveHouse", StringComparison.Ordinal) &&
                            liveHouseCapturedBenchmarkReport.Contains("▶ 全程汇总", StringComparison.Ordinal) &&
                            !liveHouseCapturedBenchmarkReport.Contains("等待交互超时", StringComparison.Ordinal),
                        "Benchmark report missing LiveHouse, overall summary, or hit watchdog timeout:\n" + liveHouseCapturedBenchmarkReport);
                    var postSnapshot = CaptureDirectorySnapshot(liveHouseTempSaveDir);
                    Require(string.Equals(liveHousePreBenchmarkSaveSnapshot, postSnapshot, StringComparison.Ordinal),
                        $"Temporary benchmark date mutated the real save root! before=[{liveHousePreBenchmarkSaveSnapshot}] after=[{postSnapshot}]");
                    FinishLiveHouseBenchmarkPlayMode();
                }
            }
            catch (Exception ex)
            {
                if (liveHousePlayModeFailure == null)
                    liveHousePlayModeFailure = ex.ToString();
                FinishLiveHouseBenchmarkPlayMode();
            }
        }

        private static bool HasMinimumSamplesPerPhase(byte[] phases, int sampleCount, int phaseCount, int minSamples)
        {
            var counts = new int[phaseCount];
            var limit = Math.Min(sampleCount, phases.Length);
            for (var i = 0; i < limit; i++)
            {
                var p = phases[i];
                if (p < phaseCount)
                    counts[p]++;
            }
            for (var p = 0; p < phaseCount; p++)
            {
                if (counts[p] < minSamples)
                    return false;
            }
            return true;
        }

        private static string CaptureDirectorySnapshot(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return string.Empty;
            var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.Ordinal)
                .Select(p => Path.GetRelativePath(dir, p) + "=" + File.ReadAllText(p, Encoding.UTF8));
            return string.Join("\n---\n", files);
        }

        private static void FinishLiveHouseBenchmarkPlayMode()
        {
            if (liveHousePlayModeStopping) return;
            liveHousePlayModeStopping = true;
            EditorApplication.update -= TickLiveHouseBenchmarkSmoke;
            EditorApplication.isPlaying = false;
        }

        private static void VerifyFastMountSnapshotCacheAndInvalidation()
        {
            var tempRoot = Path.GetFullPath("Builds/tmp/fast-mount-smoke/" + Guid.NewGuid().ToString("N"));
            var cacheDir = Path.Combine(tempRoot, "cache");
            var contentDir = Path.Combine(tempRoot, "content");
            var oldOverride = LovePlusRomDirectStore.StreamCacheRootOverrideForTests;
            try
            {
                Directory.CreateDirectory(cacheDir);
                LovePlusRomDirectStore.StreamCacheRootOverrideForTests = cacheDir;

                // 1. Loose extra fast-mount cache hit + directory mutation invalidation
                var extraUiDir = Path.Combine(contentDir, "extra", "UI", "TitleBarRedraw");
                Directory.CreateDirectory(extraUiDir);
                var png1 = Path.Combine(extraUiDir, "bar_a.png");
                File.WriteAllBytes(png1, new byte[] { 1, 2, 3, 4 });

                using (var s1 = LovePlusLooseExtraStore.TryMount(contentDir, allowStartupSnapshotCache: true))
                {
                    Require(s1 != null && s1.Count == 1 && s1.Contains("LovePlusDemo/UI/TitleBarRedraw/bar_a"),
                        "Initial loose extra mount failed.");
                }
                Require(Directory.Exists(Path.Combine(cacheDir, "loveplus-fast-mount-v1")),
                    "Fast-mount cache folder was not created.");
                using (var s2 = LovePlusLooseExtraStore.TryMount(contentDir, allowStartupSnapshotCache: true))
                {
                    Require(s2 != null && s2.Count == 1 && s2.Contains("LovePlusDemo/UI/TitleBarRedraw/bar_a"),
                        "Cached loose extra mount did not preserve entry.");
                }

                // Add a new file in extraUiDir and nudge directory mtime by +2s to ensure deterministic invalidation
                var png2 = Path.Combine(extraUiDir, "bar_b.png");
                File.WriteAllBytes(png2, new byte[] { 5, 6, 7, 8 });
                Directory.SetLastWriteTimeUtc(extraUiDir, DateTime.UtcNow.AddSeconds(2));
                using (var s3 = LovePlusLooseExtraStore.TryMount(contentDir, allowStartupSnapshotCache: true))
                {
                    Require(s3 != null && s3.Count == 2 && s3.Contains("LovePlusDemo/UI/TitleBarRedraw/bar_b"),
                        "Loose extra fast-mount snapshot failed to invalidate after directory mtime change.");
                }

                // 2. ROM-direct fast-mount cache hit + pack truncation invalidation
                var romPacksDir = Path.Combine(contentDir, "rom", "packs");
                Directory.CreateDirectory(romPacksDir);
                var packFile = Path.Combine(romPacksDir, "test_00.lpar");
                File.WriteAllBytes(packFile, Encoding.UTF8.GetBytes("hello-world"));
                var romIndexFile = Path.Combine(contentDir, "rom", "rom-index.json");
                File.WriteAllText(romIndexFile,
                    "{\"schema\":\"loveplus-rom-index-v1\",\"packs\":[{\"path\":\"rom/packs/test_00.lpar\",\"size\":11,\"sha256\":\"abc\"}]," +
                    "\"entries\":[{\"resource\":\"LovePlusDemo/Test/Hello\",\"kind\":\"text\",\"pack\":\"rom/packs/test_00.lpar\",\"offset\":0,\"length\":11}]}",
                    Encoding.UTF8);

                using (var r1 = LovePlusRomDirectStore.TryMount(contentDir, allowStartupSnapshotCache: true))
                using (var r2 = LovePlusRomDirectStore.TryMount(contentDir, allowStartupSnapshotCache: true))
                {
                    Require(r1 != null && r2 != null && r2.EntryCount == 1 && r2.Contains("LovePlusDemo/Test/Hello"),
                        "Cached ROM direct mount failed.");
                }

                // Truncating the pack file must reject the snapshot and fail validation!
                File.WriteAllBytes(packFile, Encoding.UTF8.GetBytes("short"));
                var threwOnTruncatedPack = false;
                try
                {
                    using var _ = LovePlusRomDirectStore.TryMount(contentDir, allowStartupSnapshotCache: true);
                }
                catch (InvalidDataException)
                {
                    threwOnTruncatedPack = true;
                }
                Require(threwOnTruncatedPack, "ROM snapshot cache must reject truncated pack files.");
            }
            finally
            {
                LovePlusRomDirectStore.StreamCacheRootOverrideForTests = oldOverride;
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private static void VerifyFontsCatalogZeroEagerOptionalFontLoads()
        {
            var entriesField = typeof(LovePlusFonts).GetField("entries", BindingFlags.Static | BindingFlags.NonPublic);
            var builtField = typeof(LovePlusFonts).GetField("entriesBuilt", BindingFlags.Static | BindingFlags.NonPublic);
            entriesField?.SetValue(null, null);
            builtField?.SetValue(null, false);

            var defaultFont = LovePlusResources.Load<Font>(LovePlusFonts.FallbackResource);
            Require(defaultFont != null, "Missing default fallback font sarasa-ui-sc.");

            var settings = new LovePlusGameSettingsState();
            LovePlusFonts.Configure(settings, defaultFont);
            var entries = LovePlusFonts.Entries;
            Require(entries.Count >= 13, "Expected >= 13 font catalog entries, got " + entries.Count);

            var requestedField = typeof(LovePlusFonts.Entry).GetField("Requested", BindingFlags.Instance | BindingFlags.NonPublic);
            var fontField = typeof(LovePlusFonts.Entry).GetField("Font", BindingFlags.Instance | BindingFlags.NonPublic);
            var unselectedLoaded = 0;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.id == LovePlusFonts.DefaultInterface || entry.resource == LovePlusFonts.FallbackResource)
                {
                    Require(ReferenceEquals(fontField?.GetValue(entry), defaultFont),
                        "Default font entry did not reuse preloaded originalFont.");
                }
                else
                {
                    if ((bool)(requestedField?.GetValue(entry) ?? false) || fontField?.GetValue(entry) != null)
                        unselectedLoaded++;
                }
            }
            Require(unselectedLoaded == 0,
                "Startup font configuration eagerly requested/loaded unselected optional CJK fonts: count=" + unselectedLoaded);
        }

        private static void VerifyTitleDeferredBgmLoopAndBenchmarkCap()
        {
            // 1. Verify DateBenchmarkMaxSamples was expanded to 65536 for 144Hz full-date coverage.
            var maxSamplesField = typeof(LovePlusDemoBootstrap).GetField(
                "DateBenchmarkMaxSamples", BindingFlags.Static | BindingFlags.NonPublic);
            Require(maxSamplesField != null && (int)maxSamplesField.GetRawConstantValue() == 65536,
                "Expected DateBenchmarkMaxSamples == 65536.");

            // 2. Verify deferred Title BGM loop attachment schedules seamless DSP loop handoff
            // and marks off-thread prebaked clips without redundant GetData/SetData.
            var host = new GameObject("TitleDeferredBgmSmoke");
            AudioClip introClip = null;
            AudioClip loopClip = null;
            try
            {
                introClip = AudioClip.Create("SmokeIntro", 44100 * 4, 2, 44100, false);
                loopClip = AudioClip.Create("SmokeLoop", 44100 * 8, 2, 44100, false);
                LovePlusBgmOutputGain.MarkClipPrebaked(introClip);
                Require(LovePlusBgmOutputGain.IsClipPrebaked(introClip), "MarkClipPrebaked failed.");
                Require(LovePlusBgmOutputGain.TryPrebakeClipInPlace(introClip), "TryPrebakeClipInPlace should fast-return true.");

                var titleRoot = new GameObject("TitleRoot", typeof(RectTransform));
                titleRoot.transform.SetParent(host.transform, false);
                CanvasGroup MakeGroup(string name)
                {
                    var g = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
                    g.transform.SetParent(titleRoot.transform, false);
                    return g.GetComponent<CanvasGroup>();
                }

                var bgmSource = LovePlusBgmOutputGain.CreatePrebakedSource(host.transform);
                var controller = host.AddComponent<LovePlusTitlePresentationController>();
                controller.Initialize(
                    titleRoot,
                    MakeGroup("Intro"),
                    MakeGroup("Touch"),
                    MakeGroup("TouchSurface"),
                    MakeGroup("Menu"),
                    Array.Empty<RectTransform>(),
                    Array.Empty<Image>(),
                    Array.Empty<RectTransform>(),
                    null,
                    null,
                    bgmSource,
                    introClip,
                    musicLoop: null,
                    _ => { },
                    _ => { });

                controller.Show(new DateTime(2026, 7, 10, 12, 0, 0), false, false, 7, deferBgm: false);
                var expectedEndField = typeof(LovePlusTitlePresentationController).GetField("bgmIntroExpectedEndDsp", PrivateInstance);
                var scheduledLoopField = typeof(LovePlusTitlePresentationController).GetField("bgmLoopScheduledDsp", PrivateInstance);
                var loopSourceField = typeof(LovePlusTitlePresentationController).GetField("bgmLoopSource", PrivateInstance);
                Require(expectedEndField != null && scheduledLoopField != null && loopSourceField != null,
                    "Missing Title BGM reflection fields.");

                var expectedEnd = (double)expectedEndField.GetValue(controller);
                Require(expectedEnd > AudioSettings.dspTime + 1.0, "Intro DSP end timestamp was not recorded.");
                Require((double)scheduledLoopField.GetValue(controller) == 0d, "Loop should not be scheduled before AttachDeferredBgmLoop.");

                LovePlusBgmOutputGain.MarkClipPrebaked(loopClip);
                controller.AttachDeferredBgmLoop(loopClip);
                var scheduledLoop = (double)scheduledLoopField.GetValue(controller);
                var loopSource = loopSourceField.GetValue(controller) as AudioSource;
                Require(Math.Abs(scheduledLoop - expectedEnd) < 1e-6,
                    $"AttachDeferredBgmLoop did not schedule exact intro end DSP ({scheduledLoop} vs {expectedEnd}).");
                Require(loopSource != null && ReferenceEquals(loopSource.clip, loopClip) && loopSource.loop,
                    "Loop AudioSource was not bound to deferred loopClip.");
            }
            finally
            {
                if (introClip != null) UnityEngine.Object.DestroyImmediate(introClip);
                if (loopClip != null) UnityEngine.Object.DestroyImmediate(loopClip);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
