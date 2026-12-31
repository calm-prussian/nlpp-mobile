using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using Yarn.Unity;

namespace LovePlus.Demo
{
    public sealed class LovePlusDialoguePresenter : DialoguePresenterBase
    {
        private LovePlusDemoBootstrap owner;
        private GameObject dialogueRoot;
        private GameObject dialogueWindowRoot;
        private int? choicePointerId;
        private Button lastTouchedChoice;
        private Text speakerText;
        private Text lineText;
        private TextAnchor defaultLineAlignment;
        private RectTransform optionRoot;
        private Button advanceButton;
        private Button autoModeButton;
        private Image autoModeImage;
        private Image autoModePlayIcon;
        private LovePlusAutoModeButtonVisual autoModeButtonVisual;
        private Image nextIndicatorImage;
        private LovePlusSubtitleText subtitleText;
        private LovePlusDialogueWindowCollapseController collapseController;
        private LovePlusFaceWindowPresenter faceWindowPresenter;
        private LovePlusDialogueTextScroller lineScroller;
        private Image fallbackSpeakerGlyph;
        private Sprite autoModeOnSprite;
        private Sprite autoModeOffSprite;
        private AudioSource voiceSource;
        private Font uiFont;
        private LovePlusDialogueTextResolver textResolver;

        private LovePlusMessageControlState nativeMessageControl;
        private readonly LovePlusMessageControlState unboundMessageControl = new LovePlusMessageControlState();
        private bool scenarioLineActive;
        public bool HasScenarioLine => scenarioLineActive;
        public bool IsScenarioWindowVisible => dialogueWindowRoot != null && dialogueWindowRoot.activeInHierarchy;
        public bool IsWindowCollapsed => collapseController != null && collapseController.IsCollapsed;
        public bool HasActiveOptions
        {
            get
            {
                if (optionRoot == null || !optionRoot.gameObject.activeInHierarchy) return false;
                for (var i = 0; i < optionRoot.childCount; i++)
                {
                    if (optionRoot.GetChild(i).gameObject.activeSelf) return true;
                }
                return false;
            }
        }
        public bool IsAdvanceFading => advanceFading;
        public bool NativeMessageInputAllowed => !forceAutoMessage &&
            (nativeMessageControl == null || !nativeMessageControl.IsRetired && nativeMessageControl.SkipEnabled);
        public void BindNativeMessageControl(LovePlusMessageControlState value)
        {
            if(ReferenceEquals(nativeMessageControl,value))return;
            if(nativeMessageControl!=null)nativeMessageControl.Changed-=RefreshNativeMessageControl;
            nativeMessageControl=value;
            if(value!=null)value.Changed+=RefreshNativeMessageControl;
            RefreshNativeMessageControl();
        }
        private void OnDestroy()
        {
            if(nativeMessageControl!=null)nativeMessageControl.Changed-=RefreshNativeMessageControl;
            nativeMessageControl=null;
        }
        private void RefreshNativeMessageControl()
        {
            RefreshMessageButtons();
            if (!NativeMessageInputAllowed) CancelScenarioAutoAdvance();
            else if (scenarioLineReadyForAdvance) ScheduleScenarioAutoAdvance(scenarioLineVersion);
            RefreshAutoModeImage();
        }

        private void RefreshMessageButtons()
        {
            if (advanceButton != null) advanceButton.interactable = scenarioLineActive && NativeMessageInputAllowed;
            if (autoModeButton != null)
            {
                autoModeButton.interactable = NativeMessageInputAllowed;
                autoModeButton.gameObject.SetActive(NativeMessageInputAllowed);
            }
        }

        private void Update()
        {
            if (!scenarioLineActive || scenarioPaused) return;
            var control = nativeMessageControl ?? unboundMessageControl;
            if (control.IsRetired) return;
            var playback = voiceSource == null ? null : UnityScenarioVoicePlayback.Find(voiceSource);
            var busy = voiceSource != null && (playback?.IsBusy ?? voiceSource.isPlaying);
            var delta = (ulong)Math.Max(0, Math.Round(Time.unscaledDeltaTime * 1000000000.0));
            TickScenarioAutomatic(delta, busy);
        }
        private void TickScenarioAutomatic(ulong delta,bool busy)
        {
            var control=nativeMessageControl??unboundMessageControl;
            if(control.IsRetired||!scenarioLineActive||scenarioPaused)return;
            if(control.TickAutomatic(delta,scenarioLineReadyForAdvance&&scenarioLineCoroutine==null,busy,autoModeEnabled,forceAutoMessage)&&
                (!control.SkipEnabled||forceAutoMessage) && scenarioLineAdvance!=null)
            {
                CancelScenarioAutoAdvance();scenarioLineActive=false;scenarioLineReadyForAdvance=false;scenarioLineVersion++;
                scenarioLineAdvance.Invoke();
            }
        }

        public void BindFaceWindowPresenter(LovePlusFaceWindowPresenter presenter)
        {
            faceWindowPresenter = presenter;
        }

