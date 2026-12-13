using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScriptBankImmediateCompletionSmokeTest
    {
        private const string ScenePath = "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private static int stage;
        private static double nextActionTime;
        private static bool stopping;
        private static string failure;

        public static void RunFromCommandLine()
        {
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = true;
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions =
                EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = 0;
                stopping = false;
                failure = null;
                nextActionTime = EditorApplication.timeSinceStartup + 1.5;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                if (failure != null)
                {
                    Debug.LogError(
                        "LOVEPLUS_SCRIPT_BANK_IMMEDIATE_COMPLETION_FAILED: " +
                        failure);
                    EditorApplication.Exit(1);
                    return;
                }

                Debug.Log("LOVEPLUS_SCRIPT_BANK_IMMEDIATE_COMPLETION_OK");
                EditorApplication.Exit(0);
            }
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < nextActionTime)
            {
                return;
            }

            try
            {
                switch (stage)
                {
                    case 0:
                        StartA082();
                        Advance(0.8);
                        return;
                    case 1:
                        VerifyImmediateCompletion();
                        Advance(2d);
                        return;
                    case 2:
                        RequireButton("Advance Dialogue").onClick.Invoke();
                        Advance(0.3);
                        return;
                    case 3:
                        VerifyReturnedToScriptBankDetail();
                        Finish();
                        return;
                }
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static void StartA082()
        {
            VerifyScenarioDebugVisibilityPolicy();
            var bootstrap = Resources.FindObjectsOfTypeAll<LovePlusDemoBootstrap>()
                .FirstOrDefault(candidate =>
                    candidate.gameObject.scene.IsValid() &&
                    candidate.gameObject.activeInHierarchy);
            if (bootstrap == null)
            {
                throw new UnityException("The demo bootstrap was not found.");
            }

            Invoke(bootstrap, "ShowScriptBankSelect");
            Invoke(bootstrap, "EnsureScriptBankCatalogLoaded");
            var entries = ReadField<IReadOnlyList<LovePlusScenarioPlayerCatalogEntry>>(
                bootstrap, "scriptBankEntries");
            var entry = entries.FirstOrDefault(candidate =>
                string.Equals(candidate.script, "a082", StringComparison.Ordinal));
            if (entry == null)
            {
                throw new UnityException("The full catalog did not contain script/a082.");
            }

            Invoke(bootstrap, "SelectScriptBankEntry", entry);
            Invoke(bootstrap, "StartScriptBankReplay", null, null);
        }

        private static void VerifyScenarioDebugVisibilityPolicy()
        {
            var method = typeof(LovePlusDemoBootstrap).GetMethod(
                "ShouldAllowScenarioDebugUi",
                BindingFlags.Static | BindingFlags.NonPublic);
            if (method == null)
            {
                throw new MissingMethodException(
                    typeof(LovePlusDemoBootstrap).FullName,
                    "ShouldAllowScenarioDebugUi");
            }

            var developmentDialogue = (bool)method.Invoke(
                null, new object[] { false, true, true, false });
            var developmentSummary = (bool)method.Invoke(
                null, new object[] { false, true, false, true });
            var releaseDialogue = (bool)method.Invoke(
                null, new object[] { false, false, true, false });
            if (!developmentDialogue || !developmentSummary || releaseDialogue)
            {
                throw new UnityException(
                    "Scenario DEBUG visibility policy does not match development/release builds.");
            }
        }

        private static void VerifyImmediateCompletion()
        {
            var advance = RequireButton("Advance Dialogue");
            if (!advance.interactable)
            {
                throw new UnityException(
                    "a082 completed but the dialogue advance button remained disabled.");
            }

            var line = Resources.FindObjectsOfTypeAll<Text>()
                .FirstOrDefault(candidate =>
                    candidate.gameObject.scene.IsValid() &&
                    candidate.gameObject.activeInHierarchy &&
                    candidate.name == "Line");
            if (line == null)
            {
                throw new UnityException("The active dialogue line was not found.");
            }
            if (line.text.Contains("正在读取"))
            {
                throw new UnityException(
                    "a082 completed but the loading message remained visible.");
            }
            if (!line.text.StartsWith("该剧情段", StringComparison.Ordinal))
            {
                throw new UnityException(
                    $"Unexpected immediate completion message: {line.text}");
            }
        }

        private static void VerifyReturnedToScriptBankDetail()
        {
            var bootstrap = Resources.FindObjectsOfTypeAll<LovePlusDemoBootstrap>()
                .FirstOrDefault(candidate =>
                    candidate.gameObject.scene.IsValid() &&
                    candidate.gameObject.activeInHierarchy);
            if (bootstrap == null)
            {
                throw new UnityException("The demo bootstrap was not found.");
            }
            var summary = ReadField<GameObject>(bootstrap, "summaryRoot");
            if (summary != null && summary.activeInHierarchy)
            {
                throw new UnityException(
                    "Free Mode still opened the post-execution summary menu.");
            }
            var detail = ReadField<GameObject>(bootstrap, "scriptBankDetailRoot");
            if (detail == null || !detail.activeInHierarchy)
            {
                throw new UnityException(
                    "Free Mode did not return directly to the Object list after completion.");
            }
            RequireActiveText("a082.sbin2");
        }

        private static void Advance(double delaySeconds)
        {
            stage++;
            nextActionTime = EditorApplication.timeSinceStartup + delaySeconds;
        }

        private static Button RequireButton(string name)
        {
            var button = Resources.FindObjectsOfTypeAll<Button>()
                .FirstOrDefault(candidate =>
                    candidate.gameObject.scene.IsValid() &&
                    candidate.gameObject.activeInHierarchy &&
                    candidate.name == name);
            return button ??
                throw new UnityException($"Could not find active button {name}.");
        }

        private static Text RequireActiveText(string fragment)
        {
            var text = Resources.FindObjectsOfTypeAll<Text>()
                .FirstOrDefault(candidate =>
                    candidate.gameObject.scene.IsValid() &&
                    candidate.gameObject.activeInHierarchy &&
                    candidate.text.Contains(fragment));
            return text ??
                throw new UnityException(
                    $"Could not find active text containing {fragment}.");
        }

        private static void Invoke(
            LovePlusDemoBootstrap bootstrap,
            string methodName,
            params object[] arguments)
        {
            var method = typeof(LovePlusDemoBootstrap).GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null)
            {
                throw new MissingMethodException(
                    typeof(LovePlusDemoBootstrap).FullName, methodName);
            }
            method.Invoke(bootstrap, arguments);
        }

        private static T ReadField<T>(
            LovePlusDemoBootstrap bootstrap,
            string fieldName)
        {
            var field = typeof(LovePlusDemoBootstrap).GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null)
            {
                throw new MissingFieldException(
                    typeof(LovePlusDemoBootstrap).FullName, fieldName);
            }
            if (!(field.GetValue(bootstrap) is T value))
            {
                throw new UnityException(
                    $"Field {fieldName} did not contain {typeof(T).Name}.");
            }
            return value;
        }

        private static void Finish()
        {
            EditorApplication.update -= Tick;
            stopping = true;
            EditorApplication.isPlaying = false;
        }
    }
}
