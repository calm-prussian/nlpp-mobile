using System;
using System.Linq;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeContentAuditSmokeTest
    {
        [MenuItem("LovePlus/Verify Story Mode Content Audit M9")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Story Mode content audit M9 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_STORY_MODE_CONTENT_AUDIT_M9_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        internal static void RunAll()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            var routes = LovePlusStoryModeDemoContent.CreateRouteCatalog();
            var audit = LovePlusStoryModeContentAudit.Run(
                content, routes, LovePlusStoryModeOriginalEvidence.Current);
            Require(audit.DevelopmentReady && !audit.ReleaseReady,
                "development content must not claim unproven gameplay parity");
            var blockerCodes = audit.ReleaseBlockers.Select(value => value.Code).ToArray();
            Require(blockerCodes.Length == 2,
                "jealousy producer and remaining mail page timing are release blockers");
            Require(!blockerCodes.Contains("FRIEND_MODE_TELEPHONE_SEQUENCE_UNRESOLVED"),
                "verified Friend/RealTime telephone boundary is not a missing Friend feature");
            Require(
                !blockerCodes.Contains("PROVISIONAL_EVENT_CONDITION"),
                "explicit development-only fallback conditions do not block release");
            Require(
                blockerCodes.Contains("FRIEND_MODE_MAIL_CONTENT_ROUTES_UNRESOLVED"),
                "known reply cases do not prove every mail owner/page transition");
            foreach (var route in routes.Routes)
            {
                var scene = LovePlusDemoStoryFlow.Default.RequireScenarioRoute(
                    route.SceneId, route.ObjectIndex, route.ScenarioIrFile);
                Require(scene.ObjectIndex == route.ObjectIndex,
                    "packaged route " + route.StableEventId);
            }

            var missingRoutes = LovePlusStoryModeContentAudit.Run(
                content,
                new LovePlusStoryScenarioRouteCatalog(
                    Array.Empty<LovePlusStoryScenarioRoute>()),
                LovePlusStoryModeOriginalEvidence.Current);
            Require(!missingRoutes.DevelopmentReady &&
                    missingRoutes.DevelopmentErrors.Count(value =>
                        value.Code == "EVENT_ROUTE_MISSING") == 10,
                "missing route fails the development structural audit");

            var builderAudit = LovePlusDemoEditorBridge.Invoke<LovePlusStoryModeContentAuditResult>(
                "LovePlus.Demo.Editor.LovePlusDemoBuilder", "ValidateStoryModeContentForBuild", true);
            Require(builderAudit.DevelopmentReady && !builderAudit.ReleaseReady,
                "development builds retain explicit native parity blockers");
            var rejected = false;
            try
            {
                LovePlusDemoEditorBridge.Invoke<LovePlusStoryModeContentAuditResult>(
                    "LovePlus.Demo.Editor.LovePlusDemoBuilder", "ValidateStoryModeContentForBuild", false);
            }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "release packaging must reject unresolved native parity");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Story Mode content audit M9 smoke failed: " + label);
            }
        }
    }
}