        public void SetTextResolver(LovePlusDialogueTextResolver resolver)
        {
            textResolver = resolver;
        }
        private readonly HashSet<string> reportedUnresolvedTokens =
            new HashSet<string>(StringComparer.Ordinal);
        private Vector2 defaultOptionAnchorMin;
        private Vector2 defaultOptionAnchorMax;
        private Vector2 defaultOptionPivot;
        private Vector2 defaultOptionAnchoredPosition;
        private Vector2 defaultOptionSizeDelta;
        private const float StoryChoiceWidth = 236f;
        private const float StoryChoiceLiftPixels = 40f;
        private int optionVersion;
        private bool advanceRequested;
        private bool autoModeEnabled;
        private bool forceAutoMessage;
        private bool scenarioPaused;
        private float scenarioPausedAtRealtime;
        private Coroutine scenarioLineCoroutine;
        private Coroutine scenarioAutoAdvanceCoroutine;
        private readonly List<(CanvasGroup Group, float BaseAlpha)> advanceFadeTargets =
            new List<(CanvasGroup Group, float BaseAlpha)>(3);
        private bool advanceFading;
        private string scenarioLineText = string.Empty;
        private Action scenarioLineAdvance;
        private int scenarioLineVersion;
        private bool scenarioLineReadyForAdvance;
        private float scenarioLineReadyAtRealtime;
        private float autoModeEnabledAtRealtime = float.NegativeInfinity;
        private float typewriterCharactersPerSecond = 30f;
        private float autoAdvanceDelaySeconds = 0.85f;

        public bool AutoModeEnabled => autoModeEnabled || forceAutoMessage;
        public bool ForceAutoMessage => forceAutoMessage;
        public bool AutomaticMessageAdvanceEnabled => AutoModeEnabled ||
            nativeMessageControl?.IsRetired==false && !nativeMessageControl.SkipEnabled;

        public void SetForceAutoMessage(bool enabled)
        {
            if (forceAutoMessage == enabled) return;
            var wasAuto = AutoModeEnabled;
            forceAutoMessage = enabled;
            RefreshMessageButtons();
            RefreshAutoAdvance(wasAuto);
        }

        public void Initialize(
            LovePlusDemoBootstrap bootstrap,
            GameObject root,
            Text speaker,
            Text line,
            RectTransform options,
            Button advance,
            AudioSource audioSource,
            Font font,
            LovePlusDialogueTextResolver dialogueTextResolver = null,
            Button autoButton = null,
            Image autoImage = null,
            Image autoPlayIcon = null,
            LovePlusAutoModeButtonVisual autoButtonVisual = null,
            Image nextIndicator = null,
            Image fallbackSpeakerImage = null,
            LovePlusDialogueWindowCollapseController windowCollapseController = null,
            LovePlusDialogueTextScroller dialogueLineScroller = null)
        {
            owner = bootstrap;
            dialogueRoot = root;
            speakerText = speaker;
            lineText = line;
            defaultLineAlignment = line != null ? line.alignment : TextAnchor.UpperLeft;
            optionRoot = options;
            advanceButton = advance;
            autoModeButton = autoButton;
            autoModeImage = autoImage;
            autoModePlayIcon = autoPlayIcon;
            autoModeButtonVisual = autoButtonVisual;
            nextIndicatorImage = nextIndicator;
            subtitleText = line as LovePlusSubtitleText;
            collapseController = windowCollapseController;
            lineScroller = dialogueLineScroller;
            fallbackSpeakerGlyph = fallbackSpeakerImage;
            voiceSource = audioSource;
            uiFont = font;
            textResolver = dialogueTextResolver;
            LovePlusFonts.Bind(speakerText, font, LovePlusFontRole.Story);
            LovePlusFonts.Bind(lineText, font, LovePlusFontRole.Story);
            dialogueWindowRoot = lineText != null && lineText.transform.parent != null
                ? lineText.transform.parent.gameObject
                : null;
            CaptureDefaultOptionRootLayout();
            autoModeOffSprite =
                LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/DialogueFixed/dialogue_auto_off_hd") ??
                LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/ScenarioHud/TalkWindow/dat_talkwin_autoplay_off");
            autoModeOnSprite =
                LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/DialogueFixed/dialogue_auto_on_hd") ??
                LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/ScenarioHud/TalkWindow/dat_talkwin_autoplay_on");

            BindYarnAdvanceButton();
            if (autoModeButton != null)
            {
                autoModeButton.onClick.RemoveAllListeners();
                autoModeButton.onClick.AddListener(ToggleAutoMode);
            }
            RefreshFallbackSpeakerGlyph(string.Empty);
            RefreshAutoModeImage();
        }

        public void SetTypewriterSpeed(float charactersPerSecond)
        {
            typewriterCharactersPerSecond = Mathf.Clamp(charactersPerSecond, 1f, 120f);
        }

        public bool IsScenarioPaused => scenarioPaused;

