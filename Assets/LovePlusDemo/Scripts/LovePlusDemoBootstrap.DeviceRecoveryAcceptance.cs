using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        // This mailbox exists only behind an explicit isolated development
        // launch. It drives existing host/UI callbacks, never the VM or save
        // model directly. A normal player launch never reads these files.
        private string recoveryAcceptanceRoot;
        private string recoveryAcceptanceBootId;
        private string recoveryAcceptanceLastCommandId;
        private string recoveryAcceptanceLastError;
        private string recoveryAcceptanceLastStatus;
        private string recoveryAcceptanceSnapshotPath;
        private float recoveryAcceptanceNextPoll;
        private int recoveryAcceptancePauseCount;
        private int recoveryAcceptanceResumeCount;
        private float recoveryAcceptanceLastLifecycleTime;

        [Serializable]
        private sealed class RecoveryAcceptanceCommand
        {
            public string id;
            public string action;
            public int index;
            public string name;
        }

        private void ConfigureDeviceRecoveryAcceptance(string savesRoot, string caseId)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Debug.isDebugBuild || !isolatedDeviceAcceptance || string.IsNullOrEmpty(caseId)) return;
            recoveryAcceptanceRoot = Directory.GetParent(savesRoot).FullName;
            recoveryAcceptanceBootId = Guid.NewGuid().ToString("N");
            Debug.Log("LOVEPLUS_RECOVERY_ACCEPTANCE_READY: " + recoveryAcceptanceRoot +
                ", boot=" + recoveryAcceptanceBootId);
#endif
        }

        private void UpdateDeviceRecoveryAcceptance()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Debug.isDebugBuild || !isolatedDeviceAcceptance || recoveryAcceptanceRoot == null ||
                Time.realtimeSinceStartup < recoveryAcceptanceNextPoll) return;
            recoveryAcceptanceNextPoll = Time.realtimeSinceStartup + 0.25f;
            var commandPath = Path.Combine(recoveryAcceptanceRoot, "command.json");
            try
            {
                if (File.Exists(commandPath))
                {
                    var command = JsonConvert.DeserializeObject<RecoveryAcceptanceCommand>(File.ReadAllText(commandPath));
                    // Claim before invoking. A process death must not replay a
                    // consumed input on top of an already advanced checkpoint.
                    var claimed = Path.Combine(recoveryAcceptanceRoot, "command.executing.json");
                    if (File.Exists(claimed)) File.Delete(claimed);
                    File.Move(commandPath, claimed);
                    recoveryAcceptanceLastCommandId = command?.id;
                    recoveryAcceptanceLastError = null;
                    try { ExecuteRecoveryAcceptanceCommand(command); }
                    catch (Exception exception) { recoveryAcceptanceLastError = exception.Message; }
                }
                WriteRecoveryAcceptanceStatus();
            }
            catch (Exception exception)
            {
                // A malformed developer command must not escape into Update.
                recoveryAcceptanceLastError = exception.Message;
                Debug.LogError("LOVEPLUS_RECOVERY_ACCEPTANCE_ERROR: " + exception.Message);
            }
#endif
        }

        private void WriteDeviceRecoveryLifecycleStatus(bool paused)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Debug.isDebugBuild || !isolatedDeviceAcceptance || recoveryAcceptanceRoot == null || !demoInitialized) return;
            if (paused) recoveryAcceptancePauseCount++;
            else recoveryAcceptanceResumeCount++;
            recoveryAcceptanceLastLifecycleTime = Time.realtimeSinceStartup;
            try { WriteRecoveryAcceptanceStatus(); }
            catch (Exception exception)
            { Debug.LogError("LOVEPLUS_RECOVERY_LIFECYCLE_STATUS_ERROR: " + exception.Message); }
