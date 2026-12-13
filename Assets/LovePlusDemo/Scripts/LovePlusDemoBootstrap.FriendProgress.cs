using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusFriendProgressPanel friendProgressPanel;
        private LovePlusDebugClockDialog debugClockDialog;
        private LovePlusFriendConditionDatabase friendProgressDatabase;
        private ScenarioRuntimeDriver friendProgressPausedDriver;
        private ScenarioRuntime friendProgressPausedRuntime;
        private bool friendProgressDriverWasPaused, friendProgressDialogueWasPaused;
        private Coroutine debugFastForwardCoroutine;

        // Explicitly requested read-only/debug inspection is available in optimized
        // test APKs too. Room parameter edits are strictly gated to idle Room/Home.
        private bool CanOpenFriendProgress() => persistentSession?.Progression?.FriendMode.IsActive == true &&
            !profilePreviewOnly && !eventGalleryReplay && !myroomDebugInteraction.HasValue &&
            activePlayMode != DemoPlayMode.SceneReplay && activePlayMode != DemoPlayMode.ScriptBankReplay;

        private bool CanEditFriendRoomDebugData =>
            CanOpenFriendProgress() &&
            roomRoot?.activeInHierarchy == true &&
            persistentSession?.CanSave == true &&
            !persistentSession.HasScheduledEventCheckpoint &&
            !IsScenarioRuntimeActive() &&
            (storyModeSession?.StoryMode.Phase == LovePlusStoryModePhase.Planning ||
             storyModeSession?.StoryMode.Phase == LovePlusStoryModePhase.ReadyToExecute ||
             storyModeSession?.StoryMode.Phase == LovePlusStoryModePhase.DayComplete);

        private bool CanEditTravelHomeDebugData =>
            !profilePreviewOnly && !IsMyroomDebugTest && !eventGalleryReplay &&
            loverTravelSession != null && loverTravelSession.HomeOpened &&
            !loverTravelSession.HasActiveScript && !loverTravelSession.IsReplay &&
            !loverTravelSession.ReturnNoticePending && !loverTravelSession.ReturnCompleted &&
            !loverTravelGalleryPending && !loverTravelTransitioning && travelOvernight == null &&
            loverTravelRoot?.activeInHierarchy == true && loverTravelRoot.name == "Travel Home" &&
            !IsScenarioRuntimeActive();

        private bool CanEditAnyLoverHomeDebugData =>
            CanEditTravelHomeDebugData ||
            (!profilePreviewOnly && !IsMyroomDebugTest && !eventGalleryReplay &&
             loverHomeRoot?.activeInHierarchy == true &&
             !IsScenarioRuntimeActive() &&
             (CanEditLoverDebugData || (IsSkipHome && skipSession?.IsAtHomeBoundary == true)));

        private bool IsScenarioRuntimeActive()
        {
            var runtime = scenarioDriver?.Runtime;
            return runtime != null &&
                runtime.CurrentScenarioObject != null &&
                runtime.Status != ScenarioRuntimeStatus.Idle &&
                runtime.Status != ScenarioRuntimeStatus.Completed;
        }

        private bool CanFastForwardCurrentScenario(out string reason)
        {
            var runtime = scenarioDriver?.Runtime;
            if (!IsScenarioRuntimeActive())
            {
                reason = "当前未播放剧情";
                return false;
            }
            if (storyPhotographyDriver != null || ordinaryTouchEntryTicket != null)
            {
                reason = "当前处于互动/拍照中";
                return false;
            }
            var ticket = runtime.PendingTicket;
            if (ticket != null)
            {
                if (ticket.Kind == ScenarioTicketKind.Choice ||
                    ticket.Label == StoryRecoveryResponseTicket)
                {
                    reason = "已停留在选择框";
                    return false;
                }
                if (ticket.Kind is ScenarioTicketKind.Touch or ScenarioTicketKind.Platform or
                    ScenarioTicketKind.MiniGameScriptCall or ScenarioTicketKind.EndScriptProcess)
                {
                    reason = $"等待交互({ticket.Kind})";
                    return false;
                }
                if (ReferenceEquals(ticket, loverAllowanceNoticeTicket))
                {
                    reason = "等待确认提示";
                    return false;
                }
            }
            reason = null;
            return true;
        }

        private void BindClockSeasonBadge(LovePlusHudBadgeGraphic badge)
        {
            badge.raycastTarget = true;
            var button = badge.gameObject.AddComponent<Button>();
            button.targetGraphic = badge;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(OpenLoverClockFromMonthBadge);
            button.interactable = IsDebugModeEnabled;
        }

        private void OpenLoverClockFromMonthBadge()
        {
            if (!IsDebugModeEnabled ||
                startupSequence?.IsLoading == true ||
                (debugClockDialog != null && debugClockDialog.IsVisible) ||
                (friendProgressPanel != null && friendProgressPanel.IsVisible) ||
                !CanEditAnyLoverHomeDebugData)
                return;

            var initial = IsSkipHome ? skipSession.ActionClock : LoverLocalNow;
            var allowFollowDevice = !IsSkipHome;
            ShowSharedDebugClockDialog(initial, allowFollowDevice, ApplyLoverClockImmediately);
        }

        private void ApplyLoverClockImmediately(DateTime selectedClock, bool followDevice)
        {
            if (!CanEditAnyLoverHomeDebugData) return;

            if (CanEditTravelHomeDebugData)
            {
                var device = LoverDeviceNow;
                var target = followDevice ? device : selectedClock;
                if (target.Date < new DateTime(2000, 1, 2) || target.Year > 2189) return;
                try
                {
                    new LovePlusLoverClockSynchronizationState(loverTravelSession.State).SetOffset(target - device);
                    var elapsed = loverTravelSession.ObserveTravelClock(target);
                    applicationClock.ObserveDailyUpdate(elapsed);
                }
                catch (Exception error)
                {
                    Debug.LogWarning("LOVEPLUS_TRAVEL_MONTH_BADGE_CLOCK: " + error);
                    return;
                }
                if (!PublishTravelBoundary("travel-month-badge-clock", persistSlot: dateTravelDebugOriginal == null))
                    return;
                OpenTravelHome(LoverLocalNow);
                return;
            }

            if (IsSkipHome)
            {
                var nextWeekday = (int)selectedClock.DayOfWeek;
                var h = selectedClock.Hour;
                var nextSlot = h < 12 ? 0 : h < 15 ? 1 : h < 19 ? 2 : 3;
                skipSession.SetDebugClock(selectedClock, nextWeekday, nextSlot);
                RenderSkipDay("skip-month-badge-clock");
                return;
            }

            {
                var device = LoverDeviceNow;
                var target = followDevice ? device : selectedClock;
                if (target.Date < new DateTime(2000, 1, 2) || target.Year > 2189) return;
                try
                {
                    EnsureLoverHomeFashion();
                    storyModeSession.ObserveLoverClock(target, CreateLoverActionPicker(target),
                        loverHomeFashion, applicationClock, target - device);
                }
                catch (Exception error)
                {
                    Debug.LogWarning("LOVEPLUS_LOVER_MONTH_BADGE_CLOCK: " + error);
                    return;
                }
                TrySavePersistentSession("lover-month-badge-clock");
                ShowLoverHome();
            }
        }

        private void BindFriendProgressBadge(LovePlusHudBadgeGraphic badge)
        {
            badge.raycastTarget = true;
            var button = badge.gameObject.AddComponent<Button>();
            button.targetGraphic = badge;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                if (!IsDebugModeEnabled) return;
                if (CanInspectRealtimeScript) OpenLoverDebugModal();
                else OpenFriendProgress();
            });
            button.interactable = IsDebugModeEnabled && (CanOpenFriendProgress() || CanInspectRealtimeScript);
        }

        private void EnsureFriendProgressPanelCreated()
        {
            if (friendProgressPanel == null)
                friendProgressPanel = LovePlusFriendProgressPanel.Create(canvas.transform, canvas, uiFont);
        }

        private LovePlusDebugClockDialog EnsureDebugClockDialogCreated()
        {
            if (debugClockDialog == null)
                debugClockDialog = LovePlusDebugClockDialog.Create(canvas.transform, canvas, uiFont);
            return debugClockDialog;
        }

        private void ShowSharedDebugClockDialog(
            DateTime initial,
            bool allowFollowDevice,
            Action<DateTime, bool> onApply,
            Action onCancel = null)
        {
            if (!IsDebugModeEnabled) return;
            EnsureDebugClockDialogCreated().Show(initial, allowFollowDevice, onApply, onCancel);
        }

        private void PauseScenarioForDebugModal()
        {
            friendProgressPausedDriver = scenarioDriver;
            friendProgressPausedRuntime = scenarioDriver?.Runtime;
            friendProgressDriverWasPaused = scenarioDriver?.IsPaused == true;
            friendProgressDialogueWasPaused = dialoguePresenter?.IsScenarioPaused == true;
            scenarioDriver?.SetPaused(true);
            dialoguePresenter?.SetScenarioPaused(true);
        }

        private void OpenFriendProgress()
        {
            if (!IsDebugModeEnabled || !CanOpenFriendProgress() || startupSequence.IsLoading ||
                friendProgressPanel != null && friendProgressPanel.IsVisible) return;
            friendProgressDatabase ??= LovePlusFriendConditionDatabase.LoadFromResources();
            EnsureFriendProgressPanelCreated();
            PauseScenarioForDebugModal();
            var selectedGirl = Enumerable.Range(0, 3).OrderByDescending(g =>
                persistentSession.Progression.Relationship((uint)g).NativeCandidateScore).First();
            friendProgressPanel.Show(
                girl => new LovePlusFriendProgressDebug(
                    persistentSession.Progression,
                    persistentSession.ScenarioState,
                    persistentSession.StoryMode,
                    friendProgressDatabase,
                    girl,
                    CaptureFriendProgressRuntimeInfo(isLover: false)),
                selectedGirl,
                ResumeAfterFriendProgress,
                RequestFastForwardFromDebugModal,
                ApplyDebugModalRoomEdits);
        }

        private void OpenLoverDebugModal()
        {
            if (!IsDebugModeEnabled || startupSequence?.IsLoading == true ||
                friendProgressPanel != null && friendProgressPanel.IsVisible) return;
            var activeProgression = IsSkipHome ? skipSession?.Progression : persistentSession?.Progression;
            if (activeProgression?.LoverMode.IsActive != true) return;
            EnsureFriendProgressPanelCreated();
            PauseScenarioForDebugModal();
            friendProgressPanel.ShowLover(
                CaptureLoverDebugData,
                ResumeAfterFriendProgress,
                RequestFastForwardFromDebugModal,
                ApplyDebugModalRoomEdits,
                dateTravelDebugOriginal != null ? () => FinishDateTravelDebugTest() : (Action)null);
        }

        private void RequestFastForwardFromDebugModal()
        {
            if (!CanFastForwardCurrentScenario(out _)) return;
            var targetRuntime = scenarioDriver?.Runtime;
            friendProgressPanel?.Hide();
            if (targetRuntime == null || !ReferenceEquals(scenarioDriver?.Runtime, targetRuntime)) return;
            if (debugFastForwardCoroutine != null) StopCoroutine(debugFastForwardCoroutine);
            debugFastForwardCoroutine = StartCoroutine(RunDebugScenarioFastForward(targetRuntime));
        }

        private IEnumerator RunDebugScenarioFastForward(ScenarioRuntime targetRuntime)
        {
            const int maxSteps = 240;
            var advanced = 0;
            var stopReason = "limit";
            try
            {
                while (advanced < maxSteps)
                {
                    if (friendProgressPanel != null && friendProgressPanel.IsVisible)
                    {
                        stopReason = "debug-panel-opened";
                        break;
                    }
                    var driver = scenarioDriver;
                    var runtime = driver?.Runtime;
                    if (driver == null || !ReferenceEquals(runtime, targetRuntime))
                    {
                        stopReason = "runtime-changed";
                        break;
                    }
                    if (runtime.Status is ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted or ScenarioRuntimeStatus.Idle)
                    {
                        if (scenarioRuntimeCompleted) OnScenarioAdvance();
                        stopReason = runtime.Status.ToString();
                        break;
                    }
                    if (storyPhotographyDriver != null || ordinaryTouchEntryTicket != null)
                    {
                        stopReason = "interactive-overlay";
                        break;
                    }
                    var ticket = runtime.PendingTicket;
                    if (ticket == null)
                    {
                        yield return null;
                        continue;
                    }
                    if (ticket.Kind == ScenarioTicketKind.Choice ||
                        ticket.Label == StoryRecoveryResponseTicket)
                    {
                        stopReason = "choice";
                        break;
                    }
                    if (ticket.Kind is ScenarioTicketKind.Touch or ScenarioTicketKind.Platform or
                        ScenarioTicketKind.MiniGameScriptCall or ScenarioTicketKind.EndScriptProcess)
                    {
                        stopReason = ticket.Kind.ToString();
                        break;
                    }
                    if (ReferenceEquals(ticket, loverAllowanceNoticeTicket))
                    {
                        stopReason = "allowance-notice";
                        break;
                    }

                    if (ticket.Kind == ScenarioTicketKind.Dialogue)
                    {
                        OnScenarioAdvance();
                    }
                    else
                    {
                        dialoguePresenter?.StopScenarioVoice();
                        scenarioPresentation?.StopVoiceSequence();
                        driver.ResumePending();
                    }
                    advanced++;
                    if (advanced % 6 == 0) yield return null;
                }
            }
            finally
            {
                debugFastForwardCoroutine = null;
                Debug.Log($"LOVEPLUS_DEBUG_FAST_FORWARD_STOP: reason={stopReason} steps={advanced}");
            }
        }

        private string ApplyDebugModalRoomEdits(LovePlusRoomDebugEditRequest request)
        {
            if (request == null) return "无效修改请求";
            if (!request.IsLoverMode)
            {
                if (!CanEditFriendRoomDebugData)
                    return "仅在朋友模式房间页可修改参数";
                var progression = persistentSession.Progression;
                var state = persistentSession.ScenarioState;
                var ability = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++)
                    ability.SetAndGet(axis, Mathf.Clamp(request.Abilities[axis], 0, 255));
                var rel = progression.Relationship((uint)Mathf.Clamp(request.Girl, 0, 2));
                rel.SetCharacterType(Mathf.Clamp(request.CharacterType, 0, 3));
                rel.SetNativeCandidateScores(Mathf.Clamp(request.Affection, 0, 999), rel.NativeTieBreakScore);
                rel.SetFeelingDebug(Mathf.Clamp(request.Feeling, 0, 255));

                ObserveFriendModeDebugBoundary(LovePlusFriendModeDebugWriteSource.HostWrite("friend-debug-modal-edit"));
                TrySavePersistentSession("friend-debug-modal-edit");
                friendProgressPanel?.Hide();
                ShowRoom();
                return null;
            }
            else
            {
                if (!CanEditAnyLoverHomeDebugData)
                    return "仅在恋人房间或旅行待机页可修改参数";

                if (CanEditTravelHomeDebugData)
                {
                    var session = loverTravelSession;
                    var progression = session.Progression;
                    var state = session.State;
                    var lover = progression.LoverMode;
                    var active = progression.PlayerActive;
                    var ability = new LovePlusPlayerAbilityState(state);
                    for (var axis = 0; axis < 4; axis++)
                        ability.SetAndGet(axis, Mathf.Clamp(request.Abilities[axis], 0, 255));
                    lover.SetDebugCharacterType(Mathf.Clamp(request.CharacterType, 0, 3));
                    if (lover.Friendship.HasValue)
                    {
                        var desired = Mathf.Clamp(request.Affection, 0, 0x183b2);
                        lover.AddFriendshipDelta(desired - lover.Friendship.Value);
                        active?.BindRelationship((uint)desired);
                    }
                    if (lover.Feeling.HasValue)
                        lover.ApplyDateFeelingDelta(Mathf.Clamp(request.Feeling, 0, 255) - lover.Feeling.Value);
                    if (request.Money.HasValue && lover.Wallet != null)
                        lover.Wallet.Add(Mathf.Clamp(request.Money.Value, 0, 100000000) - lover.Wallet.balance);
                    if (request.ActiveEnergy.HasValue && active != null)
                        active.Add(Mathf.Clamp(request.ActiveEnergy.Value, 0, active.Maximum) - active.Current);

                    if (request.FollowDeviceClock || request.LoverClock.HasValue)
                    {
                        var device = LoverDeviceNow;
                        var target = request.FollowDeviceClock ? device : request.LoverClock.Value;
                        if (target.Date < new DateTime(2000, 1, 2) || target.Year > 2189)
                            return "日期超出有效范围 (2000–2189)";
                        try
                        {
                            new LovePlusLoverClockSynchronizationState(state).SetOffset(target - device);
                            var elapsed = session.ObserveTravelClock(target);
                            applicationClock.ObserveDailyUpdate(elapsed);
                        }
                        catch (Exception error)
                        {
                            Debug.LogWarning("LOVEPLUS_TRAVEL_DEBUG_CLOCK: " + error);
                            return "调整时间失败：" + error.Message;
                        }
                    }

                    if (!PublishTravelBoundary("travel-debug-modal-edit", persistSlot: dateTravelDebugOriginal == null))
                        return "保存旅行调试修改失败";
                    friendProgressPanel?.Hide();
                    OpenTravelHome(LoverLocalNow);
                    return null;
                }
                else if (IsSkipHome)
                {
                    var progression = skipSession.Progression;
                    var state = skipSession.State;
                    var lover = progression.LoverMode;
                    var active = progression.PlayerActive;
                    var ability = new LovePlusPlayerAbilityState(state);
                    for (var axis = 0; axis < 4; axis++)
                        ability.SetAndGet(axis, Mathf.Clamp(request.Abilities[axis], 0, 255));
                    lover.SetDebugCharacterType(Mathf.Clamp(request.CharacterType, 0, 3));
                    if (lover.Friendship.HasValue)
                    {
                        var desired = Mathf.Clamp(request.Affection, 0, 0x183b2);
                        lover.AddFriendshipDelta(desired - lover.Friendship.Value);
                        active?.BindRelationship((uint)desired);
                    }
                    if (lover.Feeling.HasValue)
                        lover.ApplyDateFeelingDelta(Mathf.Clamp(request.Feeling, 0, 255) - lover.Feeling.Value);
                    if (request.Money.HasValue && lover.Wallet != null)
                        lover.Wallet.Add(Mathf.Clamp(request.Money.Value, 0, 100000000) - lover.Wallet.balance);
                    if (request.ActiveEnergy.HasValue && active != null)
                        active.Add(Mathf.Clamp(request.ActiveEnergy.Value, 0, active.Maximum) - active.Current);
                    if (request.LoverClock.HasValue || request.SkipWeekday.HasValue || request.SkipSlot.HasValue)
                    {
                        var nextClock = request.LoverClock ?? skipSession.EntryClock;
                        var nextWeekday = request.SkipWeekday ?? (int)nextClock.DayOfWeek;
                        skipSession.SetDebugClock(nextClock, nextWeekday, request.SkipSlot);
                    }
                    friendProgressPanel?.Hide();
                    RenderSkipDay("skip-debug-modal-edit");
                    return null;
                }
                else
                {
                    var progression = persistentSession.Progression;
                    var state = persistentSession.ScenarioState;
                    var lover = progression.LoverMode;
                    var active = progression.PlayerActive;
                    var ability = new LovePlusPlayerAbilityState(state);
                    for (var axis = 0; axis < 4; axis++)
                        ability.SetAndGet(axis, Mathf.Clamp(request.Abilities[axis], 0, 255));
                    lover.SetDebugCharacterType(Mathf.Clamp(request.CharacterType, 0, 3));
                    if (lover.Friendship.HasValue)
                    {
                        var desired = Mathf.Clamp(request.Affection, 0, 0x183b2);
                        lover.AddFriendshipDelta(desired - lover.Friendship.Value);
                        active?.BindRelationship((uint)desired);
                    }
                    if (lover.Feeling.HasValue)
                        lover.ApplyDateFeelingDelta(Mathf.Clamp(request.Feeling, 0, 255) - lover.Feeling.Value);
                    if (request.Money.HasValue && lover.Wallet != null)
                        lover.Wallet.Add(Mathf.Clamp(request.Money.Value, 0, 100000000) - lover.Wallet.balance);
                    if (request.ActiveEnergy.HasValue && active != null)
                        active.Add(Mathf.Clamp(request.ActiveEnergy.Value, 0, active.Maximum) - active.Current);

                    if (request.FollowDeviceClock || request.LoverClock.HasValue)
                    {
                        var device = LoverDeviceNow;
                        var target = request.FollowDeviceClock ? device : request.LoverClock.Value;
                        if (target.Date < new DateTime(2000, 1, 2) || target.Year > 2189)
                            return "日期超出有效范围 (2000–2189)";
                        try
                        {
                            EnsureLoverHomeFashion();
                            storyModeSession.ObserveLoverClock(target, CreateLoverActionPicker(target),
                                loverHomeFashion, applicationClock, target - device);
                        }
                        catch (Exception error)
                        {
                            Debug.LogWarning("LOVEPLUS_LOVER_DEBUG_CLOCK: " + error);
                            return "调整时间失败：" + error.Message;
                        }
                    }

                    TrySavePersistentSession("lover-debug-modal-edit");
                    friendProgressPanel?.Hide();
                    ShowLoverHome();
                    return null;
                }
            }
        }

        private LovePlusLoverDebugData CaptureLoverDebugData()
        {
            var isSkip = IsSkipHome;
            var isTravel = !isSkip && loverTravelSession != null && !loverTravelSession.IsReplay && !loverTravelSession.IsDisposed;
            var progression = isSkip ? skipSession.Progression : isTravel ? loverTravelSession.Progression : persistentSession.Progression;
            var state = isSkip ? skipSession.State : isTravel ? loverTravelSession.State : persistentSession.ScenarioState;
            var lover = progression.LoverMode;
            var active = progression.PlayerActive;
            var abilities = new LovePlusPlayerAbilityState(state);
            var girlNames = new[] { "高岭爱花", "小早川凛子", "姊崎宁宁" };
            var girlId = Mathf.Clamp(lover.GirlId, 0, 2);
            var deviceClock = LoverDeviceNow;
            var gameClock = isSkip
                ? skipSession.ActionClock
                : (CurrentLoverScriptTime ?? LoverLocalNow);
            var clockOffset = isSkip
                ? TimeSpan.Zero
                : LovePlusLoverClockSynchronizationState.ReadOffset(state);
            var started = lover.RelationshipStartedDate;
            var days = started.HasValue ? Math.Max(1, (int)(gameClock.Date - started.Value.Date).TotalDays + 1) : 0;
            var friendship = lover.Friendship ?? 0;
            var feeling = lover.Feeling ?? 128;
            var charType = lover.CharacterType ?? 0;

            var appts = new List<LovePlusLoverDebugAppointment>();
            var apptOwner = isSkip ? skipSession.Appointments : lover.Appointments;
            if (isSkip && apptOwner != null)
            {
                var draft = apptOwner.Draft;
                if (draft.TryReadNativeStatus(out var status) && status >= 1 && status <= 3)
                    appts.Add(new LovePlusLoverDebugAppointment
                    {
                        Index = 0,
                        Status = status,
                        Date = draft.Date ?? gameClock,
                        Spot = draft.Spot
                    });
            }
            for (var i = 0; !isSkip && apptOwner != null && i < 4; i++)
            {
                var rec = apptOwner.Record(i);
                if (rec.TryReadNativeStatus(out var status) && status >= 1 && status <= 3)
                    appts.Add(new LovePlusLoverDebugAppointment
                    {
                        Index = i,
                        Status = status,
                        Date = rec.Date ?? gameClock,
                        Spot = rec.Spot
                    });
            }

            var rtInfo = CaptureFriendProgressRuntimeInfo(isLover: true);
            var lightsOff = !isSkip && new LovePlusLoverClockRecoveryState(state).RoomLightsOff(gameClock);

            var anomalies = new List<LovePlusFriendProgressAnomaly>();
            if (!string.IsNullOrEmpty(rtInfo.VmError) ||
                string.Equals(rtInfo.VmStatus, "Faulted", StringComparison.OrdinalIgnoreCase))
            {
                anomalies.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Error,
                    Title = "剧情虚拟机报错",
                    Detail = $"{rtInfo.FormatScriptHeadline()} · {rtInfo.VmError ?? rtInfo.VmStatus}"
                });
            }
            if (!isSkip && Math.Abs(clockOffset.TotalMinutes) >= 1)
            {
                anomalies.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Warning,
                    Title = "当前使用自定义调试时间偏移",
                    Detail = $"游戏时间 {gameClock:yyyy-MM-dd HH:mm}（相对手机 {(clockOffset >= TimeSpan.Zero ? "+" : "-")}{Math.Abs((int)clockOffset.TotalDays)}天 {Math.Abs(clockOffset.Hours):00}:{Math.Abs(clockOffset.Minutes):00}）"
                });
            }
            if (active != null && active.Effective <= 2)
            {
                anomalies.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Info,
                    Title = $"行动力偏低（{active.Effective}/{active.Maximum}）",
                    Detail = "可在「调试修改」中补满行动力"
                });
            }
            if (appts.Count > 0)
            {
                anomalies.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Info,
                    Title = $"当前有 {appts.Count} 条约会约定",
                    Detail = string.Join("；", appts.Select(a => $"约定{a.Index + 1} {a.Date:MM-dd HH:mm} 地点{a.Spot}"))
                });
            }
            if (rtInfo.IsPlayingScenario)
            {
                anomalies.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Info,
                    Title = $"剧情播放中：{rtInfo.CurrentScript ?? "未知脚本"}",
                    Detail = "悬停于剧情VM时系统禁止中途写盘；可使用顶部「快进」跳至选择框"
                });
            }

            return new LovePlusLoverDebugData
            {
                IsSkipMode = isSkip,
                GirlId = girlId,
                GirlName = girlNames[girlId],
                CharacterType = charType,
                Friendship = friendship,
                FriendshipRank = LovePlusFriendModeNativeRules.RelationshipRank(friendship),
                Feeling = feeling,
                FeelingLevel = LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(charType, feeling),
                HasWallet = lover.Wallet != null,
                WalletBalance = lover.Wallet?.balance ?? 0,
                ActiveCurrent = active?.Current ?? 0,
                ActiveEffective = active?.Effective ?? 0,
                ActiveMaximum = active?.Maximum ?? 0,
                Abilities = new[] { abilities.Get(0), abilities.Get(1), abilities.Get(2), abilities.Get(3) },
                GameClock = gameClock,
                DeviceClock = deviceClock,
                ClockOffset = clockOffset,
                RelationshipStartedDate = started,
                RelationshipDays = days,
                SkipDayOrdinal = isSkip ? skipSession.Plan.Ordinal : 0u,
                SkipWeekday = isSkip ? skipSession.Plan.Weekday : (int)gameClock.DayOfWeek,
                SkipSlot = isSkip ? skipSession.Plan.CurrentSlot : 0,
                RoomLightOff = lightsOff,
                Appointments = appts.ToArray(),
                RuntimeInfo = rtInfo,
                Anomalies = anomalies.ToArray()
            };
        }

        private LovePlusFriendProgressRuntimeInfo CaptureFriendProgressRuntimeInfo(bool isLover)
        {
            var runtime = scenarioDriver?.Runtime;
            var isPlaying = IsScenarioRuntimeActive();
            var canFf = CanFastForwardCurrentScenario(out var ffReason);
            var canEdit = isLover ? CanEditAnyLoverHomeDebugData : CanEditFriendRoomDebugData;
            var editDisabledReason = canEdit
                ? null
                : isPlaying
                    ? "当前正在播放剧情，仅可在房间/旅行待机页修改参数"
                    : "仅在房间或旅行待机页可修改参数";

            var screen = isLover && CanEditTravelHomeDebugData
                ? "旅行待机 (REAL)"
                : isLover && loverHomeRoot?.activeInHierarchy == true
                    ? (IsSkipHome ? "恋人房间 (SKIP)" : "恋人房间 (REAL)")
                    : FriendModeDebugObservationSource();

            var info = new LovePlusFriendProgressRuntimeInfo
            {
                ScreenLabel = screen,
                IsPlayingScenario = isPlaying,
                CanFastForward = canFf,
                FastForwardBlockReason = ffReason,
                CanEditInRoom = canEdit,
                EditDisabledReason = editDisabledReason,
                ActiveEventId = persistentSession?.Progression?.ActiveEventId,
                SaveSlot = persistentSession?.SlotName,
                SaveRevision = persistentSession?.Revision ?? 0,
                AppVersion = Application.version,
                DeviceLabel = $"{SystemInfo.deviceModel} ({Application.platform})",
                ObservedChanges = friendModeDebugTracker.SnapshotHistory(),
                ResolveTokenRoute = ResolveFriendDebugTokenRoute
            };

            if (isPlaying)
            {
                var vmSnapshot = runtime.CaptureDebugSnapshot();
                var chain = runtime.CaptureCallChain();
                var chainLabels = new string[chain.Count];
                for (var i = 0; i < chain.Count; i++)
                {
                    var label = ResolveFriendDebugObjectLabel(chain[i].Object, i == 0);
                    chainLabels[i] = chain[i].EntrySelector > 0
                        ? $"{label} (e{chain[i].EntrySelector})"
                        : label;
                }

                info.CallChain = chainLabels;
                info.CurrentScript = chain.Count > 0
                    ? ResolveFriendDebugObjectLabel(chain[chain.Count - 1].Object, chain.Count == 1)
                    : ResolveFriendDebugObjectLabel(runtime.CurrentScenarioObject, true);
                info.CurrentEntrySelector = runtime.CurrentEntrySelector >= 0
                    ? runtime.CurrentEntrySelector
                    : activeScenarioEntrySelector;
                info.CurrentBlock = runtime.CurrentBlockLabel;
                info.CurrentSourceOffset = vmSnapshot?.location?.sourceOffset ?? runtime.CurrentBlockOffset;
                info.VmStatus = runtime.Status.ToString();
                info.ExecutedSteps = runtime.ExecutedSteps;
                info.VmError = runtime.Error?.Message ?? vmSnapshot?.error;

                var pending = runtime.PendingTicket;
                if (pending != null)
                {
                    info.PendingTicketKind = pending.Kind.ToString();
                    info.PendingTicketPayload = pending.Payload;
                    info.PendingTicketLabel = pending.Label;
                }

                var activeObj = runtime.CurrentScenarioObject;
                if (activeObj?.route != null)
                {
                    var selector = (uint)Math.Max(0, info.CurrentEntrySelector) & 0xffffu;
                    info.CurrentRouteToken = $"0x{(activeObj.route.Key | selector):x16}";
                }
                else
                {
                    info.CurrentRouteToken = debugScenarioTokenStack.Count > 0
                        ? debugScenarioTokenStack.Peek()
                        : debugScenarioRootToken;
                }
            }

            return info;
        }

        private string ResolveFriendDebugObjectLabel(ScenarioObjectIr scenarioObject, bool isRoot)
        {
            if (scenarioObject == null) return "unknown";
            string script = null;
            var route = scenarioObject.route;
            if (route != null)
            {
                if (scriptBankCatalog != null &&
                    scriptBankCatalog.TryFindRouteOwner(route.dispatch_route_high, route.dispatch_route_low, out var entry) &&
                    !string.IsNullOrWhiteSpace(entry?.script))
                {
                    script = entry.script;
                }
                if (script == null)
                {
                    var progressRoute = LovePlusFriendProgressRoutes.All
                        .FirstOrDefault(r => (r.Token & ~0xffffUL) == route.Key);
                    if (progressRoute != null) script = progressRoute.Script;
                }
                if (script == null && storyModeRoutes != null)
                {
                    var storyRoute = storyModeRoutes.Routes
                        .FirstOrDefault(r => (r.Token & ~0xffffUL) == route.Key);
                    if (storyRoute != null) script = StripFriendDebugScriptPrefix(storyRoute.SceneId);
                }
            }

            if (script == null && isRoot)
            {
                script = StripFriendDebugScriptPrefix(debugScenarioScriptOwner)
                    ?? StripFriendDebugScriptPrefix(selectedScene?.SceneId);
                if (string.IsNullOrWhiteSpace(script) && !string.IsNullOrWhiteSpace(selectedScene?.ScenarioIrFile))
                    script = Path.GetFileNameWithoutExtension(selectedScene.ScenarioIrFile);
                if (string.IsNullOrWhiteSpace(script))
                    script = selectedScene?.Key;
            }

            return string.IsNullOrWhiteSpace(script)
                ? $"object{scenarioObject.index}"
                : $"{script}/object{scenarioObject.index}";
        }

        private string ResolveFriendDebugTokenRoute(ulong token)
        {
            if (token == 0) return null;
            var entrySelector = (int)(token & 0xffffUL);
            if (storyModeRoutes != null && storyModeRoutes.TryResolve(token, out var storyRoute))
            {
                var script = StripFriendDebugScriptPrefix(storyRoute.SceneId);
                return entrySelector == 0
                    ? $"{script}/object{storyRoute.ObjectIndex}"
                    : $"{script}/object{storyRoute.ObjectIndex} (e{entrySelector})";
            }
            var known = LovePlusFriendProgressRoutes.All
                .FirstOrDefault(r => r.Token == token)
                ?? LovePlusFriendProgressRoutes.All
                    .FirstOrDefault(r => (r.Token & ~0xffffUL) == (token & ~0xffffUL));
            if (known != null)
            {
                return entrySelector == 0
                    ? known.ShortLabel
                    : $"{known.ShortLabel} (e{entrySelector})";
            }
            if (scriptBankCatalog != null &&
                scriptBankCatalog.TryFindTokenOwner(token, out var catalogEntry) &&
                !string.IsNullOrWhiteSpace(catalogEntry?.script))
            {
                return $"{catalogEntry.script} (0x{token:x16})";
            }
            return null;
        }

        private static string StripFriendDebugScriptPrefix(string sceneId)
        {
            if (string.IsNullOrWhiteSpace(sceneId)) return null;
            const string prefix = "lp2:script:";
            return sceneId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? sceneId.Substring(prefix.Length)
                : sceneId;
        }

        private void ResumeAfterFriendProgress()
        {
            debugClockDialog?.Hide();
            if (friendProgressPausedDriver == scenarioDriver && scenarioDriver != null &&
                scenarioDriver.Runtime == friendProgressPausedRuntime)
                scenarioDriver.SetPaused(friendProgressDriverWasPaused);
            dialoguePresenter?.SetScenarioPaused(friendProgressDialogueWasPaused);
            friendProgressPausedDriver = null;
            friendProgressPausedRuntime = null;
        }
    }
}
