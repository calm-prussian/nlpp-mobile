using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusExamCorrectCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            ExamCorrectCommandSmokeTest.RunFromCommandLine();
            LovePlusExamCorrectHostSmokeTest.RunFromCommandLine();
            RunFormalAndQuizFromCommandLine();
        }

        public static void RunFormalAndQuizFromCommandLine()
        {
            ExamCorrectScriptFlowSmokeTest.RunFromCommandLine();
            LoverQuizSmokeTest.RunAnswerWaitFromCommandLine();
            LovePlusScheduledQuizLifetimeSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_EXAM_CORRECT_COMPLETION_PASS original counter contract, actual reviewed host, shared Quiz UI answer wait and ordinary replay regressions; natural_scene=0 device=0");
        }
    }
}