        /// <summary>Pause this presenter's Scenario typing and AUTO without retiring its line.</summary>
        public void SetScenarioPaused(bool paused)
        {
            if (scenarioPaused == paused) return;
            if (paused)
            {
                scenarioPausedAtRealtime = Time.realtimeSinceStartup;
            }
            else
            {
                var elapsed = Mathf.Max(0f, Time.realtimeSinceStartup - scenarioPausedAtRealtime);
                scenarioLineReadyAtRealtime += elapsed;
                autoModeEnabledAtRealtime += elapsed;
            }
            scenarioPaused = paused;
        }

        public void PrepareForScenarioLoad()
        {
            ClearScenarioPresentation(true);
            SetDialogueWindowVisible(false);
        }

        /// <summary>Retire callbacks and typewriter work before hiding a reusable window.</summary>
        public void HideScenarioContent(bool stopVoice = false)
        {
            RestoreAdvanceFadeTargets();
            ClearScenarioPresentation(stopVoice);
            dialogueRoot.SetActive(false);
        }

        public void FadeAdvancedScenarioLine()
        {
            if (!dialogueRoot.activeInHierarchy || scenarioLineAdvance == null || advanceFading) return;
            if (!IsScenarioWindowVisible)
            {
                ClearScenarioPresentation(false);
                SetDialogueWindowVisible(false);
                return;
            }
            StopScenarioLineTypewriter();
            scenarioLineActive = false;
            scenarioLineReadyForAdvance = false;
            advanceButton.interactable = false;
            CaptureAdvanceFadeTargets();
            if (advanceFadeTargets.Count == 0)
            {
                ClearScenarioPresentation(false);
                SetDialogueWindowVisible(false);
                return;
            }
            advanceFading = true;
            StartCoroutine(FadeAdvancedScenarioLine(scenarioLineVersion));
        }

        private void CaptureAdvanceFadeTargets()
        {
            RestoreAdvanceFadeTargets();
            if (collapseController != null)
            {
                TryAddFadeTarget(collapseController.ExpandedWindowRoot);
                TryAddFadeTarget(collapseController.CollapsedBarRoot);
                TryAddFadeTarget(collapseController.SpeakerLayerRoot);
                return;
            }
            if (dialogueWindowRoot != null)
                TryAddFadeTarget(dialogueWindowRoot);

            void TryAddFadeTarget(GameObject root)
            {
                if (root == null) return;
                var group = root.GetComponent<CanvasGroup>();
                if (group != null && group.alpha <= 0.001f) return;
                if (group == null) group = root.AddComponent<CanvasGroup>();
                advanceFadeTargets.Add((group, group.alpha));
            }
        }

        private void RestoreAdvanceFadeTargets()
        {
            if (advanceFadeTargets.Count > 0)
            {
                for (var i = 0; i < advanceFadeTargets.Count; i++)
                {
                    var (group, baseAlpha) = advanceFadeTargets[i];
                    if (group != null && group.alpha > 0f || advanceFading)
                    {
                        if (group != null) group.alpha = baseAlpha;
                    }
                }
                advanceFadeTargets.Clear();
            }
            advanceFading = false;
        }

        private System.Collections.IEnumerator FadeAdvancedScenarioLine(int version)
        {
            // TalkWindow phase 12 fades only the message window at 1 / 150 ms;
            // top/bottom ClockInfo bars and gaze/camera icons remain steady.
            const float seconds = .15f;
            var elapsed = 0f;
            while (version == scenarioLineVersion && dialogueRoot.activeInHierarchy && advanceFading)
            {
                yield return null;
                if (version != scenarioLineVersion || !dialogueRoot.activeInHierarchy || !advanceFading) break;
                elapsed += Time.unscaledDeltaTime;
                var factor = 1f - Mathf.Clamp01(elapsed / seconds);
                for (var i = 0; i < advanceFadeTargets.Count; i++)
                {
                    var (group, baseAlpha) = advanceFadeTargets[i];
                    if (group != null) group.alpha = baseAlpha * factor;
                }
                if (elapsed >= seconds)
                {
                    RestoreAdvanceFadeTargets();
                    ClearScenarioPresentation(false);
                    SetDialogueWindowVisible(false);
                    break;
                }
            }
            RestoreAdvanceFadeTargets();
        }

        private void ClearScenarioPresentation(bool stopVoice)
        {
            if (stopVoice) faceWindowPresenter?.ClearImmediate();
            ClearOptions();
            StopScenarioLineTypewriter();
            scenarioLineActive=false;
            if (stopVoice) StopScenarioVoice();
            scenarioLineReadyForAdvance = false;
            advanceRequested = false;
            scenarioLineAdvance = null;
            scenarioLineText = string.Empty;
            speakerText.text = string.Empty;
            if (lineText != null && subtitleText == null) lineText.alignment = defaultLineAlignment;
            if (subtitleText != null) subtitleText.ClearLine();
            else SetLineText(string.Empty);
            RefreshFallbackSpeakerGlyph(string.Empty);
            advanceButton.interactable = false;
        }

        public override YarnTask OnDialogueStartedAsync()
        {
            dialogueRoot.SetActive(true);
            SetDialogueWindowVisible(true);
            ClearOptions();
            return YarnTask.CompletedTask;
        }

