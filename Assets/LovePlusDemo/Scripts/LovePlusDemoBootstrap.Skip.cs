using System;
using System.Collections;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusSkipSession skipSession;
        private LovePlusSaveDocument skipBaseline;
        private GameObject skipRoot;
        private Text skipStatus;
        private bool skipAdvancing;
        private bool skipMailLimitNotice;
        private LovePlusSkipSession skipExecutingPlan;

        private void StartSkipPlan()
        {
            if (!IsSkipHome || !skipSession.IsAtHomeBoundary || skipSession.Plan.IsDayComplete) return;
            skipExecutingPlan = skipSession;
            StartSkipAction();
        }

        private void ContinueSkipPlan(string message)
        {
            var next = ReferenceEquals(skipExecutingPlan, skipSession) && skipSession != null &&
                !skipSession.Plan.IsDayComplete;
            if (!next) skipExecutingPlan = null;
            RenderSkipDay(message);
            if (next) StartSkipAction();
        }

        private void StartSkipMailLimitNotice()
        {
            if (!IsSkipHome || !skipSession.IsAtHomeBoundary) return;
            if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("原始剧情资源尚未载入。");
            var token = 0x10004f0000000000ul; //6cf474 -> p079 object0; no action or slot advance.
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan,scriptBankCatalog,token);
            var scene = new LovePlusDemoSceneDefinition("skip-mail-limit","skip-mail-limit",loaded.Entry.sceneId,
                loaded.ScenarioObject.index,loaded.Entry.script + ".scenario.json.gz","邮件","邮件",
                presentsChoice:false,startsWithCharacter:false,includedInStoryRoute:false,
                visibleInSceneSelect:false,openingCharacter:-1);
            HideLoverMail(); skipMailLimitNotice = true;
            try { StartScene(scene,DemoPlayMode.Skip,0,"skip-mail-limit",loaded); }
            catch { skipMailLimitNotice = false; throw; }
        }

        private void ShowLoverSkip()
        {
            try
            {
                ObserveLoverHomeClock();
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("原始剧情资源尚未载入。");
                skipBaseline = LovePlusSaveCodec.Capture(persistentSession.Progression, persistentSession.ScenarioState,
                    persistentSession.Revision, storyMode: persistentSession.StoryMode);
                skipSession = new LovePlusSkipSession(skipBaseline, LoverLocalNow,
                    new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources()),
                    () => LoverLocalNow);
                PrepareProcessPersonEyesOwner(skipSession);
                RetireHomeProcessPersonEyes();
                RetireAudioHomeMap();
                //Skip4c0f00/4c1024 copies section3 into this new Home Map.
                ObserveAudioGlobalMapInstalled(skipSession, skipSession.State);
                // Retire presentation while keeping the parent's unsaved common history.
                RetireHomeScenePresentation();
                CompleteLoverYouthReturn();
                ForgetLoverHomeRecipeMenu();
                skipReturnSession = persistentSession;
                skipReturnSession.BeginEvent("lover-skip");
                persistentSession = skipReturnSession.CreateSkipHomeView(skipSession, SaveSkipHomeBoundary);
                RenderSkipDay();
            }
            catch (Exception error)
            {
                StopSkipSession();
                if (loverInventoryRoot?.activeInHierarchy != true) ShowLoverSettingsMenu(false);
                SettingsPopup().ShowMessage("暂时无法切换到跳过模式。请重试。");
                Debug.LogWarning("LOVEPLUS_SKIP_ENTRY: " + error);
            }
        }

        private void RenderSkipDay(string message = null)
        {
            ResetPortableScreenBoundary("skip-day");
            RenderSkipRoom(message);
        }

        private void StartSkipAction()
        {
            var owner = skipSession;
            try
            {
                if (skipSession.Plan.IsDayComplete)
                {
                    skipExecutingPlan = null;
                    skipSession.AdvanceDay();
                    for (var slot = 0; slot < 4; slot++)
                        skipSession.Plan.Select(slot, LovePlusSkipPlanState.Categories(skipSession.Plan.Weekday, slot)[0]);
                    RenderSkipDay(); return;
                }
                if (skipSession.IsDateSlotLocked(skipSession.Plan.CurrentSlot))
                {
                    StartSkipReservedDate();
                    return;
                }
                var category = skipSession.Plan.Action(skipSession.Plan.CurrentSlot).Category;
                var clock = skipSession.ActionClock;
                if (!skipSession.HasPendingScript) skipSession.BeginAction();
                if (!skipSession.HasPendingScript)
                {
                    PresentCompletedSkipAction(owner, clock);
                    return;
                }
                if (LovePlusNormalActionResult.HasLoverEstimate(category, skipSession.Plan.Grade(skipSession.Plan.CurrentSlot)))
                    normalResultPresenter.PrepareSdModel(skipSession.Progression.LoverMode.GirlId, clock.Month);
                var activeSlot = skipSession.Plan.CurrentSlot;
                scheduledActionGrade = skipSession.Plan.Grade(activeSlot);
                scheduledActionMap = LovePlusLoverActionLocation.Resolve(skipSession.Plan.Action(activeSlot));
                var token = skipSession.Token;
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token);
                var scene = new LovePlusDemoSceneDefinition("lover-skip", "lover-skip", loaded.Entry.sceneId,
                    loaded.ScenarioObject.index, loaded.Entry.script + ".scenario.json.gz", "Skip 行动", "Skip 行动",
                    presentsChoice: false, startsWithCharacter: false, includedInStoryRoute: false,
                    visibleInSceneSelect: false, openingCharacter: -1);
                skipRoot.SetActive(false);
                StartScene(scene, DemoPlayMode.Skip, checked((int)(token & 0xffff)), "lover-skip", loaded);
            }
            catch (Exception error)
            {
                skipExecutingPlan = null;
                if (skipRoot != null) skipRoot.SetActive(true);
                skipStatus.text = "当前行动尚未完成。\n" + error.Message;
                Debug.LogWarning("LOVEPLUS_SKIP_ACTION: " + error);
            }
            finally
            {
                //AdvanceDay/failed settlement may replace State on rollback.
                if (ReferenceEquals(skipSession, owner)) RefreshAudioGlobalMapSource(owner, owner?.State);
            }
        }

        private void StartSkipInvitation()
        {
            try
            {
                var progression = skipSession.Progression;
                var calendar = new LovePlusLoverCalendar(skipSession.Story.Profile,
                    progression.ProfileConfessionDate, progression.LoverMode.GirlId);
                bool Query(DateTime day, int id) => calendar.TryIsDay(day, id, out var value) ? value :
                    throw new InvalidOperationException("约会日历条件尚未就绪。");
                loverTelephoneTransaction = null;
                loverCancellationTransaction = null;
                loverIncomingTelephoneTransaction = null;
                loverInvitationTransaction = skipSession.BeginDateInvitation(Query,
                    date => Query(date, 115) || Query(date, 117) || Query(date, 121));
                loverTelephoneDate = loverInvitationTransaction.Now;
                StartLoverInvitationScene();
            }
            catch (Exception error)
            {
                loverInvitationTransaction = null;
                StopOriginalScenarioCore(false, true);
                RenderSkipDay("暂时无法邀请，请重试。");
                Debug.LogWarning("LOVEPLUS_SKIP_INVITATION_START_FAILED: " + error);
            }
        }

        private void OpenSkipTelephone() => ShowTelephoneMenu(true, startupTutorials: true);

        private void StartSkipReservedDate()
        {
            if (loverDateSession != null) return;
            try
            {
                var progression = skipSession.Progression;
                var calendar = new LovePlusLoverCalendar(skipSession.Story.Profile,
                    progression.ProfileConfessionDate, progression.LoverMode.GirlId);
                loverDateSession = skipSession.BeginReservedDate(LovePlusFriendConditionDatabase.LoadFromResources(),
                    (spot, time) => LovePlusRenewalEnvironment.ResolveWithoutReputation(spot, time,
                        query => calendar.TryIsDay(time, query, out var value) ? value :
                            throw new InvalidOperationException("约会日历条件缺失。"),
                        LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(time)).SpecialSpot,
                    EnsureLoverHomeRecipeMenu());
                StartLoverDateScene();
            }
            catch (Exception error)
            {
                FinishSkipDatePage("暂时无法赴约，预约已保留。");
                Debug.LogWarning("LOVEPLUS_SKIP_DATE_START_FAILED: " + error);
            }
        }

        private LovePlusLoverDateTextScope skipText;
        private LovePlusLoverPlayerNameSession skipVoiceNames;

        private void ConfigureSkipRuntime(NativeCommandRegistry commands)
        {
            if (activePlayMode != DemoPlayMode.Skip || skipSession == null) return;
            if (!skipMailLimitNotice)
            {
                skipSession.BindRuntime(commands, scenarioDriver.Runtime, ShowSkipShop, ShowElectronicsOutingMenu);
                skipSession.Shop.BindRegisteredWait(CreateRegisteredShopWait);
            }
            //The original manager and B5 are replaced across modes, while the
            //already-loaded TRB's text observations remain application-owned.
            if (skipText == null || skipText.IsDisposed || !ReferenceEquals(sceneScriptText, skipText))
            {
                skipText = CreateLoverHomeTextScope();
                BindLoverCallingNameText(skipText, skipSession.State, skipSession.Progression.LoverMode, skipSession.Story.Profile);
                skipText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(skipSession.ActionClock));
                BindSceneCallingNameVoice(ref skipVoiceNames, skipText,
                    skipSession.State, skipSession.Progression.LoverMode, skipSession.Story.Profile);
            }
            LovePlusLoverFoodTextCommands.Configure(commands, skipText.SetNativeSlot, runtime: scenarioDriver.Runtime);
            scenarioDriver.Runtime.RejectGenericPortableCommands = true;
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new NotSupportedException(
                "Skip 尚缺少原指令宿主：" + fallback.FunctionId);
        }

        private bool TryCompleteSkip()
        {
            if (activePlayMode != DemoPlayMode.Skip || skipSession == null) return false;
            if (!skipAdvancing) { skipAdvancing = true; StartCoroutine(CompleteSkipAction()); }
            return true;
        }
        private IEnumerator CompleteSkipAction()
        {
            var session = skipSession; var vm = scenarioDriver.Runtime;
            yield return null;
            if (!ReferenceEquals(session, skipSession) || !ReferenceEquals(vm, scenarioDriver?.Runtime)) yield break;
            var notice = skipMailLimitNotice;
            var category = notice ? (byte)0 : session.Plan.Action(session.Plan.CurrentSlot).Category;
            var clock = session.ActionClock;
            void Finish()
            {
                if (ReferenceEquals(session, skipSession) && ReferenceEquals(vm, scenarioDriver?.Runtime))
                    FinishSkipAction(session, notice, clock);
            }
            // ExecEventCommand 0x77 returns to Skip Estimate 0x56. Keep
            // the script's final frame until the Estimate cover is opaque.
            if (!notice && LovePlusNormalActionResult.HasLoverEstimate(category, session.Plan.Grade(session.Plan.CurrentSlot)) &&
                !HasFullyCoveredLoverSchedule())
                StartLoverScheduleTransition(Finish, LovePlusScreenTransition.TransitionColor.Black);
            else Finish();
        }

        private void FinishSkipAction(LovePlusSkipSession session, bool notice, DateTime clock)
        {
            var completed = false;
            try
            {
                persistentSession.CompleteEvent();
                if (!notice) session.CompleteOriginalScript();
                skipMailLimitNotice = false;
                StopOriginalScenarioCore(false, true);
                completed = true;
            }
            catch (Exception error) { AbortSkip(error.ToString()); }
            finally
            {
                if (ReferenceEquals(skipSession, session)) RefreshAudioGlobalMapSource(session, session.State);
                skipAdvancing = false;
            }
            //Retire the old END guard before starting another VM: the next
            //action can itself reach END without a presentation wait.
            if (completed && ReferenceEquals(session, skipSession))
            {
                if (notice) RenderSkipDay();
                else PresentCompletedSkipAction(session, clock);
            }
        }

        private void PresentCompletedSkipAction(LovePlusSkipSession owner, DateTime clock)
        {
            var result = owner.CreateCompletedActionEstimate();
            if (result == null)
            {
                ContinueSkipPlan("当前时段已完成。");
                return;
            }
            ResetPortableScreenBoundary("skip-estimate");
            ShowLoverScheduleResult(result, clock, () =>
            {
                if (ReferenceEquals(owner, skipSession))
                    StartLoverScheduleTransition(() => ContinueSkipPlan("当前时段已完成。"),
                        LovePlusScreenTransition.TransitionColor.White);
            });
        }

        private void ReturnSkipToHome()
        {
            var owner = skipSession;
            try
            {
                owner.AdoptHomeState(persistentSession.Progression, persistentSession.ScenarioState, persistentSession.StoryMode);
                if (!owner.ReturnCompleted) owner.ReturnToRealTime();
                skipReturnSession.PublishCompletedSkip(owner, skipBaseline);
                StopSkipSession();
                ResetPortableScreenBoundary("skip-return-home");
                ShowLoverHome();
            }
            catch (Exception error)
            {
                if (loverInventoryRoot?.activeInHierarchy != true) ShowLoverSettingsMenu(IsSkipHome);
                SettingsPopup().ShowMessage("暂时无法切换到实时模式。请重试。");
                Debug.LogWarning("LOVEPLUS_SKIP_RETURN: " + error);
            }
            finally
            {
                if (ReferenceEquals(skipSession, owner)) RefreshAudioGlobalMapSource(owner, owner?.State);
            }
        }

        private bool AbortSkip(string detail)
        {
            if (activePlayMode != DemoPlayMode.Skip || skipSession == null) return false;
            if (skipMailLimitNotice)
            {
                skipMailLimitNotice = false;
                if (!persistentSession.Progression.IsAtEventBoundary) persistentSession.CompleteEvent();
                StopOriginalScenarioCore(false,true); RenderSkipDay();
                Debug.LogWarning("LOVEPLUS_SKIP_MAIL_NOTICE: " + detail); return true;
            }
            persistentSession.AbortEvent(); StopOriginalScenario(); ShowLoverHome();
            loverHomeStatus.text = "Skip 行动未能完成，已返回进入前的进度。\n" + detail;
            Debug.LogWarning("LOVEPLUS_SKIP_ABORT: " + detail); return true;
        }
        private void StopSkipSession()
        {
            skipExecutingPlan = null;
            if (skipSession != null && loverScheduleResultContinue != null)
            {
                loverScheduleResultContinue = null;
                normalResultPresenter.StopPresentation();
                normalResultRoot.SetActive(false);
            }
            LovePlusProcessPersonEyesCommands.RetireOwner(skipSession);
            RetireAudioGlobalMap(skipSession);
            if (skipSession != null) fashionPresentation?.ReleaseScriptItemMaskOwner(skipSession);
            RetireHomeScenePresentation();
            //RTM4b5998 and Skip4bf950 own separate Contexts. Returning
            //from an actual Skip owner creates a fresh RTM byte5, even at night.
            if (skipSession != null)
            {
                ResetLoverHomeScriptContext(preserveScriptText: true);
                ResetLoverWakeupSoonGate();
                ForgetLoverHomeRecipeMenu();
            }
            if (loverInvitationTransaction?.IsSkip == true) loverInvitationTransaction = null;
            if (skipReturnSession != null)
            {
                persistentSession = skipReturnSession;
                if (persistentSession.Progression.ActiveEventId == "lover-skip") persistentSession.AbortEvent();
                skipReturnSession = null;
                RecreateStoryModeSession(); BindLoverMailState();
            }
            skipSession?.CancelReservedDate();
            skipSession?.Mail.Retire();
            skipSession?.Shop?.Retire();
            HideSkipShop();
            skipText?.Dispose(); skipText = null;
            ReleaseSceneCallingNameVoice(ref skipVoiceNames);
            if (skipRoot != null) { skipRoot.SetActive(false); if (skipRoot != loverHomeRoot) Destroy(skipRoot); }
            skipRoot = null; skipStatus = null; skipSession = null; skipBaseline = null;
            RestoreSkipDateHudStyles();
            skipAdvancing = skipMailLimitNotice = false;
        }
    }
}
