using System;
using LovePlus.Scenario.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFashionFeedbackCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunCore();
        }

        private static void RunCore()
        {
            Debug.Log("FASHION_FEEDBACK_CHECK_COMMANDS_PASS checks=" + FashionFeedbackCheckCommandSmokeTest.RunChecks());
            Debug.Log("FASHION_FEEDBACK_PART_RESET_PASS checks=" + FashionFeedbackCheckCommandSmokeTest.RunNativePartResetChecks());
            Debug.Log(FashionFeedbackPreferenceCommandSmokeTest.RunChecks());
            FashionAccessoryCommandSmokeTest.RunFromCommandLine();
            LoverFashionLifecycleSmokeTest.RunFromCommandLine();
            LoverDatePreferencesSmokeTest.RunFromCommandLine();
            VisibleFashionQueriesSmokeTest.RunFromCommandLine();
            LovePlusNativePhysicsResetSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_FASHION_FEEDBACK_COMPLETION_OK");
        }
        private static bool previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        private static int result;

        public static void RunHostFromCommandLine()
        {
            result = 1;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.isPlaying = true;
        }

        private static void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= Changed;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                EditorApplication.Exit(result);
            }
            else if (change == PlayModeStateChange.EnteredPlayMode)
            {
                try
                {
                    Debug.Log(FashionFeedbackHostCompletionSmokeTest.RunChecks());
                    result = 0;
                }
                catch (Exception exception) { Debug.LogException(exception); }
                finally { EditorApplication.isPlaying = false; }
            }
        }
    }
}
