using System.IO;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendQuestOutingCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            FriendQuestOutingQuestSmokeTest.Run();
            LoverQuestAgeSmokeTest.RunFromCommandLine();
            FriendQuestOriginalScriptSmokeTest.VerifyNativeQuestRecordLifecycle();
            FriendQuestOriginalScriptSmokeTest.VerifyNativeQuestOwnerCleanup();
            FriendQuestOriginalScriptSmokeTest.VerifyOriginalDayAdvanceQuestExpiry();
            var walkingChecks = FriendWalkingTalkSmokeTest.Verify(repository);
            StoryModeSpotVisitSmokeTest.VerifyBoundLocationCommands();
            LoverActivityStatisticsSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.RunFromCommandLine();
            Debug.Log($"LOVEPLUS_FRIEND_QUEST_OUTING_COMPLETION_OK walking={walkingChecks}");
        }
    }
}
