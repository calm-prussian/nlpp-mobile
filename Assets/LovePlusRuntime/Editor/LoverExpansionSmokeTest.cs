using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverExpansionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var checks = new Action[]
            {
                LoverCalendarMonthSmokeTest.RunFromCommandLine,
                LoverTelephoneSmokeTest.RunFromCommandLine,
                LoverInvitationSmokeTest.RunFromCommandLine,
                LoverDateHistorySmokeTest.RunFromCommandLine,
                LoverDateResultsSmokeTest.RunFromCommandLine,
                LoverDateQuestHistorySmokeTest.RunFromCommandLine,
                LoverDateOutfitCompletionSmokeTest.RunFromCommandLine,
                LoverDateStageSmokeTest.RunFromCommandLine,
                LoverDateStageClockSmokeTest.RunFromCommandLine,
                LoverDatePreparationSmokeTest.RunFromCommandLine,
                LoverDateScriptSmokeTest.RunFromCommandLine,
                LoverDateAppearanceSmokeTest.RunFromCommandLine,
                LoverDateCoordinateSmokeTest.RunFromCommandLine,
                LoverDateOutfitSmokeTest.RunFromCommandLine,
                LoverFashionLifecycleSmokeTest.RunFromCommandLine,
                SpotAreaSmokeTest.RunFromCommandLine,
                MapBackgroundSmokeTest.RunFromCommandLine,
                LoverDateSpotSelectionSmokeTest.RunFromCommandLine,
                LoverDateSpotTasteSmokeTest.RunFromCommandLine,
                LoverDateSpotLevelSmokeTest.RunFromCommandLine,
                LoverDateFriendshipSmokeTest.RunFromCommandLine,
                LoverDateLunchBoxMapSmokeTest.RunFromCommandLine,
                LoverFreeTimeSmokeTest.RunFromCommandLine,
                LoverDateMailSmokeTest.RunFromCommandLine,
                LoverScriptProcessSmokeTest.RunFromCommandLine,
                LoverDateLocationConditionSmokeTest.RunFromCommandLine,
                LoverDateConditionContextSmokeTest.RunFromCommandLine,
                LoverDateLocationVisitsSmokeTest.RunFromCommandLine,
                LoverDateEventResolverSmokeTest.RunFromCommandLine,
                LoverDateRecordingLifecycleSmokeTest.RunFromCommandLine,
                LoverDateRainyMapSmokeTest.RunFromCommandLine,
                LoverDateWalkRulesSmokeTest.RunFromCommandLine,
                LoverDateMeetingSmokeTest.RunReturnFromCommandLine,
                LoverHairPreferenceSmokeTest.RunFromCommandLine,
                LoverClothingOwnerSmokeTest.RunFromCommandLine,
                LoverQuestFinishedSmokeTest.RunFromCommandLine,
                LoverQuestAgeSmokeTest.RunFromCommandLine,
                LoverStudySessionSmokeTest.RunFromCommandLine,
                LoverActionSmokeTest.RunFromCommandLine,
                LoverSchedulePlanSmokeTest.RunFromCommandLine,
                LoverSchedulePlanningSmokeTest.RunFromCommandLine,
                LoverScheduleDueSmokeTest.RunFromCommandLine,
                LoverScheduleExecutionSmokeTest.RunFromCommandLine,
                LoverDiarySmokeTest.RunFromCommandLine,
                LoverOfflineScheduleSmokeTest.RunFromCommandLine,
                LoverMainConditionSmokeTest.RunFromCommandLine,
                LoverCommonConditionSmokeTest.RunFromCommandLine,
                LoverMainEventLiveOwnerSmokeTest.RunFromCommandLine,
                LoverRtmScheduleSmokeTest.RunFromCommandLine,
                LoverRtmScheduleSmokeTest.AuditLiveOwnersFromCommandLine,
                RenewalSkinshipInputSmokeTest.RunFromCommandLine,
                RenewalTouchSmokeTest.RunFromCommandLine,
                RenewalTutorialSessionsSmokeTest.RunFromCommandLine,
                LoverScriptBoundarySmokeTest.RunFromCommandLine,
                LoverInterruptCheckpointSmokeTest.RunFromCommandLine,
                PlayerActiveSessionSmokeTest.RunFromCommandLine,
                LoverItemSessionSmokeTest.RunFromCommandLine,
                LoverAppointmentDreamSmokeTest.RunFromCommandLine,
                LoverFoodSkillSmokeTest.RunFromCommandLine,
                LoverDreamIntegrationSmokeTest.RunFromCommandLine
            };
            var failures = new List<Exception>();
            foreach (var check in checks)
            {
                Debug.Log("LOVEPLUS_EXPANSION_BEGIN: " + check.Method.DeclaringType.Name);
                try { check(); }
                catch (Exception exception)
                {
                    failures.Add(new InvalidOperationException(check.Method.DeclaringType.Name, exception));
                    Debug.LogException(exception);
                }
            }
            if (failures.Count != 0) throw new AggregateException("Lover expansion failures", failures);
            Debug.Log("LOVEPLUS_LOVER_EXPANSION_OK");
        }
    }
}
