using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // Loads a completed trip published by the natural travel test into an isolated slot.
    public static class LovePlusTravelArchiveReplayUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            var input = Environment.GetEnvironmentVariable("LOVEPLUS_TRAVEL_REPLAY_SOURCE");
            if (string.IsNullOrEmpty(input)) throw new ArgumentException("Supply a completed natural travel QA save.");
            var bytes = File.ReadAllBytes(input);
            var fromSave = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(System.Text.Encoding.UTF8.GetString(bytes)));
            var girl = fromSave.Progression.LoverMode.GirlId;
            var date = Enumerable.Range(0, 6).Select(slot => fromSave.StoryMode.LoverTravel.Record(girl, slot))
                .Where(row => row.status == 2 && row.events.Length > 0).Select(row => DateTime.Parse(row.started).Date).First();
            var target = fromSave.StoryMode.LoverTravel.ReplayEventsOnDate(girl, date)
                .OrderBy(entry => entry.Clock).ThenBy(entry => entry.Slot).ThenBy(entry => entry.Event).First();
            using var expected = LovePlusLoverTravelSession.CreateReplay(fromSave.ScenarioState, fromSave.Progression,
                fromSave.StoryMode, target.Slot, target.Event);
            var token = expected.ReplayToken;
            var directory = Path.GetFullPath("build/native-command-finalization-20261120/travel-replay-ui");
            Directory.CreateDirectory(directory);

            var previousRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            var previousStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            var previousOptions = EditorSettings.enterPlayModeOptions;
            var previousEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", directory);
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

            var phase = 0;
            var deadline = 0d;
            var next = 0d;
            string save = null, failure = null;
            var dialogueCount = 0;
            void OnLog(string message, string _, LogType type)
            {
                if (message.StartsWith("LOVEPLUS_TRAVEL_REPLAY_ABORT:") ||
                    message.StartsWith("LOVEPLUS_TRAVEL_REPLAY_START:"))
                    failure = message;
            }
            void StateChanged(PlayModeStateChange state)
            {
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    deadline = EditorApplication.timeSinceStartup + 180;
                    EditorApplication.update += Tick;
                    return;
                }
                if (state != PlayModeStateChange.EnteredEditMode) return;
                EditorApplication.update -= Tick;
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= OnLog;
                EditorApplication.UnlockReloadAssemblies();
                AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled = previousEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                if (failure != null) Debug.LogError(failure);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
            void Tick()
            {
                if (!EditorApplication.isPlaying) return;
                try
                {
                    if (failure != null) throw new InvalidOperationException(failure);
                    if (EditorApplication.timeSinceStartup >= deadline)
                        throw new TimeoutException("Travel replay UI stalled at phase " + phase + ".");
                    if (EditorApplication.timeSinceStartup < next) return;
                    next = EditorApplication.timeSinceStartup + .1;
                    var demo = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                    if (demo == null) return;
                    T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(demo);
                    void Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(demo, args);
                    Button Find(string label) => UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(button =>
                        button.interactable && button.GetComponentsInChildren<Text>().Any(text => text.text == label));
                    if (!Get<bool>("demoInitialized")) return;
                    var live = Get<LovePlusPersistentSession>("persistentSession");
                    var replay = Get<LovePlusLoverTravelSession>("loverTravelSession");
                    var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    switch (phase)
                    {
                        case 0:
                            if (Get<LovePlusTitlePresentationController>("titlePresentation")?.Phase != LovePlusTitlePhase.TouchStart) break;
                            save = Path.Combine(directory, live.SlotName + ".json");
                            File.WriteAllBytes(save, bytes);
                            if (!live.TryLoad()) throw new InvalidOperationException("The copied travel QA save did not load.");
                            Call("RecreateStoryModeSession");
                            Call("ShowLoverDiary", date);
                            deadline = EditorApplication.timeSinceStartup + 120;
                            phase = 1;
                            break;
                        case 1:
                            var diaryButton = Find("旅行回放") ?? throw new InvalidOperationException("Calendar lacks the recorded trip.");
                            diaryButton.onClick.Invoke();
                            phase = 2;
                            break;
                        case 2:
                            var eventButton = Find($"片段 1   {target.Clock:HH:mm}") ??
                                throw new InvalidOperationException("Recorded trip selection is missing.");
                            if (Get<LovePlusTitlePresentationController>("titlePresentation").Phase != LovePlusTitlePhase.Hidden)
                                throw new InvalidOperationException("Title covers the travel replay list.");
                            LovePlusScenarioCapture.Capture(demo, directory, "travel-replay-list", 720, 1592);
                            eventButton.onClick.Invoke();
                            phase = 3;
                            break;
                        case 3:
                            if (replay?.IsReplay != true || replay.ReplayToken != token || replay.ReplayClock != target.Clock)
                                throw new InvalidOperationException("Selecting the archive created the wrong travel host.");
                            if (vm == null) break;
                            phase = 4;
                            break;
                        case 4:
                            if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                            {
                                Call("OnScenarioAdvance");
                                dialogueCount++;
                            }
                            if (replay != null) break;
                            if (Find($"片段 1   {target.Clock:HH:mm}") == null || !File.ReadAllBytes(save).SequenceEqual(bytes) ||
                                live.Progression.ActiveEventId != null)
                                throw new InvalidOperationException("Travel replay did not return to the same date without publication.");
                            Debug.Log($"LOVEPLUS_TRAVEL_ARCHIVE_UI_OK route=0x{token:x16} dialogues={dialogueCount}");
                            EditorApplication.isPlaying = false;
                            break;
                    }
                }
                catch (Exception error)
                {
                    failure = error.ToString();
                    EditorApplication.isPlaying = false;
                }
            }
            EditorApplication.playModeStateChanged += StateChanged;
            Application.logMessageReceived += OnLog;
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();
            EditorApplication.isPlaying = true;
        }
    }
}
