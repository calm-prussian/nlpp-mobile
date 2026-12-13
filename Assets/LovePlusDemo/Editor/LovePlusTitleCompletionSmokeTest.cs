using System;
using LovePlus.Scenario.Editor;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTitleCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                LovePlusTitleBackgroundAnimationSmokeTest.RunAll();
                LovePlusTitleGirlBehaviorSmokeTest.RunFromCommandLine();
                LovePlusTitleNativeUiSmokeTest.Run();
                LovePlusTitleFullscreenSmokeTest.RunGeometry();
                TitleFeb29ConditionSmokeTest.RunRelatedFromCommandLine();
                Debug.Log("LOVEPLUS_TITLE_COMPLETION_CPU_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("LOVEPLUS_TITLE_COMPLETION_CPU_FAILED: " + exception);
                EditorApplication.Exit(1);
            }
        }
    }
}
