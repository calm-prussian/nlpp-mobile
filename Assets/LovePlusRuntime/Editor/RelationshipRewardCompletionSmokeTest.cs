using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RelationshipRewardCompletionSmokeTest
    {
        //Focused retry after the unchanged core suite passed; keeps actual
        //host and formal-script failures independent for diagnosis.
        public static void RunHostsAndFormalFromCommandLine()
        {
            var failures = new List<Exception>();
            try { RelationshipStateWriteHostSmokeTest.RunFromCommandLine(); }
            catch (Exception error) { failures.Add(error); Debug.LogException(error); }
            try { RelationshipRewardScriptFlowSmokeTest.RunFromCommandLine(); }
            catch (Exception error) { failures.Add(error); Debug.LogException(error); }
            if (failures.Count != 0) throw new AggregateException("Relationship/reward host or formal verification failed.", failures);
            Debug.Log("LOVEPLUS_RELATIONSHIP_REWARD_HOSTS_AND_FORMAL_PASS unchanged-core=separate-log graphics=separate device=0");
        }

        public static void RunFromCommandLine()
        {
            var failures = new List<Exception>();
            try { RunCoreFromCommandLine(); }
            catch (Exception error) { failures.Add(error); Debug.LogException(error); }
            try { RelationshipRewardScriptFlowSmokeTest.RunFromCommandLine(); }
            catch (Exception error) { failures.Add(error); Debug.LogException(error); }
            if (failures.Count != 0) throw new AggregateException("Relationship/reward batch verification failed.", failures);
            Debug.Log("LOVEPLUS_RELATIONSHIP_REWARD_COMPLETION_PASS all17/core/formal-SBIN/ordinary-replay/transactions; graphics=separate device=0");
        }

        public static void RunCoreFromCommandLine()
        {
            var failures = new List<Exception>();
            void Run(Action test)
            {
                try { test(); }
                catch (Exception error) { failures.Add(error); Debug.LogException(error); }
            }
            Run(RelationshipCompatibilityCommandSmokeTest.RunFromCommandLine);
            Run(LoverEventReplaySmokeTest.RunRelationshipCompatibilityFromCommandLine);
            Run(RelationshipStateWriteCommandSmokeTest.RunFromCommandLine);
            Run(RelationshipStateWriteHostSmokeTest.RunFromCommandLine);
            Run(RewardItemCommandSmokeTest.RunFromCommandLine);
            Run(LoverEventReplaySmokeTest.RunRewardQueriesFromCommandLine);
            Run(StartItemSpriteCommandSmokeTest.RunFromCommandLine);
            Run(() => LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusStartItemSpriteHostSmokeTest", "RunFromCommandLine"));
            Run(LoverPrimaryInventorySmokeTest.RunFromCommandLine);
            Run(SharedStockSmokeTest.RunFromCommandLine);
            Run(TelephoneSpecialDayCommandSmokeTest.RunFromCommandLine);
            Run(LoverIncomingTelephoneSmokeTest.RunFromCommandLine);
            Run(LoverCancellationSmokeTest.RunFromCommandLine);
            Run(LoverTelephoneSmokeTest.RunFromCommandLine);
            Run(LoverInvitationSmokeTest.RunFromCommandLine);
            Run(SkipSessionSmokeTest.RunFromCommandLine);
            if (failures.Count != 0) throw new AggregateException("Relationship/reward batch verification failed.", failures);
            Debug.Log("LOVEPLUS_RELATIONSHIP_REWARD_CORE_PASS compatibility/state-writes/reward/ItemSprite/actual-ordinary-replay/stock/transactions; formal-and-graphics=separate device=0");
        }
    }
}
