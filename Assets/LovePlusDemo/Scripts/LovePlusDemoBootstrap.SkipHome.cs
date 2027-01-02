using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusPersistentSession skipReturnSession;
        private bool IsSkipHome => skipSession != null && skipReturnSession != null;
        private LovePlusSkipSession skipMailOwner;
        private ScenarioGameState skipMailState;
        private bool skipMailUnavailable;
        private float skipMailAccumulator;
        private const float SkipMailNativeTickSeconds = 0.03f;
        private readonly Dictionary<Text, SkipDateHudStyle> skipDateHudStyles = new Dictionary<Text, SkipDateHudStyle>();

        private sealed class SkipDateHudStyle
        {
            private readonly Vector2 anchorMin, anchorMax, pivot, position, size;
            private readonly TextAnchor alignment;
            private readonly int fontSize;
            private readonly HorizontalWrapMode overflow;

            public SkipDateHudStyle(Text text)
            {
                var rect = text.rectTransform;
                anchorMin = rect.anchorMin; anchorMax = rect.anchorMax; pivot = rect.pivot;
                position = rect.anchoredPosition; size = rect.sizeDelta;
                alignment = text.alignment; fontSize = text.fontSize; overflow = text.horizontalOverflow;
            }

            public void Restore(Text text)
            {
                var rect = text.rectTransform;
                rect.anchorMin = anchorMin; rect.anchorMax = anchorMax; rect.pivot = pivot;
                rect.anchoredPosition = position; rect.sizeDelta = size;
                text.alignment = alignment; text.fontSize = fontSize; text.horizontalOverflow = overflow;
            }
        }

        private void ApplySkipDateHudStyle(ScenarioHudWidgets hud)
        {
            hud.RealTimeText?.gameObject.SetActive(false);
            var text = hud.RealDateText;
            if (!skipDateHudStyles.ContainsKey(text)) skipDateHudStyles.Add(text, new SkipDateHudStyle(text));
            var badge = (RectTransform)hud.ModeBadge.transform;
            var right = badge.anchoredPosition.x - badge.rect.width * badge.pivot.x - 4;
            SetRect(text.rectTransform, new Vector2(right - 70, ScenarioTopBarHeight * .5f - 8), new Vector2(140, 18));
            text.alignment = TextAnchor.MiddleRight;
            text.fontSize = 11;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        private void RestoreSkipDateHudStyle(ScenarioHudWidgets hud)
        {
            var text = hud.RealDateText;
            if (text == null || !skipDateHudStyles.TryGetValue(text, out var style)) return;
            style.Restore(text);
            skipDateHudStyles.Remove(text);
        }

        private void RestoreSkipDateHudStyles()
        {
            foreach (var pair in skipDateHudStyles)
                if (pair.Key != null) pair.Value.Restore(pair.Key);
            skipDateHudStyles.Clear();
        }

        private void UpdateSkipHomeMail()
        {
            if (applicationPaused || profilePreviewOnly || startupSequence?.IsLoading == true ||
                loverScheduleResultContinue != null && LoverScheduleTransitionActive ||
                skipSession == null) return;
            if (!ReferenceEquals(skipMailOwner, skipSession))
            {
                skipMailOwner = skipSession; skipMailState = skipSession.State;
                skipMailUnavailable = false;
                skipMailAccumulator = SkipMailNativeTickSeconds;
            }
            else if (!ReferenceEquals(skipMailState, skipSession.State))
            {
                //Common child commits replace roots. Preserve the previous
                //slot so they cannot suppress the original slot-change flush.
                skipMailState = skipSession.State; skipMailUnavailable = false;
                skipMailAccumulator = SkipMailNativeTickSeconds;
            }
            else
            {
                skipMailAccumulator = Mathf.Min(skipMailAccumulator + Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.25f),
                    SkipMailNativeTickSeconds * 4f);
            }
            if (skipMailUnavailable || skipMailAccumulator < SkipMailNativeTickSeconds) return;
            skipMailAccumulator -= SkipMailNativeTickSeconds;
            try
            {
                var owner = skipSession;
                var progression = owner.Progression;
                var calendar = new LovePlusLoverCalendar(owner.Story.Profile,
                    progression.ProfileConfessionDate,progression.LoverMode.GirlId);
                var invitation=loverInvitationTransaction?.IsSkip==true && !loverInvitationTransaction.IsCommitted?loverInvitationTransaction:null;
                var cancellation=loverCancellationTransaction?.IsSkip==true && !loverCancellationTransaction.IsCommitted?loverCancellationTransaction:null;
                var mailState=invitation?.State ?? cancellation?.State ?? owner.State;
                var appointments=invitation?.Appointments ?? cancellation?.Appointments ?? owner.Appointments;
                Action<ScenarioGameState,int> publish=null;
                Action<ScenarioGameState> validate=null;
                var phoneOwner = (object)invitation ?? cancellation;
                var parameterWork = phoneOwner != null && ReferenceEquals(relationshipParameterOwner, phoneOwner) &&
                    ReferenceEquals(relationshipParameterRuntime, scenarioDriver?.Runtime) ? relationshipParameterWork : null;
                if(invitation!=null)
                {
                    validate=prepared=> { invitation.ValidateMailPulse(prepared);parameterWork?.ValidateMailPulse(prepared); };
                    publish=(prepared,count)=>invitation.AcceptMailPulse(prepared,count,parameterWork);
                }
                else if(cancellation!=null)
                {
                    validate=prepared=> { cancellation.ValidateMailPulse(prepared);parameterWork?.ValidateMailPulse(prepared); };
                    publish=(prepared,count)=> { cancellation.AcceptMailPulse(prepared,count);parameterWork?.AcceptMailPulse(prepared); };
                }
                var received = owner.Mail.Poll(LoverLocalNow,
                    LovePlusFriendTimeFlags.IsClockFrozen(mailState),savePaused: false,
                    new LovePlusSkipMailEventSources.AuxiliaryOwners
                    { calendar=(day,id)=>calendar.TryIsDay(day,id,out var value)?value:(bool?)null },
                    workingState:mailState,workingAppointments:appointments,afterPublish:publish,beforePublish:validate);
                if ((owner.Mail.NeedsPersistence || received.Count > 0) &&
                    invitation == null && cancellation == null && !profilePreviewOnly)
                {
                    TryPersistBrowsingMutation("skip-mail-poll");
                }
                if (received.Count > 0)
                {
                    if(loverHomeRoot?.activeInHierarchy==true && !scenarioSessionActive)RefreshLoverHomeNewMarkers();
                    PlayLoverReceivedMailRingtone(received[received.Count-1]);
                    if (loverNativeMailRoot != null && loverNativeMailRoot.activeInHierarchy)
                        loverNativeMailUi?.RefreshLiveMailView();
                }
            }
            catch (Exception error)
            {
                skipMailUnavailable = true;
                Debug.LogWarning("LOVEPLUS_SKIP_MAIL_UNAVAILABLE: " + error);
            }
        }

        private LovePlusSaveDocument SaveSkipHomeBoundary(bool returnToTitle)
        {
            skipSession.AdoptHomeState(persistentSession.Progression, persistentSession.ScenarioState, persistentSession.StoryMode);
            persistentSession.BindSkipHome(skipSession);
            var gallery = ReferenceEquals(loverCapsuleOwner, skipReturnSession) ? loverCapsuleGallery : null;
            try
            {
                var saved = skipReturnSession.SaveSkipBoundary(skipSession, skipBaseline, gallery, returnToTitle);
                skipBaseline = saved;
                if (!returnToTitle) skipReturnSession.BeginEvent("lover-skip");
                return saved;
            }
            finally
            {
                persistentSession.BindSkipHome(skipSession);
                RefreshAudioGlobalMapSource(skipSession, skipSession?.State);
            }
        }

        private void RenderSkipRoom(string message)
        {
            LovePlusFriendTimeFlags.SetClockFrozen(skipSession.State,false); //4d9230 Home re-entry
            if (skipRoot != null && skipRoot != loverHomeRoot) { skipRoot.SetActive(false); Destroy(skipRoot); }
            persistentSession.BindSkipHome(skipSession);
            RecreateStoryModeSession(); BindLoverMailState();
            StopLoverInventoryUi();
            SetPrimaryPanelsInactive();
            characterRoot.SetActive(false);
            fullBleedBackdrop.SetActive(true);
            EnsureLoverRoomShell();
            if (loverHomeRoot == null) CreateLoverOriginalHome();
            // Only the RTM Home menu creates task 0x99 (4da13c). Retire it
            // before reactivating the shared room, so OnEnable cannot select
            // an RTM SD model or consume Skip RNG while entering Skip.
            RetireLoverHomeSd();
            // Reset only the previous exit's hidden objects before applying
            // Skip's permanent visibility; its SD area must remain absent.
            roomMenuTransition.Reset();
            loverHomeSdArea.gameObject.SetActive(false);
            loverHomeContent.GetComponent<LovePlusHomeMenuLayout>().SetSkipMode(true);
            loverHomeRoot.SetActive(true); skipRoot = loverHomeRoot; skipStatus = loverHomeStatus;
            var hud = loverHomeHud;
            hud.SeasonBadge.SetSeason((uint)LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(skipSession.EntryClock.Month));
            hud.ModeBadge.SetModeLabel("SKIP");
            UpdateHudBadgeDebugInteractivity(hud, isLoverHomeHud: true, IsDebugModeEnabled);
            hud.RealDateText.gameObject.SetActive(true);
            ApplySkipDateHudStyle(hud);
            hud.RealDateText.text = $"{skipSession.Plan.Ordinal}日目（{"日一二三四五六"[skipSession.Plan.Weekday]}）";
            loverHomeActive.gameObject.SetActive(false);
            loverHomeActionPanel.gameObject.SetActive(false);
            loverHomePrimaryVisual = int.MinValue;
            var mask = LovePlusLoverHomeAvailabilityRules.SkipMask(skipSession.Plan.CurrentSlot);
            loverHomePrimaryChoice = LovePlusLoverHomeAvailabilityRules.Primary(mask, false);
            SetSharedRoomMenuContent(loverHomePrimaryBar, skipSession.Plan.IsDayComplete ? "common_icon_sleep" : "main_icon_scdule_RGBA4_NEW",
                skipSession.Plan.IsDayComplete ? "睡觉" : "日程");
            loverHomePrimaryBar.Interactable = true;
            loverHomeMailBar.Interactable = true;
            loverHomeTelephoneBar.Interactable = true;
            loverHomeLplusButton.gameObject.SetActive(true);
            loverHomeLplusButton.interactable = true;
            loverSleepButton.gameObject.SetActive(false);
            foreach (var button in loverHomeContent.GetComponentsInChildren<LovePlusMyroomButtonAnimator>(true))
            {
                if (button.name == "Room Icon btn04") button.Interactable = (mask & 0x40000) != 0;
            }
            loverHomeTelephoneBar.Notification.Attention = false;
            RefreshLoverHomeNewMarkers(); RefreshRoomBackground();
            if (!string.IsNullOrEmpty(message)) Debug.Log("LOVEPLUS_SKIP_HOME: " + message);
        }
    }
}
