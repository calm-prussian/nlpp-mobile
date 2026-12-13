using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SkipMailComponentsSmokeTest
    {
        public static void RunPersistenceAndReceiptFromCommandLine()
        {
            SkipMailHostSmokeTest.RunFromCommandLine();
            SkipMailTelephoneOwnerSmokeTest.RunFromCommandLine();
            SkipMailDeliverySmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_SKIP_MAIL_PERSISTENCE_RECEIPT_OK");
        }

        public static void RunFromCommandLine()
        {
            SkipMailSelectionSmokeTest.RunFromCommandLine();
            SkipMailEventsSmokeTest.RunFromCommandLine();
            SkipMailHostSmokeTest.RunFromCommandLine();
            SkipMailTelephoneOwnerSmokeTest.RunFromCommandLine();
            SkipHomeOwnershipSmokeTest.RunRegressionsFromCommandLine();
            LoverMeetingMailReplySmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_SKIP_MAIL_COMPONENTS_OK");
        }
    }
}
