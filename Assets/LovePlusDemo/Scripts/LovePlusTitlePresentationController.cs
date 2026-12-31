using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using LovePlus.UiAnimation;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [Serializable]
    public sealed class LovePlusTitlePresentationPack
    {
        public string schema;
        public LovePlusTitleBackgroundAsset[] backgrounds =
            Array.Empty<LovePlusTitleBackgroundAsset>();
        public LovePlusTitleCommonBackgroundAsset common_background;
        public LovePlusTitleStateAAsset state_a;
        public LovePlusTitleMenuAsset menu;
    }

    [Serializable]
    public sealed class LovePlusTitleBackgroundAsset
    {
        public int variant;
        public int package_id;
        public float x;
        public float y;
        public float rotation_z;
        public LovePlusUiLayoutDocument layout;
        public LovePlusBclanDocument animation;
    }

    [Serializable]
    public sealed class LovePlusTitleCommonBackgroundAsset
    {
        public LovePlusTitleStateAComponent horizontal_line;
        public LovePlusTitleStateAComponent vertical_line;
        public LovePlusTitleStateAComponent highlight_marks;
    }

    [Serializable]
    public sealed class LovePlusTitleStateAAsset
    {
        public float native_width;
        public float native_height;
        public LovePlusTitleStateAComponent logo;
        public LovePlusTitleStateAComponent touch;
        public LovePlusTitleStateAComponent copyright;
    }

    [Serializable]
    public sealed class LovePlusTitleStateAComponent
    {
        public string name;
        public float x;
        public float y;
        public float rotation_z;
        public LovePlusUiLayoutDocument layout;
        public LovePlusBclanDocument animation;
        public Dictionary<string, LovePlusBclanDocument> acts;

        public LovePlusBclanDocument Act(int index) =>
            acts != null && acts.TryGetValue(index.ToString("00"), out var act) ? act : null;
    }

    [Serializable]
    public sealed class LovePlusTitleMenuAsset
    {
        public LovePlusTitleStateAComponent button;
        public LovePlusTitleStateAComponent heading;
        public LovePlusTitleMenuButtonAsset[] buttons;
    }

    [Serializable]
    public sealed class LovePlusTitleMenuButtonAsset
    {
        public int control;
        public string icon;
        public string text;
    }

    /// <summary>
    /// Drives the recovered Title BCLYT/BCLAN pieces around the native Title
    /// state projection. TitleGirl playback owns the selected original SBIN2
    /// script, native motion queue, face commands and voice sequence.
    /// </summary>
    public sealed partial class LovePlusTitlePresentationController : MonoBehaviour
    {
        // The native 21-frame reveal is only 350ms. Android's Unity splash can
        // otherwise cover it because Show is called during Awake.
        public const float AndroidEntranceHoldSeconds = 0.75f;
        public const int StateABackgroundVariant = 7;

        private readonly LovePlusTitleNativeFlow flow = new LovePlusTitleNativeFlow();
        private readonly Dictionary<int, LovePlusBclanPanePlayer> backgroundPlayers =
            new Dictionary<int, LovePlusBclanPanePlayer>();
        private readonly Dictionary<int, LovePlusBclanDocument> backgroundActs =
            new Dictionary<int, LovePlusBclanDocument>();

        private LovePlusBclanPanePlayer logoPlayer;
        private LovePlusBclanDocument logoIntroAct;
        private LovePlusBclanPanePlayer touchPlayer;
        private LovePlusBclanDocument touchIdleAct;
        private LovePlusBclanPanePlayer copyrightPlayer;
        private LovePlusBclanDocument copyrightIdleAct;
        private LovePlusBclanPanePlayer horizontalLinePlayer;
        private LovePlusBclanDocument horizontalLineIntroAct;
        private LovePlusBclanPanePlayer verticalLinePlayer;
        private LovePlusBclanDocument verticalLineIntroAct;
        private LovePlusBclanPanePlayer highlightMarkPlayer;
        private LovePlusBclanDocument highlightMarkIdleAct;

        private GameObject titleRoot;
        private CanvasGroup introGroup;
        private CanvasGroup titleLogoGroup;
        private CanvasGroup touchGroup;
        private CanvasGroup touchSurfaceGroup;
        private CanvasGroup menuGroup;
        private RectTransform[] menuButtons = Array.Empty<RectTransform>();
        private Image[] menuEffects = Array.Empty<Image>();
        private RectTransform[] backgroundMotes = Array.Empty<RectTransform>();
        private GameObject titleGirlRoot;
        private Transform titleGirlCoordinate;
        private LovePlusTitleGirlComposite titleGirlComposite;
        private LovePlusTitleGirlPlayback girlPlayback;
        private bool touchExitRequested;
        private Action cancelPendingAppearance;
        public void RegisterPendingTitleAppearanceCancellation(Action callback) => cancelPendingAppearance = callback;
        public void RegisterTitleGirlPlayback(LovePlusTitleGirlPlayback playback, Camera framing, float nativeFieldOfView)
        {
            girlPlayback = playback;
            titleGirlComposite?.SetFramingCamera(framing, nativeFieldOfView);
        }
        private AudioSource bgmSource;
        private AudioSource bgmLoopSource;
        private AudioClip bgmIntro;
        private AudioClip bgmLoop;
        private double bgmIntroExpectedEndDsp;
        private double bgmLoopScheduledDsp;
        private float bgmUserVolume = 1f;
        private float bgmArchiveGain = 1f;
        private float bgmDuckMultiplier = 0.45f;
        private float bgmCurrentDuck = 1f;
        private Func<bool> bgmVoiceActiveResolver;
        private LovePlusTitleVoiceOutputGain titleVoiceGain;

        public void ConfigureBgmMix(
            float archiveGain,
            Func<bool> voiceActiveResolver = null,
            LovePlusTitleVoiceOutputGain voiceOutputGain = null,
            float duckMultiplier = 0.45f)
        {
            bgmArchiveGain = Mathf.Clamp(archiveGain, 0f, 1f);
            bgmVoiceActiveResolver = voiceActiveResolver;
            titleVoiceGain = voiceOutputGain;
            if (titleVoiceGain != null)
            {
                titleVoiceGain.BoostActive = flow.Phase != LovePlusTitlePhase.Hidden;
            }
            bgmDuckMultiplier = Mathf.Clamp(duckMultiplier, 0f, 1f);
            bgmCurrentDuck = 1f;
            ApplyEffectiveBgmVolume();
        }
        private Action<uint> playSoundEffect;
        private Action<LovePlusTitleDispatch> dispatch;
        private Func<int, bool> tryHandleMenuOverlay;
        private LovePlusTitleDispatch pendingDispatch;
        private bool hasPendingDispatch;
        private bool titleGirlResourcesReady;
        private bool bgmPlaybackStarted;
        private bool bgmLoopStarted;
        private bool logoAnimationStarted;
        private bool touchAnimationStarted;
        private float elapsedSeconds;
        private float entranceHoldRemaining;
        private bool menuSuspended;
        private Action prepareStoryContent;
        private Func<bool> storyContentReady;
        private Action cancelStoryContentPreparation;
        public void RegisterStoryContentPreparation(Action prepare, Func<bool> ready, Action cancel)
        {
            prepareStoryContent = prepare;
            storyContentReady = ready;
            cancelStoryContentPreparation = cancel;
        }
        public bool StoryContentActive { get; private set; }

        public int VisitCount { get; private set; }
        public LovePlusTitlePhase Phase => flow.Phase;
        public LovePlusTitleGirlPhase GirlPhase => flow.GirlPhase;
        public int BackgroundVariant => flow.BackgroundVariant;
        public int SelectedMenuIndex => flow.SelectedMenuIndex;
        public void RegisterTitleGirlComposite(LovePlusTitleGirlComposite composite) =>
            titleGirlComposite = composite;
        public bool UsesOriginalBackgroundAnimation =>
            backgroundPlayers.ContainsKey(flow.BackgroundVariant);
        public bool UsesOriginalStateAAnimation =>
            logoPlayer != null && logoIntroAct?.sections?.pai1?.frame_size == 131 &&
            touchPlayer != null && touchIdleAct?.sections?.pai1?.frame_size == 70 &&
            horizontalLineIntroAct?.sections?.pai1?.frame_size == 21 &&
            verticalLineIntroAct?.sections?.pai1?.frame_size == 21 &&
            highlightMarkIdleAct?.sections?.pai1?.frame_size == 720;

        public void RegisterBackgroundAnimation(
            int variant,
            LovePlusBclanPanePlayer player,
            LovePlusBclanDocument act)
        {
            if (player == null || act?.sections?.pai1 == null)
            {
                return;
            }
            backgroundPlayers[variant] = player;
            backgroundActs[variant] = act;
        }

        public void RegisterStateAAnimation(
            LovePlusBclanPanePlayer originalLogoPlayer,
            LovePlusBclanDocument originalLogoIntroAct,
            LovePlusBclanPanePlayer originalTouchPlayer,
            LovePlusBclanDocument originalTouchIdleAct,
            LovePlusBclanPanePlayer originalCopyrightPlayer,
            LovePlusBclanDocument originalCopyrightIdleAct,
            CanvasGroup touchCaptionOpacity = null)
        {
            logoPlayer = originalLogoPlayer;
            logoIntroAct = originalLogoIntroAct;
            touchPlayer = originalTouchPlayer;
            touchIdleAct = originalTouchIdleAct;
            copyrightPlayer = originalCopyrightPlayer;
            copyrightIdleAct = originalCopyrightIdleAct;
            originalTouchCaptionOpacity = touchCaptionOpacity;
        }

        public void RegisterTitleLogoLayer(CanvasGroup logoGroup)
        {
            titleLogoGroup = logoGroup;
            SetTitleLogoVisible(true);
        }

        public void RegisterCommonBackgroundAnimation(
            LovePlusBclanPanePlayer originalHorizontalLinePlayer,
            LovePlusBclanDocument originalHorizontalLineIntroAct,
            LovePlusBclanPanePlayer originalVerticalLinePlayer,
            LovePlusBclanDocument originalVerticalLineIntroAct,
            LovePlusBclanPanePlayer originalHighlightMarkPlayer,
            LovePlusBclanDocument originalHighlightMarkIdleAct)
        {
            horizontalLinePlayer = originalHorizontalLinePlayer;
            horizontalLineIntroAct = originalHorizontalLineIntroAct;
            verticalLinePlayer = originalVerticalLinePlayer;
            verticalLineIntroAct = originalVerticalLineIntroAct;
            highlightMarkPlayer = originalHighlightMarkPlayer;
            highlightMarkIdleAct = originalHighlightMarkIdleAct;
        }

        public void Initialize(
            GameObject root,
            CanvasGroup intro,
            CanvasGroup touch,
            CanvasGroup touchSurface,
            CanvasGroup menu,
            RectTransform[] buttonRects,
            Image[] buttonEffects,
            RectTransform[] motes,
            GameObject girlRoot,
            Transform girlCoordinate,
            AudioSource musicSource,
            AudioClip musicIntro,
            AudioClip musicLoop,
            Action<uint> onSoundEffect,
            Action<LovePlusTitleDispatch> onDispatch,
            Func<int, bool> onTryHandleMenuOverlay = null)
        {
            titleRoot = root ?? throw new ArgumentNullException(nameof(root));
            introGroup = intro ?? throw new ArgumentNullException(nameof(intro));
            touchGroup = touch ?? throw new ArgumentNullException(nameof(touch));
            touchSurfaceGroup = touchSurface ??
                throw new ArgumentNullException(nameof(touchSurface));
            menuGroup = menu ?? throw new ArgumentNullException(nameof(menu));
            menuButtons = buttonRects ?? Array.Empty<RectTransform>();
            menuEffects = buttonEffects ?? Array.Empty<Image>();
            backgroundMotes = motes ?? Array.Empty<RectTransform>();
            titleGirlRoot = girlRoot;
            titleGirlCoordinate = girlCoordinate;
            bgmSource = musicSource;
            if (bgmSource != null) bgmUserVolume = Mathf.Clamp01(bgmSource.volume);
            EnsureBgmLoopSource();
            bgmIntro = musicIntro;
            bgmLoop = musicLoop;
            playSoundEffect = onSoundEffect;
            dispatch = onDispatch ?? throw new ArgumentNullException(nameof(onDispatch));
            tryHandleMenuOverlay = onTryHandleMenuOverlay;
        }

        public void Show(DateTime now, bool hasValidTitleGirl, bool resourcesReady, int? backgroundVariant = null, bool deferBgm = false)
        {
            if (titleRoot == null)
            {
                throw new InvalidOperationException("Title presentation is not initialized.");
            }
            VisitCount++; // Title state 9 increments the process counter even without a girl.
            StoryContentActive = false;
            titleGirlResourcesReady = resourcesReady;
            if (hasValidTitleGirl && titleGirlCoordinate != null)
            {
                titleGirlComposite?.Bind(titleGirlRoot);
            }
            else
            {
                titleGirlComposite?.ReleaseCharacter();
            }
            touchExitRequested = false;
            elapsedSeconds = 0f;
            hasPendingDispatch = false;
            bgmPlaybackStarted = false;
            bgmLoopStarted = false;
            logoAnimationStarted = false;
            touchAnimationStarted = false;
            entranceHoldRemaining = AndroidEntranceHoldSeconds;
            menuSuspended = false;
            flow.Enter(now, hasValidTitleGirl, backgroundVariant);
            if (backgroundPlayers.TryGetValue(flow.BackgroundVariant, out var backgroundPlayer) &&
                backgroundActs.TryGetValue(flow.BackgroundVariant, out var backgroundAct))
            {
                backgroundPlayer.Play(backgroundAct, true);
            }
            titleRoot.SetActive(true);
            introGroup.alpha = 1f;
            introGroup.gameObject.SetActive(true);
            SetTitleLogoVisible(true);
            touchGroup.alpha = 1f;
            touchGroup.gameObject.SetActive(false);
            touchGroup.interactable = false;
            touchGroup.blocksRaycasts = false;
            touchSurfaceGroup.gameObject.SetActive(true);
            touchSurfaceGroup.interactable = false;
            touchSurfaceGroup.blocksRaycasts = false;
            menuGroup.alpha = 0f;
            menuGroup.gameObject.SetActive(false);
            if (titleGirlRoot != null)
            {
                titleGirlRoot.SetActive(false);
            }
            copyrightPlayer?.Play(copyrightIdleAct, true);
            logoPlayer?.Prepare(logoIntroAct);
            horizontalLinePlayer?.Play(horizontalLineIntroAct, true);
            verticalLinePlayer?.Play(verticalLineIntroAct, true);
            highlightMarkPlayer?.Play(highlightMarkIdleAct, true);
            bgmCurrentDuck = 1f;
            if (titleVoiceGain != null)
            {
                titleVoiceGain.BoostActive = true;
            }
            if (!deferBgm)
            {
                StartBgm();
            }
            else
            {
                bgmSource?.Stop();
                bgmLoopSource?.Stop();
                bgmPlaybackStarted = false;
                bgmLoopStarted = false;
                bgmIntroExpectedEndDsp = 0d;
                bgmLoopScheduledDsp = 0d;
            }
            RefreshSelection();
            ResetOriginalUiAnimation();
        }

        public bool HasBgmClips => bgmIntro != null || bgmLoop != null;
        public bool IsBgmPlaybackActive => bgmPlaybackStarted;

        public void ClearBgmClipsForDeviceReset()
        {
            if (bgmSource != null)
            {
                bgmSource.Stop();
                bgmSource.clip = null;
            }
            if (bgmLoopSource != null)
            {
                bgmLoopSource.Stop();
                bgmLoopSource.clip = null;
            }
            bgmIntro = null;
            bgmLoop = null;
            bgmPlaybackStarted = false;
            bgmLoopStarted = false;
            bgmIntroExpectedEndDsp = 0d;
            bgmLoopScheduledDsp = 0d;
        }

        public void ApplyReloadedBgmClips(AudioClip musicIntro, AudioClip musicLoop, bool restartPlayback)
        {
            bgmIntro = musicIntro;
            bgmLoop = musicLoop;
            if (restartPlayback)
                StartBgm();
        }

        public void EnsureBgmStarted()
        {
            if (flow.Phase == LovePlusTitlePhase.Hidden || bgmPlaybackStarted)
            {
                return;
            }
            StartBgm();
        }

        public void Hide(bool preserveBgm = false)
        {
            cancelStoryContentPreparation?.Invoke();
            StoryContentActive = false;
            cancelPendingAppearance?.Invoke();
            originalUiPhase = OriginalUiPhase.Hidden;
            originalPressedMenuSelection = -1;
            originalPendingSelection = -1;
            girlPlayback?.Cancel();
            flow.Hide();
            if (titleVoiceGain != null)
            {
                titleVoiceGain.BoostActive = false;
            }
            titleGirlComposite?.ReleaseCharacter();
            titleRoot?.SetActive(false);
            if (titleGirlRoot != null)
            {
                titleGirlRoot.SetActive(false);
            }
            if (!preserveBgm)
            {
                bgmSource?.Stop();
                bgmLoopSource?.Stop();
                bgmPlaybackStarted = false;
                bgmLoopStarted = false;
                bgmIntroExpectedEndDsp = 0d;
                bgmLoopScheduledDsp = 0d;
                bgmCurrentDuck = 1f;
            }
            if (titleVoiceGain != null) titleVoiceGain.BoostActive = false;
        }

        public void SetTitleGirlResourcesReady(bool ready)
        {
            titleGirlResourcesReady = ready;
            if (ready && titleRoot != null && titleRoot.activeInHierarchy)
                titleGirlComposite?.Bind(titleGirlRoot);
        }

        public void OnTouchStart()
        {
            if (flow.Phase != LovePlusTitlePhase.TouchStart || touchExitRequested) return;
            if (UsesOriginalUiTransitions && originalUiPhase != OriginalUiPhase.Touch) return;
            cancelPendingAppearance?.Invoke();
            if (UsesOriginalUiTransitions)
            {
                BeginOriginalTouchExit();
                return;
            }
            touchExitRequested = true;
            if (girlPlayback?.Active == true && !girlPlayback.Finished)
            {
                girlPlayback.Begin();
                girlPlayback.RequestExit();
                return;
            }
            CompleteTouchStart();
        }

        private void CompleteTouchStart()
        {
            if (!flow.OpenMenu()) return;
            girlPlayback?.Cancel();
            titleGirlRoot?.SetActive(false);
            titleGirlComposite?.ReleaseCharacter();
            SetTitleLogoVisible(false);
            touchSurfaceGroup.interactable = false;
            touchSurfaceGroup.blocksRaycasts = false;
            touchGroup.interactable = false;
            touchGroup.blocksRaycasts = false;
            menuGroup.gameObject.SetActive(true);
            menuGroup.interactable = true;
            menuGroup.blocksRaycasts = true;
            RefreshSelection();
        }

        public void OnMenuButton(int selection)
        {
            if (flow.Phase != LovePlusTitlePhase.Menu || menuSuspended)
            {
                return;
            }
            if (UsesOriginalUiTransitions)
            {
                BeginOriginalMenuSelection(selection);
                return;
            }
            flow.FocusSelection(selection);
            if (selection == 1) prepareStoryContent?.Invoke();
            PlayMenuConfirmation(selection);
            RefreshSelection();
            if (tryHandleMenuOverlay?.Invoke(selection) == true)
            {
                return;
            }
            pendingDispatch = flow.Select(selection);
            hasPendingDispatch = true;
            menuGroup.interactable = false;
            menuGroup.blocksRaycasts = false;
            RefreshSelection();
            Debug.Log(
                $"LOVEPLUS_TITLE_NATIVE_DISPATCH_PENDING: selection={selection}, " +
                $"process=0x{pendingDispatch.ProcessId:x2}, " +
                $"conditionalBridge={pendingDispatch.IsConditionalBridge}");
        }

        public void SetMenuSuspended(bool suspended)
        {
            if (flow.Phase != LovePlusTitlePhase.Menu)
            {
                return;
            }
            if (UsesOriginalUiTransitions)
            {
                SetOriginalMenuSuspended(suspended);
                return;
            }
            menuSuspended = suspended;
            menuGroup.gameObject.SetActive(!suspended);
            menuGroup.interactable = !suspended;
            menuGroup.blocksRaycasts = !suspended;
            if (!suspended)
            {
                menuGroup.alpha = 1f;
                RefreshSelection();
            }
        }

        public void SetMusicVolume(float musicVolume)
        {
            bgmUserVolume = Mathf.Clamp01(musicVolume);
            ApplyEffectiveBgmVolume();
        }

        private float EffectiveBgmVolume => bgmUserVolume * bgmArchiveGain * bgmCurrentDuck;

        private void ApplyEffectiveBgmVolume()
        {
            var effective = EffectiveBgmVolume;
            if (bgmSource != null)
            {
                bgmSource.volume = effective;
            }
            if (bgmLoopSource != null)
            {
                bgmLoopSource.volume = effective;
            }
        }

        private void Update()
        {
            AdvancePresentation(Mathf.Min(Time.unscaledDeltaTime, 1f / 15f), true);
        }

        public void AdvancePresentation(float deltaSeconds, bool readKeyboard = false)
        {
            if (deltaSeconds < 0f) throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            if (flow.Phase == LovePlusTitlePhase.Hidden)
            {
                // FileSelect keeps selector 0x01000021 playing. Continue the
                // intro-to-loop handoff even while the Title visuals are hidden.
                UpdateBgm();
                return;
            }
            // Android's first frame includes the synchronous external-content
            // scan performed during Awake. Do not let that one long frame skip
            // the complete cross/logo entrance sequence.
            var delta = deltaSeconds;
            var titleDelta = delta;
            if (flow.Phase == LovePlusTitlePhase.Intro && entranceHoldRemaining > 0f)
            {
                var consumed = Mathf.Min(entranceHoldRemaining, titleDelta);
                entranceHoldRemaining -= consumed;
                titleDelta -= consumed;
            }
            elapsedSeconds += titleDelta;
            flow.Advance(titleDelta, titleGirlResourcesReady);
            if (UsesOriginalUiTransitions && originalUiPhase == OriginalUiPhase.Intro &&
                flow.Phase == LovePlusTitlePhase.TouchStart)
                flow.SetGirlPlaybackPhase(LovePlusTitleGirlPhase.Loading);
            if (flow.Phase == LovePlusTitlePhase.TouchStart && titleGirlResourcesReady && girlPlayback?.Active == true &&
                (!UsesOriginalUiTransitions || originalUiPhase == OriginalUiPhase.Touch || originalUiPhase == OriginalUiPhase.LeavingTouch))
            {
                girlPlayback.Begin();
                flow.SetGirlPlaybackPhase(girlPlayback.Exiting ? LovePlusTitleGirlPhase.Exiting :
                    girlPlayback.GreetingComplete ? LovePlusTitleGirlPhase.Looping : LovePlusTitleGirlPhase.Entering);
                if (touchExitRequested && girlPlayback.Finished && !UsesOriginalUiTransitions) CompleteTouchStart();
            }
            UpdateBgm();
            if (readKeyboard && (!UsesOriginalUiTransitions || OriginalMenuReady || originalUiPhase == OriginalUiPhase.Touch))
                UpdateKeyboard();
            UpdateBackgroundAnimation(delta);
            if (UsesOriginalUiTransitions)
            {
                AdvanceOriginalUiAnimation(titleDelta);
                return;
            }
            UpdateUiAnimation();
            UpdateStateAAnimation(titleDelta);
            if (hasPendingDispatch && flow.Phase == LovePlusTitlePhase.Exiting &&
                flow.PhaseProgress >= 1f && (pendingDispatch.Selection != 1 || storyContentReady?.Invoke() != false))
            {
                hasPendingDispatch = false;
                dispatch(pendingDispatch);
            }
        }

        private void UpdateKeyboard()
        {
            if (flow.Phase == LovePlusTitlePhase.TouchStart &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)))
            {
                OnTouchStart();
                return;
            }
            if (flow.Phase != LovePlusTitlePhase.Menu || menuSuspended)
            {
                return;
            }
            var previous = flow.SelectedMenuIndex;
            if (Input.GetKeyDown(KeyCode.UpArrow))
            {
                flow.MoveSelection(-1);
            }
            else if (Input.GetKeyDown(KeyCode.DownArrow))
            {
                flow.MoveSelection(1);
            }
            if (previous != flow.SelectedMenuIndex)
            {
                RefreshSelection();
            }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))
            {
                OnMenuButton(flow.SelectedMenuIndex);
            }
        }

        private void UpdateUiAnimation()
        {
            SetTitleLogoVisible(
                flow.Phase == LovePlusTitlePhase.Intro ||
                flow.Phase == LovePlusTitlePhase.TouchStart);
            if (flow.Phase == LovePlusTitlePhase.Intro)
            {
                introGroup.alpha = 1f;
                touchGroup.gameObject.SetActive(false);
                return;
            }
            introGroup.alpha = flow.Phase == LovePlusTitlePhase.Exiting
                ? 1f - flow.PhaseProgress
                : 1f;
            if (flow.Phase == LovePlusTitlePhase.TouchStart)
            {
                if (!touchGroup.gameObject.activeSelf)
                {
                    touchGroup.gameObject.SetActive(true);
                }
                touchGroup.alpha = 1f;
                touchGroup.interactable = !touchExitRequested;
                touchGroup.blocksRaycasts = !touchExitRequested;
                touchSurfaceGroup.interactable = !touchExitRequested;
                touchSurfaceGroup.blocksRaycasts = !touchExitRequested;
                menuGroup.alpha = 0f;
            }
            else if (flow.Phase == LovePlusTitlePhase.Menu)
            {
                touchGroup.alpha = Mathf.MoveTowards(touchGroup.alpha, 0f,
                    Time.unscaledDeltaTime * 5f);
                menuGroup.alpha = Mathf.MoveTowards(menuGroup.alpha, 1f,
                    Time.unscaledDeltaTime * 4f);
            }
            else if (flow.Phase == LovePlusTitlePhase.Exiting)
            {
                menuGroup.alpha = 1f - flow.PhaseProgress;
                touchGroup.alpha = 0f;
            }
        }

        private void SetTitleLogoVisible(bool visible)
        {
            if (titleLogoGroup == null)
            {
                return;
            }
            titleLogoGroup.alpha = visible ? 1f : 0f;
            titleLogoGroup.interactable = false;
            titleLogoGroup.blocksRaycasts = false;
        }

        private void UpdateStateAAnimation(float deltaSeconds)
        {
            horizontalLinePlayer?.Advance(deltaSeconds);
            verticalLinePlayer?.Advance(deltaSeconds);
            highlightMarkPlayer?.Advance(deltaSeconds);
            var lineRevealFinished =
                (horizontalLinePlayer == null || horizontalLinePlayer.Finished) &&
                (verticalLinePlayer == null || verticalLinePlayer.Finished);
            if (!logoAnimationStarted &&
                (lineRevealFinished || elapsedSeconds >= 21f / 60f))
            {
                logoAnimationStarted = logoPlayer?.Play(logoIntroAct, true) == true;
            }
            if (logoAnimationStarted)
            {
                logoPlayer.Advance(deltaSeconds);
            }
            copyrightPlayer?.Advance(deltaSeconds);
            if (flow.Phase == LovePlusTitlePhase.TouchStart && !touchAnimationStarted)
            {
                touchAnimationStarted = touchPlayer?.Play(touchIdleAct, true) == true;
            }
            if (touchAnimationStarted)
            {
                touchPlayer.Advance(deltaSeconds);
            }
        }

        private void UpdateBackgroundAnimation(float deltaSeconds)
        {
            if (backgroundPlayers.TryGetValue(flow.BackgroundVariant, out var player))
            {
                player.Advance(deltaSeconds);
                return;
            }
            for (var index = 0; index < backgroundMotes.Length; index++)
            {
                var mote = backgroundMotes[index];
                if (mote == null)
                {
                    continue;
                }
                var phase = elapsedSeconds * (0.32f + index * 0.025f) + index * 0.91f;
                mote.localRotation = Quaternion.Euler(0f, 0f,
                    Mathf.Sin(phase * 0.7f) * (3f + index % 4));
                mote.localScale = Vector3.one * (1f + Mathf.Sin(phase) * 0.045f);
            }
        }

        private void UpdateTitleGirl()
        {
            if (titleGirlRoot == null || titleGirlCoordinate == null)
            {
                return;
            }
            var visible = flow.Phase == LovePlusTitlePhase.TouchStart &&
                girlPlayback?.Active == true && girlPlayback.Started && !girlPlayback.Finished;
            titleGirlRoot.SetActive(visible);
            titleGirlComposite?.SetVisible(visible);
        }

        private void LateUpdate()
        {
            // Visibility follows the native host; skeletal MOT root motion
            // supplies the entrance and exit, without a second slide animation.
            if (flow.Phase != LovePlusTitlePhase.Hidden)
            {
                UpdateTitleGirl();
            }
        }

        private void RefreshSelection()
        {
            if (UsesOriginalUiTransitions)
            {
                RefreshOriginalMenuSelection();
                return;
            }
            for (var index = 0; index < menuButtons.Length; index++)
            {
                var selected = index == flow.SelectedMenuIndex;
                if (menuButtons[index] != null)
                {
                    menuButtons[index].localScale = selected
                        ? Vector3.one * 1.045f
                        : Vector3.one;
                }
                if (index < menuEffects.Length && menuEffects[index] != null)
                {
                    menuEffects[index].color = selected
                        ? new Color(1f, 1f, 1f, 0.92f)
                        : new Color(1f, 1f, 1f, 0.72f);
                }
            }
        }

        private void EnsureBgmLoopSource()
        {
            if (bgmSource == null || bgmLoopSource != null)
            {
                return;
            }
            var prebaked = bgmSource.GetComponent<LovePlusPrebakedBgmSource>() != null;
            bgmLoopSource = prebaked
                ? LovePlusBgmOutputGain.CreatePrebakedSource(bgmSource.transform.parent)
                : LovePlusBgmOutputGain.CreateSource(bgmSource.transform.parent);
            bgmLoopSource.name = "Title BGM Loop Source";
            bgmLoopSource.playOnAwake = false;
            bgmLoopSource.spatialBlend = bgmSource.spatialBlend;
            bgmLoopSource.volume = bgmSource.volume;
            bgmLoopSource.priority = bgmSource.priority;
        }

        private static void EnsureClipAudioLoaded(AudioClip clip)
        {
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
        }

        public void AttachDeferredBgmLoop(AudioClip loopClip)
        {
            if (loopClip == null)
                return;
            bgmLoop = loopClip;
            EnsureBgmLoopSource();
            EnsureClipAudioLoaded(bgmLoop);
            if (bgmLoopSource != null &&
                bgmLoopSource.GetComponent<LovePlusPrebakedBgmSource>() != null &&
                !LovePlusBgmOutputGain.IsClipPrebaked(bgmLoop) &&
                bgmLoopSource.GetComponent<LovePlusBgmOutputGain>() == null)
            {
                bgmLoopSource.gameObject.AddComponent<LovePlusBgmOutputGain>();
            }
            if (!bgmPlaybackStarted || bgmLoopStarted || bgmSource == null || bgmLoopScheduledDsp > 0d)
                return;
            ApplyEffectiveBgmVolume();
            if (bgmLoopSource != null && bgmIntro != null && bgmIntroExpectedEndDsp > AudioSettings.dspTime + 0.02d)
            {
                bgmLoopSource.volume = bgmSource.volume;
                bgmLoopSource.clip = bgmLoop;
                bgmLoopSource.loop = true;
                bgmLoopSource.PlayScheduled(bgmIntroExpectedEndDsp);
                bgmLoopScheduledDsp = bgmIntroExpectedEndDsp;
            }
            else if (!bgmSource.isPlaying)
            {
                bgmLoopStarted = true;
                if (bgmLoopSource != null)
                {
                    bgmLoopSource.volume = bgmSource.volume;
                    bgmLoopSource.clip = bgmLoop;
                    bgmLoopSource.loop = true;
                    bgmLoopSource.Play();
                }
                else
                {
                    bgmSource.clip = bgmLoop;
                    bgmSource.loop = true;
                    bgmSource.Play();
                }
            }
        }

        private void StartBgm()
        {
            bgmPlaybackStarted = false;
            bgmLoopStarted = false;
            bgmIntroExpectedEndDsp = 0d;
            bgmLoopScheduledDsp = 0d;
            if (bgmSource == null)
            {
                return;
            }
            EnsureBgmLoopSource();
            EnsureClipAudioLoaded(bgmIntro);
            EnsureClipAudioLoaded(bgmLoop);
            bgmSource.Stop();
            bgmLoopSource?.Stop();
            ApplyEffectiveBgmVolume();
            if (bgmIntro != null)
            {
                var startDsp = AudioSettings.dspTime + 0.05d;
                var introDuration = bgmIntro.frequency > 0 && bgmIntro.samples > 0
                    ? (double)bgmIntro.samples / bgmIntro.frequency
                    : (double)bgmIntro.length;
                bgmSource.clip = bgmIntro;
                bgmSource.loop = false;
                bgmSource.PlayScheduled(startDsp);
                bgmIntroExpectedEndDsp = startDsp + introDuration;
                if (bgmLoop != null && bgmLoopSource != null)
                {
                    bgmLoopSource.volume = bgmSource.volume;
                    bgmLoopSource.clip = bgmLoop;
                    bgmLoopSource.loop = true;
                    bgmLoopSource.PlayScheduled(bgmIntroExpectedEndDsp);
                    bgmLoopScheduledDsp = bgmIntroExpectedEndDsp;
                }
                bgmPlaybackStarted = true;
                return;
            }
            bgmSource.loop = true;
            bgmSource.clip = bgmLoop;
            if (bgmSource.clip != null)
            {
                bgmSource.Play();
                bgmPlaybackStarted = true;
                bgmLoopStarted = true;
            }
        }

        private void UpdateBgm()
        {
            var titleVisible = flow.Phase != LovePlusTitlePhase.Hidden;
            if (titleVoiceGain != null)
            {
                titleVoiceGain.BoostActive = titleVisible;
            }
            var voiceActive = titleVisible && bgmVoiceActiveResolver?.Invoke() == true;
            var targetDuck = voiceActive ? bgmDuckMultiplier : 1f;
            if (!Mathf.Approximately(bgmCurrentDuck, targetDuck))
            {
                // Match LovePlusNativeBackgroundMusic 6-frame (100 ms @ 60 Hz) voice ducking transition.
                bgmCurrentDuck = Mathf.MoveTowards(
                    bgmCurrentDuck,
                    targetDuck,
                    Mathf.Max(Time.unscaledDeltaTime, 1f / 60f) * 10f * Mathf.Max(0.01f, 1f - bgmDuckMultiplier));
                ApplyEffectiveBgmVolume();
            }
            if (!bgmPlaybackStarted || bgmSource == null || bgmLoopStarted ||
                bgmLoop == null)
            {
                return;
            }
            if (bgmLoopSource != null && bgmLoopScheduledDsp > 0d)
            {
                if (AudioSettings.dspTime >= bgmLoopScheduledDsp)
                {
                    bgmLoopStarted = true;
                    bgmSource.Stop();
                    if (!bgmLoopSource.isPlaying)
                    {
                        bgmLoopSource.clip = bgmLoop;
                        bgmLoopSource.loop = true;
                        bgmLoopSource.Play();
                    }
                }
                return;
            }
            if (bgmSource.isPlaying)
            {
                return;
            }
            bgmLoopStarted = true;
            bgmSource.clip = bgmLoop;
            bgmSource.loop = true;
            bgmSource.Play();
        }

        private void PlayMenuConfirmation(int selection) =>
            playSoundEffect?.Invoke(selection == 1 ? 0x01000317u : 0x0100031au);
    }
}
