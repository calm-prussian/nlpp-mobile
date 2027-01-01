using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendFourSystemsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            FriendModePortableCommandSmokeTest.RunAll();
            FriendModeHomeLifecycleSmokeTest.RunAll();
            FriendMailCallbackOwnerSmokeTest.RunFromCommandLine();
            FriendConditionDatabaseSmokeTest.RunFromCommandLine();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusCommunicationsUiSmokeTest", "RunFromCommandLine");
            Debug.Log("LOVEPLUS_FRIEND_FOUR_SYSTEMS_SMOKE_OK");
        }
    }
}
