using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Content;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // No -quit: this harness exits after actual Play Mode presentation.
    public static partial class LovePlusRenewalOrdinaryUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string output, previousRoot, failure;
        private static bool previousStartup, previousOptionsEnabled, stopping;
        private static EnterPlayModeOptions previousOptions;
        private static LovePlusDemoBootstrap demo;
        private static int phase, lastFrame, pauseFrames, stageCount, acceptedInputs, voiceScenes, retries;
        private static bool heardVoice;
        private static ScenarioRuntimeDriver lastVoiceDriver;
        private static double deadline, nextDialogue, holdingSeconds, releaseSeconds, kissSeconds;
        private static bool cancelledOnce, held;
        private static object currentOwner;
        private static string pauseSnapshot;
        private static int regionIndex;
        private static float beforeGauge, beforeRemaining;
        private static int nextRomanticLog;
        private static Vector2 lastPoint;
        private static LovePlusLoverDateSession date;
        private static LovePlusLoverFreeTimeSession freeTime;
        private static LovePlusLoadedScenario ordinaryScene;
        private static Task motionPreparation;
        private static int producedHearts;
        private static int run, lastKissState = -1, kissAttempts, kissChains, successfulRuns;
        private static uint touchResult, romanticResult, kissResult;
        private static bool failedTouch, pausedOnce;
        private static string durableBefore;
        private static readonly List<object> results = new List<object>();
        private static readonly Dictionary<byte, List<Vector2>> positions = new Dictionary<byte, List<Vector2>>();
        private static bool hairDiagnostics;
        private static bool kissHandoffOnly;
        private static double choiceObservedAt;

        public static void RunFromCommandLine() => Run(false);
        public static void RunHairDiagnosticsFromCommandLine() => Run(true);
        public static void RunKissHandoffFromCommandLine() => Run(false, verifyKissHandoff: true);

        private static void Run(bool inspectHair, bool inspectLegacy = false, bool inspectShort = false, bool verifyKissHandoff = false)
        {
            hairDiagnostics = inspectHair;
            kissHandoffOnly = verifyKissHandoff;
            shortGraphical = inspectShort; shortRuns.Clear();
            legacyGraphical = inspectLegacy;
            if (legacyGraphical) InitializeLegacyGraphical();
            output = Path.GetFullPath((shortGraphical ? "build/renewal-short-ui/" : legacyGraphical ? "build/legacy-interaction-ui/" : "build/renewal-ordinary-ui/") + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            previousStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            run = kissHandoffOnly ? 2 : 0;
            successfulRuns = 0; failedTouch = pausedOnce = false; results.Clear();
            phase = 0; lastFrame = -1; stageCount = 0; acceptedInputs = voiceScenes = retries = 0;
            choiceObservedAt = 0;
            heardVoice = false; lastVoiceDriver = null;
            demo = null; currentOwner = null; stopping = cancelledOnce = held = false; failure = null;
            positions.Clear();
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies();
            Application.logMessageReceived += OnLog;
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 2400;
                EditorApplication.update += Tick;
            }
            else if (change == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= OnLog;
                if (legacyGraphical) RestoreLegacyGraphicalEnvironment();
                EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                {
                    passed = failure == null, failure, shortGraphical, shortRuns, hairDiagnostics, legacyGraphical, legacyRuns, stageCount, acceptedInputs, cancelledOnce, voiceScenes, heardVoice, retries,
                    run, successfulRuns, failedTouch, pausedOnce, kissAttempts, kissChains, results,
                    scope = shortGraphical ? ShortScope : legacyGraphical ? LegacyScope : "Seeded ordinary DateSession stage14 (success fixture Feeling255/ability255), original t912 object4, t051 model/camera preparation, actual animated screen hits and original voice subscenes. Checks transaction isolation/codec; does not claim natural Date entry or full-date publication."
                }, Formatting.Indented));
                Debug.Log((failure == null ? "LOVEPLUS_RENEWAL_ORDINARY_UI_OK: " : "LOVEPLUS_RENEWAL_ORDINARY_UI_FAILED: " + failure) + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                if (failure != null) throw new InvalidOperationException(failure);
                if (lastFrame == Time.frameCount) return;
                lastFrame = Time.frameCount;
                Require(EditorApplication.timeSinceStartup < deadline, "Ordinary UI timed out at phase " + phase + " run " + run);
                if (demo == null) demo = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (demo == null || !Get<bool>("demoInitialized")) return;
                var persistent = Get<LovePlusPersistentSession>("persistentSession");
                if (phase == 0)
                {
                    Call("StopOriginalScenario", true);
                    persistent.StartNewGame();
                    persistent.Progression.OpeningProfile.SetRoomStyle(2);
                    persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                    persistent.Progression.FriendMode.Complete(0);
                    persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0), persistent.Progression.Calendar.OriginalDate);
                    LovePlusLoverActivityStatistics.InitializeNewRelationship(persistent.ScenarioState);
                    LovePlusRenewalRomanticStatistics.InitializeNewRelationship(persistent.ScenarioState, 0);
                    persistent.StoryMode.CompleteFriendMode();
                    var document = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                        1, DateTimeOffset.UnixEpoch, persistent.StoryMode);
                    document.progression.profile_confession_date = new DateTime(2012, 4, 9).ToString("O");
                    new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(persistent.SlotName, document);
                    Require(persistent.TryLoad(), "Ordinary boundary fixture did not load.");
                    durableBefore = PersistentSnapshot(persistent);
                    File.WriteAllText(Path.Combine(output, "durable-before.json"), durableBefore);
                    BeginWarmup();
                    return;
                }
                var driver = Get<ScenarioRuntimeDriver>("scenarioDriver");
                var runtime = driver?.Runtime;
                Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, runtime?.Error?.ToString() ?? "Scenario faulted.");
                if (phase == 6)
                {
                    CaptureHairDiagnostics(); EndRun(); Finish(); return;
                }
                if (phase == 1)
                {
                    var fashion = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                    if (fashion.IsAppearanceLoading || runtime?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
                    if (!fashion.HasLoadedExternalModel) { Call("OnScenarioAdvance"); return; }
                    ordinaryScene = shortGraphical ? LoadShortGraphicalScene() : legacyGraphical ? LoadLegacyGraphicalScene() :
                        LovePlusScenarioPlayerLoader.LoadRoute(Get<LovePlusContentScanResult>("scriptBankScan"),
                        Get<LovePlusScenarioPlayerCatalogDocument>("scriptBankCatalog"), 0x1403900001010000UL);
                    motionPreparation = fashion.PrepareScenarioMotionsAsync(ordinaryScene.ScenarioObject);
                    driver.SetPaused(true);
                    phase = 2;
                    return;
                }
                if (phase == 2)
                {
                    if (!motionPreparation.IsCompleted) return;
                    if (motionPreparation.IsFaulted) throw motionPreparation.Exception;
                    PrepareOrdinary(persistent);
                    if (legacyGraphical) PrepareLegacyGraphicalFixture();
                    phase = 5;
                    return;
                }
                if (phase == 5)
                {
                    var model = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                    if (model.IsAppearanceLoading) return;
                    var visible = Get<LovePlusFashionPresentationController>("fashionPresentation").CaptureVisibleCoordinateAppearance(0);
                    Require(visible != null && visible.IsValid && model.HasLoadedExternalModel,
                        "Prepared real date outfit did not become a valid visible model.");
                    File.WriteAllText(Path.Combine(output, "run-" + run + "-visible-appearance.json"), JsonConvert.SerializeObject(visible, Formatting.Indented));
                    if (hairDiagnostics)
                    {
                        Get<LovePlusCameraPresentationController>("cameraPresentation").SetCamera(17);
                        phase = 6; return;
                    }
                    StartOrdinaryRuntime(); phase = 7; return;
                }
                if (phase == 7)
                {
                    // Native33 commits the actual outfit asynchronously. Its
                    // resource callback can finish before the model skeleton;
                    // don't start t912 and capture collision bones in between.
                    var model = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                    if (model.IsAppearanceLoading) return;
                    Require(model.HasLoadedExternalModel &&
                        Get<LovePlusFashionPresentationController>("fashionPresentation").CaptureVisibleCoordinateAppearance(0).IsValid,
                        "Native33 completed without a valid original model.");
                    AssertDurableUnchanged(persistent, "after actual native33 presentation");
                    if (legacyGraphical) BeforeLegacyGraphicalStart();
                    if (shortGraphical) BeforeShortGraphicalStart();
                    Require(runtime.PendingTicket?.Label == "ordinary test model publication",
                        "The Date stage did not retain its model preparation wait.");
                    driver.ResumePending();
                    phase = 3;
                    return;
                }
                AssertDurableUnchanged(persistent, "active ordinary interaction");
                if (legacyGraphical) { TickLegacyGraphical(runtime); return; }
                if (shortGraphical) { TickShortGraphical(runtime); return; }
                var voiceDriver = Get<ScenarioRuntimeDriver>("loverRenewalVoiceDriver");
                if (voiceDriver != null && !ReferenceEquals(voiceDriver, lastVoiceDriver))
                { lastVoiceDriver = voiceDriver; voiceScenes++; }
                if (voiceDriver != null && Get<UnityScenarioPresentationSink>("scenarioPresentation").IsVoiceSequencePlaying) heardVoice = true;
                var host = Get<LovePlusLoverSkinshipHost>("loverRenewalHost");
                var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
                var touch = Get<LovePlusRenewalTouchOwner>("loverRenewalTouch");
                if (phase == 4)
                {
                    input.FeedEditorSample(true, false, lastPoint);
                    Require(JsonConvert.SerializeObject(touch.Snapshot) == pauseSnapshot, "Paused ordinary input advanced the owner.");
                    if (++pauseFrames < 10) return;
                    pausedOnce = true;
                    Call("SetLoverRenewalPaused", false);
                    Call("StopOriginalScenario", true); // normal scene interruption disposes the real pointer owner
                    Require(Get<LovePlusLoverSkinshipHost>("loverRenewalHost") == null && !input.Active,
                        "Interrupted ordinary interaction retained its pointer or presentation owner.");
                    Require(date.CompletedStages == 0, "Interrupted ordinary interaction completed a stage.");
                    Require(PersistentSnapshot(persistent) == durableBefore, "Cancellation published partial ordinary state.");
                    cancelledOnce = true;
                    EndRun(); run = 1; BeginWarmup(); return;
                }
                if (host != null && input != null && input.Active)
                {
                    Require(!host.Tutorial, "Ordinary UI unexpectedly entered tutorial mode.");
                    input.SetEditorSamples(true);
                    if (run == 0 && touch != null)
                    {
                        pauseSnapshot = JsonConvert.SerializeObject(touch.Snapshot);
                        Call("SetLoverRenewalPaused", true);
                        pauseFrames = 0; phase = 4; return;
                    }
                    DriveInput(host, input);
                }
                if (runtime?.Status == ScenarioRuntimeStatus.Completed)
                {
                    date.CompleteStage(runtime);
                    Require(date.CompletedStages == 1, "Original VM END did not close its ordinary stage.");
                    results.Add(new { run, touchResult, romanticResult, kissResult, producedHearts, kissAttempts, kissChains,
                        feeling = date.Progression.LoverMode.Feeling, stage = date.Date.Stage });
                    Capture("run-" + run + "-completed");
                    if (run == 1)
                    {
                        Require(touchResult == 1 && romanticResult == 0 && kissResult == 0,
                            "Untouched ordinary stage did not take its original failure branch.");
                        failedTouch = true; EndRun(); run = 2; BeginWarmup(); return;
                    }
                    if (touchResult != 2 || kissResult == 0)
                    {
                        Require(++retries <= 3, "Ordinary interaction did not succeed after three physical input retries.");
                        EndRun(); BeginWarmup(); return;
                    }
                    Require(romanticResult == 2 && kissResult == 2 && producedHearts > 0 && kissAttempts >= producedHearts,
                        "Ordinary physical inputs did not spend the hearts actually earned by the live romantic gauge: " + JsonConvert.SerializeObject(results.Last()));
                    Require(LovePlusRenewalKissStatistics.TryReadTotal(date.State, out var totalKisses) && totalKisses == kissAttempts &&
                        LovePlusRenewalKissStatistics.TryReadChainTotals(date.State, out var totalChains, out _) && totalChains == (kissChains > 0 ? 1 : 0) &&
                        LovePlusRenewalRomanticStatistics.TryReadTotal(date.State, 0, out var totalRomantic) && totalRomantic == 1,
                        "Ordinary actual attempts/chain/romantic completion statistics differ from their owners.");
                    var history = new LovePlusLoverDateArchiveHistory(date.State);
                    Require(history.IsAvailable && history.CountRecent(1, date.Entry.ExecutedAt, 10) == 1 &&
                        history.CountRecent(2, date.Entry.ExecutedAt, 10) == 0,
                        "Ordinary Kiss completion did not record exactly its native category1 history.");
                    successfulRuns++;
                    // Serialize the completed interaction transaction separately.
                    // Its containing date has NOT reached its publication boundary.
                    var document = LovePlusSaveCodec.Capture(date.Progression, date.State, 1, DateTimeOffset.UnixEpoch);
                    var transactionStore = new LovePlusJsonSaveStore(Path.Combine(output, "completed-transaction"));
                    transactionStore.Save("ordinary", document);
                    var restored = LovePlusSaveCodec.Restore(transactionStore.Load("ordinary"));
                    Require(JsonConvert.SerializeObject(restored.ScenarioState.CaptureSnapshot()) == JsonConvert.SerializeObject(date.State.CaptureSnapshot()),
                        "Completed ordinary transaction lost native values through the save codec.");
                    Require(PersistentSnapshot(persistent) == durableBefore && persistent.TryLoad() && PersistentSnapshot(persistent) == durableBefore,
                        "A completed interaction published an incomplete date or changed its durable checkpoint.");
                    Require(acceptedInputs > 5 && voiceScenes > 0 && heardVoice &&
                        (kissHandoffOnly || cancelledOnce && failedTouch && pausedOnce),
                        "Ordinary presentation coverage was incomplete.");
                    EndRun();
                    if (!kissHandoffOnly && successfulRuns < 2) { run++; BeginWarmup(); return; }
                    Finish(); return;
                }
                if (EditorApplication.timeSinceStartup < nextDialogue) return;
                nextDialogue = EditorApplication.timeSinceStartup + 0.2;
                if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
                else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    if (kissHandoffOnly)
                    {
                        if (choiceObservedAt == 0) choiceObservedAt = EditorApplication.timeSinceStartup;
                        Require(EditorApplication.timeSinceStartup - choiceObservedAt < 5,
                            "Kiss choice did not expose a usable button and resume the scene.");
                    }
                    var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                        .FirstOrDefault(value => value.name == "Scenario Choice 1" && value.IsActive() && value.IsInteractable());
                    if (button != null) ClickVisibleChoice(button);
                }
                else choiceObservedAt = 0;
            }
            catch (Exception error)
            {
                if (failure == null) failure = error.ToString();
                File.WriteAllText(Path.Combine(output, "first-failure.txt"), failure);
                Debug.LogError("LOVEPLUS_INTERACTION_FIRST_FAILURE: " + failure);
                if (legacyGraphical && demo != null) Call("DisposeLoverDateSkinshipResources");
                EndRun(); Finish();
            }
        }

        private static void AssertDurableUnchanged(LovePlusPersistentSession persistent, string boundary)
        {
            var actual = PersistentSnapshot(persistent);
            if (actual == durableBefore) return;
            File.WriteAllText(Path.Combine(output, "durable-after.json"), actual);
            var differences = new List<string>();
            CollectDifferences(JToken.Parse(durableBefore), JToken.Parse(actual), "$", differences);
            throw new InvalidOperationException("Partial ordinary interaction changed durable player state at " + boundary + ": " +
                string.Join("; ", differences.Take(20)));
        }

        private static void CollectDifferences(JToken before, JToken after, string path, List<string> differences)
        {
            if (JToken.DeepEquals(before, after)) return;
            if (before is JObject a && after is JObject b)
            {
                foreach (var key in a.Properties().Select(value => value.Name).Union(b.Properties().Select(value => value.Name)))
                    CollectDifferences(a[key], b[key], path + "." + key, differences);
            }
            else if (before is JArray x && after is JArray y && x.Count == y.Count)
            {
                for (var index = 0; index < x.Count; index++) CollectDifferences(x[index], y[index], path + "[" + index + "]", differences);
            }
            else differences.Add(path + ": " + before?.ToString(Formatting.None) + " -> " + after?.ToString(Formatting.None));
        }

        private static string PersistentSnapshot(LovePlusPersistentSession persistent) => JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode));

        private static void BeginWarmup()
        {
            var catalog = Get<LovePlusScenarioPlayerCatalogDocument>("scriptBankCatalog");
            Set("selectedScriptBankEntry", catalog.RequireEntry("script/t051"));
            Set("scriptBankObjectIndex", 0); Set("scriptBankEntrySelector", 0);
            Get<LovePlusFashionPresentationController>("fashionPresentation").InitializeCharacter(0);
            Call("StartScriptBankReplay", null, null);
            currentOwner = null; positions.Clear(); held = false;
            touchResult = romanticResult = kissResult = 0; producedHearts = kissAttempts = kissChains = 0;
            phase = 1;
        }

        private static void PrepareOrdinary(LovePlusPersistentSession persistent)
        {
            // Keep the actual t051 model, camera and animation owners. Only its
            // paused VM is replaced; no tutorial scene/state initializes M4.
            var previous = Get<ScenarioRuntimeDriver>("scenarioDriver");
            Call("UnsubscribeScenarioDebugTrace"); Call("UnsubscribeScenarioDriver", previous);
            Set("scenarioDriver", null);
            UnityEngine.Object.Destroy(previous);
            Call("HideScenarioDialogue");
            persistent.AbortEvent(); // t051 prepared presentation only; its replay VM was discarded
            AssertDurableUnchanged(persistent, "after t051 before date clone");
            var snapshot = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch);
            var transaction = LovePlusSaveCodec.Restore(snapshot);
            // Eligible ordinary success fixture. At fresh Feeling128 the
            // original budget3/initial10 cannot reach its100-point threshold
            // through the available model regions. Do not alter those rules.
            if (run >= 2) transaction.Progression.LoverMode.ApplyClockFeeling(255);
            var scheduled = new DateTime(2012, 4, 15, 12, 0, 0);
            var appointments = transaction.Progression.LoverMode.Appointments;
            appointments.BeginDraft(0); appointments.SelectDate(scheduled); appointments.SelectSpot(201); appointments.CommitDraft(false);
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(transaction.ScenarioState).Set(axis, 255);
            date = new LovePlusLoverDateSession(transaction.ScenarioState, transaction.Progression,
                new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14),
                LovePlusLoverDateEntryContext.FromMainDateTask(appointments, scheduled), LovePlusFriendConditionDatabase.LoadFromResources(),
                new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                    { requests = Array.Empty<LovePlusLoverDateMailRequests.Request>() }), _ => false, (spot, clock) => false);
            date.Date.SetPart(14);
            date.Date.SetSelectedSkills(new[] { 24, 20, 28 });
            date.Date.SetResolvedBackground(Get<LovePlusBackgroundPresentationController>("backgroundPresentation").CurrentScriptBackground);
            Set("activeScenarioState", date.State);
            var fashion = Get<LovePlusFashionPresentationController>("fashionPresentation");
            fashion.ApplyDateOutfit(0, date.Outfit.Prepared);
            fashion.Commit(0);
            AssertDurableUnchanged(persistent, "after date outfit commit");
        }

        private static void StartOrdinaryRuntime()
        {
            var commands = (NativeCommandRegistry)Call("CreateScriptBankScenarioCommands", ordinaryScene.Presentations, "t912", false);
            var driver = demo.gameObject.AddComponent<ScenarioRuntimeDriver>();
            Set("scenarioDriver", driver);
            var completion = new ScenarioTicketCompletionSet(Get<UnityScenarioPresentationSink>("scenarioPresentation"),
                Get<UnityScenarioAudioSink>("audioPresentation"), Get<UnityScenarioTouchSink>("touchPresentation"),
                Get<LovePlusBackgroundPresentationController>("backgroundPresentation"),
                Get<LovePlusEventSpritePresentationController>("eventSpritePresentation"),
                Get<UnityScenarioScreenSink>("screenPresentation"),
                (IScenarioTicketCompletionSource)typeof(LovePlusDemoBootstrap).GetProperty("AllPresentationBarrier", Private).GetValue(demo));
            driver.Initialize(date.State, commands,
                new SceneDataPresentationDispatchHandler(ordinaryScene.Presentations, Get<UnityScenarioPresentationSink>("scenarioPresentation")),
                ordinaryScene.Scripts, completion);
            Call("ConfigureLoverDateSkinshipRuntime", date, commands);
            var interaction = Get<LovePlusLoverDateSkinshipSession>("renewalDateInteraction");
            freeTime = new LovePlusLoverFreeTimeSession((owner, generation) => { }, generation => { });
            date.BindStage(commands, driver.Runtime, _ => throw new InvalidOperationException("Unexpected date preparation"),
                _ => { }, _ => { }, freeTime, interaction.Process);
            driver.Faulted += error => { failure = error.ToString(); Finish(); };

            // The warmup supplies the rendered model. Publish the original
            // native33 in the real Date VM and keep its root alive through t912.
            const uint waitForModel = 65000;
            commands.Register(waitForModel, _ => ScenarioCommandResult.Suspended(
                new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "ordinary test model publication")));
            var original = ordinaryScene.ScenarioObject;
            var originalEntry = original.RequireEntryBySelector(0);
            var prepare = new ScenarioBasicBlock
            {
                label = "prepare_test_model", offset = -1,
                operations = new[]
                {
                    LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(33, (uint)date.Progression.LoverMode.GirlId),
                    LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call((int)waitForModel)
                },
                state_out = new ScenarioBlockState
                {
                    accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                    condition_flag = new ScenarioExpression { kind = "constant", value = 0 }
                },
                terminator = new ScenarioTerminator { op = "jump", target = originalEntry.target }
            };
            var stage = new ScenarioObjectIr
            {
                index = original.index, route = original.route, local_storage_size = original.local_storage_size,
                local_descriptors = original.local_descriptors, auxiliary_descriptors = original.auxiliary_descriptors,
                entry_points = original.entry_points.Select(entry => entry == originalEntry
                    ? new ScenarioEntryPoint { index = entry.index, selector = entry.selector, target = prepare.label, code_offset = -1 }
                    : entry).ToArray(),
                blocks = new[] { prepare }.Concat(original.blocks).ToArray()
            };
            driver.StartScenario(stage);
            Require(Get<LovePlusLegacySkinshipResources>("renewalDateLegacy").Ready,
                "Actual native33 did not load the seeded ordinary stage's legacy resources.");
        }

        private static void OnLog(string message, string stack, LogType kind)
        {
            if (failure == null && (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert))
                failure = "Unity " + kind + ": " + message + "\n" + stack;
        }

        private static void EndRun()
        {
            if (demo != null) Call("DisposeLoverRenewalSkinship");
            date?.Dispose(); freeTime?.Dispose(); date = null; freeTime = null;
        }

        private static void CaptureHairDiagnostics()
        {
            // Establish the offscreen viewport before taking reversible probes;
            // first publication may update native camera/material bindings.
            Capture("hair-viewport-warmup");
            var visual = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").ActiveVisual;
            var renderers = UnityEngine.Object.FindObjectsOfType<Renderer>().Where(value => value.enabled && value.gameObject.activeInHierarchy).ToArray();
            var materials = renderers.SelectMany(value => value.sharedMaterials).Where(value =>
                value != null && value.shader.name == "LovePlus/Character Unlit Hair").Distinct().ToArray();
            Require(materials.Length > 0, "Hair geometry diagnostic has no actual original hair material.");
            File.WriteAllText(Path.Combine(output, "hair-geometry.json"), JsonConvert.SerializeObject(renderers.Select(value => new
            {
                value.name, value.enabled, hierarchy = value.transform.root.name, localToWorld = value.transform.localToWorldMatrix.ToString(),
                materials = value.sharedMaterials.Select(material => new
                {
                    material.name, shader = material.shader.name, material.renderQueue,
                    sourceModel = material.GetTag("LovePlusSourceModel", false),
                    sourcePackage = material.GetTag("LovePlusSourcePackage", false),
                    sourceSlot = material.GetTag("LovePlusSourceMaterial", false),
                    alpha = material.HasProperty("_NativeAlphaTest") ? material.GetFloat("_NativeAlphaTest") : -9,
                    ztest = material.HasProperty("_NativeZTest") ? material.GetFloat("_NativeZTest") : -9,
                    zwrite = material.HasProperty("_NativeZWrite") ? material.GetFloat("_NativeZWrite") : -9,
                    texture = material.mainTexture?.name,
                    cull = material.HasProperty("_NativeCull") ? material.GetFloat("_NativeCull") : -9,
                    stencil = material.HasProperty("_NativeStencilCompare") ? material.GetFloat("_NativeStencilCompare") : -9
                }),
                bones = value is SkinnedMeshRenderer skin ? skin.bones.Select(bone => new
                    { bone.name, position = bone.position.ToString(), scale = bone.lossyScale.ToString() }).ToArray() : null
            }), Formatting.Indented));
            var properties = new[] { "_NativeZTest", "_NativeAlphaTest", "_NativeSrcBlend", "_NativeDstBlend", "_NativeCull", "_HairCameraOffset" };
            var originals = materials.Select(value => properties.Select(value.GetFloat).ToArray()).ToArray();
            var queues = materials.Select(value => value.renderQueue).ToArray();
            var sortingOrders = renderers.Select(value => value.sortingOrder).ToArray();
            var textureTransforms = materials.Select(value => value.GetVector("_MainTex_ST")).ToArray();
            var restoreIndex = 0;
            void Restore()
            {
                for (var i = 0; i < renderers.Length; i++) renderers[i].sortingOrder = sortingOrders[i];
                for (var i = 0; i < materials.Length; i++)
                {
                    for (var j = 0; j < properties.Length; j++) materials[i].SetFloat(properties[j], originals[i][j]);
                    materials[i].renderQueue = queues[i];
                    materials[i].SetVector("_MainTex_ST", textureTransforms[i]);
                }
                Capture("hair-control-" + (++restoreIndex));
            }
            try
            {
                void RecordCamera(Camera camera)
                {
                    if (camera != Get<Camera>("worldCamera")) return;
                    File.WriteAllText(Path.Combine(output, "hair-camera.json"), JsonConvert.SerializeObject(new
                    {
                        position = camera.transform.position.ToString("F7"),
                        forward = camera.transform.forward.ToString("F7"),
                        camera.nearClipPlane, camera.farClipPlane, camera.fieldOfView, camera.aspect,
                        view = camera.worldToCameraMatrix.ToString("F7"),
                        clipRange = materials[0].GetVector("_NativeCharacterClipRange").ToString("F7"),
                        clipPlane = materials[0].GetVector("_NativeCharacterClipPlane").ToString("F7")
                    }, Formatting.Indented));
                }
                Camera.onPreCull += RecordCamera;
                try { Capture("hair-0-original"); }
                finally { Camera.onPreCull -= RecordCamera; }
                void LastHair(Camera camera)
                {
                    if (camera != Get<Camera>("worldCamera")) return;
                    foreach (var material in materials) { material.SetFloat("_NativeZTest", 8); material.renderQueue = 4000; }
                    foreach (var renderer in renderers.Where(value => value.sharedMaterials.Any(materials.Contains))) renderer.sortingOrder = 32700;
                }
                // Native submission establishes queues in onPreCull. Register
                // after it so this diagnostic really draws the hair last.
                Camera.onPreCull += LastHair;
                try { Capture("hair-1-depth-always-last"); }
                finally { Camera.onPreCull -= LastHair; Restore(); }
                foreach (var material in materials)
                {
                    material.SetFloat("_NativeAlphaTest", 0); material.SetFloat("_NativeSrcBlend", 1);
                    material.SetFloat("_NativeDstBlend", 0);
                }
                Capture("hair-2-no-alpha-rejection"); Restore();
                foreach (var material in materials) material.SetFloat("_NativeCull", 0);
                Capture("hair-3-cull-off"); Restore();
                foreach (var material in materials) material.SetFloat("_HairCameraOffset", 0);
                Capture("hair-4-no-camera-offset"); Restore();
                foreach (var material in materials) material.SetVector("_MainTex_ST", new Vector4(1, -1, 0, 1));
                Capture("hair-6-flip-v-probe"); Restore();
                var hidden = renderers.Where(value => value.sharedMaterials.Any(material =>
                    material != null && material.GetTag("LovePlusSourceModel", false).Length > 0) &&
                    !value.name.StartsWith("hair::", StringComparison.Ordinal)).ToArray();
                var hiddenRendering = hidden.Select(renderer => renderer.forceRenderingOff).ToArray();
                try
                {
                    //Renderer.enabled invalidates Unity's cached skin when
                    //toggled during same-frame Camera.Render diagnostics.
                    foreach (var renderer in hidden) renderer.forceRenderingOff = true;
                    Capture("hair-7-isolated-geometry");
                }
                finally { for (var i = 0; i < hidden.Length; i++) hidden[i].forceRenderingOff = hiddenRendering[i]; }
                Capture("hair-control-visibility");
                void WithoutClip(Camera camera)
                {
                    if (camera != Get<Camera>("worldCamera")) return;
                    foreach (var material in materials) material.SetVector("_NativeCharacterClipRange", Vector4.zero);
                }
                Camera.onPreCull += WithoutClip;
                try { Capture("hair-8-without-character-clip"); }
                finally { Camera.onPreCull -= WithoutClip; }
                Capture("hair-control-clipping");
                // Diagnose procedural matrices independently of material/depth.
                // Freeze and restore both caches in the same frame; no solver
                // step, random draw or original animation channel is changed.
                var matrixOwners = UnityEngine.Object.FindObjectsOfType<LovePlus.Models.LovePlusNativeBoneMatrices>();
                var caches = matrixOwners.Select(owner => new
                {
                    owner,
                    worlds = (Dictionary<Transform, Matrix4x4>)typeof(LovePlus.Models.LovePlusNativeBoneMatrices)
                        .GetField("worlds", Private).GetValue(owner),
                    locals = (Dictionary<Transform, Matrix4x4>)typeof(LovePlus.Models.LovePlusNativeBoneMatrices)
                        .GetField("locals", Private).GetValue(owner)
                }).Select(value => new { value.owner, value.worlds, value.locals,
                    savedWorlds = new Dictionary<Transform, Matrix4x4>(value.worlds),
                    savedLocals = new Dictionary<Transform, Matrix4x4>(value.locals) }).ToArray();
                try
                {
                    foreach (var owner in matrixOwners) { owner.ResetPose(); owner.Publish(); }
                    Capture("hair-9-animation-without-procedural-matrices");
                }
                finally
                {
                    foreach (var cache in caches)
                    {
                        cache.worlds.Clear(); cache.locals.Clear();
                        foreach (var pair in cache.savedWorlds) cache.worlds.Add(pair.Key, pair.Value);
                        foreach (var pair in cache.savedLocals) cache.locals.Add(pair.Key, pair.Value);
                        cache.owner.Publish();
                    }
                }
                Capture("hair-5-restored-control");
                // Export the actual submitted skin inputs, rather than infer
                // a geometry fault from the lighting-only palette checks.
                var skins = UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>(true)
                    .Where(value => value.sharedMesh != null && value.bones.Length > 0).ToArray();
                float[] Matrix(Matrix4x4 value) => Enumerable.Range(0, 16).Select(i => value[i]).ToArray();
                float[] Point(Vector3 value) => new[] { value.x, value.y, value.z };
                File.WriteAllText(Path.Combine(output, "hair-skin-inputs.json"), JsonConvert.SerializeObject(skins.Select(skin => new
                {
                    skin.name, skin.enabled, active = skin.gameObject.activeInHierarchy,
                    owner = skin.transform.root.name, world = Matrix(skin.localToWorldMatrix),
                    source = skin.sharedMaterials.Select(m => m?.GetTag("LovePlusSourceModel", false)).ToArray(),
                    bones = skin.bones.Select(b => b == null ? null : Matrix(b.localToWorldMatrix)).ToArray(),
                    bindposes = skin.sharedMesh.bindposes.Select(Matrix).ToArray(),
                    vertices = skin.sharedMesh.vertices.Select(Point).ToArray(),
                    weights = skin.sharedMesh.boneWeights.Select(w => new
                    {
                        indices = new[] { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 },
                        values = new[] { w.weight0, w.weight1, w.weight2, w.weight3 }
                    }).ToArray(),
                    triangles = skin.sharedMesh.triangles
                }), Formatting.None));
                Require(File.ReadAllBytes(Path.Combine(output, "hair-0-original.png")).SequenceEqual(
                    File.ReadAllBytes(Path.Combine(output, "hair-5-restored-control.png"))),
                    "Hair differential probes did not restore the exact same-frame original render.");
                Debug.Log("LOVEPLUS_HAIR_GEOMETRY_DIAGNOSTICS_READY: " + output);
            }
            finally
            {
                Restore();
            }
        }

        private static void DriveInput(LovePlusLoverSkinshipHost host, UnityRenewalSkinshipInput input)
        {
            var touch = Get<LovePlusRenewalTouchOwner>("loverRenewalTouch");
            var romantic = Get<LovePlusRenewalTutorialRomanticSession>("loverRenewalRomantic");
            var kiss = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
            var owner = (object)touch ?? romantic ?? (object)kiss;
            if (owner != currentOwner)
            {
                currentOwner = owner; lastKissState = -1; holdingSeconds = releaseSeconds = kissSeconds = 0; regionIndex = 0; held = false;
                positions.Clear(); beforeGauge = romantic?.Gauge ?? 0;
                beforeRemaining = romantic?.RemainingSeconds ?? 0; nextRomanticLog = 59;
                if (owner != null)
                {
                    stageCount++; Capture("stage-" + stageCount + "-" + host.Stage);
                    if (touch != null) touch.AcceptedInput += () =>
                    {
                        acceptedInputs++;
                        Debug.Log("LOVEPLUS_RENEWAL_UI_TOUCH: " + JsonConvert.SerializeObject(touch.Snapshot));
                    };
                    if (touch != null) touch.Completed += result => touchResult = result;
                    if (romantic != null)
                    {
                        romantic.AcceptedInput += () => acceptedInputs++;
                        romantic.Finished += result =>
                        {
                            romanticResult = result; producedHearts = romantic.Kisses;
                            Debug.Log("LOVEPLUS_RENEWAL_ORDINARY_ROMANTIC_FINISHED: result=" + result + " hearts=" + romantic.Kisses + " gauge=" + romantic.Gauge);
                        };
                    }
                    if (kiss != null)
                    {
                        kiss.AcceptedInput += () =>
                        {
                            acceptedInputs++;
                            Debug.Log("LOVEPLUS_RENEWAL_ORDINARY_KISS_INPUT: attempts=" + kiss.AttemptCount + " round=" + kiss.Rounds + " cue=" + kiss.Cue + " scoreBefore=" + kiss.Score);
                            Capture("kiss-" + kiss.AttemptCount);
                        };
                        kiss.Finished += result => { kissResult = result; kissAttempts = kiss.AttemptCount; kissChains = kiss.ChainCount; };
                    }
                }
                input.FeedEditorSample(false, false, lastPoint);
                return;
            }
            var seconds = Time.unscaledDeltaTime;
            var press = false;
            byte region = 1;
            if (Get<string>("loverRenewalInputOwner") == null)
                press = host.InterruptEnabled && host.PersonEyes < 4 && !held;
            else if (touch != null)
            {
                region = new byte[] { 1, 2, 3, 6, 9 }[touch.Snapshot.Attempts % 5];
                // Observe the live native person-eyes meter and wait for its
                // lowest value, as the tutorial instructs. The producer keeps
                // advancing normally; neither context nor score is rewritten.
                press = run != 1 && touch.AcceptsInput && host.PersonEyes == 0 && !held && !VoiceBusy();
            }
            else if (romantic != null)
            {
                // Voice resource loading pauses the production owner. Judge
                // only processed gameplay time, not unchanged editor frames.
                var processedSeconds = beforeRemaining - romantic.RemainingSeconds;
                if (held && processedSeconds > 0)
                {
                    holdingSeconds += processedSeconds;
                    if (holdingSeconds > processedSeconds * 2 && romantic.Gauge - beforeGauge < processedSeconds * 2)
                    { regionIndex++; releaseSeconds = 0.9; holdingSeconds = 0; }
                }
                if (processedSeconds > 0)
                {
                    beforeGauge = romantic.Gauge;
                    beforeRemaining = romantic.RemainingSeconds;
                }
                if (romantic.RemainingSeconds < nextRomanticLog)
                {
                    Debug.Log("LOVEPLUS_RENEWAL_UI_ROMANTIC: region=" + romantic.HitRegion +
                        " gauge=" + romantic.Gauge + " remaining=" + romantic.RemainingSeconds +
                        " accepted=" + acceptedInputs);
                    nextRomanticLog -= 5;
                }
                region = new byte[] { 1, 2, 12, 9, 3, 6 }[regionIndex % 6];
                if (releaseSeconds > 0) releaseSeconds -= processedSeconds;
                else press = true;
            }
            else if (kiss != null)
            {
                if (kiss.NativeState == 1 && lastKissState != 1) kissSeconds = 0;
                lastKissState = kiss.NativeState;
                if (kiss.AcceptingInput && !VoiceBusy()) kissSeconds += seconds;
                region = new byte[] { 1, 10, 11, 3, 3 }[kiss.Cue];
                press = kiss.AcceptingInput && kissSeconds >= (kiss.Cue == 4 ? 2.6 : 4.6) && (kiss.Cue == 4 || !held);
            }
            var point = lastPoint;
            if (press && !TryFindPoint(input, region, romantic != null && held, out point))
            {
                // A moving heroine can temporarily occlude a volume. Continue
                // feeding real time/release samples instead of inventing a hit.
                // Romantic can use another currently visible body region;
                // kiss alternatives are the original same-input-kind regions.
                if (romantic != null) regionIndex++;
                var alternative = kiss == null ? (byte)0 :
                    region == 1 ? (byte)2 : region == 10 ? (byte)12 : region == 11 ? (byte)13 : (byte)4;
                press = alternative != 0 && TryFindPoint(input, alternative, false, out point);
                if (!press) point = lastPoint;
            }
            input.FeedEditorSample(press, !press && held, point);
            held = press; lastPoint = point;
        }

        private static bool TryFindPoint(UnityRenewalSkinshipInput input, byte region, bool moving, out Vector2 result)
        {
            var camera = Get<Camera>("worldCamera");
            var rect = camera.pixelRect;
            // Keep several real screen hits, validating each against the
            // current animated model. Re-scanning the entire viewport every
            // alternating stroke can itself produce multi-second frame gaps.
            if (!positions.TryGetValue(region, out var cached))
                positions[region] = cached = new List<Vector2>();
            foreach (var point in cached)
                if ((!moving || NativeMovementSquared(point, rect) > 9) && input.ResolveEditorRegion(point) == region)
                { result = point; return true; }
            for (var y = rect.yMin + 4; y < rect.yMax; y += 8)
            for (var x = rect.xMin + 4; x < rect.xMax; x += 8)
            {
                var point = new Vector2(x, y);
                if (moving && NativeMovementSquared(point, rect) <= 9) continue;
                if (input.ResolveEditorRegion(point) != region) continue;
                if (cached.Count == 32) cached.RemoveAt(0);
                cached.Add(point); result = point; return true;
            }
            result = lastPoint;
            return false;
        }

        private static float NativeMovementSquared(Vector2 point, Rect rect)
        {
            var delta = point - lastPoint;
            return new Vector2(delta.x * 240f / rect.width, delta.y * 320f / rect.height).sqrMagnitude;
        }

        private static bool VoiceBusy() => (bool)typeof(LovePlusDemoBootstrap).GetProperty("LoverRenewalVoiceBusy", Private).GetValue(demo);
        private static T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(demo);
        private static void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(demo, value);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethods(Private)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(demo, args);
        private static bool ClickVisibleChoice(Button button)
        {
            Canvas.ForceUpdateCanvases();
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>() != button) return false;
            pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            return true;
        }

        private static void Capture(string name)
        {
            // ScreenCapture has no backbuffer in batch mode. Render the actual
            // heroine camera, then the existing UI on the same portrait target.
            var canvas = Get<Canvas>("canvas");
            var world = Get<Camera>("worldCamera");
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera;
            var oldPlane = canvas.planeDistance; var oldActive = RenderTexture.active;
            var oldTarget = world.targetTexture; var oldAspect = world.aspect;
            var oldWorldMask = world.cullingMask;
            var uiObjects = canvas.GetComponentsInChildren<Transform>(true);
            var uiLayers = uiObjects.Select(value => value.gameObject.layer).ToArray();
            var target = new RenderTexture(720, 1280, 24);
            var pixels = new Texture2D(720, 1280, TextureFormat.RGBA32, false);
            var cameraHost = new GameObject("Ordinary UI capture", typeof(Camera));
            var camera = cameraHost.GetComponent<Camera>();
            try
            {
                camera.enabled = false; camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.Depth;
                // External heroine renderers can remain on default layer0;
                // isolate only this capture's Canvas to avoid a second model
                // rendered with the UI camera's unrelated perspective.
                camera.cullingMask = 1 << 31;
                foreach (var item in uiObjects) item.gameObject.layer = 31;
                camera.transform.position = new Vector3(0, 0, -10);
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                canvas.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
                world.targetTexture = target; world.aspect = 720f / 1280;
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                world.cullingMask &= ~(1 << 31);
                world.Render(); camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, 1280), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                world.targetTexture = oldTarget; world.aspect = oldAspect;
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                world.cullingMask = oldWorldMask;
                for (var index = 0; index < uiObjects.Length; index++) uiObjects[index].gameObject.layer = uiLayers[index];
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldPlane;
                RenderTexture.active = oldActive; camera.targetTexture = null;
                target.Release(); UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void Finish()
        {
            if (stopping) return;
            stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
        }
    }
}
