using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusModelCommandTestPageSmokeTest
    {
        private const string ScenePath =
            "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private static int stage;
        private static double nextActionTime;
        private static bool stopping;
        private static string failure;

        public static void Run()
        {
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions =
                EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        public static void RunFromCommandLine()
        {
            Run();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = 0;
                stopping = false;
                failure = null;
                nextActionTime = EditorApplication.timeSinceStartup + 1.5;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                if (failure != null)
                {
                    Debug.LogError(
                        $"LOVEPLUS_MODEL_COMMAND_TEST_PAGE_SMOKE_FAILED: {failure}");
                    EditorApplication.Exit(1);
                    return;
                }
                Debug.Log("LOVEPLUS_MODEL_COMMAND_TEST_PAGE_SMOKE_COMPLETE");
                EditorApplication.Exit(0);
            }
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < nextActionTime)
            {
                return;
            }
            try
            {
                switch (stage)
                {
                    case 0:
                        RequireButton("Touch Anywhere").onClick.Invoke();
                        Advance(0.4);
                        return;
                    case 1:
                        RequireButton("Button", "模型指令测试").onClick.Invoke();
                        Advance(1.0);
                        return;
                    case 2:
                        ValidateSelectorPickers();
                        Advance(0.2);
                        return;
                    case 3:
                        ValidateQuickSelectorBar();
                        Advance(0.2);
                        return;
                    case 4:
                        RunPresetAndValidate();
                        Advance(0.8);
                        return;
                    case 5:
                        ValidatePlayback();
                        Finish();
                        return;
                }
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static void ValidateSelectorPickers()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelCommandTestPage>();
            Require(page != null && page.IsVisible, "Model command test page is not visible.");
            Require(
                !page.IsCommandControlsVisible,
                "Command controls should be hidden when the test page opens.");
            Require(
                !page.IsSelectorPickerVisible,
                "Selector picker should be hidden when the test page opens.");
            RequireButton("Toggle Command Controls").onClick.Invoke();
            Require(
                page.IsCommandControlsVisible,
                "Parameters button did not reveal the command controls.");
            Require(
                page.AvailableClothSelectorCount == 180,
                $"Expected 180 Manaka cloth selectors, got {page.AvailableClothSelectorCount}.");
            Require(
                page.AvailableMotionSelectorCount == 1370,
                $"Expected 1370 motion selectors, got {page.AvailableMotionSelectorCount}.");
            Require(
                page.AvailableItemSelectorCount == 728,
                $"Expected 728 item FSP selectors, got {page.AvailableItemSelectorCount}.");
            Require(
                page.AvailableFaceSelectorCount == 64,
                $"Expected 64 face selectors, got {page.AvailableFaceSelectorCount}.");

            page.OpenClothSelectorPicker();
            Require(page.IsSelectorPickerVisible, "Cloth selector picker did not open.");
            var pickerRoot = page.transform.Find("Selector Picker");
            var pickerPanel = pickerRoot?.Find("Selector Picker Panel") as RectTransform;
            Require(pickerRoot != null, "Selector picker root is missing.");
            Require(
                pickerRoot.GetComponent<Image>() == null,
                "Selector picker still has a full-screen raycast blocker.");
            Require(
                pickerPanel != null && pickerPanel.anchorMin.x >= 0.5f,
                "Selector picker panel does not leave the character viewport visible.");
            RequireButton("Selector Choice 78").onClick.Invoke();
            Require(
                page.ClothInputValue == "0x4e",
                $"Cloth picker did not write 0x4e: {page.ClothInputValue}");
            Require(
                !page.IsSelectorPickerVisible,
                "Cloth selector picker did not close after selection.");

            page.OpenItemSelectorPicker();
            Require(page.IsSelectorPickerVisible, "Item selector picker did not open.");
            SearchSelector("8");
            RequireButton("Selector Choice 8").onClick.Invoke();
            Require(
                page.ItemInputValue == "0x8",
                $"Item picker did not write 0x8: {page.ItemInputValue}");

            page.OpenMotionSelectorPicker();
            Require(page.IsSelectorPickerVisible, "Motion selector picker did not open.");
            SearchSelector("530");
            var firstMotionChoice = Resources.FindObjectsOfTypeAll<Button>()
                .Where(candidate =>
                    candidate.gameObject.name.StartsWith(
                        "Selector Choice ",
                        StringComparison.Ordinal) &&
                    candidate.gameObject.activeInHierarchy)
                .OrderBy(candidate => candidate.transform.GetSiblingIndex())
                .First();
            Require(
                firstMotionChoice.gameObject.name == "Selector Choice 530",
                $"Exact decimal motion match was not ranked first: " +
                firstMotionChoice.gameObject.name);
            RequireButton("Selector Choice 530").onClick.Invoke();
            Require(
                page.MotionInputValue == "0x212",
                $"Motion picker did not write 0x212: {page.MotionInputValue}");
            Require(
                !page.IsSelectorPickerVisible,
                "Motion selector picker did not close after selection.");

            page.OpenFaceSelectorPicker();
            Require(page.IsSelectorPickerVisible, "Face selector picker did not open.");
            RequireButton("Selector Choice 0").onClick.Invoke();
            Require(
                page.FaceInputValue == "0x0",
                $"Face picker did not write 0x0: {page.FaceInputValue}");
            RequireButton("Toggle Command Controls").onClick.Invoke();
            Require(
                !page.IsCommandControlsVisible,
                "Parameters button did not hide the command controls.");
            Require(
                !page.IsSelectorPickerVisible,
                "Hiding command controls did not close the selector picker.");
        }

        private static void ValidateQuickSelectorBar()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelCommandTestPage>();
            var presentation = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterPresentationController>();
            Require(page != null, "Model command test page is missing.");
            Require(presentation != null, "Character presentation controller is missing.");
            Require(
                !page.IsCommandControlsVisible,
                "Command controls unexpectedly reopened before quick selector tests.");

            page.OpenMotionSelectorPicker();
            Require(page.IsSelectorPickerVisible, "Motion selector drawer did not open.");
            RequireButton("Next Motion Selector").onClick.Invoke();
            Require(
                !page.IsSelectorPickerVisible,
                "Quick motion step did not close the selector drawer.");
            var nextMotion = ParseSelector(page.MotionInputValue);
            Require(nextMotion != 0x212, "Next motion selector did not advance.");
            Require(
                page.LastAction.Contains("动作顺序切换并播放", StringComparison.Ordinal),
                $"Motion step did not immediately issue playback: {page.LastAction}");
            RequireButton("Previous Motion Selector").onClick.Invoke();
            Require(
                page.MotionInputValue == "0x212",
                $"Previous motion selector did not restore 0x212: {page.MotionInputValue}");

            RequireButton("Next Face Selector").onClick.Invoke();
            var nextFace = ParseSelector(page.FaceInputValue);
            Require(nextFace == 1, $"Expected face 1, got {nextFace}.");
            Require(
                presentation.CurrentFaceSelector == nextFace,
                $"Face step selected {nextFace} but applied " +
                $"{presentation.CurrentFaceSelector}.");
            RequireButton("Previous Face Selector").onClick.Invoke();
            Require(
                page.FaceInputValue == "0x0",
                $"Previous face selector did not restore 0: {page.FaceInputValue}");

            RequireButton("Next Cloth Selector").onClick.Invoke();
            Require(
                page.ClothInputValue != "0x4e",
                "Next cloth selector did not advance.");
            Require(
                page.LastAction.Contains("衣装顺序切换并应用", StringComparison.Ordinal),
                $"Cloth step did not report immediate application: {page.LastAction}");
            RequireButton("Previous Cloth Selector").onClick.Invoke();
            Require(
                page.ClothInputValue == "0x4e",
                $"Previous cloth selector did not restore 0x4e: {page.ClothInputValue}");
        }

        private static uint ParseSelector(string value)
        {
            var hex = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            return Convert.ToUInt32(hex ? value.Substring(2) : value, hex ? 16 : 10);
        }

        private static void SearchSelector(string value)
        {
            var search = Resources.FindObjectsOfTypeAll<InputField>()
                .First(candidate =>
                    candidate.gameObject.name == "Picker Search" &&
                    candidate.gameObject.activeInHierarchy);
            search.text = value;
            search.onEndEdit.Invoke(search.text);
        }

        private static void RunPresetAndValidate()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelCommandTestPage>();
            Require(page != null && page.IsVisible, "Model command test page is not visible.");
            page.RunReferencePreset();
            Require(
                !page.IsCommandControlsVisible,
                "Reference preset unexpectedly reopened the command controls.");
            Require(
                !page.IsSelectorPickerVisible,
                "Reference preset unexpectedly reopened the selector picker.");

            var avatar = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterAvatarController>();
            var presentation = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterPresentationController>();
            Require(avatar != null, "Character avatar controller is missing.");
            Require(presentation != null, "Character presentation controller is missing.");
            Require(page.SelectedGirl == 0, "Reference preset did not select story girl 0.");
            Require(
                avatar.OverrideRoleCount == 1,
                $"Expected one body fashion override, got {avatar.OverrideRoleCount}.");
            Require(
                avatar.ActiveFashionResourcePath ==
                    "LovePlusDemo/Characters/manaka_complete_animated",
                $"Unexpected fashion resource {avatar.ActiveFashionResourcePath}.");
            Require(
                presentation.CurrentMotionSelector == 0x212,
                $"Expected motion 0x212, got 0x{presentation.CurrentMotionSelector:x}.");
        }

        private static void ValidatePlayback()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelCommandTestPage>();
            var presentation = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterPresentationController>();
            Require(
                presentation.CurrentBodyClipName == "m_00030_40",
                $"Expected m_00030_40, got {presentation.CurrentBodyClipName}.");
            Require(
                page.LastAction.Contains("fashionSetCloth", StringComparison.Ordinal),
                $"Reference preset status is incomplete: {page.LastAction}");
        }

        private static Button RequireButton(string name, string parentName = null)
        {
            var button = Resources.FindObjectsOfTypeAll<Button>()
                .FirstOrDefault(candidate =>
                    candidate.gameObject.name == name &&
                    candidate.gameObject.activeInHierarchy &&
                    (parentName == null ||
                     candidate.transform.parent?.gameObject.name == parentName));
            return button ?? throw new InvalidOperationException(
                $"Active button {parentName ?? "*"}/{name} was not found.");
        }

        private static void Advance(double delay)
        {
            stage++;
            nextActionTime = EditorApplication.timeSinceStartup + delay;
        }

        private static void Finish()
        {
            if (stopping)
            {
                return;
            }
            stopping = true;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
