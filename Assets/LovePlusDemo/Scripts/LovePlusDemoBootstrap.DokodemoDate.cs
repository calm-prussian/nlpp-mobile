using System;
using System.Collections;
using System.IO;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusDokodemoDateStore dokodemoDateStore;
        private LovePlusDokodemoDateUi dokodemoDateUi;
        private LovePlusDokodemoDatePlaySession dokodemoDateSession;
        private LovePlusLoverDateTextScope dokodemoDateText;
        private LovePlusLoverPlayerNameSession dokodemoDateVoiceNames;
        private LovePlusLoverFoodMenuSession dokodemoDateFoodMenu;
        private LovePlusLoverFoodMenuPanel dokodemoDateFoodMenuPanel;
        private LovePlusLoverFoodManagerState dokodemoDateFoodManager;
        private LovePlusFoodInputSession dokodemoDateFoodInput;
        private LovePlusProcessKvsWait dokodemoDateFoodKvs;
        private GameObject dokodemoPushWaitHud;
        private Texture2D dokodemoRuntimePhotoTex;
        private Texture2D dokodemoRuntimeMaskTex;
        private bool dokodemoRunningSpotLoop;
        private bool dokodemoAdvancingStage;

        private LovePlusDokodemoDateStore EnsureDokodemoDateStore() =>
            dokodemoDateStore ??= new LovePlusDokodemoDateStore(Application.persistentDataPath);

        internal void ShowDokodemoDateHome(string statusMessage = null)
        {
            if (string.IsNullOrEmpty(statusMessage) && titlePresentation != null &&
                titlePresentation.Phase != LovePlusTitlePhase.Hidden &&
                titleRoot != null && titleRoot.activeSelf &&
                TryTitleSettingsTransition(() => ShowDokodemoDateHome(null)))
            {
                return;
            }
            StopOriginalScenario();
            RetireStoryPhotography();
            SetStoryAnytimeGyroActive(false, playSound: false);
            if (storyAnytimeGyroButton != null)
                storyAnytimeGyroButton.gameObject.SetActive(false);
            if (dialogueRoot != null)
                dialogueRoot.SetActive(false);
            SetPrimaryPanelsInactiveCore(true, preserveTitlePresentation: true);
            EnsureTitleStoryBackground();
            backgroundPresentation?.SetBackgroundVisible(false);
            fullBleedBackdrop.SetActive(false);
            characterRoot.SetActive(false);

            if (dokodemoDateUi == null)
            {
                var uiParent = titleRoot != null ? titleRoot.transform : (canvas != null ? canvas.transform : safeAreaRoot);
                dokodemoDateUi = LovePlusDokodemoDateUi.Create(
                    uiParent,
                    uiFont,
                    EnsureDokodemoDateStore(),
                    saveStore ?? new LovePlusJsonSaveStore(Path.Combine(Application.persistentDataPath, "saves")),
                    () =>
                    {
                        if (TitleContentHostActive)
                            NavigateTitleSettings(ShowTitleMenu, returningToMainMenu: true);
                        else
                            ShowTitle();
                    },
                    StartDokodemoDateCourse);
                dokodemoDateUi.PlaySoundEffect = PlayUiSoundEffect;
            }
            dokodemoDateUi.ShowHub(statusMessage);
            dokodemoDateUi.transform.SetAsLastSibling();
        }

        private void StartDokodemoDateCourse(LovePlusDokodemoCourse course, string loverSlotId)
        {
            if (course == null || dokodemoDateSession != null) return;
            var store = saveStore ?? new LovePlusJsonSaveStore(Path.Combine(Application.persistentDataPath, "saves"));
            if (!store.TryLoad(loverSlotId, out var saveDoc) || saveDoc == null)
            {
                ShowDokodemoDateHome("无法读取所选恋人存档槽位。");
                return;
            }

            var sandbox = LovePlusSaveCodec.Restore(saveDoc);
            if (sandbox.Progression?.LoverMode?.IsActive != true)
            {
                ShowDokodemoDateHome("所选存档尚未进入恋人模式。");
                return;
            }

            if (!EnsureScriptBankCatalogLoaded())
            {
                ShowDokodemoDateHome("剧本库尚未就绪，请检查外部资源包。");
                return;
            }

            dokodemoDateUi?.Hide();

            dokodemoRunningSpotLoop = false;
            dokodemoAdvancingStage = false;
            dokodemoDateSession = new LovePlusDokodemoDatePlaySession(
                course,
                loverSlotId,
                sandbox.ScenarioState,
                sandbox.Progression,
                sandbox.StoryMode.Profile)
            {
                YieldPushPollEachFrame = true
            };

            dokodemoDateSession.BackdropStateChanged += ApplyDokodemoSpotBackdrop;
            dokodemoDateSession.MaskStateChanged += ApplyDokodemoSpotMask;
            dokodemoDateSession.PushWaitStateChanged += SetDokodemoPushWaitHudVisible;
            dokodemoDateSession.DateEditFoodModeRequested += OnDokodemoDateFoodModeRequested;

            var girlId = sandbox.Progression.LoverMode.GirlId;
            var openingToken = LovePlusDokodemoDatePlaySession.ResolveOpeningToken(girlId);
            var route = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, openingToken);
            var scene = new LovePlusDemoSceneDefinition(
                "dokodemo-date",
                "dokodemo-date",
                route.Entry.sceneId,
                route.ScenarioObject.index,
                route.Entry.script + ".scenario.json.gz",
                course.Title,
                "どこでも",
                presentsChoice: false,
                startsWithCharacter: false,
                includedInStoryRoute: false,
                visibleInSceneSelect: false,
                openingCharacter: -1);
            StartScene(scene, DemoPlayMode.DokodemoDate, 0, "dokodemo-date", route);
        }

        private void ConfigureDokodemoDateRuntime(NativeCommandRegistry commands)
        {
            if (activePlayMode != DemoPlayMode.DokodemoDate || dokodemoDateSession == null)
                return;

            var session = dokodemoDateSession;
            var runtime = scenarioDriver.Runtime;
            runtime.RejectGenericPortableCommands = true;
            session.Configure(commands, runtime);

            var girl = (uint)session.Progression.LoverMode.GirlId;
            commands.Register(43, context =>
            {
                var completed = ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                if (!LovePlusFashionDisplayCommands.TryReadCoordinate(context, out var kind, out var targetGirl) || targetGirl >= 3)
                    return completed;
                if (fashionPresentation.IsCoordinateLocked(targetGirl))
                    return completed;
                if (kind == 9 || kind > 32) kind = 3;
                ComposeScriptFashion(runtime, session.Progression.LoverMode, kind, targetGirl);
                return completed;
            }, replace: true);

            dokodemoDateText?.Dispose();
            dokodemoDateText = CreateLoverHomeTextScope();
            BindLoverCallingNameText(dokodemoDateText, session.State, session.Progression.LoverMode, session.Profile);
            BindSceneCallingNameVoice(ref dokodemoDateVoiceNames, dokodemoDateText, session.State, session.Progression.LoverMode, session.Profile);
            dokodemoDateText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(session.ExecutionClock));

            LovePlusLoverItemSession.Register(commands);
            LovePlusLoverItemSession.AttachForDate(
                runtime,
                session.Progression.LoverMode.Inventory,
                LovePlusLoverDateStageRules.Clock.FromDateTime(session.ExecutionClock));
            LovePlusLoverFoodTextCommands.Configure(commands, dokodemoDateText.SetNativeSlot, runtime: runtime);
            LovePlusLoverFoodSession.Register(commands);
            LovePlusLoverFoodSession.ConfigureMenuQueries(commands, session.ExecutionClock.Month);
            var foodSession = new LovePlusLoverFoodSession(
                session.ExecutionClock,
                1,
                () => runtime.ScriptBackground);
            foodSession.BindCookingOwners(() => girl, session.Progression.LoverMode.Inventory);
            LovePlusLoverFoodSession.Attach(runtime, foodSession);

            dokodemoDateFoodMenuPanel?.Dispose();
            dokodemoDateFoodMenuPanel = null;
            dokodemoDateFoodMenu?.Dispose();
            dokodemoDateFoodMenu = new LovePlusLoverFoodMenuSession(
                session.State,
                session.Progression.LoverMode.Wallet,
                session.ExecutionClock,
                _ => 0,
                ShowDokodemoDateFoodMenu);
            dokodemoDateFoodMenu.BindProcessKvs(runtime.ProcessKvs);
            dokodemoDateFoodMenu.Configure(commands, CreateScenarioAllWaitTicketCore);

            dokodemoDateFoodManager?.Dispose();
            dokodemoDateFoodManager = new LovePlusLoverFoodManagerState(
                session.Progression.LoverMode.Inventory,
                girl,
                manager => PresentLoverDateFood(manager, true),
                manager => PresentLoverDateFood(manager, false),
                () => dokodemoDateFoodMenu?.ClearProcessResult(),
                includeMenuResultKey: true,
                recipeMenuBank: EnsureLoverHomeRecipeMenu());
            dokodemoDateFoodManager.Configure(commands, runtime);
            LovePlusFoodDrawCommands.BindProcessOwners(runtime, session.Progression.LoverMode, runtime.GameState);
            dokodemoDateFoodManager.BindRecipeMenuTextSlots(dokodemoDateText.SetNativeSlot);
            dokodemoDateFoodManager.BindRegisteredLoadWait(CreateRegisteredFoodLoadWait);

            dokodemoDateFoodInput?.Dispose();
            dokodemoDateFoodInput = new LovePlusFoodInputSession(
                () => unchecked((ulong)(System.Diagnostics.Stopwatch.GetTimestamp() *
                    (1000000000.0 / System.Diagnostics.Stopwatch.Frequency))),
                selector => audioPresentation?.PlayFrameSynchronizedEffect(selector));
            dokodemoDateFoodInput.BindReadinessPhase(loverFoodReadinessPhase);
            dokodemoDateFoodInput.BindProcessKvs(runtime.ProcessKvs);
            dokodemoDateFoodInput.BindRegisteredWait(CreateRegisteredFoodInputWait);
            dokodemoDateFoodInput.Configure(commands, runtime);

            LovePlusProcessKvsCommands.ConfigureDefault(commands);
            dokodemoDateFoodKvs = LovePlusProcessKvsCommands.WaitForProcess(runtime);
            dokodemoDateFoodKvs.Configure(commands, runtime);
            dokodemoDateFoodKvs.BindRegisteredWait(CreateRegisteredFoodKvsWait);
            if (commands.TryGetHandler(563, out var kvsGetHandler))
            {
                var foodInput = dokodemoDateFoodInput;
                commands.Register(563, command => command.Arguments.Count == 1 &&
                    foodInput != null &&
                    foodInput.TryReadProcessPending(command.RequireLastArgument(), out _)
                    ? ScenarioCommandResult.Completed(foodInput.Read(command.RequireLastArgument()))
                    : kvsGetHandler(command), replace: true);
            }
            LovePlusLoverObentoCommands.ConfigureDefault(commands);
            LovePlusLoverObentoCommands.Bind(runtime, scriptGlobalInputs, () =>
            {
                if (!ReferenceEquals(dokodemoDateSession, session) || !ReferenceEquals(scenarioDriver?.Runtime, runtime))
                    throw new InvalidOperationException("Dokodemo obento inputs belong to a retired VM.");
            });
            commands.Register(186, LovePlusFashionFeedbackPreferenceCommands.Execute, replace: true);
        }

        private void OnDokodemoDateFoodModeRequested() => dokodemoDateFoodMenu?.EnableDateEditFoodMode();

        private void ShowDokodemoDateFoodMenu(LovePlusLoverFoodMenuSession menu)
        {
            dokodemoDateFoodMenuPanel?.Dispose();
            var owner = dokodemoDateSession;
            dokodemoDateFoodMenuPanel = CreateLoverFoodMenuPanel(
                menu,
                () => ReferenceEquals(dokodemoDateSession, owner),
                panel =>
                {
                    if (ReferenceEquals(dokodemoDateFoodMenuPanel, panel))
                        dokodemoDateFoodMenuPanel = null;
                });
        }

        private bool TryCompleteDokodemoDate()
        {
            if (activePlayMode != DemoPlayMode.DokodemoDate || dokodemoDateSession == null)
                return false;
            if (!dokodemoAdvancingStage)
            {
                dokodemoAdvancingStage = true;
                StartCoroutine(AdvanceOrFinishDokodemoDateCoroutine());
            }
            return true;
        }

        private IEnumerator AdvanceOrFinishDokodemoDateCoroutine()
        {
            var session = dokodemoDateSession;
            yield return null;
            if (!ReferenceEquals(session, dokodemoDateSession))
                yield break;

            try
            {
                if (!dokodemoRunningSpotLoop)
                {
                    dokodemoRunningSpotLoop = true;
                    dokodemoAdvancingStage = false;
                    var loopToken = LovePlusDokodemoDatePlaySession.ResolveSpotLoopToken(session.Progression.LoverMode.GirlId);
                    var route = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, loopToken);
                    var scene = new LovePlusDemoSceneDefinition(
                        "dokodemo-date-spots",
                        "dokodemo-date-spots",
                        route.Entry.sceneId,
                        route.ScenarioObject.index,
                        route.Entry.script + ".scenario.json.gz",
                        session.Course.Title,
                        "どこでも",
                        presentsChoice: false,
                        startsWithCharacter: false,
                        includedInStoryRoute: false,
                        visibleInSceneSelect: false,
                        openingCharacter: -1);
                    StartScene(scene, DemoPlayMode.DokodemoDate, 0, "dokodemo-date-spots", route);
                    yield break;
                }

                var title = session.Course.Title;
                scenarioRuntimeCompleted = scenarioRunSucceeded = true;
                StopOriginalScenario();
                ShowDokodemoDateHome($"「{title}」のデートを完了しました！（元のセーブデータは変更されていません）");
            }
            catch (Exception ex)
            {
                AbortDokodemoDate(ex.ToString());
            }
            finally
            {
                dokodemoAdvancingStage = false;
            }
        }

        private bool AbortDokodemoDate(string detail)
        {
            if (activePlayMode != DemoPlayMode.DokodemoDate || dokodemoDateSession == null)
                return false;
            Debug.LogError("LOVEPLUS_DOKODEMO_DATE_FAILED: " + detail);
            StopOriginalScenario();
            ShowDokodemoDateHome("随时随地约会已中断，原存档未受任何影响。");
            return true;
        }

        private void StopDokodemoDateSession()
        {
            SetDokodemoPushWaitHudVisible(false);
            if (dokodemoPushWaitHud != null)
            {
                Destroy(dokodemoPushWaitHud);
                dokodemoPushWaitHud = null;
            }
            backgroundPresentation?.ClearDokodemoCompositing();
            if (dokodemoRuntimePhotoTex != null)
            {
                Destroy(dokodemoRuntimePhotoTex);
                dokodemoRuntimePhotoTex = null;
            }
            if (dokodemoRuntimeMaskTex != null)
            {
                Destroy(dokodemoRuntimeMaskTex);
                dokodemoRuntimeMaskTex = null;
            }

            dokodemoDateFoodKvs = null;
            dokodemoDateFoodMenuPanel?.Dispose();
            dokodemoDateFoodMenuPanel = null;
            dokodemoDateFoodMenu?.Dispose();
            dokodemoDateFoodMenu = null;
            dokodemoDateFoodInput?.Dispose();
            dokodemoDateFoodInput = null;
            if (loverFoodPointer != null)
            {
                loverFoodPointer.BindInput(null);
                loverFoodPointer.gameObject.SetActive(false);
            }
            if (ReferenceEquals(subscribedFoodManager, dokodemoDateFoodManager) && dokodemoDateFoodManager != null)
            {
                loverDateFoodPresenter?.Dispose();
                loverDateFoodPresenter = null;
                subscribedFoodManager = null;
            }
            dokodemoDateFoodManager?.Dispose();
            dokodemoDateFoodManager = null;
            dokodemoDateText?.Dispose();
            dokodemoDateText = null;
            ReleaseSceneCallingNameVoice(ref dokodemoDateVoiceNames);

            if (dokodemoDateSession != null)
            {
                dokodemoDateSession.BackdropStateChanged -= ApplyDokodemoSpotBackdrop;
                dokodemoDateSession.MaskStateChanged -= ApplyDokodemoSpotMask;
                dokodemoDateSession.PushWaitStateChanged -= SetDokodemoPushWaitHudVisible;
                dokodemoDateSession.DateEditFoodModeRequested -= OnDokodemoDateFoodModeRequested;
                dokodemoDateSession.Dispose();
                dokodemoDateSession = null;
            }

            dokodemoRunningSpotLoop = false;
            dokodemoAdvancingStage = false;
        }

        private void ApplyDokodemoSpotBackdrop(LovePlusDokodemoSpot spot, bool visible)
        {
            if (backgroundPresentation == null) return;
            if (!visible || spot == null)
            {
                backgroundPresentation.SetDokodemoPhotoBackdrop(null, false);
                return;
            }
            EnsureDokodemoRuntimeTextures(spot);
            backgroundPresentation.SetDokodemoPhotoBackdrop(dokodemoRuntimePhotoTex, true);
        }

        private void ApplyDokodemoSpotMask(LovePlusDokodemoSpot spot, bool visible)
        {
            if (backgroundPresentation == null) return;
            if (!visible || spot == null)
            {
                backgroundPresentation.SetDokodemoForegroundMask(dokodemoRuntimePhotoTex, null, false);
                return;
            }
            EnsureDokodemoRuntimeTextures(spot);
            backgroundPresentation.SetDokodemoForegroundMask(dokodemoRuntimePhotoTex, dokodemoRuntimeMaskTex, true);
        }

        private void EnsureDokodemoRuntimeTextures(LovePlusDokodemoSpot spot)
        {
            var store = EnsureDokodemoDateStore();
            var photoBytes = store.ReadSpotPhotoBytes(spot) ?? LovePlusDokodemoDateUi.GenerateSampleLandscapePng(0, spot.Season);
            if (dokodemoRuntimePhotoTex == null)
                dokodemoRuntimePhotoTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            dokodemoRuntimePhotoTex.LoadImage(photoBytes, false);
            dokodemoRuntimePhotoTex.wrapMode = TextureWrapMode.Clamp;

            var maskBytes = store.ReadSpotMaskBytes(spot);
            var w = Math.Max(1, spot.MaskWidth);
            var h = Math.Max(1, spot.MaskHeight);
            if (dokodemoRuntimeMaskTex == null || dokodemoRuntimeMaskTex.width != w || dokodemoRuntimeMaskTex.height != h)
            {
                if (dokodemoRuntimeMaskTex != null) Destroy(dokodemoRuntimeMaskTex);
                dokodemoRuntimeMaskTex = new Texture2D(w, h, TextureFormat.R8, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }

            // Flip vertical row order from top-down mask buffer to Unity bottom-up UV texture space.
            var flipped = new byte[w * h];
            var hasAnyForeground = false;
            for (var y = 0; y < h; y++)
            {
                var srcRow = (h - 1 - y) * w;
                var dstRow = y * w;
                for (var x = 0; x < w; x++)
                {
                    var v = (srcRow + x < maskBytes.Length && maskBytes[srcRow + x] != 0) ? (byte)255 : (byte)0;
                    flipped[dstRow + x] = v;
                    hasAnyForeground |= v != 0;
                }
            }
            if (!hasAnyForeground)
            {
                Destroy(dokodemoRuntimeMaskTex);
                dokodemoRuntimeMaskTex = null;
                return;
            }
            dokodemoRuntimeMaskTex.SetPixelData(flipped, 0);
            dokodemoRuntimeMaskTex.Apply(false, false);
        }

        private void SetDokodemoPushWaitHudVisible(bool visible)
        {
            if (!visible)
            {
                if (dokodemoPushWaitHud != null)
                    dokodemoPushWaitHud.SetActive(false);
                return;
            }
            if (dokodemoDateSession == null) return;
            if (dialogueRoot != null)
                dialogueRoot.SetActive(false);
            if (dokodemoPushWaitHud == null)
            {
                var hudParent = canvas != null ? canvas.transform : safeAreaRoot;
                dokodemoPushWaitHud = new GameObject("Dokodemo Spot Push Wait HUD", typeof(RectTransform), typeof(Image));
                dokodemoPushWaitHud.transform.SetParent(hudParent, false);
                var rt = (RectTransform)dokodemoPushWaitHud.transform;
                rt.anchorMin = new Vector2(0.5f, 0f);
                rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 44f);
                rt.sizeDelta = new Vector2(226f, 34f);
                dokodemoPushWaitHud.GetComponent<Image>().color = new Color(0.18f, 0.14f, 0.22f, 0.82f);

                LovePlusTexturedButton.Create(dokodemoPushWaitHud.transform, uiFont, "Dokodemo Open Camera", "撮影する",
                    new Vector2(-72f, 0f), new Vector2(68f, 24f), () =>
                    {
                        OpenStoryPhotography();
                    }, fontSize: 9);

                LovePlusTexturedButton.Create(dokodemoPushWaitHud.transform, uiFont, "Dokodemo Next Spot", "次の場所へ ▶",
                    new Vector2(4f, 0f), new Vector2(76f, 24f), () =>
                    {
                        PlayUiSoundEffect(0x0100031Au);
                        dokodemoDateSession?.TriggerAdvanceNextSpot();
                    }, fontSize: 9);

                LovePlusTexturedButton.Create(dokodemoPushWaitHud.transform, uiFont, "Dokodemo Quit Date", "終了",
                    new Vector2(80f, 0f), new Vector2(56f, 24f), () =>
                    {
                        PlayUiSoundEffect(0x0100031Au);
                        dokodemoDateSession?.TriggerAbortDate();
                    }, fontSize: 9);
            }
            dokodemoPushWaitHud.SetActive(true);
            dokodemoPushWaitHud.transform.SetAsLastSibling();
        }
    }
}
