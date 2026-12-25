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

        internal bool ForceScriptVoiceRecognitionInTests { get; set; }

        internal LovePlusMicrophoneService EnsureMicrophoneService()
        {
            if (microphoneService != null)
                return microphoneService;

            microphoneService = new LovePlusMicrophoneService();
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
                microphoneService.Asr.EnsureLoaded();
            microphoneService.RefreshHardwareState();
        }

        private void TickMicrophoneAndVoiceSubsystem()
        {
            microphoneService?.Tick();
        }

        private void DisposeMicrophoneAndVoiceSubsystem()
        {
            StopActiveScriptVoiceWait();
            StopStoryRecoveryVoiceListener();
            ReleaseLplusVoiceLease();
            microphoneService?.Dispose();
            microphoneService = null;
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
            if (!mic.Asr.EnsureLoaded() || !session.CanListenVoiceKeywords)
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
                    if (session.SubmitRecognizedVoiceKeyword(match.CandidateId, revision, showingAnswers))
                    {
                        Debug.Log($"LOVEPLUS_LPLUS_VOICE_RECOGNIZED: group={match.CandidateId}, lang={match.MatchedLanguage}, score={match.Score:F2}");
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
            if (!mic.Asr.EnsureLoaded())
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
                            storyRecoveryVoiceCoroutine = null;
                            dialoguePresenter.HideScenarioContent();
                            finish(outcome.RecVoiceIndex);
                            yield break;
                        }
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
            return EnsureMicrophoneService().Asr.EnsureLoaded();
        }

        internal void ConfigureLiveScriptVoiceRecognition(NativeCommandRegistry commands)
        {
            if (commands == null || !ShouldEnableLiveScriptVoiceRecognition())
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
            ReadActivePlayerNames(out var playerFull, out var playerKana);
            var candidates = recSession.BuildCandidates(
                playerFull, playerKana,
                out var outcomeMap,
                out var touchOptions,
                out var jaHint,
                out var zhHint);

            var resolved = false;
            void CompleteWith(LovePlusScriptRecognitionVoiceSession.MatchOutcome? chosen)
            {
                if (resolved)
                    return;
                resolved = true;
                if (chosen.HasValue)
                    recSession.RecordOutcome(chosen.Value);
                else
                    recSession.RecordTimeout();

                dialoguePresenter?.HideScenarioContent();
                if (ReferenceEquals(scenarioDriver, driver) && ReferenceEquals(driver.Runtime?.PendingTicket, ticket))
                    driver.ResumePending(1u);
            }

            // Dual-mode UI: show touch options alongside live bilingual speech listening
            if (dialoguePresenter != null && touchOptions.Count > 0)
            {
                var shownOptions = touchOptions.Take(5).ToList();
                var labels = shownOptions.Select(o => o.Label).Concat(new[] { "保持沉默" }).ToArray();
                dialoguePresenter.ShowTextChoices(
                    labels,
                    idx => CompleteWith(idx >= 0 && idx < shownOptions.Count ? shownOptions[idx].Outcome : (LovePlusScriptRecognitionVoiceSession.MatchOutcome?)null),
                    keepDialogueVisible: true);
            }

            var canListenLive = gameSettings != null && gameSettings.EnableVoiceRecognition && mic.Asr.EnsureLoaded();
            LovePlusMicrophoneService.Lease lease = null;
            if (canListenLive)
            {
                mic.Asr.ClearPendingTranscripts();
                activeScriptRecVoiceLease?.Dispose();
                lease = mic.AcquireLease("script-rec-voice", needBlow: false, needSpeech: true, jaHint, zhHint);
                activeScriptRecVoiceLease = lease;
            }

            try
            {
                var deadline = Time.realtimeSinceStartupAsDouble + Math.Max(3.0, recSession.TimeoutSeconds);

                while (!resolved && ReferenceEquals(scenarioDriver, driver) && ReferenceEquals(driver.Runtime?.PendingTicket, ticket))
                {
                    if (canListenLive)
                    {
                        mic.Tick();
                        while (mic.Asr.TryDequeueTranscript(out var transcript))
                        {
                            if (LovePlusBilingualSpeechMatcher.TryMatchBilingual(transcript, candidates, out var match, minScore: 0.68f) &&
                                outcomeMap.TryGetValue(match.CandidateId, out var matchedOutcome))
                            {
                                Debug.Log($"LOVEPLUS_SCRIPT_VOICE_RECOGNIZED: mode={recSession.ActiveMode}, idx={matchedOutcome.RecVoiceIndex}, word={matchedOutcome.RecVoiceWordIndex}");
                                CompleteWith(matchedOutcome);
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
                if (ReferenceEquals(activeScriptRecVoiceLease, lease))
                    activeScriptRecVoiceLease = null;
                lease?.Dispose();
                activeScriptRecVoiceCoroutine = null;
            }
        }
    }
}
