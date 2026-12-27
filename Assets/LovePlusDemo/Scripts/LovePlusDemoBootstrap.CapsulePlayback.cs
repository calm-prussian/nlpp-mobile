using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusCapsuleGalleryCatalog capsuleCatalog;
        private LovePlusCapsuleGalleryProgress capsuleProgress;
        private LovePlusCapsulePlaybackSession capsulePlayback;
        private LovePlusCapsulePlaybackInputs.Result capsuleInputs;
        private LovePlusCapsuleAssociatedSave capsuleAssociated;
        private LovePlusLoverDateTextScope capsuleText;
        private LovePlusScriptCallingNameVoice capsuleVoiceNames;
        private LovePlusPlayerProfile capsuleNameProfile;
        private Func<uint, uint?> capsuleVoiceResolver;
        private LovePlusCapsuleStaffRoll capsuleStaffRoll;
        private readonly LovePlusStaffRollCaptionBank capsuleCaptionBank = new LovePlusStaffRollCaptionBank();
        private IDisposable capsuleActivityMode;
        private GameObject capsuleExitRoot;
        private Button capsuleExitButton;
        private int capsulePlaybackGeneration;
        private bool capsuleStopping, capsuleTestPlayback, capsuleUsesConstructedHistory;
        private RectTransform capsuleConcertChoiceRoot;
        private int capsuleChoiceGeneration;
        private string capsuleFailure;

#if UNITY_EDITOR
        internal Func<Task, Task> capsuleEditorPreparation;