#endif
        }

        private void ExecuteRecoveryAcceptanceCommand(RecoveryAcceptanceCommand command)
        {
            if (command == null || string.IsNullOrEmpty(command.id) || command.id.Length > 96 ||
                command.id.Any(character => !(character >= 'a' && character <= 'z') &&
                    !(character >= 'A' && character <= 'Z') && !(character >= '0' && character <= '9') &&
                    character != '-' && character != '_'))
                throw new InvalidOperationException("A command requires an ASCII letter/digit/-/_ ID of 1..96 characters.");
            if (command.action == "snapshot")
            {
                // Mid-script state is diagnostic evidence, not a legal save
                // boundary. Never clear ActiveEventId to obtain a save snapshot.
                var json = persistentSession.Progression.IsAtEventBoundary
                    ? LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                        persistentSession.Progression, persistentSession.ScenarioState,
                        persistentSession.Revision, DateTimeOffset.UnixEpoch, persistentSession.StoryMode))
                    : JsonConvert.SerializeObject(new
                    {
                        schema = "loveplus-active-script-diagnostic-v1",
                        loadable_save = false,
                        progression = persistentSession.Progression,
                        relationships = Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                            .Select(girl => persistentSession.Progression.Relationship((uint)girl)).ToArray(),
                        scenario_state = persistentSession.ScenarioState.CaptureSnapshot(),
                        story_mode = persistentSession.StoryMode.CaptureSnapshot()
                    }, Formatting.Indented);
                var fileName = "snapshot-" + command.id + ".json";
                WriteRecoveryAcceptanceFile(fileName, json);
                WriteRecoveryAcceptanceFile("snapshot.json", json);
                recoveryAcceptanceSnapshotPath = Path.Combine(recoveryAcceptanceRoot, fileName);
                return;
            }
            if (startupSequence != null && startupSequence.IsLoading)
                throw new InvalidOperationException("The presentation is still loading.");
            switch (command.action)
            {
                case "load":
                    if (command.index < 0 || command.index >= saveSlotDocuments.Length || saveSlotLoadCoroutine != null)
                        throw new InvalidOperationException($"Load requires an idle host and slot index 0..{saveSlotDocuments.Length - 1}.");
                    if (!RecoveryPanelActive(titleRoot) && !RecoveryPanelActive(saveSelectRoot))
                        throw new InvalidOperationException("Load is accepted only from title or file selection.");
                    if (RecoveryPanelActive(saveSelectRoot) && !SaveSlotInputReady)
                        throw new InvalidOperationException("File selection is still transitioning.");
                    selectedSaveSlot = command.index;
                    BeginSelectedSaveLoad();
                    break;
                case "advance":
                    InvokeRecoveryAcceptanceButton(dialogueAdvanceButton);
                    break;
                case "choice":
                    if (command.index < 0 || command.index > 15)
                        throw new InvalidOperationException("Choice index is outside the supported UI range.");
                    InvokeRecoveryAcceptanceNamedButton("Scenario Choice " + (command.index + 1));
                    break;
                case "button":
                    InvokeRecoveryAcceptanceNamedButton(command.name);
                    break;
                case "native-button":
                    var nativeButtons = FindObjectsOfType<LovePlusMyroomButtonAnimator>().Where(button =>
                        button.name == command.name && button.gameObject.activeInHierarchy && button.Interactable).ToArray();
                    if (nativeButtons.Length != 1)
                        throw new InvalidOperationException("Expected exactly one active native menu button: " + command.name);
                    nativeButtons[0].ConfirmForAutomation();
                    break;
                default:
                    throw new InvalidOperationException("Unknown recovery command: " + command.action);
            }
        }

        private void InvokeRecoveryAcceptanceNamedButton(string name)
        {
            var matches = FindObjectsOfType<Button>().Where(button =>
                button.name == name && button.gameObject.activeInHierarchy && button.IsInteractable()).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException("Expected exactly one active interactable button: " + name);
            InvokeRecoveryAcceptanceButton(matches[0]);
        }

        private static void InvokeRecoveryAcceptanceButton(Button button)
        {
            if (button == null || !button.gameObject.activeInHierarchy || !button.IsInteractable())
                throw new InvalidOperationException("The requested UI button is not currently available.");
            button.onClick.Invoke();
        }

        private void WriteRecoveryAcceptanceStatus()
        {
            var ticket = scenarioDriver?.Runtime?.PendingTicket;
            var result = persistentSession?.StoryMode?.LastNormalResult;
            var buttons = FindObjectsOfType<Button>().Where(value => value.gameObject.activeInHierarchy)
                .OrderBy(value => value.name).Select(value => new
                {
                    name = value.name,
                    interactable = value.IsInteractable(),
                    text = value.GetComponentInChildren<Text>()?.text
                }).ToArray();
            var status = new
            {
                schema = "loveplus-device-recovery-status-v1",
                boot_id = recoveryAcceptanceBootId,
                last_command_id = recoveryAcceptanceLastCommandId,
                last_command_error = recoveryAcceptanceLastError,
                phase = persistentSession?.StoryMode?.Phase.ToString(),
                game_day = persistentSession?.Progression?.Calendar?.Day,
                day_part = persistentSession?.Progression?.Calendar?.DayPart,
                save_slot = persistentSession?.SlotName,
                revision = persistentSession?.Revision,
                checkpoint = persistentSession?.HasScheduledEventCheckpoint,
                schedule_slots = persistentSession?.StoryMode?.CurrentDaySchedule?.Slots.Select(slot => new
                {
                    slot = slot.Slot, state = slot.State.ToString(), grade = slot.Grade,
                    token = slot.CommittedCandidate?.EventState?.Token.ToString("X")
                }).ToArray(),
                runtime_status = scenarioDriver?.Runtime?.Status.ToString(),
                ticket_kind = ticket?.Kind.ToString(),
                ticket_id = ticket?.Id,
                ticket_payload = ticket?.Payload,
                ticket_label = ticket?.Label,
                ticket = ticket?.ToString(),
                token = persistentSession?.StoryMode?.Phase == LovePlusStoryModePhase.ExecutingScenario
                    ? storyModeSession?.CurrentExecutingEvent?.Token.ToString("X") : null,
                dialogue_generation = scenarioDialoguePresentationGeneration,
                speaker = dialogueSpeakerText?.text,
                line = dialogueLineText?.text,
                can_advance = RecoveryPanelActive(dialogueRoot) && dialogueAdvanceButton != null &&
                    dialogueAdvanceButton.gameObject.activeInHierarchy && dialogueAdvanceButton.IsInteractable() &&
                    !(startupSequence?.IsLoading ?? false) && !(screenPresentation?.IsFading ?? false),
                choices = buttons.Where(value => value.name.StartsWith("Scenario Choice ", StringComparison.Ordinal)).ToArray(),
                buttons,
                loading = startupSequence?.IsLoading ?? false,
                paused = applicationPaused,
                pause_count = recoveryAcceptancePauseCount,
                resume_count = recoveryAcceptanceResumeCount,
                last_lifecycle_time = recoveryAcceptanceLastLifecycleTime,
                fade = new { active = screenPresentation?.IsFading ?? false, alpha = screenPresentation?.OverlayAlpha ?? 0f },
                background = backgroundPresentation?.Current == null ? null : new
                {
                    selector = backgroundPresentation.Current.RequestedSelector,
                    context = backgroundPresentation.Current.ContextMask,
                    resource = backgroundPresentation.Current.Resource.background_id,
                    room_style = persistentSession?.Progression.OpeningProfile.RoomStyle,
                    loading = backgroundPresentation.IsLoading
                },
                room_background = roomBackgroundResourcePath,
                random_state = persistentSession?.ScenarioState.CaptureRandomState(),
                panels = new
                {
                    title = RecoveryPanelActive(titleRoot), save_select = RecoveryPanelActive(saveSelectRoot),
                    room = RecoveryPanelActive(roomRoot), schedule = RecoveryPanelActive(dailyRoot),
                    dialogue = RecoveryPanelActive(dialogueRoot), result = RecoveryPanelActive(normalResultRoot),
                    character = RecoveryPanelActive(characterRoot), summary = RecoveryPanelActive(summaryRoot)
                },
                normal_result = result == null ? null : new
                {
                    action = result.ActionId, grade = result.Grade, needs_settlement = result.NeedsSettlement,
                    settlement_stage = result.SettlementStage,
                    presentation_complete = normalResultPresenter?.PresentationComplete ?? false,
                    native_frame = normalResultPresenter?.CurrentNativeFrame ?? 0f
                },
                audio = FindObjectsOfType<AudioSource>().OrderBy(value => value.name).Select(value => new
                {
                    name = value.name, clip = value.clip?.name, playing = value.isPlaying,
                    loop = value.loop, volume = value.volume, muted = value.mute
                }).ToArray(),
                motion = new
                {
                    selector = characterPresentation?.CurrentMotionSelector,
                    paused = characterPresentation?.PlaybackPaused,
                    held_at_end = characterPresentation?.IsBodyMotionHeldAtEnd,
                    playback_time = characterPresentation?.CurrentBodyPlaybackTime,
                    missing_clips = characterPresentation?.MissingMotionClipCount
                },
                animations = FindObjectsOfType<Animation>().OrderBy(value => value.name).Select(value => new
                {
                    name = value.name, playing = value.isPlaying, clip = value.clip?.name
                }).ToArray(),
                fault = persistentSession?.StoryMode?.Fault,
                snapshot_path = recoveryAcceptanceSnapshotPath
            };
            var json = JsonConvert.SerializeObject(status, Formatting.Indented);
            if (json == recoveryAcceptanceLastStatus) return;
            WriteRecoveryAcceptanceFile("status.json", json);
            recoveryAcceptanceLastStatus = json;
        }

        private void WriteRecoveryAcceptanceFile(string name, string text)
        {
            var path = Path.Combine(recoveryAcceptanceRoot, name);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, text);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temporary, path);
        }

        private static bool RecoveryPanelActive(GameObject panel) => panel != null && panel.activeInHierarchy;
    }
}
