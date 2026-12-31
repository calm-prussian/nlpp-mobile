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
        private string gallerySaveRoot;
        private string galleryObservedSlotRoot;
        private readonly (bool Observed, bool PrimaryExists, long PrimaryTicks, long PrimaryLength,
            bool BackupExists, long BackupTicks, long BackupLength)[] galleryObservedSlotStamps =
            new (bool, bool, long, long, bool, long, long)[LovePlusJsonSaveStore.StorySlotCount];
        private LovePlusEventGalleryCatalog eventGalleryCatalog;
        private LovePlusEventGalleryProgress eventGalleryProgress;
        private LovePlusEventGalleryUi eventGalleryUi;
        private LovePlusDreamGalleryCatalog dreamGalleryCatalog;
        private LovePlusDreamGalleryProgress dreamGalleryProgress;
        private LovePlusSpecialGalleryCatalog specialGalleryCatalog;
        private LovePlusSpecialGalleryProgress specialGalleryProgress;
        private LovePlusBonusCollectionCatalog bonusCollectionCatalog;
        private LovePlusBonusCollectionProgress bonusCollectionProgress;
        private bool eventGalleryReplay;
        private LovePlusEventGalleryPlaybackContext eventGalleryContext;
        private LovePlusEventGalleryEntry currentGalleryEntry;
        private LovePlusOriginalCalendarDate galleryReplayDate;
        private DateTime? scriptBankReplayClock;
        private int? galleryPreviousBackgroundRoomStyle;
        private LovePlusCapsuleStaffRoll scenarioStaffRoll;
        private Button eventGallerySkipButton;
        private Button scriptBankSkipButton;
        private bool eventGallerySkipInProgress;
        private Image eventGalleryEntryCover;
        private AsyncOperation unusedAssetUnloadOperation;
        private bool GalleryReplayOwnsDialogue => eventGalleryReplay || capsulePlayback?.IsStopped == false || IsTravelGalleryPlaying;

        private void ScheduleUnusedAssetUnload()
        {
            LovePlus.Content.LovePlusResources.TrimCaches();
            if (unusedAssetUnloadOperation != null && !unusedAssetUnloadOperation.isDone) return;
            unusedAssetUnloadOperation = Resources.UnloadUnusedAssets();
        }

        private void StartGalleryReplayTransition(Action launch)
        {
            var transition = LovePlusScreenTransition.ForCanvas(canvas);
            if (transition.IsRunning || titleSettingsTransitionBusy) return;
            StartCoroutine(OpenGalleryReplayUnderCover(transition, launch));
        }

        private IEnumerator OpenGalleryReplayUnderCover(LovePlusScreenTransition transition, Action launch)
        {
            var source = eventGalleryUi;
            var page = source.CurrentPage;
            transition.Cover(.16f);
            var cover = transition.Surface;
            eventGalleryEntryCover = cover;
            var restoreDialogue = false;
            try
            {
                while (ReferenceEquals(transition.Surface, cover) && !transition.IsCovered) yield return null;
                if (!ReferenceEquals(transition.Surface, cover) || !source.IsVisible || source.CurrentPage != page)
                    yield break;

                var previousBackground = backgroundPresentation.Current;
                restoreDialogue = !dialoguePresenter.IsScenarioPaused;
                dialoguePresenter.SetScenarioPaused(true);
                launch();

                while (ReferenceEquals(transition.Surface, cover) &&
                    (titleSettingsTransitionBusy || startupSequence.IsLoading ||
                     ((eventGalleryReplay || capsulePlayback?.IsStopped == false || IsTravelGalleryPlaying) &&
                      !IsScenarioOpeningReady(previousBackground))))
                    yield return null;
                if (!ReferenceEquals(transition.Surface, cover)) yield break;

                transition.Finish(.24f);
                while (ReferenceEquals(transition.Surface, cover)) yield return null;
            }
            finally
            {
                if (ReferenceEquals(transition.Surface, cover)) transition.Cancel();
                if (ReferenceEquals(eventGalleryEntryCover, cover))
                {
                    eventGalleryEntryCover = null;
                    if (restoreDialogue) dialoguePresenter.SetScenarioPaused(false);
                }
            }
        }

        private bool IsScenarioOpeningReady(LovePlusBackgroundResolution previousBackground)
        {
            if (capsuleConcertChoiceRoot != null) return true;
            if (IsTravelGalleryPlaying && travelOvernight != null) return travelOvernight.ReplayOpeningReady;
            var runtime = scenarioDriver?.Runtime;
            if (runtime == null || AllPresentationBarrier.IsBusy ||
                runtime.PendingTicket?.Kind == ScenarioTicketKind.AllPresentation) return false;
            if (runtime.PendingTicket?.Kind is ScenarioTicketKind.Dialogue or ScenarioTicketKind.Choice or ScenarioTicketKind.Touch)
                return true;

            // A visual opening can play its authored timers before its first line.
            // Ignore the previous replay's background until this script has drawn a new frame.
            return screenPresentation.OverlayAlpha == 0f &&
                (eventSpritePresentation.IsVisible || characterRoot.activeInHierarchy ||
                 (backgroundPresentation.BackgroundVisible && backgroundPresentation.Current != null &&
                  !ReferenceEquals(backgroundPresentation.Current, previousBackground)));
        }

        private LovePlusPlayerProfile ReadGalleryPlayerProfile()
        {
            return saveStore.TryLoad(SaveSlotName(ReadDefaultSaveSlot()), out var save)
                ? LovePlusSaveCodec.RestoreFileSelectInformation(save).StoryMode?.Profile : null;
        }

        private void CreateEventGallerySkipButton()
        {
            var controls = CreateRectObject("Gallery Replay Controls", canvas.transform);
            Stretch((RectTransform)controls.transform);
            eventGallerySkipButton = CreateReplaySkipButton(controls.transform, "Gallery Skip", Vector2.up, Vector2.zero);
            eventGallerySkipButton.onClick.AddListener(SkipEventGalleryReplay);
            eventGallerySkipButton.gameObject.SetActive(false);

            scriptBankSkipButton = CreateReplaySkipButton(
                controls.transform,
                "Script Bank Skip",
                Vector2.one,
                new Vector2(0f, -ScenarioTopBarHeight));
            scriptBankSkipButton.onClick.AddListener(SkipScriptBankReplay);
            scriptBankSkipButton.gameObject.SetActive(false);
        }

        private Button CreateReplaySkipButton(Transform parent, string name, Vector2 corner, Vector2 offset)
        {
            var hitArea = CreateRectObject(name, parent);
            var rect = (RectTransform)hitArea.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(44f, 30f);
            var hit = hitArea.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, .001f);
            var button = hitArea.AddComponent<LovePlusGallerySkipButton>();
            button.targetGraphic = hit;

            var plate = CreateRectObject("Skip Plate", button.transform);
            var plateRect = (RectTransform)plate.transform;
            plateRect.anchorMin = plateRect.anchorMax = plateRect.pivot = corner;
            plateRect.anchoredPosition = Vector2.zero;
            plateRect.sizeDelta = new Vector2(34f, 18f);
            var surface = plate.AddComponent<LovePlusRoundedRectGraphic>();
            surface.color = Color.white;
            surface.raycastTarget = false;

            var glyph = CreateRectObject("Double Triangle", plate.transform);
            SetRect((RectTransform)glyph.transform, Vector2.zero, new Vector2(16f, 8f));
            var arrows = glyph.AddComponent<LovePlusGallerySkipGlyph>();
            arrows.color = Ink;
            arrows.raycastTarget = false;

            button.Initialize(surface);
            return button;
        }

        private void RefreshGallerySkipButton()
        {
            if (eventGallerySkipButton != null)
            {
                var visible = !eventGallerySkipInProgress && GalleryReplayOwnsDialogue && GalleryReplayHasDialogue;
                if (eventGallerySkipButton.gameObject.activeSelf != visible)
                    eventGallerySkipButton.gameObject.SetActive(visible);
            }
            if (scriptBankSkipButton != null)
            {
                var visible =
                    activePlayMode == DemoPlayMode.ScriptBankReplay &&
                    dialogueRoot != null &&
                    dialogueRoot.activeInHierarchy &&
                    !GalleryReplayOwnsDialogue &&
                    weatherDebugOriginal == null &&
                    selectedScriptBankEntry != null &&
                    !startupSequence.IsLoading;
                if (scriptBankSkipButton.gameObject.activeSelf != visible)
                    scriptBankSkipButton.gameObject.SetActive(visible);
            }
        }

        private void SkipScriptBankReplay()
        {
            if (activePlayMode != DemoPlayMode.ScriptBankReplay ||
                GalleryReplayOwnsDialogue ||
                weatherDebugOriginal != null ||
                selectedScriptBankEntry == null)
            {
                return;
            }
            if (scriptBankSkipButton != null)
            {
                scriptBankSkipButton.gameObject.SetActive(false);
            }
            scenarioSessionActive = false;
            scenarioRuntimeCompleted = false;
            scenarioAdvanceRequested = false;
            scenarioRunSucceeded = false;
            dialoguePresenter?.StopScenarioVoice();
            ResetPortableAudioBoundary("script-bank-skip");
            persistentSession?.AbortEvent();
            RefreshPersistentUi();
            ReturnAfterScriptBankReplay();
        }

        private bool GalleryReplayHasDialogue => IsTravelGalleryPlaying && travelOvernight != null
            ? travelOvernight.ReplayDialogueVisible : dialoguePresenter?.IsScenarioWindowVisible == true;

        private void SkipEventGalleryReplay()
        {
            var owner = eventGalleryContext;
            var capsule = capsulePlayback;
            var travel = IsTravelGalleryPlaying ? loverTravelSession : null;
            if ((owner == null && (capsule == null || capsule.IsStopped) && travel == null) || eventGallerySkipInProgress ||
                !eventGallerySkipButton.isActiveAndEnabled || !GalleryReplayHasDialogue)
                return;

            var transition = LovePlusScreenTransition.ForCanvas(canvas);
            StartCoroutine(PlayEventGallerySkip(owner, capsule, travel, transition));
        }

        private IEnumerator PlayEventGallerySkip(LovePlusEventGalleryPlaybackContext owner,
            LovePlusCapsulePlaybackSession capsule, LovePlusLoverTravelSession travel, LovePlusScreenTransition transition)
        {
            eventGallerySkipInProgress = true;
            Image cover = null;
            bool OwnsReplay() => ReferenceEquals(owner, eventGalleryContext) &&
                ReferenceEquals(capsule, capsulePlayback) && capsule?.IsStopped != true &&
                (travel == null || IsTravelGalleryPlaying && ReferenceEquals(travel, loverTravelSession));
            try
            {
                eventGallerySkipButton.gameObject.SetActive(false);
                while (transition.IsRunning || startupSequence.IsLoading || screenPresentation.IsFading)
                {
                    if (!OwnsReplay()) yield break;
                    yield return null;
                }
                if (!OwnsReplay()) yield break;
                transition.Cover(.5f, LovePlusScreenTransition.TransitionColor.Black);
                cover = transition.Surface;
                while (ReferenceEquals(transition.Surface, cover) && !transition.IsCovered) yield return null;
                if (!transition.IsCovered || !ReferenceEquals(transition.Surface, cover) || !OwnsReplay()) yield break;

                if (capsule == null) RestoreEventGalleryBackdrop();
                else
                {
                    if (!FinishCapsulePlayback(LovePlusCapsulePlaybackSession.ExitKind.StartStop, returnToList: false)) yield break;
                    EnsureTitleStoryBackground();
                }
                transition.Reveal(.5f, .5f);
                while (ReferenceEquals(transition.Surface, cover)) yield return null;
                if (eventGalleryContext != null || capsulePlayback != null || !titlePresentation.StoryContentActive) yield break;
                if (travel != null) eventGalleryUi.ResumeTravelListAfterPlayback();
                else if (capsule == null) eventGalleryUi.ResumeListAfterPlayback();
                else eventGalleryUi.ResumeCapsuleListAfterPlayback();
                RefreshScenarioDebugPanel();
            }
            finally
            {
                if (cover != null && ReferenceEquals(transition.Surface, cover)) transition.Cancel();
                eventGallerySkipInProgress = false;
                RefreshGallerySkipButton();
            }
        }

        private void RetireEventGalleryContext()
        {
            if (eventGallerySkipButton != null) eventGallerySkipButton.gameObject.SetActive(false);
            var owner = eventGalleryContext;
            if (owner != null && ReferenceEquals(itemSpriteHomeOwner, owner)) RetireScenarioItemSprite();
            eventGalleryContext = null;
            owner?.Retire();
        }

        private void ConfigureScenarioStaffRoll(NativeCommandRegistry commands)
        {
            RetireScenarioStaffRoll();
            var runtime = scenarioDriver.Runtime;
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            scenarioStaffRoll = gameObject.AddComponent<LovePlusCapsuleStaffRoll>();
            // The original left LCD credits overlay the scene on single-screen portrait playback
            // for both live Friend confession/story scenarios and Memory Gallery replay.
            var dialogueWindow = dialogueRoot != null
                ? (RectTransform)dialogueRoot.transform.Find("Original Dialogue Window")
                : null;
            scenarioStaffRoll.Configure(canvas, uiFont, text, commands, capsuleCaptionBank, error =>
            {
                if (ReferenceEquals(scenarioDriver?.Runtime, runtime)) OnScenarioFaulted(error);
            }, runtime: runtime, showOnPortableScreen: true, hardwarePosition: HardwarePosition,
                portraitDialogueWindow: dialogueWindow,
                dialogueTextResolver: dialogueTextResolver);
        }

        private void RetireScenarioStaffRoll()
        {
            var owner = scenarioStaffRoll;
            scenarioStaffRoll = null;
            if (owner == null) return;
            owner.Retire();
            Destroy(owner);
        }

        private void BeginGalleryBackground()
        {
            galleryPreviousBackgroundRoomStyle = backgroundPresentation.RoomStyle;
            backgroundPresentation.ConfigureRoomStyle(LovePlusEventGalleryReplayContext.UnassociatedRoomStyle);
        }

        private void RetireGalleryBackground()
        {
            if (!galleryPreviousBackgroundRoomStyle.HasValue) return;
            backgroundPresentation.ConfigureRoomStyle(galleryPreviousBackgroundRoomStyle.Value);
            galleryPreviousBackgroundRoomStyle = null;
        }

        private void EnsureEventGalleryProgress()
        {
            if (eventGalleryProgress == null || dreamGalleryProgress == null || bonusCollectionProgress == null ||
                !string.Equals(galleryObservedSlotRoot, gallerySaveRoot, StringComparison.Ordinal))
            {
                Array.Clear(galleryObservedSlotStamps, 0, galleryObservedSlotStamps.Length);
                galleryObservedSlotRoot = gallerySaveRoot;
            }
            if (eventGalleryProgress == null)
            {
                eventGalleryCatalog ??= LovePlusEventGalleryCatalog.LoadResource();
                eventGalleryProgress = LovePlusEventGalleryProgress.Load(eventGalleryCatalog,
                    Path.Combine(gallerySaveRoot, "event-gallery.json"));
            }
            if (specialGalleryProgress == null)
            {
                specialGalleryCatalog ??= LovePlusSpecialGalleryCatalog.LoadResource();
                specialGalleryProgress = LovePlusSpecialGalleryProgress.Load(specialGalleryCatalog,
                    Path.Combine(gallerySaveRoot, "special-gallery.json"));
            }
            if (dreamGalleryProgress == null)
            {
                dreamGalleryCatalog ??= LovePlusDreamGalleryCatalog.LoadResource();
                dreamGalleryProgress = LovePlusDreamGalleryProgress.Load(dreamGalleryCatalog,
                    Path.Combine(gallerySaveRoot, "dream-gallery.json"));
            }
            if (bonusCollectionProgress == null)
            {
                bonusCollectionCatalog ??= LovePlusBonusCollectionCatalog.CreateDefault();
                bonusCollectionProgress = LovePlusBonusCollectionProgress.Load(bonusCollectionCatalog,
                    Path.Combine(gallerySaveRoot, "bonus-collection.json"));
            }
        }

        private void PlaySpecialGalleryMusic(uint? selector)
        {
            // Slideshow music owns the audible bus while the shared Title
            // clock continues silently, then resumes without restarting.
            titlePresentation?.SetMusicVolume(selector.HasValue ? 0f : gameSettings.BgmVolume);
            if (selector.HasValue)
                audioPresentation?.Play(ScenarioAudioBus.BackgroundMusic, selector.Value, new uint[] { 0u, 1u, 127u, 0u });
            else
                audioPresentation?.Stop(ScenarioAudioBus.BackgroundMusic, Array.Empty<uint>());
        }

        private void SyncEventGalleryProgress(bool includeOtherSlots = false)
        {
            if (profilePreviewOnly || eventGalleryReplay || IsDreamGalleryPlaying || IsTravelGalleryPlaying ||
                capsulePlayback != null || dateTravelDebugOriginal != null || dateBenchmarkRunning) return;
            EnsureEventGalleryProgress();
            var changed = eventGalleryProgress.MergeFrom(persistentSession.ScenarioState);
            var dreamChanged = dreamGalleryProgress.MergeFrom(persistentSession.ScenarioState);
            var bonusChanged = bonusCollectionProgress.MergeFrom(
                persistentSession.ScenarioState,
                persistentSession.Progression?.LoverMode?.Inventory);
            var travel = ReadTitleTravelGallery();
            var travelChanged = travel != null && travel.ObserveFlags(persistentSession.ScenarioState);
            if (includeOtherSlots)
            {
                saveStore.WaitForPendingBackgroundWrites();
                var localRoot = saveStore.LocalRoot;
                for (var slot = 0; slot < LovePlusJsonSaveStore.StorySlotCount; slot++)
                {
                    var slotName = SaveSlotName(slot);
                    var primaryInfo = new FileInfo(Path.Combine(localRoot, slotName + ".json"));
                    var backupInfo = new FileInfo(Path.Combine(localRoot, slotName + ".bak"));
                    var stamp = (
                        Observed: true,
                        PrimaryExists: primaryInfo.Exists,
                        PrimaryTicks: primaryInfo.Exists ? primaryInfo.LastWriteTimeUtc.Ticks : 0L,
                        PrimaryLength: primaryInfo.Exists ? primaryInfo.Length : 0L,
                        BackupExists: backupInfo.Exists,
                        BackupTicks: backupInfo.Exists ? backupInfo.LastWriteTimeUtc.Ticks : 0L,
                        BackupLength: backupInfo.Exists ? backupInfo.Length : 0L);
                    if (galleryObservedSlotStamps[slot] == stamp)
                        continue;
                    if ((stamp.PrimaryExists || stamp.BackupExists) &&
                        saveStore.TryLoad(slotName, out var document))
                    {
                        var state = ScenarioGameState.FromSnapshot(document.scenario_state);
                        var slotLoverInventory = document.progression?.lover_mode?.inventory;
                        changed |= eventGalleryProgress.MergeFrom(state);
                        dreamChanged |= dreamGalleryProgress.MergeFrom(state);
                        bonusChanged |= bonusCollectionProgress.MergeFrom(state, slotLoverInventory);
                        if (travel != null) travelChanged |= travel.ObserveFlags(state);
                    }
                    if (travel != null)
                        galleryObservedSlotStamps[slot] = stamp;
                }
            }
            if (travel != null && travelChanged) saveStore.SaveTravelGallery(travel);
            if (changed) eventGalleryProgress.Save();
            if (dreamChanged) dreamGalleryProgress.Save();
            if (bonusChanged) bonusCollectionProgress.Save();
        }

        private void TrySyncEventGalleryProgress()
        {
            try { SyncEventGalleryProgress(); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                exception is FormatException || exception is InvalidOperationException)
            {
                // A separate system-data failure must not invalidate a completed
                // gameplay save or overwrite a corrupt gallery file with defaults.
                Debug.LogWarning("LOVEPLUS_EVENT_GALLERY_SAVE_FAILED: " + exception.Message);
            }
        }

        private LovePlusTravelGallery ReadTitleTravelGallery()
        {
            try { return saveStore.LoadTravelGallery(); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is FormatException)
            {
                Debug.LogWarning("LOVEPLUS_TRAVEL_GALLERY_READ_FAILED: " + error.Message);
                return null;
            }
        }

        private void ShowEventGallery()
        {
            if (capsulePlayback != null || TryTitleSettingsTransition(ShowEventGallery)) return;
            try
            {
                EnsureEventGalleryProgress();
                SyncEventGalleryProgress(includeOtherSlots: true);
                var unlockAll = IsDebugGalleryUnlockEnabled;
                if (eventGalleryUi == null)
                {
                    var root = CreateRectObject("Event Gallery", titleRoot.transform);
                    Stretch((RectTransform)root.transform);
                    eventGalleryUi = root.AddComponent<LovePlusEventGalleryUi>();
                    eventGalleryUi.Initialize(eventGalleryCatalog, eventGalleryProgress, uiFont,
                        PlayEventGalleryEntry, eventGalleryProgress.Save, () =>
                        { RetireGalleryProcessPersonEyes(); NavigateTitleSettings(ShowTitleMenu, returningToMainMenu: true); },
                        allContentAvailable: unlockAll, listSound: PlayUiSoundEffect);
                    eventGalleryUi.InitializeDream(dreamGalleryCatalog, dreamGalleryProgress, PlayDreamGalleryEntry);
                    eventGalleryUi.InitializeSpecial(specialGalleryCatalog, specialGalleryProgress,
                        PlaySpecialGalleryMusic, specialGalleryProgress.Save);
                    eventGalleryUi.InitializeBonus(bonusCollectionCatalog, bonusCollectionProgress,
                        bonusCollectionProgress.Save);
                    eventGalleryUi.TryTitlePageTransition = TryTitleSettingsTransition;
                    eventGalleryUi.TransitionToReplay = StartGalleryReplayTransition;
                }
                else
                {
                    eventGalleryUi.SetAllContentAvailable(unlockAll);
                }
                BindCapsuleGalleryPage();
                eventGalleryUi.BindTravelGallery(ReadTitleTravelGallery(), saveStore.SaveTravelGallery, PlayTravelGalleryEntry);
                eventGalleryUi.SetUseHighDefinitionCg(gameSettings.UseHighDefinitionCg);
                StopOriginalScenario();
                RetireGalleryProcessPersonEyes();
                GalleryProcessPersonEyesOwner();
                SetPrimaryPanelsInactiveCore(true, preserveTitlePresentation: true);
                EnsureTitleStoryBackground();
                backgroundPresentation.SetBackgroundVisible(false);
                fullBleedBackdrop.SetActive(false);
                characterRoot.SetActive(false);
                eventGalleryUi.ShowHome();
                eventGalleryUi.transform.SetAsLastSibling();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                exception is FormatException || exception is InvalidOperationException)
            {
                eventGalleryUi?.Hide();
                ShowTitle();
                StartCoroutine(OpenTitleMenuAfterIntro("画廊无法加载，请检查资源或存档。"));
                Debug.LogError("LOVEPLUS_EVENT_GALLERY_OPEN_FAILED: " + exception.Message);
                return;
            }
            RefreshScenarioDebugPanel();
            Debug.Log("LOVEPLUS_EVENT_GALLERY_OPENED");
        }

        private void PlayEventGalleryEntry(LovePlusEventGalleryEntry entry)
        {
            if (!eventGalleryUi.AllContentAvailable && (!eventGalleryProgress.IsUnlocked(entry) || entry.Hidden)) return;
            try
            {
                if (!EnsureScriptBankCatalogLoaded())
                    throw new InvalidOperationException("Scenario content is not available.");
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, entry.Token);
                selectedScriptBankEntry = loaded.Entry;
                selectedScriptBankLoaded = loaded;
                scriptBankObjectIndex = loaded.ScenarioObject.index;
                scriptBankEntrySelector = entry.EntrySelector;
                StartScriptBankReplay(loaded, entry);
                Debug.Log($"LOVEPLUS_EVENT_GALLERY_PLAY: id={entry.Id}, token=0x{entry.Token:x16}");
            }
            catch (Exception exception) when (exception is IOException || exception is ArgumentException ||
                exception is InvalidOperationException || exception is System.Collections.Generic.KeyNotFoundException ||
                exception is FormatException)
            {
                StopOriginalScenario();
                SetPrimaryPanelsInactive();
                characterRoot.SetActive(false);
                backgroundPresentation.SetBackgroundVisible(false);
                EnsureTitleStoryBackground();
                eventGalleryUi.ShowError("无法读取这段回忆，请确认游戏资源完整。");
                Debug.LogError("LOVEPLUS_EVENT_GALLERY_PLAY_FAILED: " + exception);
            }
        }

        private void ReturnToEventGallery()
        {
            if (eventGallerySkipInProgress || TryTitleSettingsTransition(ReturnToEventGallery)) return;
            RestoreEventGalleryBackdrop();
            eventGalleryUi.ResumeList();
            RefreshScenarioDebugPanel();
        }

        private void ReturnToEventGalleryAfterPlayback()
        {
            if (eventGallerySkipInProgress) return;
            RestoreEventGalleryBackdrop();
            eventGalleryUi.ResumeListAfterPlayback();
            RefreshScenarioDebugPanel();
        }

        private void RestoreEventGalleryBackdrop()
        {
            StopOriginalScenario();
            SetPrimaryPanelsInactive();
            characterRoot.SetActive(false);
            fullBleedBackdrop.SetActive(false);
            backgroundPresentation?.SetBackground(uint.MaxValue, 0u);
            backgroundPresentation.SetBackgroundVisible(false);
            EnsureTitleStoryBackground();
            ScheduleUnusedAssetUnload();
        }
    }
}