        public void ShowScenarioLine(SceneDialogueLine line, Action onAdvance)
        {
            if (line == null)
            {
                throw new ArgumentNullException(nameof(line));
            }

            faceWindowPresenter?.OnDialogueLineStarting();
            ClearOptions();
            StopScenarioLineTypewriter();
            RestoreAdvanceFadeTargets();
            scenarioLineReadyForAdvance = false;
            advanceRequested = false;
            dialogueRoot.SetActive(true);
            SetDialogueWindowVisible(true);
            var speaker = ResolveDisplayText(line.Speaker, true);
            speakerText.gameObject.SetActive(true);
            speakerText.enabled = true;
            speakerText.canvasRenderer.SetAlpha(1f);
            speakerText.text = speaker;
            speakerText.SetAllDirty();
            StartCoroutine(RebuildSpeakerMeshNextFrame());
            RefreshFallbackSpeakerGlyph(speaker);
            scenarioLineActive=true;
            var messageControl=nativeMessageControl??unboundMessageControl;
            if(!messageControl.IsRetired)messageControl.BeginLine();
            scenarioLineText = ResolveDisplayText(line.Text, false);
            if (lineText != null && subtitleText == null)
                lineText.alignment = scenarioLineText == LovePlusDialogueTextResolver.CenteredPauseMarker
                    ? TextAnchor.UpperCenter : defaultLineAlignment;
            if (subtitleText != null) subtitleText.BeginLine(scenarioLineText);
            else SetLineText(string.Empty);
            scenarioLineAdvance = onAdvance;
            scenarioLineVersion++;
            advanceButton.interactable = NativeMessageInputAllowed;
            advanceButton.onClick.RemoveAllListeners();
            advanceButton.onClick.AddListener(OnScenarioAdvanceButtonClicked);
            scenarioLineCoroutine = StartCoroutine(TypeScenarioLine());
        }

        private System.Collections.IEnumerator RebuildSpeakerMeshNextFrame()
        {
            yield return null;
            if (speakerText == null || !speakerText.gameObject.activeInHierarchy)
            {
                yield break;
            }
            speakerText.SetAllDirty();
            Canvas.ForceUpdateCanvases();
        }

        public void ShowScenarioChoices(
            IReadOnlyList<SceneChoiceCandidate> choices,
            Action<int, SceneChoiceCandidate> onSelected,
            int disabledIndex = -1, string disabledSuffix = null)
        {
            if (choices == null || choices.Count < 2)
            {
                throw new ArgumentException("A Scenario choice requires at least two candidates.", nameof(choices));
            }

            ShowTextChoices(choices.Select(candidate => candidate.Text).ToArray(),
                index => onSelected?.Invoke(index, choices[index]), disabledIndex, disabledSuffix);
        }

        /// <summary>Use the game's select artwork for text adaptations as well as script choices.</summary>
        public void ShowTextChoices(IReadOnlyList<string> labels, Action<int> onSelected,
            int disabledIndex = -1, string disabledSuffix = null, bool keepDialogueVisible = false)
        {
            if (labels == null || labels.Count == 0)
                throw new ArgumentException("At least one choice is required.", nameof(labels));
            ClearOptions();
            StopScenarioLineTypewriter();
            RestoreAdvanceFadeTargets();
            scenarioLineReadyForAdvance = false;
            scenarioLineAdvance = null;
            scenarioLineActive=false;
            dialogueRoot.SetActive(true);
            if (!keepDialogueVisible)
            {
                SetDialogueWindowVisible(false);
                speakerText.text = string.Empty;
                RefreshFallbackSpeakerGlyph(speakerText.text);
                SetLineText(string.Empty);
            }
            advanceButton.interactable = false;
            var buttons = CreateOptionButtons(labels.Select((label, index) =>
                ResolveDisplayText(label, true) + (index == disabledIndex ? disabledSuffix : null)).ToArray());
            var version = optionVersion;
            var committed = false;
            for (var index = 0; index < labels.Count; index++)
            {
                var capturedIndex = index;
                var button = buttons[index];
                button.interactable = index != disabledIndex;
                button.name = $"Scenario Choice {index + 1}";
                button.onClick.AddListener(() =>
                {
                    if (version != optionVersion || committed || scenarioPaused || button == null ||
                        !button.IsInteractable() || !button.gameObject.activeInHierarchy)
                    {
                        return;
                    }
                    committed = true;
                    owner?.PlayUiSoundEffect(0x0100031au);
                    foreach (var activeButton in optionRoot.GetComponentsInChildren<Button>())
                    {
                        activeButton.interactable = false;
                    }
                    ClearOptions();
                    onSelected?.Invoke(capturedIndex);
                });
            }
        }

        public void StopScenarioVoice()
        {
            if (voiceSource != null)
            {
                UnityScenarioVoicePlayback.Find(voiceSource)?.StopAll();
                voiceSource.Stop();
            }
        }

        public override YarnTask OnDialogueCompleteAsync()
        {
            if (voiceSource != null)
            {
                voiceSource.Stop();
            }
            StopScenarioLineTypewriter();
            scenarioLineReadyForAdvance = false;
            if (dialogueRoot != null)
            {
                dialogueRoot.SetActive(false);
            }
            if (owner != null)
            {
                owner.OnDialogueFinished();
            }
            return YarnTask.CompletedTask;
        }

