using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverIncomingTelephoneTransaction loverIncomingTelephoneTransaction;
        private ScenarioGameState loverIncomingBoundState;
        private uint? loverIncomingRingMusic, loverIncomingPreviousMusic;
        private bool loverIncomingClockSuspended;
        private float nextLoverIncomingUpdate;

        private bool IsLoverIncomingTelephoneRinging => persistentSession != null &&
            LovePlusLoverTelephoneManagerSession.For(persistentSession.ScenarioState).IsRinging;

        private void UpdateLoverIncomingTelephone()
        {
            if (skipSession != null) return;
            var state = persistentSession?.ScenarioState;
            if (!ReferenceEquals(state, loverIncomingBoundState))
            {
                HideLoverIncomingTelephone();
                loverIncomingBoundState = state;
                loverIncomingClockSuspended = false;
                nextLoverIncomingUpdate = 0;
            }
            if (state == null) return;
            if (applicationPaused || profilePreviewOnly || scenarioSessionActive ||
                roomMenuTransition.IsPlaying || loverSaveDialog?.IsVisible == true || settingsOverlay?.IsVisible == true ||
                loverDateSession != null || callingDateSession != null ||
                loverTravelSession != null || loverTravelTransitioning ||
                loverIncomingTelephoneTransaction != null ||
                loverTelephoneTransaction != null || loverInvitationTransaction != null || loverCancellationTransaction != null ||
                startupSequence?.IsLoading == true ||
                persistentSession.Progression.LoverMode.IsActive != true ||
                loverHomeRoot?.activeInHierarchy != true)
            {
                if (IsLoverIncomingTelephoneRinging)
                {
                    LovePlusLoverTelephoneManagerSession.For(state).ObserveBusyIncomingClock(Time.realtimeSinceStartupAsDouble);
                    loverIncomingClockSuspended = true;
                }
                return;
            }
            if (loverIncomingClockSuspended)
            {
                LovePlusLoverTelephoneManagerSession.For(state).ObserveBusyIncomingClock(Time.realtimeSinceStartupAsDouble);
                loverIncomingClockSuspended = false;
            }
            if (Time.unscaledTime < nextLoverIncomingUpdate) return;
            nextLoverIncomingUpdate = Time.unscaledTime + 0.25f;
            try
            {
                var now = LoverLocalNow;
                var lover = persistentSession.Progression.LoverMode;
                var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                    persistentSession.Progression.ProfileConfessionDate, lover.GirlId);
                var gate = state.ReadBitFlag(0x01000012) != 0 || state.ReadBitFlag(0x02000012) != 0 || state.ReadBitFlag(0x03000012) != 0;
                var busy = LovePlusLoverTelephoneRules.IsCalendarBusy(LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour), id =>
                {
                    if (!calendar.TryIsDay(now, id, out var answer))
                        throw new InvalidOperationException("当天来电日历条件尚未就绪。");
                    return answer;
                }, true, gate); //Actual5d9224 passesliteral1 to5d533c.
                var manager = LovePlusLoverTelephoneManagerSession.For(state);
                manager.PollAllInformationalIncoming(state, persistentSession.Progression,
                    persistentSession.StoryMode.Profile, storyModeSession.LoverCurrentDay, calendar,
                    now, Time.realtimeSinceStartupAsDouble, busy, includeInvitations: true, includeMeetings: true);
                if (manager.IsRinging)
                {
                    UpdateLoverIncomingRingMusic(lover.GirlId);
                }
                else if (loverIncomingRingMusic.HasValue)
                {
                    HideLoverIncomingTelephone();
                }
                RefreshLoverHomeNativeAvailability(now);
            }
            catch (Exception exception)
            {
                nextLoverIncomingUpdate = Time.unscaledTime + 60;
                Debug.LogWarning("LOVEPLUS_LOVER_INCOMING_POLL_FAILED: " + exception.Message);
            }
        }

        private void RefreshLoverIncomingTelephonePresentation()
        {
            if (loverHomeTelephoneBar != null)
                loverHomeTelephoneBar.Notification.Attention = IsLoverIncomingTelephoneRinging;
        }

        private void OpenLoverHomeTelephone()
        {
            if (IsSkipHome) { OpenSkipTelephone(); return; }
            if (loverHomeRoot?.activeInHierarchy != true ||
                !loverHomeNativeActionsAvailable) return;
            //4ad0e4 checks the real manager at entry: an incoming call bypasses
            //the outgoing selection menu and starts the original incoming VM.
            if (IsLoverIncomingTelephoneRinging) AcceptLoverIncomingTelephone();
            else ShowTelephoneMenu(false, startupTutorials: true);
        }

        private void HideLoverIncomingTelephone()
        {
            if (loverHomeTelephoneBar != null) loverHomeTelephoneBar.Notification.Attention = false;
            var ring = loverIncomingRingMusic;
            var previous = loverIncomingPreviousMusic;
            loverIncomingRingMusic = loverIncomingPreviousMusic = null;
            //5d78c8 restores the previous selector only while the phone owns
            //the BGM. If nothing was playing, stop the phone cue over 200 ms.
            if (!ring.HasValue || audioPresentation?.ActiveBackgroundMusicSelector != ring) return;
            if (previous.HasValue) audioPresentation.PlayHomeMusic(previous.Value);
            else audioPresentation.Stop(ScenarioAudioBus.BackgroundMusic, new[] { 200u });
        }

        private void UpdateLoverIncomingRingMusic(int girl)
        {
            //5d7e50 uses the same three original selectors as dynamic BGM1001.
            if (audioPresentation?.Document == null || audioPresentation.HasNativeSoundEffectHandle ||
                !audioPresentation.Document.TryResolveDynamic(1001, (uint)girl, out var cue)) return;
            var current = audioPresentation.ActiveBackgroundMusicSelector;
            if (current == cue.selector) return;
            if (current.HasValue || !loverIncomingRingMusic.HasValue) loverIncomingPreviousMusic = current;
            audioPresentation.PlayHomeMusic(cue.selector);
            loverIncomingRingMusic = cue.selector;
        }

        private void AcceptLoverIncomingTelephone()
        {
            if (!IsLoverIncomingTelephoneRinging) return;
            try
            {
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("电话剧情资源尚未就绪。");
                loverTelephoneDate = LoverLocalNow;
                var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                    persistentSession.Progression.ProfileConfessionDate, persistentSession.Progression.LoverMode.GirlId);
                ulong token;
                var incomingKind = LovePlusLoverTelephoneManagerSession.For(persistentSession.ScenarioState).IncomingKind;
                if (incomingKind == 1 || incomingKind == 2)
                {
                    bool Query(DateTime date, int id)
                    {
                        if (!calendar.TryIsDay(date, id, out var answer))
                            throw new InvalidOperationException("约会日历条件尚未就绪。");
                        return answer;
                    }
                    loverIncomingTelephoneTransaction = null;
                    loverInvitationTransaction = new LovePlusLoverInvitationTransaction(persistentSession.ScenarioState,
                        persistentSession.Progression, loverTelephoneDate, Query,
                        date => Query(date, 115) || Query(date, 117) || Query(date, 121), incomingKind: incomingKind);
                    token = loverInvitationTransaction.Token;
                }
                else
                {
                    loverIncomingTelephoneTransaction = new LovePlusLoverIncomingTelephoneTransaction(
                        persistentSession.ScenarioState, persistentSession.Progression.LoverMode, loverTelephoneDate, calendar);
                    token = loverIncomingTelephoneTransaction.Token;
                }
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token);
                HideLoverIncomingTelephone();
                var scene = new LovePlusDemoSceneDefinition("lover-incoming", "lover-incoming",
                    loaded.Entry.sceneId, loaded.ScenarioObject.index, loaded.Entry.script + ".scenario.json.gz",
                    "电话", "接听来电", presentsChoice: false, startsWithCharacter: false,
                    includedInStoryRoute: false, visibleInSceneSelect: false, openingCharacter: -1);
                StartScene(scene, DemoPlayMode.LoverTelephone, 0, "lover-incoming", loaded);
            }
            catch (Exception exception)
            {
                loverIncomingTelephoneTransaction = null;
                loverInvitationTransaction = null;
                LovePlusLoverTelephoneManagerSession.For(persistentSession.ScenarioState)
                    .DismissDateFollowup(persistentSession.ScenarioState, LoverLocalNow);
                HideLoverIncomingTelephone(); ShowLoverHome();
                loverHomeStatus.text = "暂时无法接听：" + exception.Message;
                Debug.LogWarning("LOVEPLUS_LOVER_INCOMING_START_FAILED: " + exception);
            }
        }
    }
}
