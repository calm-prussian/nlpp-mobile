using System;
using System.Reflection;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class GiftInventoryCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var tests = new[]
            {
                "LovePlus.Scenario.Editor.GiftInventoryCommandSmokeTest",
                "LovePlus.Scenario.Editor.GiftQueryCompletionSmokeTest",
                "LovePlus.Scenario.Editor.GiftPledgeCommandSmokeTest",
                "LovePlus.Scenario.Editor.GiftTransferCommandSmokeTest",
                "LovePlus.Scenario.Editor.GiftInventoryReplayIntegrationSmokeTest",
                "LovePlus.Scenario.Editor.GiftInventoryScriptFlowSmokeTest",
                "LovePlus.Scenario.Editor.GalleryGiftItemMasterSmokeTest",
                "LovePlus.Scenario.Editor.CapsuleGiftItemMasterSmokeTest",
                "LovePlus.Scenario.Editor.RewardItemCommandSmokeTest",
                "LovePlus.Scenario.Editor.LoverGiftSessionSmokeTest",
                "LovePlus.Scenario.Editor.LoverGiftTransferSmokeTest",
                "LovePlus.Scenario.Editor.LoverEventGiftSelectionSmokeTest",
                "LovePlus.Scenario.Editor.StartItemSpriteCommandSmokeTest",
                "LovePlus.Scenario.Editor.ItemSpriteSmokeTest",
                "LovePlus.Scenario.Editor.LoverCallingDatePublicationSmokeTest"
            };
            foreach (var name in tests)
            {
                var type = typeof(GiftInventoryCompletionSmokeTest).Assembly.GetType(name, throwOnError: true);
                var method = type.GetMethod("RunFromCommandLine", BindingFlags.Public | BindingFlags.Static) ??
                    throw new MissingMethodException(name, "RunFromCommandLine");
                try { method.Invoke(null, null); }
                catch (TargetInvocationException error) { throw new InvalidOperationException("Gift completion regression failed: " + name, error.InnerException); }
            }
            Debug.Log("LOVEPLUS_GIFT_INVENTORY_COMPLETION_PASS suites=" + tests.Length +
                " original-contracts/real-hosts/formal-controlled-flow/transactions/replay/source-isolation; graphics=separate device=0");
        }
    }
}