        public override async YarnTask RunLineAsync(LocalizedLine line, LineCancellationToken token)
        {
            ClearOptions();
            StopScenarioLineTypewriter();
            scenarioLineReadyForAdvance = false;
            advanceRequested = false;
            BindYarnAdvanceButton();
            advanceButton.interactable = true;
            SetDialogueWindowVisible(true);

            speakerText.text = ResolveDisplayText(
                string.IsNullOrWhiteSpace(line.CharacterName) ? "高嶺 愛花" : line.CharacterName,
                false);
            RefreshFallbackSpeakerGlyph(speakerText.text);
            var content = ResolveDisplayText(line.TextWithoutCharacterName.Text.Trim(), false);
            if (lineText != null && subtitleText == null) lineText.alignment = defaultLineAlignment;
            SetLineText(string.Empty);

            PlayVoice(line.Metadata);

            for (var index = 1; index <= content.Length; index++)
            {
                if (advanceRequested || token.IsHurryUpRequested || token.IsNextContentRequested)
                {
                    SetLineText(content);
                    break;
                }

                SetLineText(content.Substring(0, index));
                var delayMilliseconds = Mathf.RoundToInt(
                    1000f / Mathf.Max(1f, typewriterCharactersPerSecond));
                await YarnTask.Delay(
                    delayMilliseconds,
                    token.NextContentToken).SuppressCancellationThrow();
            }

            if (token.IsNextContentRequested)
            {
                return;
            }

            if (advanceRequested)
            {
                advanceRequested = false;
                await YarnTask.Yield();
            }

            var lineReadyAtRealtime = Time.realtimeSinceStartup;
            await YarnTask.WaitUntil(
                () =>
                    advanceRequested ||
                    token.IsNextContentRequested ||
                    IsAutoAdvanceDue(lineReadyAtRealtime),
                token.NextContentToken).SuppressCancellationThrow();

            if (voiceSource != null)
            {
                voiceSource.Stop();
            }
            advanceRequested = false;
        }

        public override async YarnTask<DialogueOption?> RunOptionsAsync(
            DialogueOption[] dialogueOptions,
            LineCancellationToken cancellationToken)
        {
            advanceButton.interactable = false;
            ClearOptions();
            StopScenarioLineTypewriter();
            scenarioLineReadyForAdvance = false;
            SetDialogueWindowVisible(true);

            DialogueOption selected = null;
            var available = dialogueOptions.Where(option => option.IsAvailable).ToArray();
            var buttons = CreateOptionButtons(available.Select(option =>
                ResolveDisplayText(option.Line.TextWithoutCharacterName.Text, true)).ToArray());

            for (var index = 0; index < available.Length; index++)
            {
                var option = available[index];
                var button = buttons[index];
                button.onClick.AddListener(() =>
                {
                    if (selected != null || !CanTouchChoice(button)) return;
                    owner?.PlayUiSoundEffect(0x0100031au);
                    selected = option;
                });
            }

            await YarnTask.WaitUntil(
                () => selected != null || cancellationToken.IsNextContentRequested,
                cancellationToken.NextContentToken).SuppressCancellationThrow();

            ClearOptions();
            advanceButton.interactable = true;
            return selected;
        }

        private Vector2 choicePointerDownPosition;

        private sealed class ChoicePointerRelay : MonoBehaviour,
            IPointerDownHandler, IPointerEnterHandler, IPointerUpHandler
        {
            // Deliberately omits IBeginDragHandler / IDragHandler / IEndDragHandler / IScrollHandler
            // so drag gestures starting on choice buttons bubble directly to any parent ScrollRect.
            public Action<PointerEventData> Down;
            public Action<PointerEventData> Enter;
            public Action<PointerEventData> Up;

            public void OnPointerDown(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Left) Down?.Invoke(eventData);
            }

            public void OnPointerEnter(PointerEventData eventData) => Enter?.Invoke(eventData);

