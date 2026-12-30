using System;
using System.IO;
using System.Threading.Tasks;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace LovePlus.Demo
{
    public sealed partial class LovePlusGameSettingsOverlay
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void lp_model_choose(string receiver, string cache);
#endif

        public Func<LovePlusMicrophoneService> MicrophoneServiceProvider { get; set; }

        private GameObject voiceMicSettingsRoot;
        private RectTransform voiceMicPanelArea;
        private RectTransform voiceMicPanel;
        private LovePlusTexturedButton micBlowOnButton, micBlowOffButton;
        private LovePlusTexturedButton voiceRecOnButton, voiceRecOffButton;
        private Slider micSensitivitySlider;
        private Text micSensitivityValueText;
        private RectTransform micMeterFillRect;
        private Text micMeterValueText;
        private Text voiceModelStatusText;
        private LovePlusTexturedButton importVoiceModelButton;
        private LovePlusMicrophoneService.Lease settingsMeterLease;
        private VoiceModelPickerReceiver modelPickerReceiver;
        private bool importingVoiceModel;
        private bool voiceMicStandalone;

        private sealed class VoiceModelPickerReceiver : MonoBehaviour
        {
            public Action<string> Selected;
            public Action<string> Error;

            public void OnPackSelected(string path) => Selected?.Invoke(path ?? string.Empty);
            public void OnPackCopyProgress(string _) { }
            public void OnPackError(string error) => Error?.Invoke(error ?? "读取语音模型文件失败。");
        }

        private void BuildVoiceMicSettings()
        {
            voiceMicSettingsRoot = CreateRectObject("Voice Mic Settings Page", overlayRoot.transform);
            Stretch((RectTransform)voiceMicSettingsRoot.transform);
            voiceMicSettingsRoot.AddComponent<Image>().color = Color.clear;
            LovePlusTitleBar.Create(voiceMicSettingsRoot.transform, font, "Voice Mic Title Bar", "语音与吹气");

            var safe = (RectTransform)CreateRectObject("Voice Mic Safe Area", voiceMicSettingsRoot.transform).transform;
            Stretch(safe);
            safe.gameObject.AddComponent<LovePlusSafeArea>();
            voiceMicPanelArea = (RectTransform)CreateRectObject("Voice Mic Panel Area", safe).transform;
            Stretch(voiceMicPanelArea);
            voiceMicPanelArea.offsetMin = new Vector2(0, 43);
            voiceMicPanelArea.offsetMax = new Vector2(0, -40);

            var frame = LovePlusWindowFrame.Create(voiceMicPanelArea, "Voice Mic Background",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226, 344));
            voiceMicPanel = frame.rectTransform;

            SettingsLabel(voiceMicPanel, "Mic Blow Heading", "麦克风吹气互动", 11,
                new Vector2(-48, 148), new Vector2(102, 20), TextAnchor.MiddleLeft);
            micBlowOnButton = LovePlusTexturedButton.Create(voiceMicPanel, font, "Mic Blow On", "开",
                new Vector2(-51, 125), new Vector2(90, 24), () => SetMicrophoneBlowEnabled(true), fontSize: 11);
            micBlowOffButton = LovePlusTexturedButton.Create(voiceMicPanel, font, "Mic Blow Off", "关",
                new Vector2(51, 125), new Vector2(90, 24), () => SetMicrophoneBlowEnabled(false), fontSize: 11);

            AddSolidImage("Voice Mic Divider 1", voiceMicPanel, new Color32(204, 210, 211, 255),
                new Vector2(0, 104), new Vector2(198, 1));

            SettingsLabel(voiceMicPanel, "Voice Rec Heading", "离线语音识别（中/日）", 11,
                new Vector2(-34, 84), new Vector2(130, 20), TextAnchor.MiddleLeft);
            voiceRecOnButton = LovePlusTexturedButton.Create(voiceMicPanel, font, "Voice Rec On", "开",
                new Vector2(-51, 61), new Vector2(90, 24), () => SetVoiceRecognitionEnabled(true), fontSize: 11);
            voiceRecOffButton = LovePlusTexturedButton.Create(voiceMicPanel, font, "Voice Rec Off", "关",
                new Vector2(51, 61), new Vector2(90, 24), () => SetVoiceRecognitionEnabled(false), fontSize: 11);

            AddSolidImage("Voice Mic Divider 2", voiceMicPanel, new Color32(204, 210, 211, 255),
                new Vector2(0, 40), new Vector2(198, 1));

            SettingsLabel(voiceMicPanel, "Mic Sensitivity Label", "麦克风灵敏度", 11,
                new Vector2(-55, 20), new Vector2(88, 20), TextAnchor.MiddleLeft);
            micSensitivityValueText = SettingsLabel(voiceMicPanel, "Mic Sensitivity Value", "3 (高)", 10,
                new Vector2(62, 20), new Vector2(74, 20), TextAnchor.MiddleRight);
            micSensitivitySlider = CreateSoundDisplaySlider(voiceMicPanel, "Mic Sensitivity Slider", -4, 4);
            micSensitivitySlider.minValue = LovePlusGameSettingsState.MinimumMicrophoneSensitivity;
            micSensitivitySlider.maxValue = LovePlusGameSettingsState.MaximumMicrophoneSensitivity;
            micSensitivitySlider.wholeNumbers = true;
            micSensitivitySlider.onValueChanged.AddListener(value =>
            {
                var level = Mathf.Clamp(Mathf.RoundToInt(value),
                    LovePlusGameSettingsState.MinimumMicrophoneSensitivity,
                    LovePlusGameSettingsState.MaximumMicrophoneSensitivity);
                if (refreshing || level == settings.MicrophoneSensitivity) return;
                settings.MicrophoneSensitivity = level;
                RefreshVoiceMicControls();
                CommitChange();
            });
            BindSettingsSliderSound(micSensitivitySlider);

            SettingsLabel(voiceMicPanel, "Mic Meter Heading", "实时吹气测试（达标 ≥ 20）", 10,
                new Vector2(-34, -32), new Vector2(130, 18), TextAnchor.MiddleLeft);
            micMeterValueText = SettingsLabel(voiceMicPanel, "Mic Meter Value", "0", 10,
                new Vector2(66, -32), new Vector2(66, 18), TextAnchor.MiddleRight);

            var meterBg = RoundedSurface(voiceMicPanel, "Mic Meter Track", new Vector2(0, -52),
                new Vector2(196, 14), 4, new Color32(62, 67, 69, 255));
            var fillObj = CreateRectObject("Mic Meter Fill", meterBg.transform);
            micMeterFillRect = (RectTransform)fillObj.transform;
            micMeterFillRect.anchorMin = new Vector2(0f, 0f);
            micMeterFillRect.anchorMax = new Vector2(0f, 1f);
            micMeterFillRect.pivot = new Vector2(0f, 0.5f);
            micMeterFillRect.anchoredPosition = new Vector2(2f, 0f);
            micMeterFillRect.sizeDelta = new Vector2(0f, -4f);
            var fillImg = fillObj.AddComponent<Image>();
            fillImg.color = new Color32(74, 206, 170, 255);
            fillImg.raycastTarget = false;

            // Threshold tick mark at 20 / 60 (~33.3% along the bar)
            var thresholdTick = AddSolidImage("Mic Blow Threshold Marker", meterBg.transform,
                new Color32(255, 218, 102, 235), new Vector2(-98f + (20f / 60f) * 192f, 0f), new Vector2(2f, 14f));
            thresholdTick.raycastTarget = false;

            AddSolidImage("Voice Mic Divider 3", voiceMicPanel, new Color32(204, 210, 211, 255),
                new Vector2(0, -72), new Vector2(198, 1));

            SettingsLabel(voiceMicPanel, "Voice Model Heading", "本地离线语音模型 (Whisper .bin)", 10,
                new Vector2(0, -90), new Vector2(196, 18), TextAnchor.MiddleLeft);
            voiceModelStatusText = SettingsLabel(voiceMicPanel, "Voice Model Status", string.Empty, 9,
                new Vector2(0, -117), new Vector2(196, 34), TextAnchor.UpperLeft);
            voiceModelStatusText.lineSpacing = 1.15f;

            importVoiceModelButton = LovePlusTexturedButton.Create(voiceMicPanel, font,
                "Import Voice Model Button", "导入语音模型 (.bin)",
                new Vector2(0, -147), new Vector2(168, 26), PickVoiceModelFile, fontSize: 11);

            var back = LovePlusTexturedButton.CreateArced(safe, font, "Voice Mic Back", "返回",
                Vector2.zero, arcOnRight: true, onClick: BackFromVoiceMicSettings, height: 29);
            AnchorFontAction((RectTransform)back.transform, Vector2.zero);

            voiceMicSettingsRoot.SetActive(false);
        }

        public void ShowVoiceMicSettings()
        {
            if (!IsVisible) return;
            voiceMicStandalone = false;
            RefreshVoiceMicControls();
            ShowSubpage(voiceMicSettingsRoot);
            StartSettingsMeterLease();
        }

        public void ShowVoiceMicStandalone(LovePlusGameSettingsHost host, Action onClosed)
        {
            Show(host, onClosed);
            voiceMicStandalone = true;
            RefreshVoiceMicControls();
            ShowSubpage(voiceMicSettingsRoot);
            StartSettingsMeterLease();
        }

        private void BackFromVoiceMicSettings()
        {
            StopSettingsMeterLease();
            if (voiceMicStandalone)
            {
                voiceMicStandalone = false;
                Play(cancelSound);
                Close();
                return;
            }
            CloseSubpage();
            Play(cancelSound);
        }

        private void StartSettingsMeterLease()
        {
            StopSettingsMeterLease();
            var mic = MicrophoneServiceProvider?.Invoke();
            if (mic != null)
            {
                mic.Asr.InvalidateModelDiscovery();
                mic.Asr.RequestAsyncLoad();
                settingsMeterLease = mic.AcquireLease("settings-meter", needBlow: true, needSpeech: false);
            }
            RefreshVoiceMicControls();
        }

        private void StopSettingsMeterLease()
        {
            settingsMeterLease?.Dispose();
            settingsMeterLease = null;
        }

        private void SetMicrophoneBlowEnabled(bool enabled)
        {
            if (settings.EnableMicrophoneBlow == enabled) return;
            settings.EnableMicrophoneBlow = enabled;
            Play(cursorSound);
            RefreshVoiceMicControls();
            CommitChange();
        }

        private void SetVoiceRecognitionEnabled(bool enabled)
        {
            if (settings.EnableVoiceRecognition == enabled) return;
            settings.EnableVoiceRecognition = enabled;
            Play(cursorSound);
            RefreshVoiceMicControls();
            CommitChange();
        }

        private void RefreshVoiceMicControls()
        {
            if (settings == null) return;

            var mic = MicrophoneServiceProvider?.Invoke();
            var modelReady = false;
            var modelLoading = false;
            var modelPath = string.Empty;
            if (mic != null)
            {
                if (mic.Asr.IsReady)
                {
                    modelReady = true;
                    modelPath = mic.Asr.ActiveModelPath;
                }
                else
                {
                    modelLoading = mic.Asr.IsLoading;
                    var discovered = mic.Asr.PeekDiscoveredModelPath();
                    if (!string.IsNullOrEmpty(discovered))
                    {
                        modelReady = !modelLoading;
                        modelPath = discovered;
                    }
                }
            }

            if (micBlowOnButton != null) micBlowOnButton.Selected = settings.EnableMicrophoneBlow;
            if (micBlowOffButton != null) micBlowOffButton.Selected = !settings.EnableMicrophoneBlow;
            if (voiceRecOnButton != null) voiceRecOnButton.Selected = settings.EnableVoiceRecognition;
            if (voiceRecOffButton != null) voiceRecOffButton.Selected = !settings.EnableVoiceRecognition;

            if (micSensitivitySlider != null)
                micSensitivitySlider.SetValueWithoutNotify(settings.MicrophoneSensitivity);

            if (micSensitivityValueText != null)
            {
                var tag = settings.MicrophoneSensitivity switch
                {
                    1 => "1 (低)",
                    2 => "2 (标准)",
                    3 => "3 (高)",
                    4 => "4 (极高)",
                    _ => settings.MicrophoneSensitivity.ToString()
                };
                micSensitivityValueText.text = tag;
            }

            if (importVoiceModelButton != null)
                importVoiceModelButton.interactable = !importingVoiceModel;

            if (voiceModelStatusText != null && !importingVoiceModel)
            {
                if (modelLoading)
                {
                    var loadingFile = string.IsNullOrEmpty(modelPath)
                        ? LovePlusOfflineAsrEngine.BuiltInModelFileName
                        : Path.GetFileName(modelPath);
                    voiceModelStatusText.text = "当前状态：正在后台加载模型…\n模型文件：" + loadingFile;
                }
                else if (modelReady)
                {
                    var usingBuiltIn = mic != null && mic.Asr.IsUsingBuiltInModel;
                    var fileName = string.IsNullOrEmpty(modelPath)
                        ? "测试识别器"
                        : (usingBuiltIn ? LovePlusOfflineAsrEngine.BuiltInModelFileName : Path.GetFileName(modelPath));
                    voiceModelStatusText.text = usingBuiltIn
                        ? $"当前状态：已就绪（内置默认模型）\n模型文件：{fileName}（可导入更佳模型）"
                        : $"当前状态：已就绪（自定义模型）\n模型文件：{fileName}";
                }
                else if (mic != null && mic.Asr.HasBuiltInPackagedModel())
                {
                    voiceModelStatusText.text = "当前状态：已内置默认模型（待加载）\n模型文件：" +
                        LovePlusOfflineAsrEngine.BuiltInModelFileName;
                }
                else
                {
                    voiceModelStatusText.text = settings.EnableVoiceRecognition
                        ? "当前状态：未安装模型（已回退触屏）\n请从 whisper.cpp 官方获取 ggml-tiny-q5_1.bin (约31MB) 并点击下方导入，或放入 extra/ASR/。"
                        : "当前状态：未安装模型\n推荐导入多语种 ggml-tiny-q5_1.bin (约31MB) 或 ggml-base-q5_1.bin (约57MB)。";
                }
            }
        }

        private void TickVoiceMicMeter()
        {
            if (currentSubpage != voiceMicSettingsRoot || voiceMicSettingsRoot == null || !voiceMicSettingsRoot.activeInHierarchy)
                return;

            var mic = MicrophoneServiceProvider?.Invoke();
            mic?.Tick();
            var vol = mic != null ? mic.ReadMeterVolume3() : 0;
            var ratio = Mathf.Clamp01(vol / 60f);

            if (micMeterFillRect != null)
            {
                micMeterFillRect.sizeDelta = new Vector2(192f * ratio, -4f);
                var img = micMeterFillRect.GetComponent<Image>();
                if (img != null)
                {
                    img.color = vol >= LovePlus3dsMicProcessor.BlowThreshold
                        ? new Color32(250, 146, 82, 255)
                        : new Color32(74, 206, 170, 255);
                }
            }

            if (micMeterValueText != null)
            {
                micMeterValueText.text = vol >= LovePlus3dsMicProcessor.BlowThreshold
                    ? $"{vol} (吹气达标)"
                    : vol.ToString();
            }
        }

        private void PickVoiceModelFile()
        {
            if (importingVoiceModel)
                return;

#if UNITY_EDITOR
            var editorUtility = Type.GetType("UnityEditor.EditorUtility, UnityEditor");
            var openMethod = editorUtility?.GetMethod("OpenFilePanel", new[] { typeof(string), typeof(string), typeof(string) });
            var chosen = openMethod?.Invoke(null, new object[] { "选择 Whisper GGML 多语种语音模型 (.bin)", "", "bin" }) as string;
            if (!string.IsNullOrWhiteSpace(chosen))
                ImportVoiceModelAsync(chosen, deleteTemporaryAfter: false);
#elif UNITY_ANDROID
            EnsureModelPickerReceiver();
            importingVoiceModel = true;
            if (importVoiceModelButton != null) importVoiceModelButton.interactable = false;
            if (voiceModelStatusText != null) voiceModelStatusText.text = "请在系统文件选择器中选取 .bin 模型文件…";
            using (var picker = new AndroidJavaClass("dev.loveplus.content.ContentPicker"))
            {
                picker.CallStatic("chooseModel", modelPickerReceiver.gameObject.name,
                    Path.Combine(Application.temporaryCachePath, "loveplus-asr-import"));
            }
#elif UNITY_IOS
            EnsureModelPickerReceiver();
            importingVoiceModel = true;
            if (importVoiceModelButton != null) importVoiceModelButton.interactable = false;
            if (voiceModelStatusText != null) voiceModelStatusText.text = "请在「文件」中选取 .bin 模型文件…";
            lp_model_choose(modelPickerReceiver.gameObject.name,
                Path.Combine(Application.temporaryCachePath, "loveplus-asr-import"));
#else
            if (voiceModelStatusText != null)
                voiceModelStatusText.text = "请将 ggml-model.bin 放入 " + LovePlusOfflineAsrEngine.PersistentAsrDirectory;
#endif
        }

        private void EnsureModelPickerReceiver()
        {
            if (modelPickerReceiver != null)
                return;
            var go = new GameObject("LovePlusVoiceModelPicker_" + GetInstanceID());
            go.transform.SetParent(transform, false);
            modelPickerReceiver = go.AddComponent<VoiceModelPickerReceiver>();
            modelPickerReceiver.Selected = path =>
            {
                if (string.IsNullOrWhiteSpace(path))
                {
                    importingVoiceModel = false;
                    RefreshVoiceMicControls();
                    return;
                }
                ImportVoiceModelAsync(path, deleteTemporaryAfter: true);
            };
            modelPickerReceiver.Error = err =>
            {
                importingVoiceModel = false;
                if (importVoiceModelButton != null) importVoiceModelButton.interactable = true;
                if (voiceModelStatusText != null) voiceModelStatusText.text = err;
            };
        }

        private async void ImportVoiceModelAsync(string selectedPath, bool deleteTemporaryAfter)
        {
            var mic = MicrophoneServiceProvider?.Invoke();
            if (mic == null)
                return;

            importingVoiceModel = true;
            if (importVoiceModelButton != null) importVoiceModelButton.interactable = false;
            if (voiceModelStatusText != null) voiceModelStatusText.text = "正在校验并导入离线语音模型…";

            var result = await Task.Run(() =>
            {
                var ok = mic.Asr.TryImportModelFile(selectedPath, out var msg);
                if (deleteTemporaryAfter)
                {
                    try { if (File.Exists(selectedPath)) File.Delete(selectedPath); }
                    catch { }
                }
                return (ok, msg);
            });

            importingVoiceModel = false;
            if (this == null)
                return;
            RefreshVoiceMicControls();
            if (!result.ok && voiceModelStatusText != null)
                voiceModelStatusText.text = result.msg;
            mic.RefreshHardwareState();
        }
    }
}
