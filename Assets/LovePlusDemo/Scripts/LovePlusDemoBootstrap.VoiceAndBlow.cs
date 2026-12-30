using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private const string ScriptVoiceRecognitionTicket = "script-rec-voice:wait";

        private LovePlusMicrophoneService microphoneService;
        private LovePlusMicrophoneService.Lease lplusVoiceLease;
        private int lplusVoiceRevision = -1;
        private bool lplusVoiceAnswerPhase;
        private IReadOnlyList<LovePlusSpeechCandidate> lplusVoiceCandidates;
        private LovePlusScriptRecognitionVoiceSession activeScriptRecVoice;
        private Coroutine activeScriptRecVoiceCoroutine;
        private LovePlusMicrophoneService.Lease activeScriptRecVoiceLease;
        private Coroutine storyRecoveryVoiceCoroutine;
        private LovePlusMicrophoneService.Lease storyRecoveryVoiceLease;
        private LovePlusVoiceRecognitionIndicator voiceRecognitionIndicator;
        internal readonly LovePlusKonamiCommandSession activeKonamiCommand = new LovePlusKonamiCommandSession();
        private int konamiTouchId = -1;
        private Vector2 konamiTouchStart;
        private bool konamiTouchSwipeConsumed;

        internal bool ForceScriptVoiceRecognitionInTests { get; set; }

        internal LovePlusMicrophoneService EnsureMicrophoneService()
        {
            if (microphoneService != null)
                return microphoneService;

            microphoneService = new LovePlusMicrophoneService
            {
                IsPlaybackVoiceBusy = () =>
                    (scenarioPresentation != null && scenarioPresentation.IsVoiceSequencePlaying) ||
                    (dialogueAudioSource != null && dialogueAudioSource.isPlaying) ||
                    (UnityScenarioVoicePlayback.Find(dialogueAudioSource)?.IsBusy == true),
            };
            if (Application.isBatchMode)
                microphoneService.DisableHardwareMicrophoneForTests = true;
            SyncMicrophoneSettings();
            return microphoneService;
        }

        private void SyncMicrophoneSettings()
        {
            if (microphoneService == null || gameSettings == null)
                return;
            microphoneService.Sensitivity = gameSettings.MicrophoneSensitivity;
            microphoneService.EnableBlowSetting = gameSettings.EnableMicrophoneBlow;
            microphoneService.EnableVoiceSetting = gameSettings.EnableVoiceRecognition;
            if (gameSettings.EnableVoiceRecognition)
                microphoneService.Asr.RequestAsyncLoad();
            microphoneService.RefreshHardwareState();
        }

        private void TickMicrophoneAndVoiceSubsystem()
        {
            TickKonamiCommandInput();
            microphoneService?.Tick();
            UpdateVoiceRecognitionIndicator();
        }

        private void DisposeMicrophoneAndVoiceSubsystem()
        {
            StopActiveScriptVoiceWait();
            StopStoryRecoveryVoiceListener();
            ReleaseLplusVoiceLease();
            if (voiceRecognitionIndicator != null)
            {
                if (Application.isPlaying)
                    Destroy(voiceRecognitionIndicator.gameObject);
                else
                    DestroyImmediate(voiceRecognitionIndicator.gameObject);
                voiceRecognitionIndicator = null;
            }
            microphoneService?.Dispose();
            microphoneService = null;
        }

        private static bool HasSystemMicrophoneDevice() =>
            LovePlusMicrophoneService.HasCachedSystemMicrophone();

        internal bool CanRunPureLiveVoiceRecognition()
        {
            if (gameSettings == null || !gameSettings.EnableVoiceRecognition)
                return false;
            var mic = EnsureMicrophoneService();
            mic.Asr.RequestAsyncLoad();
            if (!mic.Asr.IsReady)
                return false;
            if (mic.Asr.TestTranscriberOverride != null)
                return true;
            if (Application.isBatchMode || mic.DisableHardwareMicrophoneForTests)
                return false;
            return HasSystemMicrophoneDevice();
        }

        private void UpdateVoiceRecognitionIndicator()
        {
            var hostRect = canvas != null ? (RectTransform)canvas.transform : safeAreaRoot;
            if (hostRect == null)
                return;

            var voiceSettingOn = gameSettings != null && gameSettings.EnableVoiceRecognition;
            var blowSettingOn = gameSettings != null && gameSettings.EnableMicrophoneBlow;
            var asrReady = microphoneService != null && microphoneService.Asr.IsReady;
            var photographyVoice = voiceSettingOn &&
                                   asrReady &&
                                   loverPhotographyMicLease != null &&
                                   loverPhotographyFeedback != null &&
                                   !loverPhotographyFeedback.Suspended &&
                                   loverPhotographyRoot != null &&
                                   loverPhotographyRoot.activeInHierarchy &&
                                   (loverPhotographySpeechPanel == null || !loverPhotographySpeechPanel.activeInHierarchy);
            var scriptVoice = voiceSettingOn && (activeScriptRecVoiceLease != null || storyRecoveryVoiceLease != null);
            var lplusVoice = voiceSettingOn && lplusVoiceLease != null && activePlayMode == DemoPlayMode.LplusHome;
            var dreamVoice = voiceSettingOn &&
                             microphoneService != null &&
                             microphoneService.HasActiveLeaseWithTag("dream-speech");
            // Original TripDream (code.bin 0x5a4c4c / 0x5a2c04 / 0x5a3030) displays the exact same
            // 7-frame Com_Mike_Ico_Anm indicator via 0x457c48 during active steam-blowing windows.
            var travelDreamBlow = blowSettingOn &&
                                  microphoneService != null &&
                                  (microphoneService.HasActiveLeaseWithTag("travel-dream-blow") ||
                                   microphoneService.HasActiveLeaseWithTag("dream-blow"));

            var shouldShow = scriptVoice || lplusVoice || photographyVoice || dreamVoice || travelDreamBlow;
            if (!shouldShow)
            {
                voiceRecognitionIndicator?.SetDebugTranscript(false, null);
                voiceRecognitionIndicator?.SetState(false, 0f);
                return;
            }

            if (voiceRecognitionIndicator == null)
                voiceRecognitionIndicator = LovePlusVoiceRecognitionIndicator.Attach(hostRect);
            else if (voiceRecognitionIndicator.transform.parent != hostRect)
                voiceRecognitionIndicator.transform.SetParent(hostRect, false);

            var micActive = microphoneService != null &&
                            (microphoneService.Vad.IsInSpeech ||
                             microphoneService.ReadMeterVolume3() >= 8 ||
                             (travelDreamBlow && microphoneService.ReadBlowVolume10() >= 8));

            var showDebugTranscript = IsDebugModeEnabled &&
                                      gameSettings != null &&
                                      gameSettings.ShowDebugVoiceTranscript;
            var blowOnly = travelDreamBlow && !(scriptVoice || lplusVoice || photographyVoice || dreamVoice);
            var debugTranscriptText = showDebugTranscript && microphoneService != null
                ? microphoneService.Asr.FormatDebugHudText(
                    isListeningSpeech: microphoneService.Vad.IsInSpeech,
                    isBlowOnly: blowOnly,
                    blowVolume: microphoneService.ReadBlowVolume10())
                : null;

            // 1. L+ Mode: align center horizontally on the exact same line as LovePlusLplusHud's
            //    mail/call/alarm icons (TitleBar local y = -35f, size 24x24, symmetric right x = +100f).
            if (lplusVoice && lplusHomePanel?.TitleBar != null)
            {
                var rightHudOccupied = lplusHomeSession?.TimeTools?.TimerEnabled == true &&
                                       ((persistentSession?.Progression?.FriendMode?.Communications?.UnreadCount ?? 0) > 0 ? 1 : 0) +
                                       (IsLoverIncomingTelephoneRinging ? 1 : 0) +
                                       (lplusHomeSession?.TimeTools?.AlarmEnabled == true ? 1 : 0) >= 3;
                var rightX = rightHudOccupied ? 72f : 100f;
                var worldCenter = lplusHomePanel.TitleBar.transform.TransformPoint(new Vector3(rightX, -35f, 0f));
                voiceRecognitionIndicator.SetStateWorldCenter(worldCenter, iconSize: 24f, speechActive: micActive);
                voiceRecognitionIndicator.SetDebugTranscript(showDebugTranscript, debugTranscriptText, uiFont);
                return;
            }

            // 2. 3D Photography: sit cleanly beneath top-right 46x46 Shutter button (respecting safe-area top).
            var safeTop = ComputeSafeTopInsetInCanvas(hostRect);
            if (photographyVoice)
            {
                voiceRecognitionIndicator.SetState(true, safeTop + 50f, rightInset: 10f, speechActive: micActive, iconSize: 24f);
                voiceRecognitionIndicator.SetDebugTranscript(showDebugTranscript, debugTranscriptText, uiFont);
                return;
            }

            // 3. Travel Dream Blowing / Dream Speech: top-right corner respecting safe-area top.
            if (travelDreamBlow || dreamVoice)
            {
                voiceRecognitionIndicator.SetState(true, safeTop + 8f, rightInset: 8f, speechActive: micActive, iconSize: 24f);
                voiceRecognitionIndicator.SetDebugTranscript(showDebugTranscript, debugTranscriptText, uiFont);
                return;
            }

            // 4. Story / Scenario / StoryRecovery:
            //    Sit immediately below Original Top Bar (40px) on the right side.
            //    If the fast-forward Skip button (▶▶, 34px wide at top-right below top bar) is visible,
            //    place immediately to its left; otherwise flush near the right edge.
            var topBarVisible = dialogueRoot != null && dialogueRoot.activeInHierarchy &&
                                dialogueHud?.TopBarRoot != null && dialogueHud.TopBarRoot.activeInHierarchy &&
                                (scenarioTopBarGroup == null || scenarioTopBarGroup.alpha > 0.05f);
            var fastForwardRightVisible = IsRightSideFastForwardButtonVisible(hostRect);
            var cameraBtnVisible = !fastForwardRightVisible &&
                                   storyPhotographyButton != null &&
                                   storyPhotographyButton.gameObject.activeInHierarchy;

            var topInset = topBarVisible ? ScenarioTopBarHeight + 1f : safeTop + 8f;
            var rightInset = fastForwardRightVisible ? 38f : (cameraBtnVisible ? 50f : 6f);
            voiceRecognitionIndicator.SetState(true, topInset, rightInset, speechActive: micActive, iconSize: 24f);
            voiceRecognitionIndicator.SetDebugTranscript(showDebugTranscript, debugTranscriptText, uiFont);
        }

        private float ComputeSafeTopInsetInCanvas(RectTransform canvasRect)
        {
            if (safeAreaRoot == null || canvasRect == null)
                return 0f;
            var canvasTopLocal = canvasRect.rect.yMax;
            var safeTopWorld = safeAreaRoot.TransformPoint(new Vector3(0f, safeAreaRoot.rect.yMax, 0f));
            var safeTopInCanvas = canvasRect.InverseTransformPoint(safeTopWorld).y;
            return Mathf.Max(0f, canvasTopLocal - safeTopInCanvas);
        }

        private bool IsRightSideFastForwardButtonVisible(RectTransform canvasRect)
        {
            if (scriptBankSkipButton != null && scriptBankSkipButton.gameObject.activeInHierarchy)
                return true;
            if (canvasRect == null)
                return false;
            var skipButtons = LovePlusGallerySkipButton.EnabledInstances;
            for (var i = 0; i < skipButtons.Count; i++)
            {
                var btn = skipButtons[i];
                if (btn == null || !btn.gameObject.activeInHierarchy || !btn.transform.IsChildOf(canvasRect))
                    continue;
                var localX = canvasRect.InverseTransformPoint(btn.transform.position).x;
                if (localX > 20f)
                    return true;
            }
            return false;
        }

        private void ReadActivePlayerNames(out string fullName, out string kanaReading)
        {
            fullName = string.Empty;
            kanaReading = string.Empty;
            var profile = persistentSession?.StoryMode?.Profile;
            if (profile != null)
            {
                fullName = ((profile.FamilyName ?? string.Empty) + (profile.GivenName ?? string.Empty)).Trim();
                kanaReading = ((profile.FamilyNameReading ?? string.Empty) + (profile.GivenNameReading ?? string.Empty)).Trim();
            }
        }

        // =====================================================================
        // L+ Mode Real-Time Bilingual Conversation Voice Input
        // =====================================================================
        private void TickLplusLiveVoiceInput(LovePlusLplusHomeSession session)
        {
            if (session == null || session.Conversation == null || gameSettings == null || !gameSettings.EnableVoiceRecognition)
            {
                ReleaseLplusVoiceLease();
                return;
            }

            var mic = EnsureMicrophoneService();
            mic.Asr.RequestAsyncLoad();
            if (!mic.Asr.IsReady || !session.CanListenVoiceKeywords)
            {
                ReleaseLplusVoiceLease();
                return;
            }

            var showingAnswers = session.ShowingKeywordAnswers;
            var revision = session.Conversation.ChoiceRevision;
            if (lplusVoiceLease == null || lplusVoiceRevision != revision || lplusVoiceAnswerPhase != showingAnswers)
            {
                lplusVoiceRevision = revision;
                lplusVoiceAnswerPhase = showingAnswers;
                lplusVoiceCandidates = session.Conversation.BuildVoiceCandidates(showingAnswers, out var jaHint, out var zhHint);
                mic.Asr.ClearPendingTranscripts();
                if (lplusVoiceLease == null)
                {
                    lplusVoiceLease = mic.AcquireLease("lplus-conversation", needBlow: false, needSpeech: true, jaHint, zhHint);
                }
                else
                {
                    lplusVoiceLease.JapanesePrompt = jaHint;
                    lplusVoiceLease.ChinesePrompt = zhHint;
                }
            }

            if (lplusVoiceCandidates == null || lplusVoiceCandidates.Count == 0)
                return;

            while (mic.Asr.TryDequeueTranscript(out var transcript))
            {
                if (LovePlusBilingualSpeechMatcher.TryMatchBilingual(transcript, lplusVoiceCandidates, out var match, minScore: 0.69f) &&
                    match.CandidateId >= 0)
                {
                    mic.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: true);
                    if (session.SubmitRecognizedVoiceKeyword(match.CandidateId, revision, showingAnswers))
                    {
                        Debug.Log($"LOVEPLUS_LPLUS_VOICE_RECOGNIZED: group={match.CandidateId}, lang={match.MatchedLanguage}, score={match.Score:F2}");
                        ReleaseLplusVoiceLease();
                        return;
                    }
                }
                else
                {
                    mic.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: false);
                    if (HasMeaningfulUnmatchedSpeech(transcript) &&
                        session.SubmitUnrecognizedVoiceKeyword(revision, showingAnswers))
                    {
                        Debug.Log($"LOVEPLUS_LPLUS_VOICE_UNRECOGNIZED_FALLBACK: answer={showingAnswers}, ja='{transcript.JapaneseText}', zh='{transcript.ChineseText}'");
                        ReleaseLplusVoiceLease();
                        return;
                    }
                }
            }
        }

        private void ReleaseLplusVoiceLease()
        {
            lplusVoiceLease?.Dispose();
            lplusVoiceLease = null;
            lplusVoiceCandidates = null;
            lplusVoiceRevision = -1;
        }

        // =====================================================================
        // StoryRecovery (925 Apology / Confession) Dual-Mode Live Voice Support
        // =====================================================================
        private void StartStoryRecoveryVoiceListener(int girl, uint dictMode, Action<uint> finish)
        {
            StopStoryRecoveryVoiceListener();
            if (gameSettings == null || !gameSettings.EnableVoiceRecognition)
                return;
            var mic = EnsureMicrophoneService();
            if (!mic.Asr.RequestAsyncLoad() && !mic.Asr.IsLoading)
                return;
            storyRecoveryVoiceCoroutine = StartCoroutine(RunStoryRecoveryVoiceListener(mic, girl, (int)dictMode, finish));
        }

        private void StopStoryRecoveryVoiceListener()
        {
            if (storyRecoveryVoiceCoroutine != null)
            {
                StopCoroutine(storyRecoveryVoiceCoroutine);
                storyRecoveryVoiceCoroutine = null;
            }
            storyRecoveryVoiceLease?.Dispose();
            storyRecoveryVoiceLease = null;
        }

        private IEnumerator RunStoryRecoveryVoiceListener(
            LovePlusMicrophoneService mic,
            int girl,
            int dictMode,
            Action<uint> finish)
        {
            while (mic.Asr.IsLoading && activePlayMode == DemoPlayMode.StoryRecovery)
                yield return null;
            if (!mic.Asr.IsReady || activePlayMode != DemoPlayMode.StoryRecovery)
            {
                storyRecoveryVoiceCoroutine = null;
                yield break;
            }

            var candidates = LovePlusScriptRecognitionVoiceSession.BuildStaticModeCandidates(
                girl, dictMode, null, null, out var outcomeMap, out _, out var jaHint, out var zhHint);
            mic.Asr.ClearPendingTranscripts();
            storyRecoveryVoiceLease?.Dispose();
            var lease = mic.AcquireLease("story-recovery-voice", needBlow: false, needSpeech: true, jaHint, zhHint);
            storyRecoveryVoiceLease = lease;
            try
            {
                while (activePlayMode == DemoPlayMode.StoryRecovery && dialogueRoot != null && dialogueRoot.activeSelf)
                {
                    mic.Tick();
                    while (mic.Asr.TryDequeueTranscript(out var transcript))
                    {
                        if (LovePlusBilingualSpeechMatcher.TryMatchBilingual(transcript, candidates, out var match, minScore: 0.68f) &&
                            outcomeMap.TryGetValue(match.CandidateId, out var outcome))
                        {
                            if (!LovePlusScriptRecognitionVoiceSession.IsLoudEnoughForMode(dictMode, transcript))
                            {
                                mic.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: false, "音量偏小");
                                Debug.Log($"LOVEPLUS_STORY_RECOVERY_VOICE_TOO_QUIET: mode={dictMode}, nativeVol={transcript.NativePeakVolume}, peak={transcript.PeakAmplitude:F3}");
                                continue;
                            }
                            mic.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: true);
                            storyRecoveryVoiceCoroutine = null;
                            dialoguePresenter.HideScenarioContent();
                            finish(outcome.RecVoiceIndex);
                            yield break;
                        }
                        mic.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: false);
                    }
                    yield return null;
                }
            }
            finally
            {
                if (ReferenceEquals(storyRecoveryVoiceLease, lease))
                    storyRecoveryVoiceLease = null;
                lease?.Dispose();
                storyRecoveryVoiceCoroutine = null;
            }
        }

        // =====================================================================
        // General Scenario ScriptRecognitionVoice (649..656, 669, 699)
        // =====================================================================
        private bool ShouldEnableLiveScriptVoiceRecognition()
        {
            if (eventGalleryReplay || activePlayMode == DemoPlayMode.LoverArchiveReplay)
                return false;
            if (IsVoiceBlowDebugActive)
                return true;
            if (Application.isBatchMode && !ForceScriptVoiceRecognitionInTests)
                return false;
            if (gameSettings == null || !gameSettings.EnableVoiceRecognition)
                return false;
            var asr = EnsureMicrophoneService().Asr;
            return asr.RequestAsyncLoad() || asr.IsLoading;
        }

        private void TickKonamiCommandInput()
        {
            var liveActive = activeKonamiCommand.IsActive;
            var recoveryActive = StoryRecoveryKonamiSession.IsActive;
            if (!liveActive && !recoveryActive)
            {
                konamiTouchId = -1;
                konamiTouchSwipeConsumed = false;
                return;
            }

            void Emit(KonamiCommandToken token)
            {
                if (token == KonamiCommandToken.None) return;
                if (liveActive) activeKonamiCommand.PushInput(token);
                if (recoveryActive) StoryRecoveryKonamiSession.PushInput(token);
            }

            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
                Emit(KonamiCommandToken.Up);
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
                Emit(KonamiCommandToken.Down);
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
                Emit(KonamiCommandToken.Left);
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
                Emit(KonamiCommandToken.Right);
            else if (Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Escape))
                Emit(KonamiCommandToken.B);
            else if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
                Emit(KonamiCommandToken.A);

            if (Input.touchCount <= 0)
            {
                konamiTouchId = -1;
                konamiTouchSwipeConsumed = false;
                return;
            }

            var touch = Input.GetTouch(0);
            if (touch.phase == TouchPhase.Began)
            {
                konamiTouchId = touch.fingerId;
                konamiTouchStart = touch.position;
                konamiTouchSwipeConsumed = false;
            }
            else if (touch.fingerId == konamiTouchId)
            {
                var delta = touch.position - konamiTouchStart;
                const float swipeMinPixels = 32f;
                if (!konamiTouchSwipeConsumed && delta.sqrMagnitude >= swipeMinPixels * swipeMinPixels)
                {
                    konamiTouchSwipeConsumed = true;
                    if (Mathf.Abs(delta.y) >= Mathf.Abs(delta.x))
                        Emit(delta.y > 0f ? KonamiCommandToken.Up : KonamiCommandToken.Down);
                    else
                        Emit(delta.x > 0f ? KonamiCommandToken.Right : KonamiCommandToken.Left);
                }
                else if (touch.phase == TouchPhase.Ended && !konamiTouchSwipeConsumed && delta.sqrMagnitude < 18f * 18f)
                {
                    // After the 8 directional swipes (Progress >= 8), left-half tap = B and right-half tap = A
                    // so taps during normal choice clicks never collide with Konami progression.
                    var progress = Mathf.Max(
                        liveActive ? activeKonamiCommand.Progress : 0,
                        recoveryActive ? StoryRecoveryKonamiSession.Progress : 0);
                    if (progress >= 8)
                    {
                        Emit(touch.position.x < Screen.width * 0.5f ? KonamiCommandToken.B : KonamiCommandToken.A);
                    }
                }

                if (touch.phase is TouchPhase.Ended or TouchPhase.Canceled)
                {
                    konamiTouchId = -1;
                    konamiTouchSwipeConsumed = false;
                }
            }
        }

        internal void ConfigureLiveScriptVoiceRecognition(NativeCommandRegistry commands)
        {
            if (commands == null)
                return;

            activeKonamiCommand.Reset();
            activeKonamiCommand.Configure(commands);

            if (!ShouldEnableLiveScriptVoiceRecognition())
                return;

            var recSession = new LovePlusScriptRecognitionVoiceSession();
            activeScriptRecVoice = recSession;

            commands.Register(649, context =>
            {
                recSession.Initialize();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(650, context =>
            {
                recSession.Terminate();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(651, context =>
            {
                // ScenarioObjectIr vm_push_order: [0] = minScore, [1] = dictMode, [2] = girlSelector
                var minScore = context.Arguments.Count > 0 ? (int)context.Arguments[0] : 20;
                var mode = context.Arguments.Count > 1 ? (int)context.Arguments[1] : 0;
                var girl = context.Arguments.Count > 2 ? (int)context.Arguments[2] : 0;
                recSession.ConfigureDictionary(girl, mode, minScore);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(652, context =>
            {
                recSession.StartListening();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(653, context =>
            {
                recSession.StopListening();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(654, context =>
            {
                var sec = context.Arguments.Count > 0 ? context.Arguments[0] : 10u;
                recSession.SetTimerSeconds(sec);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(655, context =>
            {
                if (!recSession.IsListening)
                    return ScenarioCommandResult.Completed(1u);
                return ScenarioCommandResult.Suspended(
                    new ScenarioAsyncTicket(ScenarioTicketKind.Platform, (uint)recSession.ActiveMode, ScriptVoiceRecognitionTicket));
            }, replace: true);

            commands.Register(656, _ =>
                ScenarioCommandResult.Completed(recSession.LastResultIndex), replace: true);

            commands.Register(699, _ =>
                ScenarioCommandResult.Completed(recSession.LastWordIndex), replace: true);

            commands.Register(669, context =>
            {
                var arity = (uint)context.Arguments.Count;
                if (context.Arguments.Count >= 2 && context.Arguments[1] < 3u)
                {
                    LovePlusLoverHerNameSession.TryWriteFriendEncounterName(
                        context.GameState, (int)context.Arguments[1], unchecked((byte)(context.Arguments[0] & 0xffu)));
                }
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
        }

        private bool TryHandleScriptVoiceRecognitionTicket(ScenarioAsyncTicket ticket)
        {
            if (ticket == null || ticket.Label != ScriptVoiceRecognitionTicket || activeScriptRecVoice == null)
                return false;

            StopActiveScriptVoiceWait();
            activeScriptRecVoiceCoroutine = StartCoroutine(RunScriptVoiceRecognitionWait(ticket, activeScriptRecVoice));
            return true;
        }

        private void StopActiveScriptVoiceWait()
        {
            if (activeScriptRecVoiceCoroutine != null)
            {
                StopCoroutine(activeScriptRecVoiceCoroutine);
                activeScriptRecVoiceCoroutine = null;
            }
            activeScriptRecVoiceLease?.Dispose();
            activeScriptRecVoiceLease = null;
        }

        private IEnumerator RunScriptVoiceRecognitionWait(
            ScenarioAsyncTicket ticket,
            LovePlusScriptRecognitionVoiceSession recSession)
        {
            var driver = scenarioDriver;
            if (driver == null)
                yield break;

            var mic = EnsureMicrophoneService();
            while (mic.Asr.IsLoading && ReferenceEquals(scenarioDriver, driver) && ReferenceEquals(driver.Runtime?.PendingTicket, ticket))
                yield return null;

            ReadActivePlayerNames(out var playerFull, out var playerKana);
            var candidates = recSession.BuildCandidates(
                playerFull, playerKana,
                out var outcomeMap,
                out var touchOptions,
                out var jaHint,
                out var zhHint);

            var resolved = false;
            var fallbackChoicesShown = false;
            void CompleteWith(LovePlusScriptRecognitionVoiceSession.MatchOutcome? chosen, bool unrecognizedSpeech = false)
            {
                if (resolved)
                    return;
                resolved = true;
                if (chosen.HasValue)
                    recSession.RecordOutcome(chosen.Value);
                else if (unrecognizedSpeech)
                    recSession.RecordUnrecognizedSpeech();
                else
                    recSession.RecordTimeout();

                if (fallbackChoicesShown)
                    dialoguePresenter?.HideScenarioContent();
                if (ReferenceEquals(scenarioDriver, driver) && ReferenceEquals(driver.Runtime?.PendingTicket, ticket))
                    driver.ResumePending(1u);
            }

            void ShowFallbackTouchChoices(int pageIndex = 0)
            {
                if (dialoguePresenter == null || touchOptions.Count == 0)
                    return;
                fallbackChoicesShown = true;
                RenderFallbackTouchChoicesPage(pageIndex);
            }

            void RenderFallbackTouchChoicesPage(int pageIndex)
            {
                if (resolved || dialoguePresenter == null || touchOptions.Count == 0)
                    return;

                // Show up to 6 touch options directly; paginate 5-per-page when larger (e.g. Mode 2's 9 calling names)
                // so all 9 entries are reachable without overflowing the dialogue viewport.
                const int pageSize = 5;
                var paginated = touchOptions.Count > 6;
                var pageCount = paginated ? (touchOptions.Count + pageSize - 1) / pageSize : 1;
                var clampedPage = Math.Clamp(pageIndex, 0, pageCount - 1);
                var slice = paginated
                    ? touchOptions.Skip(clampedPage * pageSize).Take(pageSize).ToList()
                    : touchOptions.ToList();

                var labelList = slice.Select(o => o.Label).ToList();
                var nextPageChoiceIndex = -1;
                if (paginated && pageCount > 1)
                {
                    nextPageChoiceIndex = labelList.Count;
                    var nextPage = (clampedPage + 1) % pageCount;
                    labelList.Add(nextPage == 0 ? "◀ 上一页" : $"更多称呼 ({nextPage + 1}/{pageCount}) ▶");
                }
                labelList.Add("保持沉默");

                dialoguePresenter.ShowTextChoices(
                    labelList.ToArray(),
                    idx =>
                    {
                        if (idx >= 0 && idx < slice.Count)
                        {
                            CompleteWith(slice[idx].Outcome);
                            return;
                        }
                        if (nextPageChoiceIndex >= 0 && idx == nextPageChoiceIndex)
                        {
                            RenderFallbackTouchChoicesPage((clampedPage + 1) % pageCount);
                            return;
                        }
                        CompleteWith(null);
                    },
                    keepDialogueVisible: true);
            }

            var pureLiveVoice = CanRunPureLiveVoiceRecognition();
            if (!pureLiveVoice)
            {
                ShowFallbackTouchChoices();
            }

            LovePlusMicrophoneService.Lease lease = null;
            if (pureLiveVoice)
            {
                mic.Asr.ClearPendingTranscripts();
                activeScriptRecVoiceLease?.Dispose();
                lease = mic.AcquireLease("script-rec-voice", needBlow: false, needSpeech: true, jaHint, zhHint);
                activeScriptRecVoiceLease = lease;
            }

            void OnKonamiCompleted() => CompleteWith(null, unrecognizedSpeech: false);
            activeKonamiCommand.Completed += OnKonamiCompleted;

            try
            {
                var startTime = Time.realtimeSinceStartupAsDouble;
                var deadline = startTime + Math.Max(3.0, recSession.TimeoutSeconds);

                while (!resolved && ReferenceEquals(scenarioDriver, driver) && ReferenceEquals(driver.Runtime?.PendingTicket, ticket))
                {
                    if (pureLiveVoice)
                    {
                        mic.Tick();
                        UpdateVoiceRecognitionIndicator();

                        // If the player explicitly denied OS microphone permission, reveal fallback choices
                        // so they are not forced to wait out multiple timeouts in silence.
                        if (!fallbackChoicesShown &&
                            mic.Asr.TestTranscriberOverride == null &&
                            Application.isFocused &&
                            Time.realtimeSinceStartupAsDouble - startTime > 0.75 &&
                            !mic.HasMicrophonePermission())
                        {
                            ShowFallbackTouchChoices();
                        }

                        while (mic.Asr.TryDequeueTranscript(out var transcript))
                        {
                            if (LovePlusBilingualSpeechMatcher.TryMatchBilingual(
                                    transcript,
                                    candidates,
                                    out var match,
                                    minScore: recSession.EffectiveMatchThreshold) &&
                                outcomeMap.TryGetValue(match.CandidateId, out var matchedOutcome))
                            {
                                if (!recSession.IsLoudEnough(transcript))
                                {
                                    mic.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: false, "音量偏小");
                                    Debug.Log($"LOVEPLUS_SCRIPT_VOICE_TOO_QUIET: mode={recSession.ActiveMode}, nativeVol={transcript.NativePeakVolume}, peak={transcript.PeakAmplitude:F3}");
                                    CompleteWith(null, unrecognizedSpeech: true);
                                    yield break;
                                }
                                mic.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: true);
                                Debug.Log($"LOVEPLUS_SCRIPT_VOICE_RECOGNIZED: mode={recSession.ActiveMode}, idx={matchedOutcome.RecVoiceIndex}, word={matchedOutcome.RecVoiceWordIndex}, minScore={recSession.MinScore}");
                                CompleteWith(matchedOutcome);
                                yield break;
                            }

                            mic.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: false);
                            if (HasMeaningfulUnmatchedSpeech(transcript))
                            {
                                Debug.Log($"LOVEPLUS_SCRIPT_VOICE_UNRECOGNIZED: mode={recSession.ActiveMode}, ja='{transcript.JapaneseText}', zh='{transcript.ChineseText}'");
                                CompleteWith(null, unrecognizedSpeech: true);
                                yield break;
                            }
                        }
                    }

                    if (Time.realtimeSinceStartupAsDouble >= deadline)
                    {
                        CompleteWith(null);
                        yield break;
                    }
                    yield return null;
                }
            }
            finally
            {
                activeKonamiCommand.Completed -= OnKonamiCompleted;
                if (ReferenceEquals(activeScriptRecVoiceLease, lease))
                    activeScriptRecVoiceLease = null;
                lease?.Dispose();
                activeScriptRecVoiceCoroutine = null;
                UpdateVoiceRecognitionIndicator();
            }
        }

        private static bool HasMeaningfulUnmatchedSpeech(LovePlusBilingualTranscript transcript)
        {
            if (!transcript.HasAnyText)
                return false;
            var jaConfident = !string.IsNullOrWhiteSpace(transcript.JapaneseText) &&
                              transcript.JapaneseText.Trim().Length >= 2 &&
                              transcript.JapaneseNoSpeech < 0.45f;
            var zhConfident = !string.IsNullOrWhiteSpace(transcript.ChineseText) &&
                              transcript.ChineseText.Trim().Length >= 2 &&
                              transcript.ChineseNoSpeech < 0.45f;
            return jaConfident || zhConfident;
        }
    }
}