            public void OnPointerUp(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Left) Up?.Invoke(eventData);
            }
        }

        private Button CreateOptionButton(int index, string label, LovePlusChoiceStyle style, float depth, float height)
        {
            var button = LovePlusDialogueChoiceButton.Create(optionRoot, uiFont, $"Option {index + 1}", index, label,
                new Vector2(0, -depth - height / 2), new Vector2(StoryChoiceWidth, height), style);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
            var relay = button.gameObject.AddComponent<ChoicePointerRelay>();
            relay.Down = pointer =>
            {
                if (choicePointerId.HasValue || !CanTouchChoice(button)) return;
                choicePointerId = pointer.pointerId;
                choicePointerDownPosition = pointer.position;
                TouchChoice(button);
            };
            relay.Enter = pointer =>
            {
                if (choicePointerId == pointer.pointerId && !IsInsideActiveScrollRect()) TouchChoice(button);
            };
            relay.Up = pointer =>
            {
                if (choicePointerId != pointer.pointerId) return;
                choicePointerId = null;
                lastTouchedChoice = null;
                var inScroll = IsInsideActiveScrollRect();
                var dragThreshold = EventSystem.current != null ? EventSystem.current.pixelDragThreshold : 10;
                if (inScroll && (pointer.dragging ||
                    Vector2.Distance(pointer.position, choicePointerDownPosition) > dragThreshold))
                {
                    pointer.eligibleForClick = false;
                    return;
                }
                var hit = pointer.pointerCurrentRaycast.gameObject;
                // Unity sends PointerUp to the press owner. SelectWindowProcess
                // accepts the option under the release, including after a slide
                // (except inside a scrollable list, where dragging must never submit).
                var released = hit != null ? hit.GetComponentInParent<Button>() : null;
                pointer.eligibleForClick = false;
                if (inScroll && released != button) return;
                if (CanTouchChoice(released)) released.onClick.Invoke();
            };
            return button;
        }

        private bool IsInsideActiveScrollRect()
        {
            var scroll = optionRoot != null ? optionRoot.GetComponentInParent<ScrollRect>() : null;
            return scroll != null && scroll.isActiveAndEnabled;
        }

        private bool CanTouchChoice(Button button) =>
            !scenarioPaused && button != null && button.transform.parent == optionRoot &&
            button.IsActive() && button.IsInteractable();

        private void TouchChoice(Button button)
        {
            if (!CanTouchChoice(button) || lastTouchedChoice == button) return;
            lastTouchedChoice = button;
            owner?.PlayUiSoundEffect(0x01000319u);
        }

        private void CaptureDefaultOptionRootLayout()
        {
            if (optionRoot == null)
            {
                return;
            }

            defaultOptionAnchorMin = optionRoot.anchorMin;
            defaultOptionAnchorMax = optionRoot.anchorMax;
            defaultOptionPivot = optionRoot.pivot;
            defaultOptionAnchoredPosition = optionRoot.anchoredPosition;
            defaultOptionSizeDelta = optionRoot.sizeDelta;
        }

        private void RestoreDefaultOptionRootLayout()
        {
            if (optionRoot == null)
            {
                return;
            }

            optionRoot.anchorMin = defaultOptionAnchorMin;
            optionRoot.anchorMax = defaultOptionAnchorMax;
            optionRoot.pivot = defaultOptionPivot;
            optionRoot.anchoredPosition = defaultOptionAnchoredPosition;
            optionRoot.sizeDelta = defaultOptionSizeDelta;
        }

        internal void LayoutQuizQuestion(RectTransform question)
        {
            var floor = collapseController?.ChoiceBottom ?? 0f;
            var canvasScale = optionRoot.GetComponentInParent<Canvas>()?.rootCanvas.scaleFactor ?? 1f;
            var first = (RectTransform)optionRoot.GetComponentInChildren<Button>().transform;
            question.gameObject.AddComponent<LovePlusQuizQuestionLayout>().Initialize(optionRoot,
                floor, floor + 72f + StoryChoiceLiftPixels / canvasScale, -(first.anchoredPosition.y + first.rect.yMax));
        }

        private Button[] CreateOptionButtons(IReadOnlyList<string> labels)
        {
            var (compactHeight, gap) = labels.Count switch
            {
                >= 6 => (29f, 2.5f),
                5 => (31.5f, 5.5f),
                _ => (35f, 9f)
            };
            var style = labels.Any(label => LovePlusDialogueChoiceButton.StyleForLabel(uiFont, label,
                new Vector2(StoryChoiceWidth, compactHeight)) == LovePlusChoiceStyle.Spacious)
                ? LovePlusChoiceStyle.Spacious : LovePlusChoiceStyle.Compact;
            var height = style == LovePlusChoiceStyle.Spacious
                ? LovePlusChoiceButton.ReferenceSize(style).y : compactHeight;
            var buttons = new Button[labels.Count];
            var depth = 0f;
            for (var index = 0; index < labels.Count; index++)
            {
                buttons[index] = CreateOptionButton(index, labels[index], style, depth, height);
                depth += height + gap;
            }
            var totalHeight = Mathf.Max(0, depth - gap);
            optionRoot.anchorMin = optionRoot.anchorMax = new Vector2(.5f, 0f);
            optionRoot.pivot = new Vector2(.5f, 0f);
            var footer = collapseController?.ChoiceBottom ?? 0f;
            var viewport = (RectTransform)optionRoot.parent;
            var highestBottom = viewport.rect.height - totalHeight - 46f;
            var scale = viewport.GetComponentInParent<Canvas>()?.rootCanvas.scaleFactor ?? 1f;
            var preferredBottom = footer + 72f + StoryChoiceLiftPixels / scale;
            optionRoot.anchoredPosition = new Vector2(0f, Mathf.Max(footer, Mathf.Min(preferredBottom, highestBottom)));
            optionRoot.sizeDelta = new Vector2(StoryChoiceWidth, totalHeight);
            return buttons;
        }

        private System.Collections.IEnumerator TypeScenarioLine()
        {
            var version = scenarioLineVersion;
            var delay = 1f / Mathf.Max(1f, typewriterCharactersPerSecond);
            for (var index = 1; index <= scenarioLineText.Length; index++)
            {
                if (version != scenarioLineVersion)
                {
                    yield break;
                }
                while (scenarioPaused)
                {
                    yield return null;
                    if (version != scenarioLineVersion) yield break;
                }
                if (subtitleText != null) subtitleText.RevealCharacters(index);
                else SetLineText(scenarioLineText.Substring(0, index));
                var remaining = delay;
                while (remaining > 0f)
                {
                    yield return null;
                    if (version != scenarioLineVersion) yield break;
                    if (!scenarioPaused) remaining -= Time.unscaledDeltaTime;
                }
            }

            scenarioLineCoroutine = null;
            MarkScenarioLineReady(false);
        }

        private void OnScenarioAdvanceButtonClicked()
        {
            if (scenarioPaused || !NativeMessageInputAllowed || advanceButton == null || !advanceButton.IsInteractable()) return;
            if (scenarioLineCoroutine != null)
            {
                FinishScenarioLineTypewriter();
                return;
            }

            CancelScenarioAutoAdvance();
            scenarioLineReadyForAdvance = false;
            scenarioLineActive=false;
            scenarioLineVersion++;
            scenarioLineAdvance?.Invoke();
        }

        // Replay's fast-forward follows the same reveal/advance and native
        // input gates as an ordinary tap; it never changes world time scale.
        public void AdvanceReplayLine() => OnScenarioAdvanceButtonClicked();

        private void FinishScenarioLineTypewriter()
        {
            StopScenarioLineTypewriter();
            MarkScenarioLineReady(true);
        }

        private void MarkScenarioLineReady(bool revealAll)
        {
            if (subtitleText != null) subtitleText.CompleteLine();
            else if (revealAll) SetLineText(scenarioLineText);
            scenarioLineReadyForAdvance = true;
            scenarioLineReadyAtRealtime = Time.realtimeSinceStartup;
            ScheduleScenarioAutoAdvance(scenarioLineVersion);
        }

        private void StopScenarioLineTypewriter()
        {
            scenarioLineVersion++;
            CancelScenarioAutoAdvance();
            if (scenarioLineCoroutine == null)
            {
                return;
            }

            StopCoroutine(scenarioLineCoroutine);
            scenarioLineCoroutine = null;
        }

        private void ToggleAutoMode()
        {
            if (scenarioPaused || !NativeMessageInputAllowed) return;
            var wasAuto = AutoModeEnabled;
            autoModeEnabled = !autoModeEnabled;
            // Original TalkWindow 23ed30 toggles +dc0 with PC_ON / PC_OFF.
            owner?.PlayUiSoundEffect(autoModeEnabled ? 0x01000325u : 0x01000326u);
            RefreshAutoAdvance(wasAuto);
        }

        private void RefreshAutoAdvance(bool wasAuto)
        {
            if (AutoModeEnabled)
            {
                if (!wasAuto) autoModeEnabledAtRealtime = Time.realtimeSinceStartup;
                if (scenarioLineReadyForAdvance) ScheduleScenarioAutoAdvance(scenarioLineVersion);
            }
            else
            {
                autoModeEnabledAtRealtime = float.NegativeInfinity;
                CancelScenarioAutoAdvance();
            }
            RefreshAutoModeImage();
        }

        private void ScheduleScenarioAutoAdvance(int version)
        {
            CancelScenarioAutoAdvance();
            // Script AUTO uses TalkWindow's voice-idle nanosecond counter in
            // Update. Only the player's independent AUTO preference uses this
            // presentation delay; it must not race the native timer.
            if (!autoModeEnabled || forceAutoMessage || !NativeMessageInputAllowed ||
                !scenarioLineReadyForAdvance ||
                scenarioLineAdvance == null ||
                advanceButton == null ||
                !advanceButton.interactable)
            {
                return;
            }

            scenarioAutoAdvanceCoroutine = StartCoroutine(AutoAdvanceScenarioLine(version));
        }

        private System.Collections.IEnumerator AutoAdvanceScenarioLine(int version)
        {
            while (autoModeEnabled && !forceAutoMessage && scenarioLineReadyForAdvance &&
                   version == scenarioLineVersion &&
                   !CanAutoAdvanceScenarioLine())
            {
                yield return null;
            }

            // Resume the VM on a following frame, but retain the coroutine handle
            // and line ownership until dispatch. Hide/clear can then cancel it,
            // and an application pause cannot consume the pending callback.
            yield return null;
            while (autoModeEnabled && !forceAutoMessage && scenarioLineReadyForAdvance &&
                   version == scenarioLineVersion && !CanAutoAdvanceScenarioLine())
            {
                yield return null;
            }
            scenarioAutoAdvanceCoroutine = null;
            if (!autoModeEnabled || forceAutoMessage || !scenarioLineReadyForAdvance ||
                version != scenarioLineVersion)
            {
                yield break;
            }
            scenarioLineReadyForAdvance = false;
            scenarioLineActive=false;
            scenarioLineVersion++;
            scenarioLineAdvance?.Invoke();
        }

        private bool CanAutoAdvanceScenarioLine()
        {
            if (scenarioPaused || !IsAutoAdvanceDue(scenarioLineReadyAtRealtime)) return false;
            if (voiceSource == null) return true;
            var playback = UnityScenarioVoicePlayback.Find(voiceSource);
            return !(playback?.IsBusy ?? voiceSource.isPlaying);
        }

        private void CancelScenarioAutoAdvance()
        {
            if (scenarioAutoAdvanceCoroutine == null)
            {
                return;
            }

            StopCoroutine(scenarioAutoAdvanceCoroutine);
            scenarioAutoAdvanceCoroutine = null;
        }

        private bool IsAutoAdvanceDue(float lineReadyAtRealtime)
        {
            return AutoModeEnabled &&
                   Time.realtimeSinceStartup >=
                   Mathf.Max(lineReadyAtRealtime, autoModeEnabledAtRealtime) +
                   autoAdvanceDelaySeconds;
        }

        private void RefreshAutoModeImage()
        {
            if (autoModeImage == null)
            {
                return;
            }

            autoModeImage.gameObject.SetActive(NativeMessageInputAllowed);
            autoModeImage.sprite = AutoModeEnabled && autoModeOnSprite != null
                ? autoModeOnSprite
                : autoModeOffSprite;
            autoModeImage.color = AutoModeEnabled
                ? Color.white
                : new Color(1f, 1f, 1f, 0.86f);
            autoModeButtonVisual?.SetAutoModeEnabled(AutoModeEnabled);
            if (autoModePlayIcon != null)
            {
                // code.bin's TalkWindowProcess uses the package's independent
                // 16x16 autoplay icon over the left disc of the on-state plate.
                // It is not baked into dat_talkwin_autoplay_on.
                autoModePlayIcon.gameObject.SetActive(AutoModeEnabled);
            }
            if (nextIndicatorImage != null)
            {
                nextIndicatorImage.gameObject.SetActive(!AutoModeEnabled);
            }
        }

        private void SetLineText(string value)
        {
            if (lineScroller != null)
            {
                lineScroller.SetText(value);
                return;
            }

            if (lineText != null)
            {
                lineText.text = value ?? string.Empty;
            }
        }

        private void SetDialogueWindowVisible(bool visible)
        {
            if (collapseController != null)
            {
                collapseController.SetContentVisible(visible);
                return;
            }
            if (dialogueWindowRoot == null)
            {
                return;
            }

            dialogueWindowRoot.SetActive(visible);
        }

        private void RefreshFallbackSpeakerGlyph(string speaker)
        {
            if (fallbackSpeakerGlyph == null)
            {
                return;
            }

            fallbackSpeakerGlyph.enabled = false;
            speakerText.enabled = true;
        }

        private void BindYarnAdvanceButton()
        {
            advanceButton.onClick.RemoveAllListeners();
            advanceButton.onClick.AddListener(() =>
            {
                if (advanceButton.IsInteractable()) advanceRequested = true;
            });
        }

        private void PlayVoice(string[] metadata)
        {
            if (voiceSource == null)
            {
                return;
            }

            voiceSource.Stop();
            var tag = metadata.FirstOrDefault(value => value.StartsWith("voice:", StringComparison.OrdinalIgnoreCase));
            if (tag == null)
            {
                return;
            }

            var id = tag.Substring("voice:".Length);
            var clip = LovePlus.Content.LovePlusResources.Load<AudioClip>($"LovePlusDemo/Audio/voice_{id}");
            if (clip == null)
            {
                Debug.LogWarning($"LovePlus demo voice asset was not found: {id}");
                return;
            }

            voiceSource.clip = clip;
            voiceSource.Play();
        }

        private string ResolveDisplayText(string source, bool richText)
        {
            if (textResolver == null)
            {
                return source ?? string.Empty;
            }
            var resolved = textResolver.Resolve(source, richText);
            foreach (var token in resolved.UnresolvedTokens)
            {
                if (reportedUnresolvedTokens.Add(token))
                {
                    Debug.LogWarning(
                        $"LOVEPLUS_DIALOGUE_TOKEN_UNRESOLVED: ▲{token}▲ preserved until its owning subsystem is recovered",
                        this);
                }
            }
            return resolved.Text;
        }

        private void ClearOptions()
        {
            optionVersion++;
            choicePointerId = null;
            lastTouchedChoice = null;
            if (optionRoot == null)
            {
                return;
            }

            for (var index = optionRoot.childCount - 1; index >= 0; index--)
            {
                // Destroy is deferred until frame-end. Retire input and layout
                // immediately so an old callback cannot consume a new request.
                var option = optionRoot.GetChild(index).gameObject;
                option.SetActive(false);
                foreach (var button in option.GetComponentsInChildren<Button>(true))
                {
                    button.interactable = false;
                    button.onClick.RemoveAllListeners();
                }
                Destroy(option);
            }
            RestoreDefaultOptionRootLayout();
        }
    }
}