#endif

        private void BindCapsuleGalleryPage()
        {
            capsuleCatalog ??= LovePlusCapsuleGalleryCatalog.LoadResource();
            capsuleProgress = saveStore.LoadCapsuleProgress(capsuleCatalog) ??
                (capsuleCommonEmptyAtBoot ? LovePlusCapsuleGalleryProgress.CreateNativeConstructed(capsuleCatalog) :
                    new LovePlusCapsuleGalleryProgress(capsuleCatalog));
            eventGalleryUi.InitializeCapsule(capsuleCatalog, capsuleProgress, PlayCapsuleEntry,
                snapshot => saveStore.SaveCapsuleProgress(capsuleCatalog, snapshot),
                eventGalleryUi.AllContentAvailable ? entry => StartCapsuleEntry(entry, testing: true) : null);
        }

        private void PlayCapsuleEntry(LovePlusCapsuleGalleryCatalog.Entry entry) => StartCapsuleEntry(entry, testing: false);

        private void StartCapsuleEntry(LovePlusCapsuleGalleryCatalog.Entry entry, bool testing)
        {
            if (capsulePlayback != null) throw new InvalidOperationException("A Capsule child is already active.");
            if (!ReferenceEquals(capsuleCatalog.RequireEntry(entry.Id), entry) || entry.Hidden ||
                (testing ? !eventGalleryUi.AllContentAvailable :
                    !capsuleProgress.TryReadUnlocked(entry, out var unlocked) || !unlocked))
                throw new InvalidOperationException("Capsule confirmation no longer belongs to its directory.");
            var band = saveStore.LoadSharedBandSettings();
            StopOriginalScenario();
            SetPrimaryPanelsInactive();
            capsuleTestPlayback = testing;
            capsuleUsesConstructedHistory = false;
            capsulePlayback = new LovePlusCapsulePlaybackSession(entry, true, true, band, testing ? null : ProcessRandom,
                allowUnobservedBand: true);
            capsuleFailure = null;
            var generation = ++capsulePlaybackGeneration;
            activePlayMode = DemoPlayMode.ScriptBankReplay;
            activeOpeningProfile = new LovePlusOpeningProfileState();
            BeginScenarioLoadingPresentation();
            var owner = capsulePlayback;
            var loading = StartCoroutine(LoadCapsuleEntry(owner, generation));
            if (IsCurrentCapsule(owner, generation) && scenarioDriver == null) scenarioLoadCoroutine = loading;
        }

        private bool IsCurrentCapsule(LovePlusCapsulePlaybackSession owner, int generation) =>
            ReferenceEquals(capsulePlayback, owner) && generation == capsulePlaybackGeneration && !capsuleStopping && !owner.IsStopped;

        private IEnumerator LoadCapsuleEntry(LovePlusCapsulePlaybackSession owner, int generation)
        {
            yield return null; //Confirmation publishes before the private child can run.
            if (!IsCurrentCapsule(owner, generation)) yield break;
            LovePlusLoadedScenario loaded = null; Task motions = null; Exception failure = null;
            try
            {
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("Scenario content is unavailable.");
                var history = capsuleTestPlayback ? null : saveStore.LoadCapsuleHistory();
                if (!capsuleTestPlayback && history == null && capsuleCommonEmptyAtBoot)
                { history = LovePlusCapsuleHistory.CreateNativeConstructed(); history.ReadEmptyExtraGalleryBlock(); }
                if (!capsuleTestPlayback && (history == null || !history.HasObservedUsage(owner.Entry.Girl, owner.Entry.Index)))
                {
                    // An old directory can preserve an unlock without its history row.
                    // Play with constructed appearance/clock inputs for this viewing only.
                    history = null;
                    capsuleUsesConstructedHistory = true;
                    Debug.Log("LOVEPLUS_CAPSULE_NO_CAPTURED_HISTORY: " + owner.Entry.Id);
                }
                var associated = capsuleTestPlayback || capsuleUsesConstructedHistory
                    ? LovePlusCapsuleAssociatedSave.CreateUnassociatedPreview() : saveStore.LoadCapsuleAssociatedSlot(0);
                capsuleAssociated = associated;
                capsuleNameProfile = ReadGalleryPlayerProfile() ?? associated.Profile;
                capsuleInputs = LovePlusCapsulePlaybackInputs.Prepare(owner.Entry, LoverLocalNow,
                    history == null ? LovePlusCapsulePlaybackInputs.OwnerPresence.Absent :
                        LovePlusCapsulePlaybackInputs.OwnerPresence.Present, history, associated.ProfileGirl,
                    (girl, background, filter) => associated.CaptureFashion(girl, background, filter,
                        fashionPresentation.CaptureCapsuleAssociatedFashion));
                owner.Prepare(associated, capsuleInputs, true, null);
                activeScenarioState = owner.Context.State;
                RefreshDialogueTextResolver();
                ConfigureStoryFashionContext();
                fashionPresentation.ResetAllCharacters();
                ConfigureOpeningCharacter(owner.Entry.Girl);
                // 0x43dd80..0x43dd9c: mode 3 sets FashionOwner+0x84 = 1 for the entry girl.
                capsuleActivityMode?.Dispose();
                capsuleActivityMode = fashionPresentation.BeginActivityAppearanceMode((uint)owner.Entry.Girl, 1);
                fashionPresentation.ApplyArchivedDateAppearance((uint)owner.Entry.Girl, capsuleInputs.CaptureAppearance());
                characterRoot.SetActive(false);
                backgroundPresentation.ConfigureRuntimeContext(LovePlusDemoStoryFlow.OpeningBackgroundContextMask(ResolveScenarioSeason()));
                backgroundPresentation.SetBackgroundVisible(true);
                selectedActivity = owner.Entry.Title;
                SetScenarioHud(owner.Entry.Title, "回想");
                loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, owner.Entry.Token);
                selectedScriptBankLoaded = loaded;
                motions = scenarioFashionSession.PrepareScenarioMotionsAsync(loaded.ScenarioObject);
#if UNITY_EDITOR
                if (capsuleEditorPreparation != null) motions = capsuleEditorPreparation(motions) ??
                    throw new InvalidOperationException("Capsule preparation gate returned no task.");
#endif
            }
            catch (Exception error) { failure = error; }
            if (failure != null) { FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, failure); yield break; }
            while (IsCurrentCapsule(owner, generation) && !motions.IsCompleted) yield return null;
            if (!IsCurrentCapsule(owner, generation)) yield break;
            LovePlusFriendMailTextCatalog textCatalog = null;
            var bandChoice = -1;
            try
            {
                motions.GetAwaiter().GetResult();
                textCatalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                if (owner.NeedsConcertBandChoice)
                {
                    ShowCapsuleConcertBandChoice(textCatalog, index => bandChoice = index);
                    EndScenarioLoadingPresentation();
                }
            }
            catch (Exception error) { failure = error; }
            if (failure != null) { FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, failure); yield break; }
            if (capsuleConcertChoiceRoot != null)
            {
                while (IsCurrentCapsule(owner, generation) && bandChoice < 0) yield return null;
                if (!IsCurrentCapsule(owner, generation)) yield break;
                CloseCapsuleConcertBandChoice();
                scenarioLoadCoroutine = null;
                if (bandChoice == 4)
                {
                    FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind.StartStop);
                    yield break;
                }
                owner.SelectConcertReplayBand((byte)bandChoice);
            }
            try
            {
                scenarioLoadCoroutine = null;
                loaded.Presentations?.ResetPresentationCursors();
                var commands = CreateScriptBankScenarioCommands(loaded.Presentations, loaded.Entry.script, false);
                capsuleStaffRoll = gameObject.AddComponent<LovePlusCapsuleStaffRoll>();
                capsuleStaffRoll.Configure(canvas, uiFont, textCatalog, commands, capsuleCaptionBank, error =>
                {
                    if (IsCurrentCapsule(owner, generation))
                        FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, error);
                }, hardwarePosition: HardwarePosition, dialogueTextResolver: dialogueTextResolver,
                    fitScrollRows: true);
                var runtime = owner.CreateRuntime(commands, loaded.Scripts, loaded.Presentations == null ? null :
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, scenarioPresentation, screenPresentation), scriptGlobalInputs);
                capsuleStaffRoll.BindRuntime(runtime);
                runtime.RejectGenericPortableCommands = true;
                capsuleText = CreateLoverHomeTextScope();
                owner.InitializeText(capsuleText, textCatalog, capsuleNameProfile);
                capsuleNameProfile ??= CapsuleAssociatedNameProfile();
                capsuleVoiceNames = new LovePlusScriptCallingNameVoice(runtime, capsuleNameProfile,
                    capsuleAssociated.ProfileGirl, false, owner.Process.Replay, textCatalog, capsuleText.SetNativeSlot);
                var names = capsuleVoiceNames;
                capsuleVoiceResolver = selector =>
                {
                    if (!IsCurrentCapsule(owner, generation) || !ReferenceEquals(capsuleVoiceNames, names) ||
                        !ReferenceEquals(scenarioDriver?.Runtime, runtime))
                        throw new InvalidOperationException("Capsule name voice belongs to a retired Process.");
                    return names.Resolve(selector);
                };
                scenarioPresentation.SpecialVoiceResolver = capsuleVoiceResolver;
                scenarioDriver = gameObject.AddComponent<ScenarioRuntimeDriver>();
                scenarioDriver.Initialize(runtime, new ScenarioTicketCompletionSet(scenarioPresentation, audioPresentation,
                    touchPresentation, backgroundPresentation, eventSpritePresentation, screenPresentation,
                    AllPresentationBarrier));
                //Keep CreateRuntime's final scene/VM guards and query table;
                //only lend its actual C0 view/metadata after the driver exists.
                BindScenarioItemSpriteOutput(owner.Process.Replay);
                ConfigureExamCorrectCommands(runtime, owner.Process.Replay, () =>
                {
                    if (!IsCurrentCapsule(owner, generation) || !ReferenceEquals(scenarioDriver?.Runtime, runtime))
                        throw new InvalidOperationException("Capsule exam result belongs to a retired playback.");
                });
                ConfigureReplaySelectSkipCommands(runtime, owner.Process.Replay, () =>
                {
                    if (!IsCurrentCapsule(owner, generation) || !ReferenceEquals(scenarioDriver?.Runtime, runtime))
                        throw new InvalidOperationException("Capsule answer skip belongs to a retired playback.");
                });
                Action validateCapsuleProcess = () =>
                {
                    if (!IsCurrentCapsule(owner, generation) || !ReferenceEquals(scenarioDriver?.Runtime, runtime) ||
                        !ReferenceEquals(activeScenarioState, runtime.GameState))
                        throw new InvalidOperationException("The Capsule private Process has retired.");
                    if (!ReferenceEquals(owner.Runtime, runtime) || !ReferenceEquals(runtime.LoverScriptProcess, owner.Process))
                        throw new InvalidOperationException("The Capsule private Process has been replaced.");
                };
                ConfigureCameraCommandOwners(runtime, validateCapsuleProcess);
                LovePlusFashionDisplayCommands.Bind(runtime, new LovePlusFashionDisplayCommands.Inputs
                {
                    ItemMask = fashionPresentation.SelectScriptItemMaskOwner(owner.Process),
                    Coordinate = (kind, girl) => ComposeScriptFashion(runtime, owner.Context.Lover, kind, girl),
                    Validate = validateCapsuleProcess
                });
                LovePlusEventSpriteCommands.Bind(runtime, girl => fashionPresentation?.CaptureScriptQueryAppearance(girl,
                    LovePlusReviewedStateQueryCommands.BackgroundOverride(runtime)), validateCapsuleProcess);
                ConfigureAudioProcessOwners(runtime, owner.Context.Lover, 0, validateCapsuleProcess, useGlobalMap: true);
                ConfigureReviewedQuizOwners(runtime, owner.Context.Lover, null, validateCapsuleProcess);
                LovePlusQuizCommands.BindText(runtime, capsuleText, textCatalog, validateCapsuleProcess);
                LovePlusCallingDateCommands.Bind(runtime, new LovePlusCallingDateCommands.Inputs
                { Schedule = () => null, Validate = validateCapsuleProcess });
                ConfigureCapsuleVisitCommands(runtime, owner.Process, validateCapsuleProcess);
                ConfigureProcessPersonEyes(runtime, () =>
                {
                    if (!IsCurrentCapsule(owner, generation) || !ReferenceEquals(scenarioDriver?.Runtime, runtime) ||
                        !ReferenceEquals(owner.Runtime, runtime) || !ReferenceEquals(runtime.LoverScriptProcess, owner.Process))
                        throw new InvalidOperationException("Capsule person eyes belongs to a retired private Process.");
                });
                scenarioDriver.Suspended += OnScenarioSuspended;
                scenarioDriver.Completed += _ =>
                { if (IsCurrentCapsule(owner, generation) && !eventGallerySkipInProgress) FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind.End); };
                scenarioDriver.Faulted += error =>
                { if (IsCurrentCapsule(owner, generation)) FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, error); };
                SubscribeScenarioDebugTrace(scenarioDriver, commands);
                scenarioSessionActive = true; scenarioRuntimeCompleted = false; scenarioAdvanceRequested = false;
                Debug.Log($"LOVEPLUS_CAPSULE_PLAY_START: {owner.Entry.Id}, token=0x{owner.Entry.Token:x16}");
                scenarioDriver.StartScenario(loaded.ScenarioObject, owner.Entry.EntrySelector);
                EndScenarioLoadingPresentation();
            }
            catch (Exception error)
            { if (IsCurrentCapsule(owner, generation)) FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, error); }
        }

        private void ShowCapsuleConcertBandChoice(LovePlusFriendMailTextCatalog text, Action<int> choose)
        {
            capsuleConcertChoiceRoot = LovePlusInformationDialog.CreateModalLayer(canvas.transform, "Concert Band Choice");
            var dialog = LovePlusInformationDialog.Create(capsuleConcertChoiceRoot, uiFont, "Concert Band Dialog", Vector2.zero,
                "请选择本次回放的乐队名");
            var root = capsuleConcertChoiceRoot;
            void AddChoice(int index, string label, Vector2 position)
            {
                LovePlusStandardButton.Create(dialog.transform, uiFont, $"Concert Band {index}", label, position,
                    new Vector2(100f, 34f), () =>
                    {
                        if (!ReferenceEquals(capsuleConcertChoiceRoot, root) || !root.gameObject.activeSelf) return;
                        PlayUiSoundEffect(0x0100031au);
                        root.gameObject.SetActive(false);
                        choose(index);
                    });
            }
            for (var index = 0; index < 4; index++)
                AddChoice(index, text.Resolve(0x208, index), new Vector2(index % 2 == 0 ? -53f : 53f, 42f - index / 2 * 43f));
            AddChoice(4, "返回", new Vector2(0f, -58f));
        }

        private void CloseCapsuleConcertBandChoice()
        {
            if (capsuleConcertChoiceRoot != null)
            {
                capsuleConcertChoiceRoot.gameObject.SetActive(false);
                Destroy(capsuleConcertChoiceRoot.gameObject);
            }
            capsuleConcertChoiceRoot = null;
        }

        private void ConfigureCapsuleVisitCommands(ScenarioRuntime runtime, LovePlusLoverScriptProcessState process, Action validate)
        {
            RetireVisitCommandOwners();
            visitCommandRuntime = runtime;
            var owner = callingNameGlobalMapOwner;
            var map = callingNameGlobalMapSource;
            LovePlusFriendSpotVisitCommands.Bind(runtime, new LovePlusFriendSpotVisitCommands.Inputs
            {
                Replay = process.Replay,
                //43f20c supplies Context+68=0, copied to Process+b4 by3f46d8.
                C0Present = false,
                MapPresent = callingNameGlobalMapObserved ? map != null : (bool?)null,
                Map = map,
                Clock = () => runtime.ScriptInputClock,
                Background = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime),
                Extra = () => process.ContextClockMode.HasValue ? process.ContextClockMode.Value != 0 : (bool?)null,
                DatePresent = () => scriptGlobalInputs.DatePresent,
                DateTheaterSelection = () => (loverDateSession?.Date ?? loverArchiveDate?.Date)?.CinemaSelection,
                Validate = () =>
                {
                    validate();
                    if (!ReferenceEquals(owner, callingNameGlobalMapOwner) || !ReferenceEquals(map, callingNameGlobalMapSource))
                        throw new InvalidOperationException("The Capsule location command's global Map owner was replaced.");
                }
            });
        }

        private void ShowCapsuleSaveRetry(int generation)
        {
            if (capsuleExitRoot != null) return;
            capsuleExitRoot = CreateScenarioOverlay("Capsule Save Retry", canvas.transform, canvas);
            var rect = (RectTransform)capsuleExitRoot.transform;
            Stretch(rect); capsuleExitRoot.AddComponent<LovePlusSafeArea>();
            capsuleExitButton = CreateSizedTextButton(rect, "重试保存", new Vector2(-48, -112), new Vector2(76, 30), 11,
                () => { if (capsulePlayback != null && generation == capsulePlaybackGeneration)
                    FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind.StartStop); });
            var buttonRect = (RectTransform)capsuleExitButton.transform.parent;
            buttonRect.anchorMin = buttonRect.anchorMax = Vector2.one;
        }

        private Action CapsuleAdvanceCallback()
        {
            var owner = capsulePlayback; var runtime = scenarioDriver.Runtime;
            var line = scenarioDialoguePresentationGeneration;
            return () =>
            {
                if (ReferenceEquals(capsulePlayback, owner) && !capsuleStopping && !owner.IsStopped &&
                    ReferenceEquals(scenarioDriver?.Runtime, runtime) && line == scenarioDialoguePresentationGeneration)
                    OnScenarioAdvance();
            };
        }

        private LovePlusPlayerProfile CapsuleAssociatedNameProfile()
        {
            var associated = capsuleAssociated ?? throw new InvalidOperationException("Capsule normal Profile owner is unavailable.");
            var profile = associated.Profile;
            if (!associated.HasSave)
            {
                //Only the known-empty native Player branch uses the original
                //constructor text. This projection is never a saved Profile.
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                profile = new LovePlusPlayerProfile(text.Resolve(0x718a, 2), text.Resolve(0x718a, 3),
                    text.Resolve(0x718a, 4), text.Resolve(0x718a, 5), associated.BirthMonth, associated.BirthDay);
            }
            return profile ?? throw new InvalidOperationException("Associated Capsule Profile is incomplete.");
        }

        private LovePlusDialogueProfile CapsuleDialogueProfile(string firstPerson) =>
            SavedCallingNameProfile(capsulePlayback.Context.State, capsulePlayback.Context.Lover,
                capsuleNameProfile ?? CapsuleAssociatedNameProfile(), firstPerson);

        private void ShowCapsuleChoices(System.Collections.Generic.IReadOnlyList<SceneChoiceCandidate> choices)
        {
            var owner = capsulePlayback; var runtime = scenarioDriver.Runtime;
            var generation = ++capsuleChoiceGeneration;
            dialoguePresenter.ShowScenarioChoices(choices, (index, candidate) =>
            {
                if (ReferenceEquals(capsulePlayback, owner) && !capsuleStopping && !owner.IsStopped &&
                    ReferenceEquals(scenarioDriver?.Runtime, runtime) && generation == capsuleChoiceGeneration)
                { capsuleChoiceGeneration++; OnScenarioChoiceSelected(index, candidate); }
            });
            EndScenarioLoadingPresentation();
        }

        //The stopped child remains the owner until its frozen common save has
        //succeeded. Retry never starts another VM or rereads the associated slot.
        private bool FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind kind, Exception failure = null, bool returnToList = true)
        {
            var owner = capsulePlayback;
            if (owner == null) return true;
            if (capsuleStopping) return false;
            CloseCapsuleConcertBandChoice();
            if (failure != null) capsuleFailure = failure.ToString();
            capsuleStopping = true;
            try
            {
                if (!owner.PresentationStopped)
                    owner.Stop(kind, () =>
                    {
                        if (scenarioDriver != null) { scenarioDriver.SetPaused(true); scenarioDriver.enabled = false; }
                        dialoguePresenter?.HideScenarioContent(stopVoice: true);
                        if (scenarioSilentAutoAdvanceCoroutine != null)
                        { StopCoroutine(scenarioSilentAutoAdvanceCoroutine); scenarioSilentAutoAdvanceCoroutine = null; }
                        if (capsuleStaffRoll != null)
                        {
                            capsuleStaffRoll.Retire();
                            Destroy(capsuleStaffRoll);
                            capsuleStaffRoll = null;
                        }
                        if (ReferenceEquals(scenarioPresentation?.SpecialVoiceResolver, capsuleVoiceResolver))
                            scenarioPresentation.SpecialVoiceResolver = null;
                        capsuleVoiceNames?.Dispose(); capsuleVoiceNames = null;
                        capsuleVoiceResolver = null; capsuleNameProfile = null;
                        capsuleActivityMode?.Dispose(); capsuleActivityMode = null;
                        StopOriginalScenarioCore(false, false);
                        capsuleText?.Dispose(); capsuleText = null;
                        characterRoot.SetActive(false);
                        backgroundPresentation?.SetBackground(uint.MaxValue, 0u);
                        backgroundPresentation.SetBackgroundVisible(false);
                        fullBleedBackdrop.SetActive(false);
                        ScheduleUnusedAssetUnload();
                    });
                owner.SaveExitCommon(!capsuleTestPlayback && !capsuleUsesConstructedHistory, saveStore.SaveCapsuleBandSettings);
                owner.Dispose(); capsulePlayback = null; capsuleInputs = null; capsuleAssociated = null;
                capsuleTestPlayback = capsuleUsesConstructedHistory = false;
                RefreshDialogueTextResolver();
                capsulePlaybackGeneration++;
                if (capsuleExitRoot != null) Destroy(capsuleExitRoot);
                capsuleExitRoot = null; capsuleExitButton = null;
                if (returnToList)
                {
                    ResumeCapsuleGalleryAfterPlayback(capsuleFailure);
                }
                if (capsuleFailure != null) Debug.LogWarning("LOVEPLUS_CAPSULE_PLAY_FAILED: " + capsuleFailure);
                else Debug.Log("LOVEPLUS_CAPSULE_PLAY_RETURNED: " + owner.Entry.Id);
                return true;
            }
            catch (Exception error)
            {
                ShowCapsuleSaveRetry(capsulePlaybackGeneration);
                SetScenarioHud("回放保存未完成", "请重试");
                Debug.LogWarning("LOVEPLUS_CAPSULE_EXIT_PENDING: " + error.Message);
                return false;
            }
            finally { capsuleStopping = false; }
        }
        private void ResumeCapsuleGalleryAfterPlayback(string failure)
        {
            EnsureTitleStoryBackground();
            if (failure == null) eventGalleryUi.ResumeCapsuleListAfterPlayback();
            else eventGalleryUi.ShowError("这段青春回忆未能播放，请检查历史记录或资源后重试。");
        }

    }
}
