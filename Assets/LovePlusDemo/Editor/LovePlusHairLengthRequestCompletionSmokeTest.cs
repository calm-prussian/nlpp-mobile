using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusHairLengthRequestCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log(HairLengthRequestCommandSmokeTest.RunChecks());
            Debug.Log("LOVEPLUS_HAIR_REQUEST_LEGACY_PASS rows=" +
                LoverAppearanceRequestsSmokeTest.Verify(System.IO.Directory.GetCurrentDirectory()));
            LoverDatePreferencesSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_HAIR_LENGTH_REQUEST_COMPLETION_OK: only347/932; existing943-946 and Date preference rules retained; background-only/no APK/no device");
        }
    }
}
