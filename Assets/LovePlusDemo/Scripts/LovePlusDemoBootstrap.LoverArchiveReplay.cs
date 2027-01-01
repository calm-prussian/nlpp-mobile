using System;
using System.Collections;
using System.Collections.Generic;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverDateReplaySession loverArchiveDate;
        private LovePlusLoverEventReplaySession loverArchiveEvent;
        private LovePlusProgressionState LoverArchiveProgression => loverArchiveDate?.Progression ?? loverArchiveEvent?.Progression;
        private ScenarioGameState LoverArchiveState => loverArchiveDate?.State ?? loverArchiveEvent?.State;
        private bool HasLoverArchiveReplay => loverArchiveDate != null || loverArchiveEvent != null;
        private LovePlusLoverDiaryReplayContext loverArchiveContext;
        private LovePlusLoverDateArchiveReader loverArchiveReader;
        private LovePlusSaveDocument loverArchiveBaseline;
        private IDisposable loverArchiveFashionDescriptors;
        private LovePlusLoverDateTextScope loverArchiveText;
        private LovePlusLoverPlayerNameSession loverArchiveVoiceNames;
        private GameObject loverArchiveExit;
        private DateTime loverArchiveViewedDate;
        private bool loverArchiveAdvancing;
        private Text loverDiaryStatus;

        private Action ArchiveReplayAdvanceCallback()
        {
            var owner = loverArchiveContext;
            var runtime = scenarioDriver.Runtime;
            var line = scenarioDialoguePresentationGeneration;
            return () =>
            {
                if (activePlayMode == DemoPlayMode.LoverArchiveReplay && ReferenceEquals(loverArchiveContext, owner) &&
                    ReferenceEquals(scenarioDriver?.Runtime, runtime) && line == scenarioDialoguePresentationGeneration &&
                    runtime.Status == ScenarioRuntimeStatus.Suspended &&
                    runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                    OnScenarioAdvance();
            };
        }

        private LovePlusLoverDiaryDaySnapshot SelectLoverDiaryArchiveDay(DateTime date)
        {
            //4a932c selects the live Day for today's calendar entries. Use the
            //same day as the Diary view so an older monthly copy cannot hide it.
            return persistentSession.StoryMode.LoverDiary?.FindDay(date);
        }

        private void ShowLoverDiaryArchives(DateTime date, int page = 0)
        {
            HideScenarioDialogue();
            HideLoverCalendar();
            loverCalendarRoot = CreateLoverRoomPage("Lover Diary Archives", "日历");
            var pageRoot = loverCalendarRoot;
            var parent = pageRoot.transform;
            AddText("Title", parent, "日记回放", 18, Ink,
                new Vector2(0, 175), new Vector2(230, 32), TextAnchor.MiddleCenter);
            AddText("Date", parent, date.ToString("yyyy 年 M 月 d 日"), 13, Ink,
                new Vector2(0, 139), new Vector2(230, 28), TextAnchor.MiddleCenter);
            var available = false;
            var snapshot = SelectLoverDiaryArchiveDay(date);
            var day = LovePlusLoverDiaryDay.Restore(snapshot);
            if (snapshot == null && persistentSession.StoryMode.LoverDiary != null)
            {
                available = true;
                AddText("Empty", parent, "这一天还没有回放记录。", 13, Ink,
                    new Vector2(0, 25), new Vector2(230, 70), TextAnchor.MiddleCenter);
            }
            else if (day != null && day.TryGetArchiveOwners(out var summaries, out _, out var indices))
            {
                available = true;
                const int pageSize = 4;
                var lastPage = Math.Max(0, (indices.Length - 1) / pageSize);
                page = Math.Max(0, Math.Min(page, lastPage));
                if (indices.Length == 0) AddText("Empty", parent, "这一天还没有回放记录。", 13, Ink,
                    new Vector2(0, 25), new Vector2(230, 70), TextAnchor.MiddleCenter);
                for (var i = page * pageSize; i < Math.Min(indices.Length, (page + 1) * pageSize); i++)
                {
                    var index = indices[i];
                    var record = summaries.Get(index);
                    var deferred = LovePlusLoverDeferredEventSession.CanExecute(record);
                    var deferredDate = IsPendingLoverDate(record);
                    var canReplay = CanReplayLoverArchive(record) || deferred || deferredDate;
                    var button = CreateSizedTextButton(parent, deferredDate ? "补做约会" : deferred ? "执行未完成事件" : canReplay ? (record.subtype == 1 ? "约会回放" : "事件回放") : "日记条目（暂无回放）",
                        new Vector2(0, 89 - (i % pageSize) * 44), new Vector2(230, 36), 12,
                        WhileCurrent(() =>
                        {
                            if (deferredDate) StartDeferredLoverDate(date, index);
                            else if (deferred) StartLoverDeferred(date, index, snapshot);
                            else StartLoverArchiveReplay(date, index);
                        }));
                    button.name = "Diary Archive " + index;
                    button.interactable = canReplay;
                }
                if (page > 0) CreateSizedTextButton(parent, "上一页", new Vector2(-60, -105), new Vector2(105, 30), 11,
                    WhileCurrent(() => ShowLoverDiaryArchives(date, page - 1)));
                if (page < lastPage) CreateSizedTextButton(parent, "下一页", new Vector2(60, -105), new Vector2(105, 30), 11,
                    WhileCurrent(() => ShowLoverDiaryArchives(date, page + 1)));
            }
            if (!available) AddText("Unavailable", parent, "这一天的旧日记不含回放信息。", 13, Ink,
                new Vector2(0, 25), new Vector2(230, 70), TextAnchor.MiddleCenter);
            loverDiaryStatus = AddText("Status", parent, "", 11, Ink,
                new Vector2(0, -139), new Vector2(235, 40), TextAnchor.MiddleCenter);
            CreateTextButton(parent, "返回日记", new Vector2(0, -185), WhileCurrent(() => ShowLoverDiary(date)));

            Action WhileCurrent(Action action) => () =>
            {
                if (ReferenceEquals(loverCalendarRoot, pageRoot) && pageRoot != null && pageRoot.activeInHierarchy) action();
            };
        }

        private void StartLoverArchiveReplay(DateTime date, ushort summaryIndex)
        {
            if (HasLoverArchiveReplay || loverArchiveAdvancing) return;
            var pageHidden = false;
            try
            {
                if (!persistentSession.CanSave || persistentSession.HasScheduledEventCheckpoint)
                    throw new InvalidOperationException("请先完成当前活动。");
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("回放资源尚未就绪。");
                var day = LovePlusLoverDiaryDay.Restore(SelectLoverDiaryArchiveDay(date));
                if (day == null || !day.TryGetArchiveOwners(out var summaries, out var archive, out _))
                    throw new NotSupportedException("这一天的旧日记不含完整回放信息。");
                var entry = summaries.Get(summaryIndex);
                if (!CanReplayLoverArchive(entry))
                    throw new NotSupportedException("这项日记尚无完整的回放片段。");
                //4b6658 refreshes once before3a8804 overlays the scene clock.
                //Resource waits and later controller6 rebinds do not resample it.
                var homeGrade = ObserveLoverHomeActionContext(LoverLocalNow);
                var homeMap = loverHomeActionMap.Value;
                loverArchiveContext = LovePlusLoverDiaryReplayContext.Apply(entry, persistentSession.ScenarioState,
                    persistentSession.Progression, persistentSession.StoryMode.Profile);
                if (!loverArchiveContext.RoomStyle.HasValue)
                    throw new NotSupportedException("这段旧记录的房间资料不完整。");
                loverArchiveReader = new LovePlusLoverDateArchiveReader(archive);
                if (!loverArchiveReader.Select(entry.root.Value, entry.prefetch.Value))
                    throw new FormatException("回放记录关联无效。");
                if (entry.subtype == 1)
                {
                    var data = LovePlusLoverDateArchiveReplayData.Decode(archive, loverArchiveReader,
                        loverArchiveContext.CreateDateContext());
                    var origin = entry.prefetch.Value != 0 ? (byte)2 : unchecked((byte)(entry.flags.Value >> 24));
                    loverArchiveDate = new LovePlusLoverDateReplaySession(loverArchiveContext.State,
                        loverArchiveContext.Progression, data, LovePlusFriendConditionDatabase.LoadFromResources(), 1, origin, ProcessRandom);
                    var dateOwner = loverArchiveDate;
                    loverReplayDateGlobalLease = scriptGlobalInputs.ObserveDateCreated(dateOwner, () => dateOwner.Date.Hunger, dateOwner.Date.AddHunger,
                        () => dateOwner.Date.CinemaSelection, new LovePlusLoverDateStateCommands.Inputs(
                            dateOwner.Date, dateOwner.Entry, dateOwner.Evaluation, dateOwner.State,
                            new LovePlusRelationshipParameterCommands.Inputs
                            {
                                Lover = dateOwner.Progression.LoverMode, Friends = dateOwner.Progression.Relationship
                            }));
                }
                else
                {
                    archive.ReadEvents(entry.root.Value); //Validate the complete saved chain before launching.
                    var origin = entry.prefetch.Value != 0 ? (byte)2 : unchecked((byte)(entry.flags.Value >> 24));
                    var fashionHome = EnsureHomeScenePresentation();
                    var sourceSession = persistentSession;
                    loverArchiveEvent = new LovePlusLoverEventReplaySession(loverArchiveContext, loverArchiveReader, origin, homeGrade, homeMap,
                        fashionHome.FashionManagerOwner, ProcessRandom);
                    loverArchiveFashionDescriptors = fashionPresentation.CaptureOrdinaryReplayDescriptors(persistentSession.Progression.ProfileGirl, () =>
                        ReferenceEquals(homeStudioPresentation, fashionHome) && !fashionHome.IsRetired &&
                        ReferenceEquals(persistentSession, sourceSession));
                }
                loverArchiveBaseline = LovePlusSaveCodec.Capture(persistentSession.Progression, persistentSession.ScenarioState,
                    persistentSession.Revision, storyMode: persistentSession.StoryMode);
                loverArchiveViewedDate = date;
                var token = loverArchiveDate != null ? loverArchiveDate.ResolveNextToken() : loverArchiveEvent.RootToken;
                var route = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token);
                SetPrimaryPanelsInactive();
                pageHidden = true;
                StartScene(CreateLoverArchiveScene(route), DemoPlayMode.LoverArchiveReplay,
                    (int)(token & ushort.MaxValue), "lover-archive-replay", route);
            }
            catch (Exception error)
            {
                if (pageHidden)
                {
                    StopOriginalScenario();
                    ShowLoverDiary(date);
                }
                else StopLoverArchiveReplay();
                ShowLoverDiaryNotice("这段记录暂时无法回放，原进度已保留。");
                Debug.LogWarning("LOVEPLUS_DIARY_REPLAY_START_FAILED: " + error);
            }
        }

        private static bool IsPendingLoverDate(LovePlusLoverArchiveSummaryState.Entry entry) =>
            entry?.used == 1 && entry.subtype == 1 && (entry.flags.GetValueOrDefault() & 1u) != 0;

        private static bool CanReplayLoverArchive(LovePlusLoverArchiveSummaryState.Entry entry) =>
            entry?.subtype.HasValue == true && LovePlusLoverDiaryDay.DiaryGroup(entry.subtype.Value) != 0 &&
            entry.flags.HasValue && (entry.flags.Value & 0x02000001u) == 0x02000000u &&
            entry.root.HasValue && entry.prefetch.HasValue && entry.context != null;

        private LovePlusDemoSceneDefinition CreateLoverArchiveScene(LovePlusLoadedScenario route) =>
            new LovePlusDemoSceneDefinition("lover-archive-replay", "lover-archive-replay", route.Entry.sceneId,
                route.ScenarioObject.index, route.Entry.script + ".scenario.json.gz", loverArchiveDate != null ? "约会回放" : "事件回放", "日记回放",
                presentsChoice: false, startsWithCharacter: false, includedInStoryRoute: false,
                visibleInSceneSelect: false, openingCharacter: -1);

        private void ConfigureScenarioOwners(NativeCommandRegistry commands)
        {
            ConfigureTutorialPopup(commands);
            if (IsDeferredScene)
            { ConfigureLoverDeferredRuntime(commands); ConfigureSceneScriptTextCommands(commands); ConfigureReviewedStateQueryOwners(commands); return; }
            ObserveUnsupportedStandbyEntry();
            if (activePlayMode == DemoPlayMode.LoverArchiveReplay)
            {
                ConfigureLoverArchiveReplayRuntime(commands);
                ConfigureSceneScriptTextCommands(commands);
                ConfigureReviewedStateQueryOwners(commands);
                return;
            }
            ConfigureLoverShopRuntime(commands);
            ConfigureLoverItemRuntime(commands);
            ConfigurePlayerActiveRuntime(commands);
            ConfigureLoverFoodRuntime(commands);
            ConfigureLoverQuizRuntime(commands);
            ConfigureLoverTelephoneRuntime(commands);
            ConfigureLoverSkinshipRuntime(commands);
            ConfigureFriendDeclarationSkinshipRuntime(commands);
            ConfigureFriendEndingRuntime(commands);
            if (activePlayMode is DemoPlayMode.ScriptBankReplay or DemoPlayMode.SceneReplay or
                DemoPlayMode.ScheduledEvent or DemoPlayMode.PostActionReaction or DemoPlayMode.StoryOpening)
                ConfigureScenarioStaffRoll(commands);
            ConfigureLoverScriptHistory(commands);
            LovePlusLoverDateMailRequests.ConfigureForGameState(commands, scenarioDriver.Runtime);
            ConfigureLoverDateRuntime(commands);
            ConfigureCallingDateRuntime(commands);
            ConfigureDokodemoDateRuntime(commands);
            ConfigureSkipRuntime(commands);
            ConfigureTravelRuntime(commands);
            ConfigureLoverOutingRuntime(commands);
            if (scheduledInteraction != null) ConfigureScheduledLoverQuizRuntime(commands, scheduledInteraction);
            ConfigureLoverOrdinaryEventQueries(commands);
            ConfigureScheduledFoodRuntime(commands);
            ConfigureScheduledPhotographyRuntime(commands);
            ConfigureLoverObentoRuntime(commands);
            if (storyModeSession?.IsExecutingLoverHomeInterrupt == true)
            {
                ConfigureScenarioItemSprite(commands, 0);
                ConfigureLoverAllowance(commands);
            }
            //Scheduled quiz/presentation adapters can replace921. The real
            //Home/Skip process wins after all adapters and before archive capture.
            if ((activePlayMode == DemoPlayMode.ScheduledEvent || IsSkipActionScene) && scheduledInteraction != null)
            {
                scheduledInteraction.Process.ConfigureHomeActionMapQuery(commands);
                if (!IsSkipActionScene)
                    LovePlusLoverRtcEventCommands.BindHistory(scenarioDriver.Runtime);
                scheduledInteraction.GuardSceneCommands(commands, 853, 854, 855, 921);
            }
            ConfigureReviewedStateQueryOwners(commands);
            if (!eventGalleryReplay)
            {
                ConfigureLiveScriptVoiceRecognition(commands);
                ConfigureBookMonthRuntime(commands);
            }
            ConfigureLoverEventArchive(commands);
            ConfigureSceneScriptTextCommands(commands);
            BindLoverYouthCapture(commands);
        }

        private LovePlusBookMonthSession activeBookMonthSession;

        internal void ConfigureBookMonthRuntime(NativeCommandRegistry commands)
        {
            var runtime = scenarioDriver?.Runtime;
            if (commands == null || runtime == null)
                return;
            activeBookMonthSession = new LovePlusBookMonthSession();
            activeBookMonthSession.Configure(
                commands,
                runtime,
                readClock: () => CurrentLoverScriptTime ?? storyModeSession?.LoverCurrentDay?.ObservedAt ?? LoverLocalNow,
                onReadingMonthUpdated: updated => lplusReadingMonth = updated);
        }

        private void ConfigureLoverArchiveReplayRuntime(NativeCommandRegistry commands)
        {
            if (!HasLoverArchiveReplay) throw new InvalidOperationException("The selected archive session is unavailable.");
            var runtime = scenarioDriver.Runtime;
            runtime.RejectGenericPortableCommands = true;
            if (loverArchiveExit == null)
            {
                loverArchiveExit = new GameObject("Archive Replay Exit", typeof(RectTransform));
                // Inherit the date/mode header's visibility, fade and hit testing.
                loverArchiveExit.transform.SetParent(dialogueHud.TopBarRoot.transform, false);
                var rect = (RectTransform)loverArchiveExit.transform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.sizeDelta = Vector2.zero;
                var controls = loverArchiveExit;
                var skip = CreateReplaySkipButton(controls.transform, "Archive Skip", Vector2.one,
                    new Vector2(0, -ScenarioTopBarHeight));
                skip.onClick.AddListener(() =>
                {
                    if (ReferenceEquals(controls, loverArchiveExit) && controls.activeInHierarchy &&
                        activePlayMode == DemoPlayMode.LoverArchiveReplay && HasLoverArchiveReplay)
                        ReturnFromLoverArchiveReplay();
                });
            }
            if (loverArchiveEvent != null)
            {
                ConfigureLoverOrdinaryArchiveRuntime(commands);
                return;
            }
            var owner = loverArchiveDate;
            fashionPresentation.SelectScriptItemMaskOwner(EnsureHomeScenePresentation().FashionManagerOwner);
            var namesText = LovePlusFriendMailTextCatalog.LoadFromResources();
            var newNameScope = loverArchiveText == null;
            if (newNameScope) loverArchiveText = new LovePlusLoverDateTextScope(dialogueTextResolver, namesText);
            else loverArchiveText.Rebind(dialogueTextResolver);
            var textScope = loverArchiveText;
            owner.BindStage(commands, runtime,
                (girl, appearance) => fashionPresentation.ApplyArchivedDatePresentation(girl, appearance),
                lighting => backgroundPresentation.ConfigureNativeLightingEnvironment(unchecked((int)lighting)),
                visibleAppearance: fashionPresentation.CaptureVisibleCoordinateAppearance,
                setGiftName: (slot, item) => textScope.SetNativeSlot(slot, namesText.Resolve(0x0404, item)),
                globalInputs: scriptGlobalInputs,
                initializeFashion: (girl, appearance) => fashionPresentation.ApplyArchivedDateAppearance(girl, appearance, restoreTemporary: true),
                accessoryAppearance: CaptureInteractionQueryAppearance,
                createAccessoryWait: CreateScenarioAllWaitTicket, umbrellaBackground: CaptureUmbrellaQueryBackground);
            BindLoverCallingNameText(loverArchiveText, owner.State, owner.Progression.LoverMode,
                owner.Data.ArchivedContext.ReplayProfile, newNameScope);
            loverArchiveText.SetStageClock(owner.CurrentStage.Clock);
            BindSceneCallingNameVoice(ref loverArchiveVoiceNames, loverArchiveText, owner.State, owner.Progression.LoverMode,
                owner.Data.ArchivedContext.ReplayProfile);
            commands.CompatibilityFallbackApplied += (_, fallback) =>
                throw new NotSupportedException("回放尚缺原指令的宿主：" + fallback.FunctionId);
            SetScenarioHud("约会回放", "日记");
        }

        private bool TryCompleteLoverArchiveReplay()
        {
            if (activePlayMode != DemoPlayMode.LoverArchiveReplay || !HasLoverArchiveReplay) return false;
            if (!loverArchiveAdvancing)
            {
                loverArchiveAdvancing = true;
                StartCoroutine(AdvanceLoverArchiveReplay());
            }
            return true;
        }

        private IEnumerator AdvanceLoverArchiveReplay()
        {
            var owner = loverArchiveDate;
            var ordinary = loverArchiveEvent;
            var runtime = scenarioDriver.Runtime;
            yield return null;
            if (!ReferenceEquals(owner, loverArchiveDate) || !ReferenceEquals(ordinary, loverArchiveEvent) ||
                !ReferenceEquals(runtime, scenarioDriver?.Runtime)) yield break;
            try
            {
                if (ordinary != null)
                {
                    ordinary.Complete(runtime);
                    ReturnFromLoverArchiveReplay();
                    yield break;
                }
                owner.CompleteStage(runtime);
                if (owner.AtReturnBoundary) ReturnFromLoverArchiveReplay();
                else
                {
                    var token = owner.ResolveNextToken();
                    var route = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token);
                    selectedScene = CreateLoverArchiveScene(route);
                    preparedOriginalScenario = route;
                    activeScenarioEntrySelector = (int)(token & ushort.MaxValue);
                    scenarioRuntimeCompleted = scenarioAdvanceRequested = scenarioRunSucceeded = false;
                    HideScenarioDialogue(); BeginScenarioLoadingPresentation();
                    scenarioLoadCoroutine = StartCoroutine(LoadAndRunOriginalScenario());
                }
            }
            catch (Exception error) { AbortLoverArchiveReplay(error.ToString()); }
            finally { loverArchiveAdvancing = false; }
        }

        private IEnumerator ResumeLoverArchiveChoice(ScenarioAsyncTicket ticket, ScenarioRuntime runtime,
            LovePlusLoverDateReplaySession owner, LovePlusLoverEventReplaySession ordinary)
        {
            yield return null;
            while (ReferenceEquals(owner, loverArchiveDate) && ReferenceEquals(ordinary, loverArchiveEvent) &&
                ReferenceEquals(runtime, scenarioDriver?.Runtime) && ReferenceEquals(ticket, runtime.PendingTicket))
            {
                var waiting = false;
                try
                {
                    uint value;
                    var selected = ordinary != null ? ordinary.TryReadChoice(ticket, out value) : owner.TryReadChoice(ticket, out value);
                    if (!selected && ordinary != null && ticket.ChoiceListKind == ScenarioChoiceListKind.SceneData)
                        waiting = true;
                    else if (!selected) throw new NotSupportedException("This replay choice requires its original menu owner.");
                    else scenarioDriver.ResumePending(value);
                }
                catch (Exception error) { AbortLoverArchiveReplay(error.ToString()); yield break; }
                if (!waiting) yield break;
                yield return null;
            }
        }

        private void ReturnFromLoverArchiveReplay()
        {
            var date = loverArchiveViewedDate;
            StopOriginalScenario();
            ShowLoverDiary(date);
        }

        private bool AbortLoverArchiveReplay(string detail)
        {
            if (activePlayMode != DemoPlayMode.LoverArchiveReplay || !HasLoverArchiveReplay) return false;
            var date = loverArchiveViewedDate;
            StopOriginalScenario();
            ShowLoverDiary(date);
            ShowLoverDiaryNotice("这段回放未能完成，原进度已保留。");
            Debug.LogError("LOVEPLUS_DIARY_REPLAY_FAILED: " + detail);
            return true;
        }

        private void StopLoverArchiveReplay()
        {
            var controls = loverArchiveExit;
            loverArchiveExit = null;
            if (controls != null) { controls.SetActive(false); Destroy(controls); }
            DisposeArchiveFoodPresentation();
            if (persistentSession?.Progression.ActiveEventId == "lover-archive-replay") persistentSession.AbortEvent();
            if (loverArchiveBaseline != null)
            {
                var sharedRandom = loverArchiveEvent?.UsesSharedProcessRandom == true || loverArchiveDate?.UsesSharedProcessRandom == true;
                var unchanged = persistentSession.Revision == loverArchiveBaseline.revision &&
                    JsonConvert.SerializeObject(persistentSession.Progression.CaptureSnapshot()) == JsonConvert.SerializeObject(loverArchiveBaseline.progression) &&
                    ArchiveReplaySourceStateFingerprint(persistentSession.ScenarioState.CaptureSnapshot(), sharedRandom) ==
                        ArchiveReplaySourceStateFingerprint(loverArchiveBaseline.scenario_state, sharedRandom) &&
                    JsonConvert.SerializeObject(persistentSession.StoryMode.CaptureSnapshot()) == JsonConvert.SerializeObject(loverArchiveBaseline.story_mode);
                if (unchanged) Debug.Log("LOVEPLUS_DIARY_REPLAY_SOURCE_UNCHANGED" + (sharedRandom ? " process_rng=shared-retained" : ""));
                else Debug.LogError("LOVEPLUS_DIARY_REPLAY_SOURCE_CHANGED");
            }
            loverArchiveText?.Dispose(); loverArchiveText = null;
            ReleaseSceneCallingNameVoice(ref loverArchiveVoiceNames);
            if (loverArchiveDate != null && ReferenceEquals(itemSpriteHomeOwner, loverArchiveDate)) RetireScenarioItemSprite();
            loverArchiveDate?.Dispose(); loverArchiveDate = null;
            loverReplayDateGlobalLease?.Dispose(); loverReplayDateGlobalLease = null;
            var fashionDescriptors = loverArchiveFashionDescriptors;
            loverArchiveFashionDescriptors = null;
            try { loverArchiveEvent?.Dispose(); }
            finally { loverArchiveEvent = null; fashionDescriptors?.Dispose(); }
            loverArchiveReader?.Dispose(); loverArchiveReader = null;
            loverArchiveContext?.Dispose(); loverArchiveContext = null;
            loverArchiveBaseline = null; loverArchiveAdvancing = false;
        }

        private static string ArchiveReplaySourceStateFingerprint(ScenarioGameStateSnapshot snapshot, bool sharedRandom)
        {
            var fields = Newtonsoft.Json.Linq.JObject.FromObject(snapshot);
            if (sharedRandom)
            {
                fields.Remove("random_state"); fields.Remove("random_state_words");
            }
            return fields.ToString(Newtonsoft.Json.Formatting.None);
        }
    }
}
