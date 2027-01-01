using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private ScenarioRuntime questCommandRuntime;
        private GameObject questRewardOverlay;

        private void ConfigureQuestCommandOwners(ScenarioRuntime runtime, LovePlusProgressionState progression,
            LovePlusEventGalleryPlaybackContext gallery, LovePlusLoverCalendar calendar, byte replay, Action validate)
        {
            RetireQuestCommandOwners();
            questCommandRuntime = runtime;
            var state = runtime.GameState;
            if (!LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var flags))
                throw new InvalidOperationException("Quest commands require the bound Process flag owners.");
            LovePlusQuestCommands.Bind(runtime, new LovePlusQuestCommands.Inputs
            {
                ProcessPresent = flags.ProcessPresent,
                Replay = replay,
                QuestState = gallery == null ? state : null,
                PlayerState = state,
                U8State = flags.U8OwnerPresent == true ? flags.U8State : null,
                SpecialItemState = gallery == null ? state : null,
                ProgressDay = flags.PlayerPresent == false ? () => 0u : flags.PlayerDayCounter,
                Clock = () => runtime.QuestCompletionDate ?? runtime.ScriptInputClock,
                OrdinaryFriend = progression == null ? (bool?)null : !progression.LoverMode.IsActive,
                Retrospect = progression?.IsRetrospectActive,
                GlobalGirl = progression == null ? (int?)null :
                    progression.LoverMode.HasNativeRecord ? progression.LoverMode.GirlId : -1,
                ProgressDayOffset = progression != null && !progression.LoverMode.IsActive &&
                    !progression.IsRetrospectActive ? 1 : 0,
                SchoolHoliday = calendar != null && progression?.LoverMode.IsActive == true &&
                    IsScheduledLoverScene && !IsSkipActionScene ? calendar.IsSchoolHoliday : null,
                Validate = validate,
                Report = message => Debug.LogWarning("LOVEPLUS_TODO_REWARD: " + message)
            });
        }

        private void RetireQuestCommandOwners()
        {
            if (questCommandRuntime == null) return;
            LovePlusQuestCommands.Retire(questCommandRuntime);
            questCommandRuntime = null;
        }

        private bool ShowQuestRewardNotice(GameObject home, Action continueHome = null)
        {
            if (profilePreviewOnly || IsMyroomDebugTest || persistentSession?.CanSave != true ||
                persistentSession.HasScheduledEventCheckpoint || home == null || !home.activeInHierarchy)
                return false;

            var session = persistentSession;
            var state = session.ScenarioState;
            var received = LovePlusQuestCommands.PendingRewardMask(state);
            if (received == 0) return false;

            HideQuestRewardNotice();
            var overlay = CreateSolidPanel("ToDo Reward Notice Overlay", home.transform, new Color(0, 0, 0, .2f));
            questRewardOverlay = overlay;
            var dialog = LovePlusInformationDialog.Create(overlay.transform, uiFont, "ToDo Reward Notice", Vector2.zero);
            var achieved = new List<string>();
            var thresholds = LovePlusQuestCommands.RewardThresholds;
            for (var index = 0; index < thresholds.Count; index++)
                if ((received & (1u << index)) != 0)
                    achieved.Add(thresholds[index].ToString());

            var message = "获得了 ToDo 积分特典。\n达成积分：" + string.Join("、", achieved);
            void Acknowledge()
            {
                if (!ReferenceEquals(questRewardOverlay, overlay) || !overlay.activeInHierarchy ||
                    !ReferenceEquals(persistentSession, session) || !ReferenceEquals(session.ScenarioState, state))
                    return;
                var pending = LovePlusQuestCommands.PendingRewardMask(state);
                LovePlusQuestCommands.SetPendingRewardMask(state, pending & ~received);
                HideQuestRewardNotice();
                if (!ShowQuestRewardNotice(home, continueHome)) continueHome?.Invoke();
            }
            dialog.ShowAcknowledgement(message, Acknowledge, "确定");
            return true;
        }

        private void HideQuestRewardNotice()
        {
            if (questRewardOverlay == null) return;
            questRewardOverlay.SetActive(false);
            Destroy(questRewardOverlay);
            questRewardOverlay = null;
        }
    }
}
