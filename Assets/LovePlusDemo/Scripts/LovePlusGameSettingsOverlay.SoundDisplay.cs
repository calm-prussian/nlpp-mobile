using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusGameSettingsOverlay
    {
        private static readonly Vector2 SoundPanelSize = new Vector2(226, 542);
        private static readonly Color32 SettingLabelInk = new Color32(50, 52, 52, 255);
        private RectTransform soundPanel;
        private RectTransform soundPanelArea;
        private RectTransform soundPanelContent;
        private ScrollRect soundPanelScroll;
        private LovePlusTexturedButton everyTimeButton, onceButton;
        private LovePlusTexturedButton cgHd, cgOriginal, backgroundHd, backgroundOriginal;
        private LovePlusTexturedButton backgroundBlurOn, backgroundBlurOff;
        private LovePlusTexturedButton skinshipEasyButton, skinshipNativeButton;
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
        private Text frameRateValue;
        private LovePlusTexturedButton scaleDown, scaleUp, aaToggle;
        private UnityEngine.UI.Text scaleValue;
#endif
        private Text storyFontName;
        private Text interfaceFontName;
        private GameObject directAboutButton;
        public Func<int> ActiveWorldSamplesProvider { get; set; }

        private void BuildSoundDisplay()
        {
            var page = soundPage = CreateRectObject("Sound Display Page", overlayRoot.transform);
            Stretch((RectTransform)page.transform);
            LovePlusTitleBar.Create(page.transform, font, "Sound Display Title Bar", "声音显示");
            var safeArea = CreateRectObject("Sound Display Safe Area", page.transform);
            Stretch((RectTransform)safeArea.transform);
            safeArea.AddComponent<LovePlusSafeArea>();
            var root = safeArea.transform;
            soundPanelArea = (RectTransform)CreateRectObject("Sound Panel Area", root).transform;
            Stretch(soundPanelArea);
            soundPanelArea.offsetMin = new Vector2(0, 43);
            soundPanelArea.offsetMax = new Vector2(0, -40);
            soundPanelArea.gameObject.AddComponent<Image>().color = Color.clear;
            soundPanelArea.gameObject.AddComponent<RectMask2D>();
            soundPanelContent = (RectTransform)CreateRectObject("Sound Panel Content", soundPanelArea).transform;
            soundPanelContent.anchorMin = new Vector2(0.5f, 1f);
            soundPanelContent.anchorMax = new Vector2(0.5f, 1f);
            soundPanelContent.pivot = new Vector2(0.5f, 1f);
            soundPanelContent.sizeDelta = new Vector2(SoundPanelSize.x, SoundPanelSize.y + 12f);
            soundPanelContent.anchoredPosition = Vector2.zero;
            soundPanelScroll = soundPanelArea.gameObject.AddComponent<ScrollRect>();
            soundPanelScroll.viewport = soundPanelArea;
            soundPanelScroll.content = soundPanelContent;
            soundPanelScroll.horizontal = false;
            soundPanelScroll.vertical = true;
            soundPanelScroll.movementType = ScrollRect.MovementType.Clamped;
            soundPanelScroll.scrollSensitivity = 20f;
            var frame = LovePlusWindowFrame.Create(soundPanelContent, "Settings Panel", LovePlusWindowStyle.TelephonePlus,
                new Vector2(0f, -(6f + SoundPanelSize.y * 0.5f)), SoundPanelSize);
            soundPanel = frame.rectTransform;
            soundPanel.anchorMin = new Vector2(0.5f, 1f);
            soundPanel.anchorMax = new Vector2(0.5f, 1f);
            soundPanel.pivot = new Vector2(0.5f, 0.5f);
            var panel = frame.transform;

            SectionLabel("Help View Label", "帮助视图", 250);
            everyTimeButton = HelpChoice("Every Time Button", "每次", -51, true);
            onceButton = HelpChoice("Once Button", "仅一次", 51, false);
            Divider("Help Divider", 205);

            SectionLabel("Text Speed Label", "文字显示速度", 184);
            textSpeedSlider = CreateSoundDisplaySlider(panel, "Text Speed Slider", 184, 4);
            textSpeedSlider.onValueChanged.AddListener(value =>
            {
                var speed = Mathf.RoundToInt(value);
                if (refreshing || speed == settings.TextSpeed) return;
                settings.TextSpeed = speed;
                RestartTextSpeedPreview();
                CommitChange();
            });
            BindSettingsSliderSound(textSpeedSlider);
            var previewBar = RoundedSurface(panel, "Text Speed Preview", new Vector2(0, 158),
                new Vector2(198, 23), 4, new Color32(88, 93, 95, 255));
            textSpeedPreview = AddText("Preview Text", previewBar.transform, string.Empty, 11, Color.white,
                Vector2.zero, new Vector2(182, 19), TextAnchor.MiddleLeft);
            textSpeedPreview.fontStyle = FontStyle.Normal;
            textSpeedPreview.GetComponent<Shadow>().enabled = false;
            textSpeedPreview.raycastTarget = false;

            storyFontName = FontRow("Story", "剧情字体", LovePlusFontRole.Story, 130);
            interfaceFontName = FontRow("Interface", "UI 字体", LovePlusFontRole.Interface, 107);
            Divider("Display Sound Divider", 90);

            bgmSlider = Volume("BGM", "BGM", 71, 0);
            soundEffectSlider = Volume("Sound Effect", "音量", 47, 1);
            voiceSlider = Volume("Voice", "语音", 23, 2);
            Divider("Sound Quality Divider", 4);

            SectionLabel("Picture Quality Heading", "高清素材", -15);
            SectionLabel("CG Quality Label", "CG图", -38, 10);
            cgHd = Choice("CG Redrawn", "重绘版", -51, -58, () => SetPictureQuality(false, true));
            cgOriginal = Choice("CG Original", "原版", 51, -58, () => SetPictureQuality(false, false));
            SectionLabel("Background Quality Label", "背景图", -82, 10);
            backgroundHd = Choice("Background Redrawn", "重绘版", -51, -102, () => SetPictureQuality(true, true));
            backgroundOriginal = Choice("Background Original", "原版", 51, -102, () => SetPictureQuality(true, false));
            SectionLabel("Background Blur Label", "背景虚化", -126, 10);
            backgroundBlurOn = Choice("Background Blur On", "开", -51, -146, () => SetBackgroundBlur(true));
            backgroundBlurOff = Choice("Background Blur Off", "关", 51, -146, () => SetBackgroundBlur(false));
            Divider("Voice Mic Divider", -167);
            SettingsLabel(panel, "Voice Mic Label", "语音与吹气", 11, new Vector2(-62, -187),
                new Vector2(74, 20), TextAnchor.MiddleLeft);
            LovePlusTexturedButton.Create(panel, font, "Voice Mic Settings", "设置",
                new Vector2(81, -187), new Vector2(38, 20), ShowVoiceMicSettings, fontSize: 10);
            Divider("Skinship Tuning Divider", -205);
            SectionLabel("Skinship Tuning Label", "触摸判定模式", -222, 10);
            skinshipEasyButton = Choice("Skinship Tuning Mobile", "手机宽松", -51, -244, () => SetNativeSkinshipTuning(false));
            skinshipNativeButton = Choice("Skinship Tuning Native", "原版数值", 51, -244, () => SetNativeSkinshipTuning(true));

            var back = LovePlusTexturedButton.CreateArced(root, font, "Settings Back Button", "返回",
                Vector2.zero, arcOnRight: true, onClick: BackFromCategory, height: 29);
            LovePlusButtonPressSound.Bind(back, () =>
            {
                if (navigationHost == LovePlusGameSettingsHost.Myroom) Play(cursorSound);
            });
            var backRect = (RectTransform)back.transform;
            backRect.anchorMin = backRect.anchorMax = backRect.pivot = Vector2.zero;
            backRect.anchoredPosition = Vector2.zero;
            skipModeButton = CreateOriginalTextButton("Myroom Skip Mode", root, "Skip 模式",
                Vector2.zero, new Vector2(76, 22), () =>
                {
                    var callback = enterSkip;
                    if (callback == null || !IsVisible) return;
                    Close();
                    callback();
                }, false).gameObject;
            PlaceSoundFooter(skipModeButton.transform, 71, 40);
            skipModeButton.SetActive(false);
            tutorialModeButton = CreateOriginalTextButton("Myroom Tutorial Button", root, "教程说明",
                Vector2.zero, new Vector2(76, 22), OpenTutorialBrowser, false).gameObject;
            PlaceSoundFooter(tutorialModeButton.transform, 71, 14);
            tutorialModeButton.SetActive(false);
            var aboutArc = LovePlusTexturedButton.CreateArced(root, font, "Settings About Button", "关于",
                Vector2.zero, arcOnRight: false, onClick: OpenAboutSubpage, height: 29);
            LovePlusButtonPressSound.Bind(aboutArc, () =>
            {
                if (navigationHost == LovePlusGameSettingsHost.Myroom) Play(cursorSound);
            });
            var aboutArcRect = (RectTransform)aboutArc.transform;
            aboutArcRect.anchorMin = aboutArcRect.anchorMax = aboutArcRect.pivot = new Vector2(1f, 0f);
            aboutArcRect.anchoredPosition = Vector2.zero;
            directAboutButton = aboutArc.gameObject;
            directAboutButton.SetActive(false);

            void SectionLabel(string name, string value, float y, int size = 11)
            {
                SettingsLabel(panel, name, value, size, new Vector2(-48, y),
                    new Vector2(102, 20), TextAnchor.MiddleLeft);
            }

            Text FontRow(string name, string label, LovePlusFontRole role, float y)
            {
                SettingsLabel(panel, name + " Font Label", label, 11, new Vector2(-70, y),
                    new Vector2(58, 20), TextAnchor.MiddleLeft);
                var value = SettingsLabel(panel, name + " Font Name", string.Empty, 11,
                    new Vector2(12, y), new Vector2(98, 20), TextAnchor.MiddleLeft);
                LovePlusFonts.Bind(value, font, role);
                value.resizeTextForBestFit = true;
                value.resizeTextMinSize = 8;
                value.resizeTextMaxSize = 11;
                LovePlusTexturedButton.Create(panel, font, name + " Font Settings", "设置",
                    new Vector2(81, y), new Vector2(38, 20), () => ShowFontSettings(role), fontSize: 10);
                return value;
            }

            LovePlusTexturedButton Choice(string name, string value, float x, float y, Action choose) =>
                LovePlusTexturedButton.Create(panel, font, name, value, new Vector2(x, y),
                    new Vector2(90, 24), choose, fontSize: 11);

            LovePlusTexturedButton HelpChoice(string name, string value, float x, bool everyTime)
            {
                var button = Choice(name, value, x, 226, () => SetHelpFrequency(everyTime));
                // Lyt_Opt_Scene changes the selected help option on touch-down (6c8ab0).
                LovePlusButtonPressSound.Bind(button, () => SetHelpFrequency(everyTime));
                return button;
            }

            void Divider(string name, float y) => AddSolidImage(name, panel,
                new Color32(204, 210, 211, 255), new Vector2(0, y), new Vector2(198, 1));

            Slider Volume(string name, string label, float y, int channel)
            {
                SectionLabel(name + " Label", label, y);
                var slider = CreateSoundDisplaySlider(panel, name + " Slider", y, 1);
                slider.onValueChanged.AddListener(value => SetVolume(channel, value));
                BindSettingsSliderSound(slider);
                return slider;
            }
        }

        private void BindSettingsSliderSound(Slider slider)
        {
            // Lyt_Opt_Sound and Lyt_Opt_Scene both call 6c45c8 on press
            // and 6c445c when the held slider changes.
            slider.gameObject.AddComponent<SettingsSliderSound>().Initialize(slider, () => Play(cursorSound));
        }

        private sealed class SettingsSliderSound : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
        {
            private Slider slider;
            private Action play;
            private int? pointerId;
            private float lastValue;

            public void Initialize(Slider target, Action playCursor)
            {
                slider = target;
                play = playCursor;
            }

            public void OnPointerDown(PointerEventData pointer)
            {
                if (pointer.button != PointerEventData.InputButton.Left || pointerId.HasValue || !slider.IsInteractable()) return;
                pointerId = pointer.pointerId;
                lastValue = slider.value;
                play();
            }

            public void OnDrag(PointerEventData pointer)
            {
                if (pointerId != pointer.pointerId || !slider.IsInteractable() || slider.value == lastValue) return;
                lastValue = slider.value;
                play();
            }

            public void OnPointerUp(PointerEventData pointer)
            {
                if (pointer.button == PointerEventData.InputButton.Left && pointerId == pointer.pointerId) pointerId = null;
            }

            private void OnDisable() => pointerId = null;
            private void OnApplicationFocus(bool focused)
            {
                if (!focused) pointerId = null;
            }
        }

        private Slider CreateSoundDisplaySlider(Transform panel, string name, float y, float maximum)
        {
            var root = (RectTransform)CreateRectObject(name, panel).transform;
            SetRect(root, new Vector2(43, y), new Vector2(122, 24));
            // The full row captures pointer presses. The knob and track share
            // the same endpoints in the inset handle area.
            root.gameObject.AddComponent<Image>().color = Color.clear;
            var track = RoundedSurface(root, "Slider Track", Vector2.zero, new Vector2(104, 5.5f), 2.75f,
                new Color32(53, 58, 59, 255));
            track.ConfigureBorder(2.75f, .7f, new Color32(169, 179, 181, 255), .5f);
            var handleArea = (RectTransform)CreateRectObject("Handle Slide Area", root).transform;
            handleArea.anchorMin = new Vector2(0, .5f);
            handleArea.anchorMax = new Vector2(1, .5f);
            handleArea.offsetMin = new Vector2(9, -8);
            handleArea.offsetMax = new Vector2(-9, 8);
            // Slider stretches its handle vertically to the handle area.
            var knob = RoundedSurface(handleArea, "Slider Knob", Vector2.zero, new Vector2(11, 0), 4,
                new Color32(245, 255, 255, 255));
            knob.ConfigureBorder(4, 2.2f, new Color32(47, 201, 208, 255), .8f);
            var slider = root.gameObject.AddComponent<Slider>();
            slider.targetGraphic = knob;
            slider.handleRect = knob.rectTransform;
            slider.maxValue = maximum;
            return slider;
        }

        private static LovePlusRoundedRectGraphic RoundedSurface(Transform parent, string name,
            Vector2 position, Vector2 size, float radius, Color color)
        {
            var surface = CreateRectObject(name, parent).AddComponent<LovePlusRoundedRectGraphic>();
            SetRect(surface.rectTransform, position, size);
            surface.Configure(radius);
            surface.color = color;
            surface.raycastTarget = false;
            return surface;
        }

        private Text SettingsLabel(Transform parent, string name, string value, int size,
            Vector2 position, Vector2 bounds, TextAnchor alignment)
        {
            var label = AddText(name, parent, value, size, SettingLabelInk, position, bounds, alignment);
            label.fontStyle = FontStyle.Normal;
            label.raycastTarget = false;
            label.GetComponent<Shadow>().enabled = false;
            return label;
        }

        private void FitSoundDisplayPanel()
        {
            if (soundPanel == null || soundPanelArea == null || !soundPanel.gameObject.activeInHierarchy)
                return;
            var bounds = soundPanelArea.rect;
            if (bounds.width <= 1f || bounds.height <= 1f)
                return;
            var size = soundPanel.sizeDelta;
            // Scale strictly by available width so tall Sound Display contents never shrink horizontally
            // into a narrow strip; vertical overflow scrolls smoothly inside soundPanelArea.
            var widthScale = Mathf.Clamp(bounds.width / size.x, .05f, 1f);
            if (!Mathf.Approximately(soundPanel.localScale.x, widthScale))
                soundPanel.localScale = Vector3.one * widthScale;

            var scaledHeight = size.y * widthScale;
            var needsScroll = scaledHeight + 8f > bounds.height;
            if (soundPanelContent != null)
            {
                var contentHeight = needsScroll ? scaledHeight + 12f : bounds.height;
                var targetContentSize = new Vector2(bounds.width, contentHeight);
                if ((soundPanelContent.sizeDelta - targetContentSize).sqrMagnitude > 0.01f)
                    soundPanelContent.sizeDelta = targetContentSize;
                var targetPanelY = needsScroll ? -(6f + scaledHeight * 0.5f) : -bounds.height * 0.5f;
                var targetPanelPos = new Vector2(0f, targetPanelY);
                if ((soundPanel.anchoredPosition - targetPanelPos).sqrMagnitude > 0.01f)
                    soundPanel.anchoredPosition = targetPanelPos;
            }
            if (soundPanelScroll != null)
            {
                soundPanelScroll.vertical = needsScroll;
                if (!needsScroll && !Mathf.Approximately(soundPanelScroll.verticalNormalizedPosition, 1f))
                    soundPanelScroll.verticalNormalizedPosition = 1f;
            }
        }

        private void ResetSoundDisplayScrollToTop()
        {
            if (soundPanelScroll == null) return;
            soundPanelScroll.StopMovement();
            soundPanelScroll.verticalNormalizedPosition = 1f;
        }

        private static void FitSettingsPanel(RectTransform panel, RectTransform area)
        {
            if (panel == null || !panel.gameObject.activeInHierarchy) return;
            var bounds = area.rect;
            var size = panel.sizeDelta;
            var scale = Mathf.Clamp(Mathf.Min(bounds.height / size.y, bounds.width / size.x), .05f, 1);
            if (!Mathf.Approximately(panel.localScale.x, scale))
                panel.localScale = Vector3.one * scale;
        }

        private static void PlaceSoundFooter(Transform item, float x, float y)
        {
            var rect = (RectTransform)item;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
            rect.anchoredPosition = new Vector2(x, y);
        }

        private void RefreshHelpButtons()
        {
            everyTimeButton.Selected = settings.ShowHelpEveryTime;
            onceButton.Selected = !settings.ShowHelpEveryTime;
        }

        private void RefreshPictureQualityButtons()
        {
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
            if (graphicsPresetButton != null)
            {
                var preset = settings.DetectGraphicsPreset();
                graphicsPresetButton.Label.text = FormatGraphicsPresetLabel(preset);
                graphicsPresetButton.Selected = preset != LovePlusGraphicsPreset.Custom &&
                    preset != LovePlusGraphicsPreset.OriginalExact;
            }
            hairQualityButton.Label.text = HairModes[settings.HairQuality] + "  ›";
            frameRateValue.text = settings.TargetFps + " FPS";
            scaleValue.text = settings.ResolutionPercent + "%";
            scaleDown.interactable = settings.ResolutionPercent > 50;
            scaleUp.interactable = settings.ResolutionPercent < 100;
            aaToggle.Selected = settings.WorldSamples > 1;
            if (settings.WorldSamples <= 1)
            {
                aaToggle.Label.text = "关闭";
            }
            else
            {
                var activeSamples = ActiveWorldSamplesProvider?.Invoke() ?? settings.WorldSamples;
                aaToggle.Label.text = activeSamples > 0 && activeSamples < settings.WorldSamples
                    ? $"MSAA {settings.WorldSamples}×→{activeSamples}×"
                    : $"MSAA {settings.WorldSamples}×";
            }
            if (characterOutlineToggle != null)
            {
                characterOutlineToggle.Selected = settings.EnableCharacterOutline;
                characterOutlineToggle.Label.text = settings.EnableCharacterOutline ? "原版开启" : "关闭";
            }
            RefreshGraphicsBackendButtonLabel();
            RefreshDeveloperToolsVisibility();
#endif
            cgHd.Selected = settings.UseHighDefinitionCg;
            cgOriginal.Selected = !settings.UseHighDefinitionCg;
            backgroundHd.Selected = settings.UseHighDefinitionBackgrounds;
            backgroundOriginal.Selected = !settings.UseHighDefinitionBackgrounds;
            backgroundBlurOn.Selected = settings.BlurSceneBackgrounds;
            backgroundBlurOff.Selected = !settings.BlurSceneBackgrounds;
            if (skinshipEasyButton != null) skinshipEasyButton.Selected = !settings.UseNativeSkinshipTuning;
            if (skinshipNativeButton != null) skinshipNativeButton.Selected = settings.UseNativeSkinshipTuning;
        }

        private void SetNativeSkinshipTuning(bool useNative)
        {
            if (settings.UseNativeSkinshipTuning == useNative) return;
            settings.UseNativeSkinshipTuning = useNative;
            Play(cursorSound);
            RefreshPictureQualityButtons();
            CommitChange();
        }

        private void SetBackgroundBlur(bool enabled)
        {
            if (settings.BlurSceneBackgrounds == enabled) return;
            settings.BlurSceneBackgrounds = enabled;
            Play(cursorSound);
            RefreshPictureQualityButtons();
            CommitChange();
        }
    }
}
