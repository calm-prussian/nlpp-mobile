using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// A separately owned instance of the existing game's TalkWindow. Artwork,
    /// text layout, AUTO, typing and collapse behavior remain shared with story playback.
    /// </summary>
    public sealed class LovePlusDreamDialogueUi : IDisposable
    {
        private const float ReferenceWidth = 240f;
        private readonly GameObject root;
        private readonly LovePlusDialoguePresenter presenter;
        private readonly LovePlusDialogueTextResolver textResolver;
        private readonly bool subtitles;
        private ScrollRect choiceScroll;
        private bool disposed;

        public RectTransform Root => (RectTransform)root.transform;
        public LovePlusDialoguePresenter Presenter => presenter;
        public bool IsVisible => !disposed && root.activeSelf;
        public ScrollRect ChoiceScroll => choiceScroll;
        public Text LineText { get; }
        public Button AdvanceButton { get; }

        public LovePlusDreamDialogueUi(
            RectTransform parent,
            GameObject template,
            AudioSource voice,
            Font font,
            LovePlusDialogueTextResolver resolver = null, bool subtitles = false)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            this.textResolver = resolver;
            this.subtitles = subtitles;
            if (subtitles)
            {
                root = NewRect("Dream Subtitles", parent).gameObject;
                root.SetActive(false);
                Root.anchorMin = Root.anchorMax = Root.pivot = new Vector2(.5f, 0);
                var display = NewRect("Subtitle Surface", Root);
                display.anchorMin = Vector2.zero;
                display.anchorMax = Vector2.one;
                display.offsetMin = display.offsetMax = Vector2.zero;
                var hit = display.gameObject.AddComponent<Image>();
                hit.color = new Color(1, 1, 1, .001f);
                AdvanceButton = display.gameObject.AddComponent<Button>();
                AdvanceButton.targetGraphic = hit;
                AdvanceButton.transition = Selectable.Transition.None;
                var line = NewRect("Subtitle", display);
                line.anchorMin = Vector2.zero;
                line.anchorMax = Vector2.right;
                line.offsetMin = new Vector2(18, 10);
                line.offsetMax = new Vector2(-18, 118);
                LineText = line.gameObject.AddComponent<LovePlusSubtitleText>();
                LineText.fontSize = 16;
                LineText.alignment = TextAnchor.LowerCenter;
                LineText.color = Color.white;
                LineText.raycastTarget = false;
                LineText.horizontalOverflow = HorizontalWrapMode.Wrap;
                LineText.verticalOverflow = VerticalWrapMode.Overflow;
                var outline = line.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(.04f, .035f, .05f, .82f);
                outline.effectDistance = new Vector2(.55f, -.55f);
                var speaker = NewRect("Subtitle Speaker", display).gameObject.AddComponent<Text>();
                speaker.color = Color.clear;
                speaker.raycastTarget = false;
                var options = NewRect("Dialogue Options", Root);
                options.sizeDelta = new Vector2(ReferenceWidth, 0);
                presenter = root.AddComponent<LovePlusDialoguePresenter>();
                presenter.Initialize(null, root, speaker, LineText, options, AdvanceButton, voice, font, resolver);
                presenter.PrepareForScenarioLoad();
                Fit(parent.rect.width);
                return;
            }
            if (template == null)
                throw new InvalidOperationException("Dream playback requires the initialized game dialogue template.");

            root = UnityEngine.Object.Instantiate(template, parent, false);
            root.name = "Dream Game Dialogue";
            root.SetActive(false);
            try
            {
                // The initialized template is the single source of artwork and geometry.
                // Retire HUD branches before activating the independent dialogue instance.
                for (var index = root.transform.childCount - 1; index >= 0; index--)
                {
                    var child = root.transform.GetChild(index);
                    if (child.name == "Original Dialogue Window" ||
                        child.name == "Collapsed Dialogue Bar" ||
                        child.name == "Dialogue Options" ||
                        child.name == "Dialogue Speaker Layer") continue;
                    child.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(child.gameObject);
                }

                var window = Required<RectTransform>("Original Dialogue Window");
                var collapsed = Required<RectTransform>("Collapsed Dialogue Bar");
                var speakerLayer = Required<RectTransform>("Dialogue Speaker Layer");
                var speaker = Required<Text>("Dialogue Speaker Layer/Speaker");
                var line = Required<Text>("Original Dialogue Window/Dialogue Line Viewport/Line");
                // The shared dialogue template may still carry transient UpperCenter alignment
                // from a centered pause line ("……"); restore standard left alignment before binding.
                line.alignment = TextAnchor.UpperLeft;
                var options = Required<RectTransform>("Dialogue Options");
                var advance = Required<Button>("Original Dialogue Window/Advance Dialogue");
                LineText = line;
                AdvanceButton = advance;
                var collapseButton = Required<Button>("Original Dialogue Window/Name Plate Chevron Button");
                var restoreButton = Required<Button>("Collapsed Dialogue Bar/Collapsed Dialogue Arrow Button");
                var autoButton = Required<Button>("Original Dialogue Window/Auto Mode Button");
                var autoImage = Required<Image>("Original Dialogue Window/Auto Mode");
                var autoPlayIcon = Required<Image>("Original Dialogue Window/Auto Mode/Auto Mode Play Icon");
                var next = Required<Image>("Original Dialogue Window/Next");
                var fallback = Required<Image>("Original Dialogue Window/Speaker Fallback Glyph");

                // Remove the story status-bar gap while preserving the exact original
                // relative positions of the window, independent name layer and controls.
                var oldBottom = window.anchoredPosition.y - window.rect.height * window.pivot.y;
                window.anchoredPosition -= Vector2.up * oldBottom;
                speaker.rectTransform.anchoredPosition -= Vector2.up * oldBottom;
                Root.anchorMin = Root.anchorMax = new Vector2(.5f, 0f);
                Root.pivot = new Vector2(.5f, 0f);
                Root.sizeDelta = new Vector2(ReferenceWidth, window.rect.height);
                Root.anchoredPosition = Vector2.zero;

                foreach (var button in root.GetComponentsInChildren<Button>(true))
                    button.onClick.RemoveAllListeners();
                collapseButton.GetComponent<LovePlusPressedSpriteVisual>().Initialize(
                    Required<Image>("Original Dialogue Window/Name Plate Chevron"),
                    "LovePlusDemo/UI/ScenarioHud/TalkWindow/dat_talkwin_show",
                    "LovePlusDemo/UI/ScenarioHud/TalkWindow/dat_talkwin_show_on");
                restoreButton.GetComponent<LovePlusPressedSpriteVisual>().Initialize(
                    Required<Image>("Collapsed Dialogue Bar/Collapsed Dialogue Arrow"),
                    "LovePlusDemo/UI/ScenarioHud/TalkWindow/dat_talkwin_show",
                    "LovePlusDemo/UI/ScenarioHud/TalkWindow/dat_talkwin_show_on");
                var autoVisual = autoButton.GetComponent<LovePlusAutoModeButtonVisual>();
                autoVisual.Initialize(autoImage);
                var scroller = Required<LovePlusDialogueTextScroller>(
                    "Original Dialogue Window/Dialogue Line Viewport");
                var templateScroller = template.transform.Find(
                    "Original Dialogue Window/Dialogue Line Viewport")
                    ?.GetComponent<LovePlusDialogueTextScroller>();
                if (templateScroller == null)
                    throw new InvalidOperationException("Game dialogue template has no text scroller.");
                scroller.Initialize(line, templateScroller.TopPadding);
                var collapse = root.GetComponent<LovePlusDialogueWindowCollapseController>();
                if (collapse == null)
                    throw new InvalidOperationException("Game dialogue template has no collapse controller.");
                collapse.Initialize(window.gameObject, collapsed.gameObject,
                    speakerLayer.gameObject, collapseButton, restoreButton);
                collapse.SetCollapsed(false);
                if (font != null)
                {
                    LovePlusFonts.Bind(speaker, font, LovePlusFontRole.Story);
                    LovePlusFonts.Bind(line, font, LovePlusFontRole.Story);
                }
                presenter = root.AddComponent<LovePlusDialoguePresenter>();
                // A dream presenter must never call the main story's OnDialogueFinished.
                presenter.Initialize(null, root, speaker, line, options, advance, voice,
                    font != null ? font : line.font, resolver, autoButton, autoImage,
                    autoPlayIcon, autoVisual, next, fallback, collapse, scroller);
                presenter.PrepareForScenarioLoad();
                Fit(parent.rect.width);
            }
            catch
            {
                UnityEngine.Object.Destroy(root);
                throw;
            }
        }

        public void Fit(float width, float bottomInset = 0f, float center = 0f)
        {
            ThrowIfDisposed();
            Root.localScale = Vector3.one * (subtitles ? 1f : Mathf.Max(.01f, width / ReferenceWidth));
            Root.anchoredPosition = new Vector2(center, bottomInset);
            if (subtitles)
            {
                Root.sizeDelta = new Vector2(width, Mathf.Max(1, ((RectTransform)Root.parent).rect.height - bottomInset));
                var line = LineText.rectTransform;
                var inset = Mathf.Max(18f, (width - 540f) * .5f);
                line.offsetMin = new Vector2(inset, line.offsetMin.y);
                line.offsetMax = new Vector2(-inset, line.offsetMax.y);
            }
            if (choiceScroll != null && choiceScroll.gameObject.activeSelf) FitChoices();
        }

        public void ShowLine(SceneDialogueLine line, Action onAdvance)
        {
            ThrowIfDisposed();
            if (choiceScroll != null) choiceScroll.gameObject.SetActive(false);
            root.SetActive(true);
            if (subtitles)
            {
                var text = line.Text;
                if (!string.IsNullOrWhiteSpace(line.Speaker) && !AlreadyStartsWithSpeaker(line.Speaker, text))
                    text = line.Speaker.Trim() + "\u00a0\u00a0" + text?.TrimStart();
                line = new SceneDialogueLine { Text = text };
            }
            presenter.ShowScenarioLine(line, onAdvance);
        }

        private bool AlreadyStartsWithSpeaker(string rawSpeaker, string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawSpeaker) || string.IsNullOrWhiteSpace(rawText)) return false;
            var resolvedSpeaker = (textResolver != null ? textResolver.Resolve(rawSpeaker, true).Text : rawSpeaker)?.Trim();
            var resolvedBody = (textResolver != null ? textResolver.Resolve(rawText, false).Text : rawText)?.TrimStart();
            if (string.IsNullOrEmpty(resolvedSpeaker) || string.IsNullOrEmpty(resolvedBody)) return false;
            if (!resolvedBody.StartsWith(resolvedSpeaker, StringComparison.Ordinal)) return false;
            if (resolvedBody.Length == resolvedSpeaker.Length) return true;
            var next = resolvedBody[resolvedSpeaker.Length];
            return char.IsWhiteSpace(next) || next is '『' or '「' or '（' or '(' or '：' or ':' or '、' or '，' or '。' or '\u3000' or '\u00a0';
        }

        public void ShowChoices(IReadOnlyList<string> labels, Action<int> onSelected)
        {
            PrepareChoices();
            presenter.ShowTextChoices(labels, index => { Hide(); onSelected?.Invoke(index); });
            FitChoices(resetScroll: true);
        }

        public void ShowChoices(IReadOnlyList<SceneChoiceCandidate> candidates, Action<int> onSelected)
        {
            PrepareChoices();
            presenter.ShowScenarioChoices(candidates, (index, _) => { Hide(); onSelected?.Invoke(index); });
            FitChoices(resetScroll: true);
        }

        private void PrepareChoices()
        {
            ThrowIfDisposed();
            presenter.HideScenarioContent();
            if (choiceScroll == null)
            {
                var options = Required<RectTransform>("Dialogue Options");
                var viewport = NewRect("Dream Choice Viewport", Root);
                if (subtitles)
                {
                    // RectMask2D uses the portrait Canvas axes and inverts its bounds at 90 degrees.
                    // Keep raycastTarget = true so dragging in gaps between choice buttons also scrolls.
                    var maskImage = viewport.gameObject.AddComponent<Image>();
                    maskImage.color = Color.white;
                    maskImage.raycastTarget = true;
                    viewport.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                }
                else
                {
                    var touchImage = viewport.gameObject.AddComponent<Image>();
                    touchImage.color = new Color(1f, 1f, 1f, 0.001f);
                    touchImage.raycastTarget = true;
                    viewport.gameObject.AddComponent<RectMask2D>();
                }
                choiceScroll = viewport.gameObject.AddComponent<ScrollRect>();
                choiceScroll.viewport = viewport;
                choiceScroll.viewport.anchorMin = choiceScroll.viewport.anchorMax = new Vector2(.5f, 0);
                choiceScroll.viewport.pivot = new Vector2(.5f, 0);
                options.SetParent(viewport.transform, false);
                choiceScroll.content = options;
                choiceScroll.horizontal = false;
                choiceScroll.movementType = ScrollRect.MovementType.Clamped;
                choiceScroll.scrollSensitivity = 24f;
            }
            choiceScroll.gameObject.SetActive(true);
            choiceScroll.StopMovement();
        }

        private void FitChoices(bool resetScroll = false)
        {
            var availableHeight = ((RectTransform)Root.parent).rect.height / Root.localScale.x;
            var content = choiceScroll.content;
            // Choice buttons are top-pivoted but placed with center-offset Y in presenter;
            // normalize their top/bottom bounds inside content so the bottom option is never clipped.
            const float topPadding = 6f;
            const float bottomPadding = 10f;
            var topMost = float.NegativeInfinity;
            var bottomMost = float.PositiveInfinity;
            for (var i = 0; i < content.childCount; i++)
            {
                var child = content.GetChild(i) as RectTransform;
                if (child == null || !child.gameObject.activeSelf) continue;
                var yTop = child.anchoredPosition.y + child.sizeDelta.y * (1f - child.pivot.y);
                var yBottom = child.anchoredPosition.y - child.sizeDelta.y * child.pivot.y;
                if (yTop > topMost) topMost = yTop;
                if (yBottom < bottomMost) bottomMost = yBottom;
            }
            if (!float.IsNegativeInfinity(topMost) && !float.IsPositiveInfinity(bottomMost))
            {
                var shiftY = -topPadding - topMost;
                if (Mathf.Abs(shiftY) > 0.01f)
                {
                    for (var i = 0; i < content.childCount; i++)
                    {
                        var child = content.GetChild(i) as RectTransform;
                        if (child == null || !child.gameObject.activeSelf) continue;
                        child.anchoredPosition += new Vector2(0f, shiftY);
                    }
                }
                var span = Mathf.Max(0f, topMost - bottomMost);
                content.sizeDelta = new Vector2(content.sizeDelta.x, span + topPadding + bottomPadding);
            }
            var contentHeight = content.sizeDelta.y;
            var maxViewportHeight = Mathf.Max(64f, availableHeight * .78f);
            var height = Mathf.Min(contentHeight, maxViewportHeight);
            choiceScroll.viewport.sizeDelta = new Vector2(ReferenceWidth + 12f, height);
            choiceScroll.viewport.anchoredPosition = new Vector2(0, 8f);
            content.anchorMin = content.anchorMax = new Vector2(.5f, 1);
            content.pivot = new Vector2(.5f, 1);
            if (resetScroll) content.anchoredPosition = Vector2.zero;
            choiceScroll.vertical = contentHeight > height + 0.5f;
        }

        public void SetPaused(bool paused)
        {
            if (!disposed) presenter.SetScenarioPaused(paused);
        }

        public void Hide()
        {
            if (!disposed)
            {
                presenter.HideScenarioContent();
                if (choiceScroll != null) choiceScroll.gameObject.SetActive(false);
            }
        }

        public void Clear()
        {
            if (!disposed) presenter.HideScenarioContent(true);
        }

        public void Dispose()
        {
            if (disposed) return;
            presenter.HideScenarioContent(true);
            disposed = true;
            UnityEngine.Object.Destroy(root);
        }

        private T Required<T>(string path) where T : Component
        {
            var child = root.transform.Find(path);
            var component = child != null ? child.GetComponent<T>() : null;
            if (component == null)
                throw new InvalidOperationException("Game dialogue template is missing " + path + " (" + typeof(T).Name + ").");
            return component;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusDreamDialogueUi));
        }
    }
}
