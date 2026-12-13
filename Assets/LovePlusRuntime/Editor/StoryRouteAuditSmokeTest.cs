using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.StoryReview;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryRouteAuditSmokeTest
    {
        [MenuItem("LovePlus/Verify Story Route Audit M9")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Story Route Audit M9 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_STORY_ROUTE_AUDIT_M9_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = Path.Combine(repository, "build", "LovePlusContentM11", "v1");
            var scan = LovePlusExternalContentScanner.Scan(contentRoot, true);
            Require(scan.Status == LovePlusContentScanStatus.Available, "M11 content scan");
            Require(LovePlusStoryRouteAuditLibrary.TryCreate(scan, out var library, out var error),
                "route audit library: " + error);
            Require(library.Audit.candidates.Length == 10, "ten candidates");
            Require(library.Audit.candidates.Count(value => value.decision == "approved") == 5,
                "five approved candidates");
            Require(library.Graph.nodes
                    .Where(value => value.scene_id == "lp2:NLP_01:t001")
                    .Select(value => value.object_index)
                    .SequenceEqual(new[] { 0, 1, 4, 5, 12 }),
                "manual friendship route order");
            Require(library.Graph.save_boundary == "after_each_node" &&
                    !library.Graph.replay_updates_story_progress &&
                    library.Graph.nodes.Last().kind == "portable_ending",
                "save replay ending contract");
            Require(library.Audit.explicit_exclusions.Any(value =>
                    value.scene_id == "lp2:script:t028" && value.object_index == 11),
                "t028 object11 exclusion");
            var objectFourLines = library.ReviewLines(4);
            Require(objectFourLines.Count(value => value.Kind.StartsWith("OPTION", StringComparison.Ordinal)) == 3,
                "object 4 three choices");
            Require(objectFourLines.Count(value => value.PortableEffect) >= 4,
                "object 4 portable affection effects");
            Require(library.ResourceEvidence(4).Count > 0, "object 4 resource evidence");

            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            foreach (var objectIndex in new[] { 0, 1, 4, 5, 12 })
            {
                var entry = LovePlusStoryRouteAuditLibrary.CreateScenarioEntry(objectIndex);
                var loaded = LovePlusScenarioPlayerLoader.Load(
                    scan, catalog, entry, objectIndex, 0);
                Require(loaded.Entry.id == $"NLP_01/t001/object{objectIndex}" &&
                        loaded.ScenarioObject.index == objectIndex,
                    "approved object player target " + objectIndex);
                using (var session = new LovePlusScenarioPlayerSession(loaded))
                {
                    var preflight = LovePlusScenarioPreflight.Analyze(
                        loaded, session.CreateCommandRegistry());
                    Require(preflight.ObjectCount == 1 && preflight.TokenCallCount == 0,
                        "approved object preflight " + objectIndex);
                }
            }
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Story Route Audit M9 smoke failed: " + label);
            }
        }
    }
}
