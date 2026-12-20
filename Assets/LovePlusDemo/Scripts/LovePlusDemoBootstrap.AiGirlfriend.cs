using System;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.AI;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusAiPanel aiPanel;
        private LovePlusAiSettings aiSettings;
        private LovePlusAiServices aiServices;
        private LovePlusAiConversation aiConversation;
        private LovePlusAiAudioPlayer aiAudio;
        private LovePlusLoadedSave aiSnapshot;
        private IDisposable aiAppearanceMode, aiFraming;
        private LovePlusScreenTransition aiTransition;
        private CancellationTokenSource aiTurn;
        private int aiGirl, aiGeneration;
        private bool aiReady, aiOldLipEnabled;
        private LovePlusVoiceLipSync aiOriginalLip;
        private string AiReadyStatus => aiSettings.mode == "offline" ? "离线演示 · 固定回复" :
            aiSettings.HasSpeech(aiGirl) ? "AI 对话 · 文字与语音" : "AI 对话 · 仅文字";

        private void StartAiGirlfriend()
        {
            if (aiPanel != null) return;
            ClearScreensForTitle(); titlePresentation.Hide();
            activePlayMode = DemoPlayMode.AiGirlfriend;
            aiSnapshot = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(persistentSession.Progression,
                persistentSession.ScenarioState, persistentSession.Revision, storyMode: persistentSession.StoryMode,
                guide: persistentSession.Guide));
            activeScenarioState = aiSnapshot.ScenarioState;
            activeOpeningProfile = aiSnapshot.Progression.OpeningProfile;
            aiGirl = aiSnapshot.Progression.LoverMode.IsActive ? aiSnapshot.Progression.LoverMode.GirlId : 0;
            aiPanel = new LovePlusAiPanel((RectTransform)safeAreaRoot, canvas.transform, uiFont,
                SendAiInput, CancelAiTurn, ExitAiGirlfriend, ShowAiConfiguration);
            aiPanel.SetReady(false);
            aiOriginalLip = GetComponent<LovePlusVoiceLipSync>();
            aiOldLipEnabled = aiOriginalLip != null && aiOriginalLip.enabled;
            if (aiOriginalLip != null) aiOriginalLip.enabled = false;
            var audioRoot = new GameObject("AI Speech Playback"); audioRoot.transform.SetParent(transform, false);
            aiAudio = audioRoot.AddComponent<LovePlusAiAudioPlayer>();
            aiAudio.Initialize(dialogueAudioSource, value => {
                if (scenarioFashionSession?.IsActive == true) scenarioFashionSession.SetMouthOpenType(value);
            });
            RefreshScenarioChromeVisibility();
            try {
                aiSettings = LovePlusAiSettings.Load();
                aiDiagnostics = new LovePlusAiDiagnostics(aiSettings.chat.api_key, aiSettings.speech.api_key, aiSettings.speech.secret_id, aiSettings.speech.secret_key, aiSettings.speech.session_token);
                aiServices = new LovePlusAiServices(aiSettings, aiDiagnostics);
            }
            catch (Exception) { aiPanel.SetStatus("本地配置有误，请修正后重新进入"); return; }
            _ = PrepareAiGirlAsync(++aiGeneration);
        }

        private bool IsCurrentAi(int generation) => this != null && aiPanel != null && generation == aiGeneration;
        private async Task PrepareAiGirlAsync(int generation)
        {
            aiReady = false; aiFace = null; aiExpression = "neutral"; aiMotion = "idle";
            aiMotionDuration = 0; aiMotionExpires = aiFaceExpires = 0;
            cameraPresentation.SetAiActionFraming(false);
            aiOriginalOutfit = null; aiOriginalAppearance = null;
            aiPanel.CloseModal(); aiPanel.SetReady(false); aiPanel.SetStatus("正在准备房间与人物……");
            aiConversation?.Dispose(); aiConversation = null;
            aiAppearanceMode?.Dispose(); aiAppearanceMode = null;
            aiFraming?.Dispose(); aiFraming = null;
            aiTransition = LovePlusScreenTransition.ForCanvas(canvas);
            aiTransition.Cover(.25f);
            try
            {
                while (IsCurrentAi(generation) && !aiTransition.IsCovered) await Task.Yield();
                if (!IsCurrentAi(generation)) return;
                characterRoot.SetActive(false); scenarioFashionSession.Deactivate();
                fashionPresentation.ResetCharacter((uint)aiGirl);
                ConfigureOpeningCharacter(aiGirl);
                aiAppearanceMode = fashionPresentation.BeginActivityAppearanceMode((uint)aiGirl, 2);
                ConfigureScenarioBackgroundOwner(activeOpeningProfile, false, LoverLocalNow);
                var roomStyle = activeOpeningProfile.RoomStyle;
                // A player who has not started a save has no room owner yet.
                // Only this standalone view uses the first built-in room in that case.
                backgroundPresentation.ConfigureRoomStyle(roomStyle >= 0 && roomStyle < 3 ? roomStyle : 0);
                // 489 is the existing player-room selector. The original L+ initializer's
                // 0x2b61 is a cleared scene until its activity script supplies a background.
                backgroundPresentation.SetBackground(489, 0);
                backgroundPresentation.SetBackgroundVisible(true); fullBleedBackdrop.SetActive(false);
                var selectedLover = aiSnapshot.Progression.LoverMode;
                fashionPresentation.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment {
                    CurrentState = () => aiSnapshot.ScenarioState,
                    CurrentDate = () => aiSnapshot.Progression.Calendar.OriginalDate,
                    CurrentHour = () => LoverLocalNow.Hour,
                    NextRandom = aiSnapshot.ScenarioState.NextRandom,
                    CurrentCharacterType = girl => selectedLover.IsActive && selectedLover.GirlId == girl
                        ? selectedLover.CharacterType.Value : aiSnapshot.Progression.Relationship(girl).CharacterType,
                    CurrentRuntimeKind = girl => selectedLover.IsActive && selectedLover.GirlId == girl
                        ? LovePlusGirlFeelingRules.Level(selectedLover.CharacterType.Value, selectedLover.Feeling.Value)
                        : LovePlusGirlFeelingRules.Level(aiSnapshot.Progression.Relationship(girl).CharacterType,
                            aiSnapshot.Progression.Relationship(girl).Feeling),
                    CurrentBackground = () => 489,
                    CurrentResolvedBackground = () => backgroundPresentation.Current == null ? -1 :
                        checked((int)backgroundPresentation.Current.Resource.background_id),
                    CurrentLoverGirl = () => selectedLover.IsActive ? selectedLover.GirlId : -1,
                    CurrentLoverAppearance = girl => selectedLover.IsActive && selectedLover.GirlId == girl ? selectedLover.Appearance : null,
                    CurrentScriptUmbrellaMode = () => 0u
                });
                // All outfit preparation consumes only the detached snapshot's relationship and RNG.
                fashionPresentation.PrepareActivityCasualOutfit((uint)aiGirl, LoverLocalNow,
                    aiSnapshot.Progression, aiSnapshot.ScenarioState);
                LovePlusCommittedFashionState committed = null;
                LovePlusFashionAppearanceState appearance = null;
                void Cloth(LovePlusCommittedFashionState state) => committed = state;
                void Appearance(LovePlusFashionAppearanceState state) => appearance = state;
                fashionPresentation.FashionCommitted += Cloth; fashionPresentation.AppearanceChanged += Appearance;
                try { fashionPresentation.Commit((uint)aiGirl); }
                finally { fashionPresentation.FashionCommitted -= Cloth; fashionPresentation.AppearanceChanged -= Appearance; }
                if (committed == null) throw new InvalidOperationException("人物服装尚未就绪。");
                aiOriginalOutfit = committed; aiOriginalAppearance = appearance;
                scenarioSessionActive = true; characterRoot.SetActive(true);
                aiFraming = cameraPresentation.AcquireFullActivityFraming(
                    LovePlusCameraPresentationController.FullActivityFramingSource.LplusActivity);
                await scenarioFashionSession.ActivateAsync(aiGirl);
                if (!IsCurrentAi(generation)) return;
                await scenarioFashionSession.ApplyFashionStateAsync(committed);
                if (!IsCurrentAi(generation)) return;
                if (appearance != null) await scenarioFashionSession.ApplyAppearanceStateAsync(appearance);
                if (!IsCurrentAi(generation)) return;
                scenarioFashionSession.SetAutomaticMotionReturn(false);
                scenarioFashionSession.PlayMotion(0x27a, false, new[] { 0u, 0u, 0x27au });
                scenarioFashionSession.SetEyesTowardCamera(true, 0);
                scenarioFashionSession.SetVisible(true);
                cameraPresentation.SetCamera((uint)LovePlusLplusPresentation.Camera(aiGirl, 0, 2));
                var deadline = Time.realtimeSinceStartupAsDouble + 30;
                while (IsCurrentAi(generation) && (!scenarioFashionSession.HasVisiblePublishedAppearance || scenarioFashionSession.IsMotionStartPending ||
                    backgroundPresentation.IsLoading || !backgroundPresentation.HasPublishedBackground))
                {
                    if (Time.realtimeSinceStartupAsDouble > deadline) throw new InvalidOperationException("人物加载超时。");
                    await Task.Yield();
                }
                if (!IsCurrentAi(generation)) return;
                var lover = aiSnapshot.Progression.LoverMode;
                var sameLover = lover.IsActive && lover.GirlId == aiGirl;
                int? personality = sameLover ? lover.CharacterType : aiSnapshot.Progression.Relationship((uint)aiGirl).CharacterType;
                if (aiPerformance == null)
                {
                    var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusAiPerformanceCatalog");
                    if (asset == null) throw new InvalidOperationException("找不到 AI 表现目录。");
                    aiPerformance = LovePlusAiPerformanceCatalog.Load(asset.text);
                }
                var context = new LovePlusAiContext(aiGirl, personality, sameLover ? "当前存档的恋人" : "独立 AI 女友演示，不代表原存档关系变化",
                    aiSnapshot.StoryMode.Profile?.GivenName, aiPerformance);
                aiConversation = new LovePlusAiConversation(context, aiSettings.mode == "offline"
                    ? (ILovePlusAiChat)new LovePlusAiOfflineChat() : aiServices);
                aiPanel.ResetConversation(aiSettings.mode == "offline" ? "离线演示已准备好。输入文字可以检查界面和表情；配置服务后启用 AI 回复。" : "想聊些什么？");
                aiReady = true; aiPanel.SetReady(true); aiPanel.SetStatus(AiReadyStatus);
                SetAiExpression("neutral", "房间准备");
                aiDiagnostics?.Add("房间就绪", new { girl = aiGirl, mode = aiSettings.mode });
                Debug.Log("LOVEPLUS_AI_ROOM_READY: girl=" + aiGirl + ", offline=" + (aiSettings.mode == "offline"));
            }
            catch (Exception error)
            {
                if (IsCurrentAi(generation))
                {
                    aiPanel.SetStatus("房间准备失败，可切换女友重试或返回");
                    Debug.LogWarning("LOVEPLUS_AI_ROOM_FAILED: " + error.GetType().Name + ": " + error.Message);
                }
                // This path only prepares game resources; service exceptions are handled separately without logging.
            }
            finally { if (IsCurrentAi(generation)) aiTransition.Finish(.25f); }
        }

        private void NextAiGirl()
        {
            if (aiPanel == null || aiSettings == null || (!aiReady && aiConversation == null && aiTransition?.IsRunning == true)) return;
            CancelAiTurn(); aiGirl = (aiGirl + 1) % 3;
            _ = PrepareAiGirlAsync(++aiGeneration);
        }
        private async void SendAiInput()
        {
            if (!aiReady || aiConversation == null || aiPanel.Busy) return;
            var input = aiPanel.Input.text.Trim(); if (input.Length == 0) return;
            var panel = aiPanel; var generation = aiGeneration;
            var turn = aiTurn = new CancellationTokenSource();
            var replyPublished = false;
            panel.SetBusy(true); panel.Append("你", input); panel.Input.text = string.Empty;
            panel.SetStatus("正在想怎么回答……");
            try
            {
                var reply = await aiConversation.SendAsync(input, LoverLocalNow);
                if (!IsCurrentAi(generation) || !ReferenceEquals(aiTurn, turn)) return;
                var motionAvailable = PlayAiMotion(reply.motion);
                if (!motionAvailable) PlayAiMotion("idle");
                var faceHold = Mathf.Clamp(1.5f + reply.text.Length * .045f, 2f, 4f);
                var faceAvailable = SetAiExpression(reply.expression, reply.ExplicitExpression ? "明确表情请求" : "模型选择", faceHold);
                if (!faceAvailable) SetAiExpression("neutral", "资源回退");
                var renderedExpression = aiExpression;
                aiDiagnostics?.Add("回复执行", new { model_expression = reply.ModelExpression, expression = reply.expression,
                    model_motion = reply.ModelMotion, motion = reply.motion, applied_expression = renderedExpression,
                    applied_motion = aiMotion, explicit_expression = reply.ExplicitExpression, explicit_motion = reply.ExplicitMotion });
                if (!motionAvailable && reply.ExplicitMotion || !faceAvailable && reply.ExplicitExpression)
                    panel.Append("系统", "（当前外观缺少请求的表现资源）");
                panel.Append(LovePlusAiContext.Names[aiGirl], "（" + AiExpressionName(aiExpression) + " · " + AiMotionName(aiMotion) + "）" + reply.text);
                replyPublished = true;
                if (aiSettings.mode != "offline" && aiSettings.HasSpeech(aiGirl))
                {
                    panel.SetStatus("正在准备语音……");
                    var pcm = await aiServices.SynthesizeAsync(aiGirl, reply.text_ja, turn.Token);
                    if (!IsCurrentAi(generation) || !ReferenceEquals(aiTurn, turn)) return;
                    if (aiFace.GetValueOrDefault() != 0)
                        aiFaceExpires = double.PositiveInfinity;
                    aiAudio.Play(pcm); panel.SetStatus("正在说话……");
                    aiDiagnostics?.Add("语音播放开始", new { girl = aiGirl, samples = pcm.Samples.Length, sample_rate = pcm.SampleRate, channels = pcm.Channels });
                    while (IsCurrentAi(generation) && aiAudio.IsPlaying)
                    { turn.Token.ThrowIfCancellationRequested(); await Task.Yield(); }
                    if (IsCurrentAi(generation)) { aiAudio.Stop(); aiDiagnostics?.Add("语音播放结束", new { girl = aiGirl }); }
                }
                if (IsCurrentAi(generation)) panel.SetStatus(AiReadyStatus);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (IsCurrentAi(generation) && ReferenceEquals(aiTurn, turn))
                {
                    panel.SetStatus(error is LovePlusAiServiceException ? error.Message : "回复未完成，可重新发送；已有文字已保留");
                    // Keep the input available for explicit retry, without replaying any game operation.
                    if (!replyPublished && string.IsNullOrEmpty(panel.Input.text)) panel.Input.text = input;
                }
            }
            finally
            {
                if (IsCurrentAi(generation) && ReferenceEquals(aiTurn, turn))
                {
                    if (double.IsPositiveInfinity(aiFaceExpires))
                        aiFaceExpires = Time.realtimeSinceStartupAsDouble + .65;
                    aiTurn = null; panel.SetBusy(false);
                }
                turn.Dispose();
            }
        }
        private void CancelAiTurn()
        {
            var retired = aiTurn; aiTurn = null; retired?.Cancel(); aiConversation?.Cancel(); aiAudio?.Stop();
            aiPanel?.SetBusy(false);
            if (aiReady)
            {
                if (aiMotionDuration > 0) PlayAiMotion("idle");
                if (aiFace.GetValueOrDefault() != 0) SetAiExpression("neutral", "停止回复");
                aiPanel?.SetStatus("已停止 · 可以继续输入");
            }
        }
        private void TickAiGirlfriend()
        {
            RefreshAppearanceLoadingHold();
            if (scenarioFashionSession?.IsActive == true) scenarioFashionSession.Tick(Mathf.Min(Time.unscaledDeltaTime, 1f / 15f));
            TickAiAction();
            TickAiFace();
            UpdateScenarioViewportLayout(); UpdateActorShadow();
            aiPanel.Tick(LoverLocalNow, aiGirl);
            if (LovePlusNavigationInput.BackPressed) { if (aiPanel.HasModal) aiPanel.CloseModal(); else ExitAiGirlfriend(); }
        }
        private void ExitAiGirlfriend() { StopOriginalScenario(); ShowTitleMenu(); }
        private void StopAiGirlfriend()
        {
            if (aiPanel == null) return;
            ++aiGeneration; aiReady = false; CancelAiTurn();
            aiConversation?.Dispose(); aiConversation = null;
            aiAudio?.Stop(); if (aiAudio != null) Destroy(aiAudio.gameObject); aiAudio = null;
            aiAppearanceMode?.Dispose(); aiAppearanceMode = null;
            cameraPresentation.SetAiActionFraming(false);
            aiFraming?.Dispose(); aiFraming = null;
            aiTransition?.Cancel(); aiTransition = null;
            aiPanel.Dispose(); aiPanel = null;
            if (aiOriginalLip != null) aiOriginalLip.enabled = aiOldLipEnabled;
            aiOriginalLip = null; aiSettings = null; aiServices = null; aiSnapshot = null;
            aiDiagnostics = null; aiFace = null; aiOriginalOutfit = null; aiOriginalAppearance = null;
            activeScenarioState = null; activeOpeningProfile = persistentSession.Progression.OpeningProfile;
            ConfigureStoryFashionContext();
            RefreshScenarioChromeVisibility();
        }
    }
}
