using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private const int LiveHouseSpotId = 101;
        private const int DateBenchmarkMaxSamples = 65536;
        private const int DateBenchmarkWarmupFrames = 4;
        private const int DateBenchmarkPhaseCount = 5;

        private static readonly string[] DateBenchmarkPhaseLabels =
        {
            "1. 准备与碰面(满男友力)",
            "2. LiveHouse 主场景",
            "3. 逛街与街区移动",
            "4. 餐厅点餐与进食",
            "5. 返程与告别",
        };

        private static readonly string[] DateBenchmarkGirlLabels = { "爱花", "凛子", "宁宁" };
        // Prefer Towano street/shopping spots for逛街 (avoiding 103 Arcade minigame unless only option).
        private static readonly int[] PreferredTowanoStrollSpots = { 105, 107, 108, 104, 112, 113, 102 };
        // Prefer Towano restaurants/cafes for吃饭.
        private static readonly int[] PreferredTowanoDiningSpots = { 106, 109, 110, 111, 114, 115, 116, 117 };

        private bool dateBenchmarkRunning;
        private bool dateBenchmarkFinishing;
        private bool dateBenchmarkOpenedFromDebugMenu;
        private LovePlusGameSettingsHost dateBenchmarkOriginHost;
        private LovePlusJsonSaveStore dateBenchmarkOriginalSaveStore;
        private LovePlusEventGalleryProgress dateBenchmarkOriginalEventGallery;
        private LovePlusSpecialGalleryProgress dateBenchmarkOriginalSpecialGallery;
        private LovePlusDreamGalleryProgress dateBenchmarkOriginalDreamGallery;
        private LovePlusBonusCollectionProgress dateBenchmarkOriginalBonusCollection;
        private int dateBenchmarkGirl;
        private Coroutine dateBenchmarkCoroutine;
        private GameObject dateBenchmarkHudRoot;
        private Text dateBenchmarkHudLabel;

        private double[] dateBenchmarkFrameDurations;
        private byte[] dateBenchmarkFramePhases;
        private double[] dateBenchmarkSortScratch;
        private int dateBenchmarkSampleCount;
        private long dateBenchmarkStartManagedBytes;
        private int dateBenchmarkStartGc0;
        private double dateBenchmarkStartTime;
        private int dateBenchmarkStageTransitions;

        private readonly int[] dateBenchmarkClickedAbilityGrades = new int[4];
        private bool dateBenchmarkAbilityConfirmed;
        private bool dateBenchmarkStrollRequested;
        private bool dateBenchmarkDiningRequested;
        private int dateBenchmarkStrollSpotChosen = -1;
        private int dateBenchmarkDiningSpotChosen = -1;
        private int dateBenchmarkFoodOrderedId = -1;
        private int dateBenchmarkFeedingCount;
        private long dateBenchmarkFoodPressedTicketId = -1;
        private long dateBenchmarkFoodDragTicketId = -1;
        private int dateBenchmarkFoodDragStep;

        // Skinship / legacy interaction auto-driver state
        private object dateBenchmarkRenewalOwner;
        private bool dateBenchmarkRenewalHeld;
        private Vector2 dateBenchmarkRenewalLastPoint;
        private double dateBenchmarkRenewalHoldSec;
        private double dateBenchmarkRenewalReleaseSec;
        private double dateBenchmarkRenewalKissSec;
        private int dateBenchmarkRenewalLastKissState = -1;
        private int dateBenchmarkRenewalRegionIdx;
        private float dateBenchmarkRenewalBeforeGauge;
        private float dateBenchmarkRenewalProbeGauge;
        private float dateBenchmarkRenewalBeforeRem;
        private readonly Dictionary<byte, List<Vector2>> dateBenchmarkRegionPoints =
            new Dictionary<byte, List<Vector2>>();
        private readonly Dictionary<byte, double> dateBenchmarkRegionNextGridScanAt =
            new Dictionary<byte, double>();

        private UnityRenewalSkinshipInput dateBenchmarkLegacyInput;
        private bool dateBenchmarkLegacyHeld;
        private double dateBenchmarkLegacyPressedAt;
        private double dateBenchmarkLegacyNextPress;
        private Vector2 dateBenchmarkLegacyPoint;
        private int dateBenchmarkLegacyRound;

        private readonly List<Button> dateBenchmarkButtonsScratch = new List<Button>(64);
        private readonly List<RaycastResult> dateBenchmarkRaycastScratch = new List<RaycastResult>(16);

        public bool IsAutomatedDateBenchmarkRunning => dateBenchmarkRunning;

        private bool CanStartAutomatedDateBenchmark
        {
            get
            {
                if (!IsDebugModeEnabled || dateBenchmarkRunning || dateTravelDebugOriginal != null)
                    return false;
                if (!demoInitialized)
                    return false;
                if (titleRoot != null && titleRoot.activeInHierarchy)
                    return true;
                return !loverSettingsFromSkip &&
                       persistentSession?.Progression?.LoverMode?.IsActive == true &&
                       !persistentSession.Progression.IsRetrospectActive &&
                       persistentSession.CanSave &&
                       !persistentSession.HasScheduledEventCheckpoint;
            }
        }

        private int ResolveDefaultAutomatedDateBenchmarkGirl()
        {
            if (persistentSession?.Progression?.LoverMode?.IsActive == true)
                return Mathf.Clamp(persistentSession.Progression.LoverMode.GirlId, 0, 2);
            if (dateTravelDebugGirl >= 0 && dateTravelDebugGirl <= 2)
                return dateTravelDebugGirl;
            return 0;
        }

        private void StartAutomatedLiveHouseDateBenchmarkFromOverlay(
            int girl,
            bool openedFromDebugMenu,
            LovePlusGameSettingsHost originHost)
        {
            if (!CanStartAutomatedDateBenchmark) return;
            StartAutomatedLiveHouseDateBenchmark(Mathf.Clamp(girl, 0, 2), openedFromDebugMenu, originHost);
        }

        public bool StartAutomatedLiveHouseDateBenchmark(
            int girl,
            bool openedFromDebugMenu = true,
            LovePlusGameSettingsHost originHost = LovePlusGameSettingsHost.Title)
        {
            if (dateBenchmarkRunning || dateTravelDebugOriginal != null)
                return false;

            dateBenchmarkOpenedFromDebugMenu = openedFromDebugMenu;
            dateBenchmarkOriginHost = originHost;
            gameDebugHost = originHost;
            dateBenchmarkGirl = Mathf.Clamp(girl, 0, 2);

            try
            {
                if (!EnsureScriptBankCatalogLoaded())
                    throw new InvalidOperationException("原剧情资源尚未就绪。");

                CreateGameSettingsOverlay();
                settingsOverlay?.HideImmediately();
                if (originHost == LovePlusGameSettingsHost.Title)
                {
                    if (titleOptionsRoot != null) titleOptionsRoot.SetActive(false);
                }
                else
                {
                    StopLoverInventoryUi();
                    HideLoverHome();
                }

                // Spring Sunday 12:00 noon ordinary LiveHouse appointment (Spot 101, Towano)
                var clock = new DateTime(2026, 4, 19, 12, 0, 0);
                var debugCase = new LovePlusDateTravelDebugCase
                {
                    Id = "benchmark-livehouse-101",
                    Group = LovePlusDateTravelDebugCatalog.Groups[0],
                    Label = "Livehouse",
                    Spot = LiveHouseSpotId,
                    DateType = 0,
                    Month = 4,
                    Day = 19,
                    Hour = 12,
                };

                dateTravelDebugTemporaryRoot = Path.Combine(
                    Application.temporaryCachePath,
                    "LovePlusDateBenchmark",
                    Guid.NewGuid().ToString("N"));
                var tempStore = new LovePlusJsonSaveStore(Path.Combine(dateTravelDebugTemporaryRoot, "saves"));
                var testSession = persistentSession.CreateDateTravelDebugCopy(
                    tempStore,
                    debugCase,
                    dateBenchmarkGirl,
                    clock,
                    storyModeContent,
                    allowWithoutActiveLover: true);

                // Boost all 4 Boyfriend Power axes to 255 (max 6/6/6/6 hearts), top up wallet for restaurant dining,
                // and mark all tutorial pages seen on the isolated copy so tutorial modals never interrupt FPS sampling.
                var abilityState = new LovePlusPlayerAbilityState(testSession.ScenarioState);
                for (var axis = 0; axis < 4; axis++)
                    abilityState.Set(axis, 255);
                testSession.Progression.LoverMode.Wallet?.Add(500);
                var benchmarkGuide = testSession.Guide ?? LovePlusGuideState.CreateNew();
                for (var tutIdx = 0; tutIdx < LovePlusGuideState.TutorialCount; tutIdx++)
                    benchmarkGuide.MarkTutorialSeen(tutIdx);
                var savedDoc = LovePlusSaveCodec.Capture(
                    testSession.Progression,
                    testSession.ScenarioState,
                    testSession.Revision + 1,
                    storyMode: testSession.StoryMode,
                    guide: benchmarkGuide);
                savedDoc.progression.profile_confession_date = clock.AddDays(-7).ToString("O");
                tempStore.Save(testSession.SlotName, savedDoc);
                if (!testSession.TryLoad())
                    throw new InvalidOperationException("自动约会基准测试临时存档无法载入。");

                dateTravelDebugOriginal = persistentSession;
                dateBenchmarkOriginalSaveStore = saveStore;
                dateBenchmarkOriginalEventGallery = eventGalleryProgress;
                dateBenchmarkOriginalSpecialGallery = specialGalleryProgress;
                dateBenchmarkOriginalDreamGallery = dreamGalleryProgress;
                dateBenchmarkOriginalBonusCollection = bonusCollectionProgress;
                dateTravelDebugOriginalMode = activePlayMode;
                dateTravelDebugApplicationClock = applicationClock.Copy();
                dateTravelDebugOriginalSkip = skipSession;
                dateTravelDebugOriginalSkipReturn = skipReturnSession;
                dateTravelDebugGalleryRoot = gallerySaveRoot;
                dateTravelDebugClock = clock;

                saveStore = tempStore;
                eventGalleryProgress = null;
                specialGalleryProgress = null;
                dreamGalleryProgress = null;
                bonusCollectionProgress = null;
                persistentSession = testSession;
                skipSession = null;
                skipReturnSession = null;
                gallerySaveRoot = Path.Combine(dateTravelDebugTemporaryRoot, "gallery");
                Directory.CreateDirectory(gallerySaveRoot);
                RecreateStoryModeSession();
                activeOpeningProfile = testSession.Progression.OpeningProfile;
                RefreshDialogueTextResolver();

                if (dateBenchmarkFrameDurations == null || dateBenchmarkFrameDurations.Length < DateBenchmarkMaxSamples)
                {
                    dateBenchmarkFrameDurations = new double[DateBenchmarkMaxSamples];
                    dateBenchmarkFramePhases = new byte[DateBenchmarkMaxSamples];
                    dateBenchmarkSortScratch = new double[DateBenchmarkMaxSamples];
                }
                ResetDateBenchmarkRunState();

                dateBenchmarkRunning = true;
                dateBenchmarkFinishing = false;
                EnsureDateBenchmarkHud();
                dateBenchmarkHudRoot.SetActive(true);
                dateBenchmarkHudRoot.transform.SetAsLastSibling();
                dateBenchmarkHudLabel.text = "准备 LiveHouse 自动约会…";

                BeginRealtimeLoverDate(clock);
                dateBenchmarkCoroutine = StartCoroutine(RunAutomatedLiveHouseDateBenchmarkCoroutine());
                Debug.Log(
                    $"LOVEPLUS_DATE_BENCHMARK_START: spot={LiveHouseSpotId} girl={dateBenchmarkGirl} " +
                    $"clock={clock:O}");
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_DATE_BENCHMARK_START_FAILED: " + error);
                FinishDateBenchmarkIfActive("启动失败: " + error.Message);
                return false;
            }
        }

        private void ResetDateBenchmarkRunState()
        {
            dateBenchmarkSampleCount = 0;
            dateBenchmarkStartManagedBytes = 0;
            dateBenchmarkStartGc0 = 0;
            dateBenchmarkStartTime = 0.0;
            dateBenchmarkStageTransitions = 0;
            Array.Clear(dateBenchmarkClickedAbilityGrades, 0, dateBenchmarkClickedAbilityGrades.Length);
            dateBenchmarkAbilityConfirmed = false;
            dateBenchmarkStrollRequested = false;
            dateBenchmarkDiningRequested = false;
            dateBenchmarkStrollSpotChosen = -1;
            dateBenchmarkDiningSpotChosen = -1;
            dateBenchmarkFoodOrderedId = -1;
            dateBenchmarkFeedingCount = 0;
            dateBenchmarkFoodPressedTicketId = -1;
            dateBenchmarkFoodDragTicketId = -1;
            dateBenchmarkFoodDragStep = 0;
            dateBenchmarkRenewalOwner = null;
            dateBenchmarkRenewalHeld = false;
            dateBenchmarkRegionPoints.Clear();
            dateBenchmarkRegionNextGridScanAt.Clear();
            dateBenchmarkLegacyInput = null;
            dateBenchmarkLegacyHeld = false;
        }

        private void EnsureDateBenchmarkHud()
        {
            if (dateBenchmarkHudRoot != null || canvas == null) return;

            dateBenchmarkHudRoot = new GameObject(
                "Automated Date Benchmark Pill",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(GraphicRaycaster));
            var hudCanvas = dateBenchmarkHudRoot.GetComponent<Canvas>();
            hudCanvas.overrideSorting = true;
            hudCanvas.sortingOrder = 29500;

            var hudRect = (RectTransform)dateBenchmarkHudRoot.transform;
            hudRect.SetParent(canvas.transform, false);
            hudRect.anchorMin = hudRect.anchorMax = hudRect.pivot = new Vector2(0.5f, 1f);
            hudRect.anchoredPosition = new Vector2(0f, -10f);
            hudRect.sizeDelta = new Vector2(228f, 26f);

            var pillBg = dateBenchmarkHudRoot.AddComponent<Image>();
            pillBg.color = new Color32(20, 32, 36, 220);

            dateBenchmarkHudLabel = AddText(
                "Date Benchmark HUD Label",
                hudRect,
                "约会实测中…",
                9,
                Color.white,
                new Vector2(-26f, 0f),
                new Vector2(162f, 22f),
                TextAnchor.MiddleLeft);
            dateBenchmarkHudLabel.raycastTarget = false;

            LovePlusTexturedButton.Create(
                hudRect,
                uiFont,
                "Date Benchmark Stop",
                "停止",
                new Vector2(84f, 0f),
                new Vector2(48f, 20f),
                () => FinishDateBenchmarkCore(cancelled: true, failureReason: null),
                fontSize: 9);

            dateBenchmarkHudRoot.SetActive(false);
        }

        private double ResolveDateBenchmarkActionIntervalSeconds()
        {
#if UNITY_EDITOR
            var env = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_BENCHMARK_ACTION_INTERVAL");
            if (!string.IsNullOrWhiteSpace(env) &&
                double.TryParse(env, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
                parsed >= 0.02 && parsed <= 2.0)
            {
                return parsed;
            }
#endif
            return 0.24;
        }

        private byte ClassifyCurrentDateBenchmarkPhase(LovePlusLoverDateSession session)
        {
            if (session == null)
                return 4;

            var stage = session.Date.Stage;
            var destination = session.Date.Destination;
            var activeMapOpen = scriptDestinationPicker != null &&
                                loverDateMenu != null &&
                                loverDateMenu.activeInHierarchy;
            var activeMapMode = activeMapOpen ? scriptDestinationPicker.ScriptMapMode : null;

            // Phase 3: Dining (meal destination picker mode 5, food menu, 3D food model, or stages 7..9)
            if (activeMapMode == 5 ||
                loverDateFoodMenuPanel != null ||
                (stage >= 7 && stage <= 9) ||
                session.FoodManager?.FoodsetModelPresent == true)
            {
                return 3;
            }

            // Phase 0: Preparation, Boyfriend Power 6/6/6/6, meeting & arrival
            if (stage <= 4 || (stage == 5 && !activeMapOpen))
                return 0;

            // Phase 4: Evening return, farewell & settlement
            if (stage >= 20)
                return 4;

            // Phase 2: Street stroll / moving / Towano shopping extra spot
            if (activeMapOpen ||
                stage == 6 ||
                (stage >= 17 && stage <= 19) ||
                destination != LiveHouseSpotId)
            {
                return 2;
            }

            // Phase 1: LiveHouse main spot (stages 10..16 at spot 101)
            return 1;
        }

        private IEnumerator RunAutomatedLiveHouseDateBenchmarkCoroutine()
        {
            var warmupRemaining = DateBenchmarkWarmupFrames;
            var lastTimestamp = Time.realtimeSinceStartupAsDouble;
            var nextActionAt = lastTimestamp + 0.15;
            var actionInterval = ResolveDateBenchmarkActionIntervalSeconds();
            var lastObservedStage = uint.MaxValue;
            var lastProgressSignature = string.Empty;
            var lastProgressTime = lastTimestamp;
            var liveWindowStart = lastTimestamp;
            var liveWindowFrames = 0;

            while (dateBenchmarkRunning && !dateBenchmarkFinishing)
            {
                yield return null;
                if (!dateBenchmarkRunning || dateBenchmarkFinishing)
                    yield break;

                var now = Time.realtimeSinceStartupAsDouble;
                var dt = now - lastTimestamp;
                lastTimestamp = now;

                var session = loverDateSession;
                // Date naturally completed
                if (session == null && !loverDateAdvancing)
                {
                    FinishDateBenchmarkCore(cancelled: false, failureReason: null);
                    yield break;
                }

                var phaseIndex = ClassifyCurrentDateBenchmarkPhase(session);

                if (warmupRemaining > 0)
                {
                    warmupRemaining--;
                    if (warmupRemaining == 0)
                    {
                        dateBenchmarkStartTime = now;
                        dateBenchmarkStartManagedBytes = GC.GetTotalMemory(false);
                        dateBenchmarkStartGc0 = GC.CollectionCount(0);
                        liveWindowStart = now;
                        liveWindowFrames = 0;
                    }
                    continue;
                }

                if (dt > 0.0 && dateBenchmarkSampleCount < DateBenchmarkMaxSamples)
                {
                    dateBenchmarkFrameDurations[dateBenchmarkSampleCount] = dt;
                    dateBenchmarkFramePhases[dateBenchmarkSampleCount] = phaseIndex;
                    dateBenchmarkSampleCount++;
                }

                if (session != null && session.Date.Stage != lastObservedStage)
                {
                    if (lastObservedStage != uint.MaxValue)
                        dateBenchmarkStageTransitions++;
                    lastObservedStage = session.Date.Stage;
                }

                liveWindowFrames++;
                var windowElapsed = now - liveWindowStart;
                if (windowElapsed >= 0.45 && dateBenchmarkHudLabel != null)
                {
                    var liveFps = liveWindowFrames / windowElapsed;
                    var shortPhase = phaseIndex switch
                    {
                        0 => "1.满男友力碰面",
                        1 => "2.LiveHouse",
                        2 => "3.街区逛街",
                        3 => "4.餐厅进食",
                        _ => "5.返程告别",
                    };
                    dateBenchmarkHudLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} | {1:F0} FPS",
                        shortPhase,
                        liveFps);
                    liveWindowStart = now;
                    liveWindowFrames = 0;
                }

                if (dateBenchmarkSampleCount >= DateBenchmarkMaxSamples)
                {
                    FinishDateBenchmarkCore(cancelled: false, failureReason: $"已达采样帧上限 ({DateBenchmarkMaxSamples} 帧)");
                    yield break;
                }

                var runtime = scenarioDriver?.Runtime;
                var signature = string.Concat(
                    session != null ? session.Date.Stage.ToString(CultureInfo.InvariantCulture) : "end",
                    ":",
                    runtime != null ? runtime.Status.ToString() : "none",
                    ":",
                    runtime?.PendingTicket != null ? runtime.PendingTicket.Id.ToString(CultureInfo.InvariantCulture) : "0",
                    ":",
                    loverDateFreeTimePanel?.Root != null && loverDateFreeTimePanel.Root.activeInHierarchy ? "ft" : "-",
                    ":",
                    loverDateMenu != null && loverDateMenu.activeInHierarchy ? "map" : "-",
                    ":",
                    townMapSelection != null ? townMapSelection.Spot.ToString(CultureInfo.InvariantCulture) : "-",
                    ":",
                    townMapOverlay != null && townMapOverlay.activeInHierarchy ? "ov" : "-");
                if (!string.Equals(signature, lastProgressSignature, StringComparison.Ordinal))
                {
                    lastProgressSignature = signature;
                    lastProgressTime = now;
                }
                else if (now - lastProgressTime > 28.0)
                {
                    Debug.LogWarning("LOVEPLUS_DATE_BENCHMARK_WATCHDOG: state=" + signature);
                    FinishDateBenchmarkCore(cancelled: false, failureReason: "等待交互超时自动收束 (" + signature + ")");
                    yield break;
                }

                // Continuous per-frame touch / skinship drivers when active
                if (TryDriveDateBenchmarkLegacySkinship(now))
                {
                    lastProgressTime = now;
                    continue;
                }
                if (TryDriveDateBenchmarkRenewalSkinship())
                {
                    lastProgressTime = now;
                    continue;
                }

                if (now < nextActionAt)
                    continue;
                nextActionAt = now + actionInterval;

                if (TryStepDateBenchmarkUi(session, runtime))
                    lastProgressTime = now;
            }
        }

        private bool TryStepDateBenchmarkUi(LovePlusLoverDateSession session, ScenarioRuntime runtime)
        {
            if (session == null || startupSequence?.Phase == LovePlusStartupPhase.Loading)
                return false;

            CollectInteractableBenchmarkButtons(dateBenchmarkButtonsScratch);

            // 1. Any active InformationDialog (e.g. Town Map place confirmation or acknowledgment popup)
            if (townMapOverlay != null && townMapOverlay.activeInHierarchy)
            {
                var mapConfirm = FindButtonByName(dateBenchmarkButtonsScratch, "Information Confirm");
                if (mapConfirm != null && ClickBenchmarkButton(mapConfirm))
                {
                    if (townMapSelection != null)
                    {
                        var mapMode = scriptDestinationPicker?.ScriptMapMode;
                        if (mapMode == 5)
                        {
                            dateBenchmarkDiningSpotChosen = townMapSelection.Spot;
                            dateBenchmarkDiningRequested = true;
                        }
                        else
                        {
                            dateBenchmarkStrollSpotChosen = townMapSelection.Spot;
                            dateBenchmarkStrollRequested = true;
                        }
                    }
                    return true;
                }
            }

            var infoDialog = canvas != null
                ? canvas.GetComponentInChildren<LovePlusInformationDialog>(false)
                : null;
            if (infoDialog != null)
            {
                if (infoDialog.CancelButton != null &&
                    infoDialog.CancelButton.IsActive() &&
                    infoDialog.CancelButton.IsInteractable() &&
                    infoDialog.transform.parent != null &&
                    infoDialog.transform.parent.name.IndexOf("Tutorial", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (ClickBenchmarkButton(infoDialog.CancelButton))
                        return true;
                }
                if (infoDialog.ConfirmButton != null &&
                    infoDialog.ConfirmButton.IsActive() &&
                    infoDialog.ConfirmButton.IsInteractable())
                {
                    if (ClickBenchmarkButton(infoDialog.ConfirmButton))
                        return true;
                }
            }

            // 2. Stage 1 Boyfriend Power selection: max out all 4 axes to 6/6/6/6 hearts!
            if (!dateBenchmarkAbilityConfirmed)
            {
                for (var axis = 0; axis < 4; axis++)
                {
                    if (dateBenchmarkClickedAbilityGrades[axis] >= 6)
                        continue;
                    var nextGrade = dateBenchmarkClickedAbilityGrades[axis] + 1;
                    var heartBtn = FindButtonByName(
                        dateBenchmarkButtonsScratch,
                        "Ability Heart " + axis + " " + nextGrade);
                    if (heartBtn != null)
                    {
                        if (ClickBenchmarkButton(heartBtn))
                            dateBenchmarkClickedAbilityGrades[axis] = nextGrade;
                        return true;
                    }
                }

                var abilityConfirm = FindButtonByName(dateBenchmarkButtonsScratch, "Ability Confirm");
                if (abilityConfirm != null)
                {
                    if (ClickBenchmarkButton(abilityConfirm))
                        dateBenchmarkAbilityConfirmed = true;
                    return true;
                }
            }

            // 3. Gift selection prompt if presented during preparation
            var giftDetailConfirm = FindButtonByName(dateBenchmarkButtonsScratch, "Gift Detail Confirm") ??
                                    FindButtonByName(dateBenchmarkButtonsScratch, "Gift Confirm");
            if (giftDetailConfirm != null)
                return ClickBenchmarkButton(giftDetailConfirm);
            var giftItem = FindButtonStartingWith(dateBenchmarkButtonsScratch, "Calling Date Gift ") ??
                           FindButtonStartingWith(dateBenchmarkButtonsScratch, "Gift Item ");
            if (giftItem != null)
                return ClickBenchmarkButton(giftItem);

            // 4. Restaurant Food Menu (select an affordable dish -> confirm)
            var foodConfirm = FindButtonByName(dateBenchmarkButtonsScratch, "Food Confirm");
            if (foodConfirm != null && session.FoodMenu != null)
            {
                var selectedItem = foodConfirm.transform.parent != null
                    ? foodConfirm.transform.parent.GetComponentsInChildren<LovePlusOptionMenuItem>()
                    : Array.Empty<LovePlusOptionMenuItem>();
                LovePlusOptionMenuItem activeFoodOption = null;
                for (var i = 0; i < selectedItem.Length; i++)
                {
                    if (selectedItem[i] != null && selectedItem[i].Selected &&
                        selectedItem[i].name.StartsWith("Food Menu Item ", StringComparison.Ordinal))
                    {
                        activeFoodOption = selectedItem[i];
                        break;
                    }
                }
                if (activeFoodOption != null)
                {
                    if (int.TryParse(
                            activeFoodOption.name.Substring("Food Menu Item ".Length),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out var parsedFoodId))
                    {
                        dateBenchmarkFoodOrderedId = parsedFoodId;
                        dateBenchmarkDiningRequested = true;
                    }
                    return ClickBenchmarkButton(foodConfirm);
                }
            }
            var foodChoice = FindButtonStartingWith(dateBenchmarkButtonsScratch, "Food Menu Item ");
            if (foodChoice != null)
                return ClickBenchmarkButton(foodChoice);

            // 5. Dining 555 feeding input (FromHer tap / FromMe drag on loverFoodPointer)
            if (TryStepDateBenchmarkFoodFeeding(session, runtime))
                return true;

            // 6. Town Map destination selection (逛街 extra spot or 吃饭 restaurant)
            if (scriptDestinationPicker != null && loverDateMenu != null && loverDateMenu.activeInHierarchy)
            {
                if (townMapSelectedArea < 0)
                {
                    var towanoAreaBtn = FindButtonByName(dateBenchmarkButtonsScratch, "Town Map Area 1");
                    if (towanoAreaBtn != null && ClickBenchmarkButton(towanoAreaBtn))
                        return true;
                    if (scriptDestinationPicker.HasArea(1))
                    {
                        SelectTownMapArea(1);
                        return true;
                    }
                    var anyAreaBtn = FindButtonStartingWith(dateBenchmarkButtonsScratch, "Town Map Area ");
                    if (anyAreaBtn != null && ClickBenchmarkButton(anyAreaBtn))
                        return true;
                    for (var a = 0; a < 7; a++)
                    {
                        if (scriptDestinationPicker.HasArea(a))
                        {
                            SelectTownMapArea(a);
                            return true;
                        }
                    }
                }

                var mapMode = scriptDestinationPicker?.ScriptMapMode;
                var preferredSpots = mapMode == 5 ? PreferredTowanoDiningSpots : PreferredTowanoStrollSpots;

                // Once a place marker is highlighted, confirm that SAME marker rather than switching to newly panned-in markers.
                if (townMapSelection != null)
                {
                    var alreadySelectedBtn = FindButtonByName(
                        dateBenchmarkButtonsScratch,
                        "Date Map Choice " + townMapSelection.Spot);
                    if (alreadySelectedBtn != null && ClickBenchmarkButton(alreadySelectedBtn) && townMapOverlay != null)
                        return true;
                    ShowTownMapPickerConfirmation();
                    return townMapOverlay != null;
                }

                for (var i = 0; i < preferredSpots.Length; i++)
                {
                    var preferredBtn = FindButtonByName(
                        dateBenchmarkButtonsScratch,
                        "Date Map Choice " + preferredSpots[i]);
                    if (preferredBtn != null && ClickBenchmarkButton(preferredBtn) && townMapSelection != null)
                        return true;
                }
                var anyMapSpot = FindButtonStartingWith(dateBenchmarkButtonsScratch, "Date Map Choice ");
                if (anyMapSpot != null && ClickBenchmarkButton(anyMapSpot) && townMapSelection != null)
                    return true;

                // Fallback when candidate 3D markers start outside the initial zoomed camera frustum (or headless batchmode viewport)
                if (townMapMarkers.Count > 0)
                {
                    LovePlusLoverTownMap.Entry chosenEntry = null;
                    for (var p = 0; p < preferredSpots.Length && chosenEntry == null; p++)
                    {
                        for (var m = 0; m < townMapMarkers.Count; m++)
                        {
                            if (townMapMarkers[m]?.Row != null && townMapMarkers[m].Row.Spot == preferredSpots[p])
                            {
                                chosenEntry = townMapMarkers[m].Row;
                                break;
                            }
                        }
                    }
                    if (chosenEntry == null)
                    {
                        for (var m = 0; m < townMapMarkers.Count; m++)
                        {
                            if (townMapMarkers[m]?.Row != null)
                            {
                                chosenEntry = townMapMarkers[m].Row;
                                break;
                            }
                        }
                    }
                    if (chosenEntry != null)
                    {
                        SelectTownMapPlace(chosenEntry);
                        return true;
                    }
                }
            }

            // 7. Accessory / Media / Calling-name conversation selectors
            var auxChoice = FindButtonStartingWith(dateBenchmarkButtonsScratch, "Date Accessory Choice ") ??
                            FindButtonStartingWith(dateBenchmarkButtonsScratch, "Date Media Choice ") ??
                            FindButtonStartingWith(dateBenchmarkButtonsScratch, "Date Name Choice ");
            if (auxChoice != null)
                return ClickBenchmarkButton(auxChoice);

            // 8. Photography fallback if triggered
            var shutter = FindButtonByName(dateBenchmarkButtonsScratch, "Photography Shutter");
            if (shutter != null && loverPhotography?.IsReady == true)
            {
                if (loverPhotography.CompletedPhotographs == 0)
                    return ClickBenchmarkButton(shutter);
                var finishPhoto = FindButtonByName(dateBenchmarkButtonsScratch, "Photography Finish");
                if (finishPhoto != null)
                    return ClickBenchmarkButton(finishPhoto);
            }

            // 9. Free-Time Mode 4 menu: exercise 逛街 (menu 8/9) AND 吃饭 (menu 6/7), then Free Time Next
            if (loverDateFreeTimePanel?.Root != null && loverDateFreeTimePanel.Root.activeInHierarchy)
            {
                if (!dateBenchmarkStrollRequested)
                {
                    var strollBtn = FindButtonInParent(loverDateFreeTimePanel.Root.transform, "Free Time Menu 9") ??
                                    FindButtonInParent(loverDateFreeTimePanel.Root.transform, "Free Time Menu 8");
                    if (strollBtn != null && ClickBenchmarkButton(strollBtn))
                    {
                        dateBenchmarkStrollRequested = true;
                        return true;
                    }
                }
                if (!dateBenchmarkDiningRequested)
                {
                    var dineBtn = FindButtonInParent(loverDateFreeTimePanel.Root.transform, "Free Time Menu 7") ??
                                  FindButtonInParent(loverDateFreeTimePanel.Root.transform, "Free Time Menu 6");
                    if (dineBtn != null && ClickBenchmarkButton(dineBtn))
                    {
                        dateBenchmarkDiningRequested = true;
                        return true;
                    }
                }
                var nextBtn = FindButtonInParent(loverDateFreeTimePanel.Root.transform, "Free Time Next");
                if (nextBtn != null)
                    return ClickBenchmarkButton(nextBtn);

                var fallbackFreeTimeBtn = FirstInteractableButtonInParent(loverDateFreeTimePanel.Root.transform);
                if (fallbackFreeTimeBtn != null)
                    return ClickBenchmarkButton(fallbackFreeTimeBtn);
            }

            // 10. Scenario Touch wait (handshake / tap character body)
            if (runtime?.PendingTicket != null &&
                (runtime.PendingTicket.Kind == ScenarioTicketKind.Touch ||
                 (runtime.PendingTicket.Kind == ScenarioTicketKind.AllPresentation &&
                  touchPresentation?.HasPendingTouch == true)) &&
                !ReferenceEquals(runtime.PendingTicket, loverRenewalHost?.ResultTicket))
            {
                if (TryPressBenchmarkScenarioBody())
                    return true;
            }

            // 11. Dialogue advance & Choice selection
            if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
            {
                OnScenarioAdvance();
                return true;
            }
            if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
            {
                var choiceBtn = FindButtonByName(dateBenchmarkButtonsScratch, "Scenario Choice 1") ??
                                FindButtonStartingWith(dateBenchmarkButtonsScratch, "Scenario Choice ");
                if (choiceBtn != null)
                    return ClickBenchmarkButton(choiceBtn);
            }

            return false;
        }

        private bool TryStepDateBenchmarkFoodFeeding(LovePlusLoverDateSession session, ScenarioRuntime runtime)
        {
            var wait = runtime?.PendingTicket;
            if (wait == null || session?.FoodInput?.Input == null || loverFoodPointer == null ||
                !loverFoodPointer.gameObject.activeInHierarchy)
            {
                return false;
            }

            var ownsFoodWait = wait.Label?.StartsWith("food-input", StringComparison.Ordinal) == true ||
                               (HasRegisteredAsyncCommand(runtime, 555u) &&
                                allPresentationBarrier != null &&
                                allPresentationBarrier.OwnsScopedWait(runtime, wait));
            if (!ownsFoodWait)
                return false;

            var uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (session.FoodInput.Input.FromMe)
            {
                if (dateBenchmarkFoodDragTicketId != wait.Id)
                {
                    dateBenchmarkFoodDragTicketId = wait.Id;
                    dateBenchmarkFoodDragStep = 0;
                }
                if (dateBenchmarkFoodDragStep < 3)
                {
                    var rect = (RectTransform)loverFoodPointer.transform;
                    var local = rect.rect.center + (dateBenchmarkFoodDragStep == 0
                        ? Vector2.zero
                        : new Vector2(rect.rect.width * 0.06f, 0f));
                    var screenPos = RectTransformUtility.WorldToScreenPoint(uiCam, rect.TransformPoint(local));
                    var pointer = new PointerEventData(EventSystem.current)
                    {
                        position = screenPos,
                        button = PointerEventData.InputButton.Left,
                    };
                    if (dateBenchmarkFoodDragStep == 0)
                        ExecuteEvents.Execute(loverFoodPointer.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                    else if (dateBenchmarkFoodDragStep == 1)
                        ExecuteEvents.Execute(loverFoodPointer.gameObject, pointer, ExecuteEvents.dragHandler);
                    else
                    {
                        ExecuteEvents.Execute(loverFoodPointer.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                        dateBenchmarkFeedingCount++;
                    }
                    dateBenchmarkFoodDragStep++;
                    return true;
                }
            }

            if (session.FoodInput.Input.FromHer && dateBenchmarkFoodPressedTicketId != wait.Id)
            {
                var screenPos = RectTransformUtility.WorldToScreenPoint(uiCam, loverFoodPointer.transform.position);
                var pointer = new PointerEventData(EventSystem.current)
                {
                    position = screenPos,
                    button = PointerEventData.InputButton.Left,
                };
                ExecuteEvents.Execute(loverFoodPointer.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                dateBenchmarkFoodPressedTicketId = wait.Id;
                dateBenchmarkFeedingCount++;
                return true;
            }

            return false;
        }

        private bool TryPressBenchmarkScenarioBody()
        {
            if (touchPresentation == null) return false;
            var w = Mathf.Max(240, Screen.width);
            var h = Mathf.Max(320, Screen.height);
            for (var y = h * 0.80f; y > h * 0.20f; y -= 14f)
            {
                for (var x = w * 0.15f; x < w * 0.85f; x += 14f)
                {
                    var point = new Vector2(x, y);
                    var region = touchPresentation.ResolveEditorRegion(point);
                    if (region == 0 || region >= 24) continue;
                    touchPresentation.FeedEditorPointerBegan(point);
                    return true;
                }
            }
            return false;
        }

        private bool TryDriveDateBenchmarkLegacySkinship(double now)
        {
            if (legacyDateSkinship == null || !legacyDateSkinship.Active || legacyDatePresentation?.Input == null)
            {
                if (dateBenchmarkLegacyInput != null)
                {
                    dateBenchmarkLegacyInput.SetEditorSamples(false);
                    dateBenchmarkLegacyInput = null;
                }
                dateBenchmarkLegacyHeld = false;
                return false;
            }

            var current = legacyDatePresentation.Input;
            if (!current.Active) return false;
            if (!ReferenceEquals(current, dateBenchmarkLegacyInput))
            {
                dateBenchmarkLegacyInput?.SetEditorSamples(false);
                dateBenchmarkLegacyInput = current;
                current.SetEditorSamples(true);
                dateBenchmarkLegacyHeld = false;
                dateBenchmarkLegacyNextPress = now;
                current.FeedEditorSample(false, false, Vector2.zero);
            }

            var runtime = scenarioDriver?.Runtime;
            var native = legacyDateSkinship.KissActive ? 260u : 243u;
            var registeredWait = runtime?.PendingTicket?.Kind == ScenarioTicketKind.AllPresentation &&
                                 HasRegisteredAsyncCommand(runtime, native);
            if (!legacyDateSkinship.AcceptsPointer || (!registeredWait && legacyDateSkinship.PendingTicket?.Payload != native))
            {
                if (dateBenchmarkLegacyHeld)
                {
                    current.FeedEditorSample(false, true, dateBenchmarkLegacyPoint);
                    dateBenchmarkLegacyHeld = false;
                }
                return false;
            }

            if (dateBenchmarkLegacyHeld)
            {
                if (now - dateBenchmarkLegacyPressedAt < 0.05) return true;
                current.FeedEditorSample(false, true, dateBenchmarkLegacyPoint);
                dateBenchmarkLegacyHeld = false;
                dateBenchmarkLegacyNextPress = now + 0.14;
                dateBenchmarkLegacyRound++;
                return true;
            }
            if (now < dateBenchmarkLegacyNextPress) return true;

            var wanted = new byte[] { 5, 1, 2, 3, 4, 6, 10, 12 }[dateBenchmarkLegacyRound % 8];
            if (!TryFindSkinshipScreenPoint(current, wanted, false, ref dateBenchmarkLegacyPoint) &&
                !TryFindSkinshipScreenPoint(current, 0, false, ref dateBenchmarkLegacyPoint))
            {
                return true;
            }

            current.FeedEditorSample(true, false, dateBenchmarkLegacyPoint);
            dateBenchmarkLegacyHeld = true;
            dateBenchmarkLegacyPressedAt = now;
            return true;
        }

        private bool TryDriveDateBenchmarkRenewalSkinship()
        {
            if (loverRenewalHost == null || loverRenewalInput == null || !loverRenewalInput.Active)
                return false;

            loverRenewalInput.SetEditorSamples(true);
            var owner = (object)loverRenewalTouch ?? loverRenewalRomantic ?? (object)loverRenewalKiss;
            if (!ReferenceEquals(owner, dateBenchmarkRenewalOwner))
            {
                dateBenchmarkRenewalOwner = owner;
                dateBenchmarkRenewalLastKissState = -1;
                dateBenchmarkRenewalHoldSec = 0;
                dateBenchmarkRenewalReleaseSec = 0;
                dateBenchmarkRenewalKissSec = 0;
                dateBenchmarkRenewalRegionIdx = 0;
                dateBenchmarkRenewalHeld = false;
                dateBenchmarkRegionPoints.Clear();
                dateBenchmarkRegionNextGridScanAt.Clear();
                dateBenchmarkRenewalProbeGauge = dateBenchmarkRenewalBeforeGauge = loverRenewalRomantic?.Gauge ?? 0f;
                dateBenchmarkRenewalBeforeRem = loverRenewalRomantic?.RemainingSeconds ?? 0f;
                loverRenewalInput.FeedEditorSample(false, false, dateBenchmarkRenewalLastPoint);
                return true;
            }

            var dt = Time.unscaledDeltaTime;
            var press = false;
            byte region = 1;
            if (loverRenewalInputOwner == null)
            {
                press = loverRenewalHost.InterruptEnabled && loverRenewalHost.PersonEyes < 4 && !dateBenchmarkRenewalHeld;
            }
            else if (loverRenewalTouch != null)
            {
                region = new byte[] { 1, 2, 3, 6, 9 }[loverRenewalTouch.Snapshot.Attempts % 5];
                press = loverRenewalTouch.AcceptsInput &&
                        loverRenewalHost.PersonEyes == 0 &&
                        !dateBenchmarkRenewalHeld &&
                        !LoverRenewalVoiceBusy;
            }
            else if (loverRenewalRomantic != null)
            {
                var processed = dateBenchmarkRenewalBeforeRem - loverRenewalRomantic.RemainingSeconds;
                if (dateBenchmarkRenewalHeld && processed > 0f)
                {
                    dateBenchmarkRenewalHoldSec += processed;
                    if (dateBenchmarkRenewalHoldSec >= 4.0 ||
                        loverRenewalRomantic.Gauge < dateBenchmarkRenewalBeforeGauge ||
                        (dateBenchmarkRenewalHoldSec >= 1.0 &&
                         loverRenewalRomantic.Gauge - dateBenchmarkRenewalProbeGauge < dateBenchmarkRenewalHoldSec * 2.0))
                    {
                        dateBenchmarkRenewalRegionIdx++;
                        dateBenchmarkRenewalReleaseSec = 0.85;
                        dateBenchmarkRenewalHoldSec = 0.0;
                    }
                }
                if (processed > 0f)
                {
                    dateBenchmarkRenewalBeforeGauge = loverRenewalRomantic.Gauge;
                    dateBenchmarkRenewalBeforeRem = loverRenewalRomantic.RemainingSeconds;
                }
                region = new byte[] { 1, 2, 12, 9, 3, 6 }[dateBenchmarkRenewalRegionIdx % 6];
                if (dateBenchmarkRenewalReleaseSec > 0.0)
                    dateBenchmarkRenewalReleaseSec -= processed;
                else
                    press = loverRenewalRomantic.Kisses == 0;
                if (press && !dateBenchmarkRenewalHeld)
                {
                    dateBenchmarkRenewalProbeGauge = loverRenewalRomantic.Gauge;
                    dateBenchmarkRenewalHoldSec = 0.0;
                }
            }
            else if (loverRenewalKiss != null)
            {
                if (loverRenewalKiss.NativeState == 1 && dateBenchmarkRenewalLastKissState != 1)
                    dateBenchmarkRenewalKissSec = 0.0;
                dateBenchmarkRenewalLastKissState = loverRenewalKiss.NativeState;
                if (loverRenewalKiss.AcceptingInput && !LoverRenewalVoiceBusy)
                    dateBenchmarkRenewalKissSec += dt;
                region = new byte[] { 1, 10, 11, 3, 3 }[Mathf.Clamp(loverRenewalKiss.Cue, 0, 4)];
                press = loverRenewalKiss.AcceptingInput &&
                        dateBenchmarkRenewalKissSec >= (loverRenewalKiss.Cue == 4 ? 2.6 : 4.6) &&
                        (loverRenewalKiss.Cue == 4 || !dateBenchmarkRenewalHeld);
            }

            var point = dateBenchmarkRenewalLastPoint;
            if (press && !TryFindSkinshipScreenPoint(
                    loverRenewalInput,
                    region,
                    loverRenewalRomantic != null && dateBenchmarkRenewalHeld,
                    ref point))
            {
                if (loverRenewalRomantic != null)
                    dateBenchmarkRenewalRegionIdx++;
                var alt = loverRenewalKiss == null ? (byte)0 :
                    region == 1 ? (byte)2 :
                    region == 10 ? (byte)12 :
                    region == 11 ? (byte)13 : (byte)4;
                press = alt != 0 && TryFindSkinshipScreenPoint(loverRenewalInput, alt, false, ref point);
                if (!press) point = dateBenchmarkRenewalLastPoint;
            }

            loverRenewalInput.FeedEditorSample(press, !press && dateBenchmarkRenewalHeld, point);
            dateBenchmarkRenewalHeld = press;
            dateBenchmarkRenewalLastPoint = point;
            return true;
        }

        private static readonly Vector2[] BenchmarkRegionProbeRingOffsets =
        {
            Vector2.zero,
            new Vector2(0f, 0.014f),
            new Vector2(0f, -0.014f),
            new Vector2(0.018f, 0f),
            new Vector2(-0.018f, 0f),
            new Vector2(0.016f, 0.016f),
            new Vector2(-0.016f, 0.016f),
            new Vector2(0.016f, -0.016f),
            new Vector2(-0.016f, -0.016f),
            new Vector2(0f, 0.032f),
            new Vector2(0f, -0.032f),
            new Vector2(0.036f, 0f),
            new Vector2(-0.036f, 0f),
        };

        private bool TryFindSkinshipScreenPoint(
            UnityRenewalSkinshipInput input,
            byte region,
            bool requireMovement,
            ref Vector2 pointOut)
        {
            if (worldCamera == null || input == null) return false;
            var rect = worldCamera.pixelRect;
            if (rect.width <= 1f || rect.height <= 1f) return false;

            if (region != 0)
            {
                if (!dateBenchmarkRegionPoints.TryGetValue(region, out var cached))
                    dateBenchmarkRegionPoints[region] = cached = new List<Vector2>(16);

                // 1. O(1) cached screen-point probe
                for (var i = 0; i < cached.Count; i++)
                {
                    var candidate = cached[i];
                    if ((!requireMovement || BenchmarkNativeMoveSq(candidate, dateBenchmarkRenewalLastPoint, rect) > 9f) &&
                        input.ResolveEditorRegion(candidate) == region)
                    {
                        pointOut = candidate;
                        return true;
                    }
                }

                // 2. O(1) direct 3D skeletal MCB bone-center projection (avoids full-screen raycast sweeps on 2K displays)
                if (ReferenceEquals(input, loverRenewalInput))
                {
                    var resolver = EnsureLoverRenewalCollisionResolver();
                    if (resolver != null && resolver.TryGetRegionWorldCenter(region, out var worldCenter))
                    {
                        var projected = worldCamera.WorldToScreenPoint(worldCenter);
                        if (projected.z > 0f)
                        {
                            var basePt = new Vector2(projected.x, projected.y);
                            for (var k = 0; k < BenchmarkRegionProbeRingOffsets.Length; k++)
                            {
                                var off = BenchmarkRegionProbeRingOffsets[k];
                                var candidate = new Vector2(
                                    basePt.x + off.x * rect.width,
                                    basePt.y + off.y * rect.height);
                                if (!rect.Contains(candidate))
                                    continue;
                                if (requireMovement && BenchmarkNativeMoveSq(candidate, dateBenchmarkRenewalLastPoint, rect) <= 9f)
                                    continue;
                                if (input.ResolveEditorRegion(candidate) != region)
                                    continue;
                                if (cached.Count >= 24) cached.RemoveAt(0);
                                cached.Add(candidate);
                                pointOut = candidate;
                                return true;
                            }
                        }
                    }
                }

                // 3. Throttled resolution-independent 20x28 sparse grid fallback (at most 560 points, <= 3.3 Hz per region)
                var now = Time.realtimeSinceStartupAsDouble;
                if (dateBenchmarkRegionNextGridScanAt.TryGetValue(region, out var retryAt) && now < retryAt)
                    return false;
                dateBenchmarkRegionNextGridScanAt[region] = now + 0.30;

                var stepX = Mathf.Max(8f, rect.width / 20f);
                var stepY = Mathf.Max(8f, rect.height / 28f);
                for (var y = rect.yMin + stepY * 0.5f; y < rect.yMax; y += stepY)
                {
                    for (var x = rect.xMin + stepX * 0.5f; x < rect.xMax; x += stepX)
                    {
                        var candidate = new Vector2(x, y);
                        if (requireMovement && BenchmarkNativeMoveSq(candidate, dateBenchmarkRenewalLastPoint, rect) <= 9f)
                            continue;
                        if (input.ResolveEditorRegion(candidate) != region)
                            continue;
                        if (cached.Count >= 24) cached.RemoveAt(0);
                        cached.Add(candidate);
                        dateBenchmarkRegionNextGridScanAt.Remove(region);
                        pointOut = candidate;
                        return true;
                    }
                }
                return false;
            }

            var anyNow = Time.realtimeSinceStartupAsDouble;
            if (dateBenchmarkRegionNextGridScanAt.TryGetValue(0, out var anyRetryAt) && anyNow < anyRetryAt)
                return false;
            dateBenchmarkRegionNextGridScanAt[0] = anyNow + 0.25;

            var anyStepX = Mathf.Max(10f, rect.width / 18f);
            var anyStepY = Mathf.Max(10f, rect.height / 24f);
            for (var y = rect.yMin + anyStepY * 0.5f; y < rect.yMax; y += anyStepY)
            {
                for (var x = rect.xMin + anyStepX * 0.5f; x < rect.xMax; x += anyStepX)
                {
                    var candidate = new Vector2(x, y);
                    if (input.ResolveEditorRegion(candidate) != 0)
                    {
                        dateBenchmarkRegionNextGridScanAt.Remove(0);
                        pointOut = candidate;
                        return true;
                    }
                }
            }
            return false;
        }

        private static float BenchmarkNativeMoveSq(Vector2 a, Vector2 b, Rect rect)
        {
            var d = a - b;
            var nx = d.x * 240f / Mathf.Max(1f, rect.width);
            var ny = d.y * 320f / Mathf.Max(1f, rect.height);
            return nx * nx + ny * ny;
        }

        private void CollectInteractableBenchmarkButtons(List<Button> output)
        {
            output.Clear();
            if (canvas == null) return;
            var all = canvas.GetComponentsInChildren<Button>(false);
            for (var i = 0; i < all.Length; i++)
            {
                var btn = all[i];
                if (btn == null || !btn.IsActive() || !btn.IsInteractable())
                    continue;
                if (dateBenchmarkHudRoot != null && btn.transform.IsChildOf(dateBenchmarkHudRoot.transform))
                    continue;
                output.Add(btn);
            }
        }

        private static Button FindButtonByName(List<Button> buttons, string exactName)
        {
            for (var i = 0; i < buttons.Count; i++)
            {
                if (string.Equals(buttons[i].name, exactName, StringComparison.Ordinal))
                    return buttons[i];
            }
            return null;
        }

        private static Button FindButtonStartingWith(List<Button> buttons, string prefix)
        {
            for (var i = 0; i < buttons.Count; i++)
            {
                if (buttons[i].name.StartsWith(prefix, StringComparison.Ordinal))
                    return buttons[i];
            }
            return null;
        }

        private static Button FindButtonInParent(Transform root, string exactName)
        {
            if (root == null) return null;
            var buttons = root.GetComponentsInChildren<Button>(false);
            for (var i = 0; i < buttons.Length; i++)
            {
                var btn = buttons[i];
                if (btn != null && btn.IsActive() && btn.IsInteractable() &&
                    string.Equals(btn.name, exactName, StringComparison.Ordinal))
                {
                    return btn;
                }
            }
            return null;
        }

        private static Button FirstInteractableButtonInParent(Transform root)
        {
            if (root == null) return null;
            var buttons = root.GetComponentsInChildren<Button>(false);
            for (var i = 0; i < buttons.Length; i++)
            {
                var btn = buttons[i];
                if (btn != null && btn.IsActive() && btn.IsInteractable())
                    return btn;
            }
            return null;
        }

        private bool ClickBenchmarkButton(Button button)
        {
            if (button == null || !button.IsActive() || !button.IsInteractable())
                return false;
            Canvas.ForceUpdateCanvases();
            var rootCanvas = button.GetComponentInParent<Canvas>()?.rootCanvas;
            var uiCamera = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? rootCanvas.worldCamera
                : null;
            var rect = (RectTransform)button.transform;
            var screenPos = RectTransformUtility.WorldToScreenPoint(uiCamera, rect.TransformPoint(rect.rect.center));
            if (EventSystem.current != null)
            {
                var pointer = new PointerEventData(EventSystem.current)
                {
                    position = screenPos,
                    button = PointerEventData.InputButton.Left,
                };
                dateBenchmarkRaycastScratch.Clear();
                EventSystem.current.RaycastAll(pointer, dateBenchmarkRaycastScratch);
                if (dateBenchmarkRaycastScratch.Count > 0 &&
                    dateBenchmarkRaycastScratch[0].gameObject.GetComponentInParent<Button>() == button)
                {
                    pointer.pointerCurrentRaycast = dateBenchmarkRaycastScratch[0];
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                    return true;
                }
            }
            button.onClick?.Invoke();
            return true;
        }

        private bool FinishDateBenchmarkIfActive(string failureReason = null)
        {
            if (!dateBenchmarkRunning || dateBenchmarkFinishing)
                return false;
            FinishDateBenchmarkCore(cancelled: false, failureReason: failureReason);
            return true;
        }

        private void FinishDateBenchmarkCore(bool cancelled, string failureReason)
        {
            if (!dateBenchmarkRunning || dateBenchmarkFinishing)
                return;
            dateBenchmarkFinishing = true;
            dateBenchmarkRunning = false;

            if (dateBenchmarkCoroutine != null)
            {
                StopCoroutine(dateBenchmarkCoroutine);
                dateBenchmarkCoroutine = null;
            }
            if (dateBenchmarkHudRoot != null)
                dateBenchmarkHudRoot.SetActive(false);

            dateBenchmarkLegacyInput?.SetEditorSamples(false);
            dateBenchmarkLegacyInput = null;
            loverRenewalInput?.SetEditorSamples(false);

            var endManagedBytes = GC.GetTotalMemory(false);
            var endGc0 = GC.CollectionCount(0);
            var reportSummary = BuildAutomatedDateBenchmarkSummary(
                cancelled,
                failureReason,
                Math.Max(0L, endManagedBytes - dateBenchmarkStartManagedBytes),
                Math.Max(0, endGc0 - dateBenchmarkStartGc0));
            Debug.Log("LOVEPLUS_DATE_BENCHMARK_RESULT:\n" + reportSummary);

            var original = dateTravelDebugOriginal;
            if (original != null)
            {
                try
                {
                    if (dateTravelDebugExit != null)
                    {
                        dateTravelDebugExit.SetActive(false);
                        Destroy(dateTravelDebugExit);
                        dateTravelDebugExit = null;
                    }
                    StopOriginalScenario();
                    StopLoverTravel();
                }
                finally
                {
                    if (dateBenchmarkOriginalSaveStore != null)
                        saveStore = dateBenchmarkOriginalSaveStore;
                    dateBenchmarkOriginalSaveStore = null;
                    eventGalleryProgress = dateBenchmarkOriginalEventGallery;
                    specialGalleryProgress = dateBenchmarkOriginalSpecialGallery;
                    dreamGalleryProgress = dateBenchmarkOriginalDreamGallery;
                    bonusCollectionProgress = dateBenchmarkOriginalBonusCollection;
                    dateBenchmarkOriginalEventGallery = null;
                    dateBenchmarkOriginalSpecialGallery = null;
                    dateBenchmarkOriginalDreamGallery = null;
                    dateBenchmarkOriginalBonusCollection = null;
                    persistentSession = original;
                    skipSession = dateTravelDebugOriginalSkip;
                    skipReturnSession = dateTravelDebugOriginalSkipReturn;
                    dateTravelDebugOriginalSkip = null;
                    dateTravelDebugOriginalSkipReturn = null;
                    activePlayMode = dateTravelDebugOriginalMode;
                    applicationClock.Publish(dateTravelDebugApplicationClock);
                    gallerySaveRoot = dateTravelDebugGalleryRoot;
                    dateTravelDebugOriginal = null;
                    dateTravelDebugStarting = false;
                    dateTravelDebugFinishing = false;
                    RecreateStoryModeSession();
                    activeOpeningProfile = original.Progression.OpeningProfile;
                    RefreshDialogueTextResolver();
                }

                characterRoot.SetActive(false);
                dialogueRoot.SetActive(false);
                fullBleedBackdrop.SetActive(true);
                try
                {
                    if (!string.IsNullOrEmpty(dateTravelDebugTemporaryRoot) &&
                        Directory.Exists(dateTravelDebugTemporaryRoot))
                    {
                        Directory.Delete(dateTravelDebugTemporaryRoot, true);
                    }
                }
                catch (IOException cleanupError)
                {
                    Debug.LogWarning("LOVEPLUS_DATE_BENCHMARK_CACHE_CLEANUP: " + cleanupError.Message);
                }
                dateTravelDebugTemporaryRoot = null;
            }

            dateBenchmarkFinishing = false;
            settingsOverlay?.SetExternalBenchmarkReport(reportSummary);
            RestoreBenchmarkPageAfterAutomatedDate();
        }

        private void RestoreBenchmarkPageAfterAutomatedDate()
        {
            if (dateBenchmarkOriginHost == LovePlusGameSettingsHost.Title)
            {
                if (TryTitleSettingsTransition(RestoreBenchmarkPageAfterAutomatedDate))
                    return;
                ShowTitleOptions();
                if (dateBenchmarkOpenedFromDebugMenu)
                {
                    ShowTitleDebugMenu();
                    settingsOverlay?.OpenBenchmarkFromDebugMenu();
                }
                else
                {
                    settingsOverlay?.ShowGraphics(LovePlusGameSettingsHost.Title, null, titleOptionsRoot);
                    settingsOverlay?.OpenBenchmarkFromTools();
                }
                return;
            }

            ShowLoverHome();
            ShowLoverSettingsMenu(false);
            if (dateBenchmarkOpenedFromDebugMenu)
            {
                ShowLoverRoomDebugMenu();
                settingsOverlay?.OpenBenchmarkFromDebugMenu();
            }
            else
            {
                settingsOverlay?.ShowGraphics(
                    LovePlusGameSettingsHost.Myroom,
                    () => RestoreLoverRoomMenuAfterOverlay(),
                    loverInventoryRoot,
                    loverRoomPageHeader);
                settingsOverlay?.OpenBenchmarkFromTools();
            }
        }

        private string ResolveBenchmarkSpotDisplayName(int spot)
        {
            if (spot <= 0) return "无";
            try
            {
                var text = LovePlusFriendMailTextCatalog.TryLoadFromResources();
                if (text != null && LovePlusLoverDateTextScope.TryMapResource(spot, out var cat, out var idx))
                {
                    var resolved = text.Resolve(cat, idx);
                    if (!string.IsNullOrWhiteSpace(resolved))
                        return resolved;
                }
            }
            catch
            {
            }
            return "地点#" + spot.ToString(CultureInfo.InvariantCulture);
        }

        private string BuildAutomatedDateBenchmarkSummary(
            bool cancelled,
            string failureReason,
            long netManagedBytesDelta,
            int gcGen0Delta)
        {
            var sb = new StringBuilder(1536);
            var girlName = DateBenchmarkGirlLabels[Mathf.Clamp(dateBenchmarkGirl, 0, 2)];
            sb.Append("【自动约会多阶段实测 · LiveHouse (").Append(girlName).Append(")】");
            if (cancelled) sb.Append(" [手动提前停止]");
            sb.AppendLine();

            if (!string.IsNullOrEmpty(failureReason))
                sb.Append("备注: ").AppendLine(failureReason);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "男友力设定: {0}/{1}/{2}/{3} 心 | 阶段切换: {4} 次\n",
                dateBenchmarkClickedAbilityGrades[0],
                dateBenchmarkClickedAbilityGrades[1],
                dateBenchmarkClickedAbilityGrades[2],
                dateBenchmarkClickedAbilityGrades[3],
                dateBenchmarkStageTransitions);

            var strollName = dateBenchmarkStrollSpotChosen > 0
                ? ResolveBenchmarkSpotDisplayName(dateBenchmarkStrollSpotChosen)
                : (dateBenchmarkStrollRequested ? "十羽野街区" : "未触发");
            var diningName = dateBenchmarkDiningSpotChosen > 0
                ? ResolveBenchmarkSpotDisplayName(dateBenchmarkDiningSpotChosen)
                : (dateBenchmarkDiningRequested || dateBenchmarkFoodOrderedId >= 0 ? "十羽野餐厅" : "未触发");
            sb.Append("路线覆盖: LiveHouse → 逛街(").Append(strollName)
              .Append(") → 吃饭(").Append(diningName);
            if (dateBenchmarkFoodOrderedId >= 0)
                sb.Append("#").Append(dateBenchmarkFoodOrderedId.ToString(CultureInfo.InvariantCulture));
            if (dateBenchmarkFeedingCount > 0)
                sb.Append(", 喂食").Append(dateBenchmarkFeedingCount.ToString(CultureInfo.InvariantCulture)).Append("次");
            sb.AppendLine(")");

            if (dateBenchmarkSampleCount < 3)
            {
                sb.AppendLine("(采样帧数不足，未生成分阶段统计)");
                return sb.ToString();
            }

            // Overall metrics
            sb.AppendLine();
            AppendDateBenchmarkSegmentMetrics(
                sb,
                "▶ 全程汇总",
                phaseFilter: -1,
                includeMemoryLine: true,
                netManagedBytesDelta,
                gcGen0Delta);

            // Per-phase breakdown
            for (var p = 0; p < DateBenchmarkPhaseCount; p++)
            {
                sb.AppendLine();
                AppendDateBenchmarkSegmentMetrics(
                    sb,
                    "· " + DateBenchmarkPhaseLabels[p],
                    phaseFilter: p,
                    includeMemoryLine: false,
                    0L,
                    0);
            }

            return sb.ToString();
        }

        private static double QueryPhysicalRefreshRateForBenchmarkHz()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var windowManager = activity?.Call<AndroidJavaObject>("getWindowManager");
                using var display = windowManager?.Call<AndroidJavaObject>("getDefaultDisplay");
                using var mode = display?.Call<AndroidJavaObject>("getMode");
                if (mode != null)
                {
                    var hz = mode.Call<float>("getRefreshRate");
                    if (hz > 1f) return hz;
                }
            }
            catch
            {
            }
#endif
            try
            {
                var hz = Screen.currentResolution.refreshRateRatio.value;
                if (hz > 1.0) return hz;
            }
            catch
            {
            }
            return 60.0;
        }

        private void AppendDateBenchmarkSegmentMetrics(
            StringBuilder sb,
            string heading,
            int phaseFilter,
            bool includeMemoryLine,
            long netManagedBytesDelta,
            int gcGen0Delta)
        {
            var displayHz = QueryPhysicalRefreshRateForBenchmarkHz();
            // At 60 Hz physical VSync (16.67 ms), normal VSync jitter lands around 16.60-16.80 ms;
            // count a real missed VSync frame at >= 1.25x VSync (~20.8 ms at 60 Hz), while keeping
            // 16.7 ms (<60 FPS) when running on active >65 Hz high-refresh modes (90/120/144 Hz).
            var mildDropSec = displayHz <= 65.0
                ? Math.Max(0.0208, (1.0 / Math.Max(30.0, displayHz)) * 1.25)
                : (1.0 / 59.0);
            var mildDropLabelMs = displayHz <= 65.0 ? mildDropSec * 1000.0 : 16.7;
            const double severeDropSec = 1.0 / 29.5;

            var count = 0;
            var totalSec = 0.0;
            var overMild = 0;
            var over333 = 0;

            for (var i = 0; i < dateBenchmarkSampleCount; i++)
            {
                if (phaseFilter >= 0 && dateBenchmarkFramePhases[i] != phaseFilter)
                    continue;
                var d = dateBenchmarkFrameDurations[i];
                dateBenchmarkSortScratch[count++] = d;
                totalSec += d;
                if (d > mildDropSec) overMild++;
                if (d > severeDropSec) over333++;
            }

            sb.AppendLine(heading);
            if (count == 0)
            {
                sb.AppendLine("  (本阶段未采集到帧样本)");
                return;
            }

            Array.Sort(dateBenchmarkSortScratch, 0, count);
            var avgSec = totalSec / count;
            var avgFps = totalSec > 0.0 ? count / totalSec : 0.0;
            var maxDt = dateBenchmarkSortScratch[count - 1];
            var minFps = maxDt > 0.0 ? 1.0 / maxDt : 0.0;
            var p50Ms = SampleSortedPercentile(dateBenchmarkSortScratch, count, 0.50) * 1000.0;
            var p95Ms = SampleSortedPercentile(dateBenchmarkSortScratch, count, 0.95) * 1000.0;
            var p99Ms = SampleSortedPercentile(dateBenchmarkSortScratch, count, 0.99) * 1000.0;

            var worstOnePctCount = Math.Max(1, count / 100);
            var worstSum = 0.0;
            for (var i = count - worstOnePctCount; i < count; i++)
                worstSum += dateBenchmarkSortScratch[i];
            var onePctLowFps = worstSum > 0.0 ? worstOnePctCount / worstSum : 0.0;

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "  时长/帧数: {0:F2}s ({1}帧) | 均帧: {2:F1} FPS ({3:F2}ms)\n",
                totalSec,
                count,
                avgFps,
                avgSec * 1000.0);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "  1% Low: {0:F1} FPS (最低 {1:F1}) | 掉帧 >{2:F1}ms:{3} ({4:F1}%) >33.3ms:{5}\n",
                onePctLowFps,
                minFps,
                mildDropLabelMs,
                overMild,
                overMild * 100.0 / count,
                over333);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "  分位耗时: P50 {0:F2}ms | P95 {1:F2}ms | P99 {2:F2}ms | Max {3:F2}ms",
                p50Ms,
                p95Ms,
                p99Ms,
                maxDt * 1000.0);

            if (includeMemoryLine)
            {
                sb.AppendLine();
                var endHeapMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
                var kbPerFrame = netManagedBytesDelta / 1024.0 / count;
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "  托管内存: {0:F1} MB | 净增 {1:F2} KB/帧 | GC Gen0: {2} 次",
                    endHeapMb,
                    kbPerFrame,
                    gcGen0Delta);
            }
            else
            {
                sb.AppendLine();
            }
        }

        private static bool HasRegisteredAsyncCommand(ScenarioRuntime runtime, uint commandId)
        {
            var commands = runtime?.RegisteredAsyncCommands;
            if (commands == null) return false;
            for (var i = 0; i < commands.Count; i++)
            {
                if (commands[i] == commandId)
                    return true;
            }
            return false;
        }

        private static double SampleSortedPercentile(double[] sorted, int count, double p)
        {
            if (count <= 0) return 0.0;
            var idx = Mathf.Clamp(Mathf.CeilToInt((float)(count * p)) - 1, 0, count - 1);
            return sorted[idx];
        }
    }
}
