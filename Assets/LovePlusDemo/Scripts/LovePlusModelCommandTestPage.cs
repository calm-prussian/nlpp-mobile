using System;
using LovePlus.Models;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Small development-player surface for invoking recovered model Native
    /// commands against the same registry and presentation objects as scenarios.
    /// </summary>
    public sealed class LovePlusModelCommandTestPage : MonoBehaviour
    {
        private static readonly Color Paper = new Color(0.965f, 0.995f, 0.995f);
        private static readonly Color Ink = new Color(0.18f, 0.27f, 0.29f);
        private static readonly Color Mint = new Color(0.48f, 0.87f, 0.83f);
        private static readonly Color Muted = new Color(0.35f, 0.46f, 0.47f);
        private static readonly Color Error = new Color(0.76f, 0.18f, 0.24f);
        private const int PickerPageSize = 6;

        private readonly Button[] characterButtons = new Button[3];
        private readonly List<SelectorChoice> pickerChoices = new List<SelectorChoice>();
        private readonly List<SelectorChoice> filteredPickerChoices =
            new List<SelectorChoice>();
        private Font font;
        private NativeCommandRegistry commands;
        private ScenarioRuntime runtime;
        private LovePlusCharacterPresentationController presentation;
        private LovePlusCharacterAvatarController avatar;
        private LovePlusPresentationDocument presentationDatabase;
        private LovePlusFashionDocument fashionDatabase;
        private LovePlusExternalModelCommandSession externalSession;
        private GameObject characterRoot;
        private Action<int> selectCharacter;
        private Action close;
        private Text statusText;
        private Text noticeText;
        private InputField clothInput;
        private InputField itemInput;
        private InputField motionInput;
        private InputField faceInput;
        private InputField upperTransitionInput;
        private InputField upperModeInput;
        private InputField lowerTransitionInput;
        private InputField lowerModeInput;
        private GameObject commandControlsRoot;
        private GameObject selectorPickerRoot;
        private RectTransform selectorPickerRows;
        private Text selectorPickerTitle;
        private Text selectorPickerSummary;
        private Text selectorPickerPageText;
        private Text clothStepText;
        private Text motionStepText;
        private Text faceStepText;
        private InputField selectorPickerSearch;
        private Button selectorPickerPrevious;
        private Button selectorPickerNext;
        private SelectorPickerKind selectorPickerKind;
        private InputField selectorPickerTargetInput;
        private int selectorPickerPage;
        private int selectedGirl;
        private float nextStatusRefresh;

        public bool IsVisible => gameObject.activeSelf;
        public int SelectedGirl => selectedGirl;
        public bool IsSelectorPickerVisible =>
            selectorPickerRoot != null && selectorPickerRoot.activeSelf;
        public bool IsCommandControlsVisible =>
            commandControlsRoot != null && commandControlsRoot.activeSelf;
        public int AvailableClothSelectorCount => BuildClothChoices().Count;
        public int AvailableItemSelectorCount => BuildItemChoices().Count;
        public int AvailableMotionSelectorCount => BuildMotionChoices().Count;
        public int AvailableFaceSelectorCount => BuildFaceChoices().Count;
        public string ClothInputValue => clothInput?.text ?? string.Empty;
        public string ItemInputValue => itemInput?.text ?? string.Empty;
        public string MotionInputValue => motionInput?.text ?? string.Empty;
        public string FaceInputValue => faceInput?.text ?? string.Empty;
        public string LastAction { get; private set; } = "尚未执行指令";

        public void Initialize(
            Font uiFont,
            NativeCommandRegistry commandRegistry,
            ScenarioRuntime commandRuntime,
            LovePlusCharacterPresentationController presentationController,
            LovePlusCharacterAvatarController avatarController,
            LovePlusPresentationDocument presentationDocument,
            LovePlusFashionDocument fashionDocument,
            GameObject characterSceneRoot,
            Action<int> characterSelector,
            Action closeAction,
            LovePlusPerformanceLibrary preparedPerformance = null,
            Camera characterCamera = null)
        {
            font = uiFont ?? throw new ArgumentNullException(nameof(uiFont));
            commands = commandRegistry ?? throw new ArgumentNullException(nameof(commandRegistry));
            runtime = commandRuntime ?? throw new ArgumentNullException(nameof(commandRuntime));
            presentation = presentationController ??
                throw new ArgumentNullException(nameof(presentationController));
            avatar = avatarController ?? throw new ArgumentNullException(nameof(avatarController));
            presentationDatabase = presentationDocument ??
                throw new ArgumentNullException(nameof(presentationDocument));
            fashionDatabase = fashionDocument ??
                throw new ArgumentNullException(nameof(fashionDocument));
            characterRoot = characterSceneRoot ??
                throw new ArgumentNullException(nameof(characterSceneRoot));
            selectCharacter = characterSelector ??
                throw new ArgumentNullException(nameof(characterSelector));
            close = closeAction ?? throw new ArgumentNullException(nameof(closeAction));
            externalSession = new LovePlusExternalModelCommandSession(
                presentation.transform,
                avatar, preparedPerformance);
            externalSession.BindCharacterCamera(characterCamera);
            externalSession.Changed += RefreshStatus;
            BuildInterface();
            gameObject.SetActive(false);
        }

        public void Show()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            HideCommandControls();
            SelectGirl(0);
            LastAction = "测试页已就绪";
            SetNotice(
                Application.isBatchMode
                    ? "输入支持十进制和 0x 十六进制，批处理使用内置回退资源"
                    : "输入支持十进制和 0x 十六进制，正在扫描手机外部资源",
                false);
            RefreshStatus();
            if (!Application.isBatchMode)
            {
                _ = externalSession.ActivateAsync(selectedGirl);
            }
        }

        public void Hide()
        {
            HideCommandControls();
            CloseSelectorPicker();
            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
            externalSession?.Deactivate();
        }

        public void RunReferencePreset()
        {
            try
            {
                CloseSelectorPicker();
                SelectGirl(0, false);
                Execute(36, "fashionSetCloth", 0x4e, 0);
                Execute(33, "on", 0);
                Execute(50, "motion", 0, 0x212);
                LastAction =
                    "预设完成: fashionSetCloth(0x4e,0) -> on(0) -> motion(0,0x212)";
                SetNotice(LastAction, false);
                RefreshStatus();
                _ = RunExternalReferencePresetAsync();
            }
            catch (Exception exception)
            {
                ReportFailure("预设执行失败", exception);
            }
        }

        private async System.Threading.Tasks.Task RunExternalReferencePresetAsync()
        {
            if (externalSession == null || !externalSession.IsActive)
            {
                return;
            }
            await externalSession.ApplyClothAsync(0x4e, 0);
            externalSession.SetVisible(true);
            externalSession.PlayMotion(0x212, false);
        }

        private void Update()
        {
            externalSession?.Tick(Time.unscaledDeltaTime);
            if (LovePlusNavigationInput.BackPressed)
            {
                if (IsSelectorPickerVisible)
                {
                    CloseSelectorPicker();
                    return;
                }
                if (IsCommandControlsVisible)
                {
                    HideCommandControls();
                    return;
                }
                close();
                return;
            }
            if (Time.unscaledTime >= nextStatusRefresh)
            {
                nextStatusRefresh = Time.unscaledTime + 0.2f;
                RefreshStatus();
            }
        }

        private void OnDisable()
        {
            externalSession?.Deactivate();
        }

        private void OnDestroy()
        {
            if (externalSession == null)
            {
                return;
            }
            externalSession.Changed -= RefreshStatus;
            externalSession.Dispose();
            externalSession = null;
        }

        private void BuildInterface()
        {
            var root = transform as RectTransform;
            if (root == null)
            {
                throw new InvalidOperationException(
                    "LovePlusModelCommandTestPage requires a RectTransform.");
            }
            Stretch(root);

            var header = CreateRect("Header", root);
            Anchor(header, 0f, 1f, 1f, 1f, 0f, -36f, 0f, 0f);
            AddImage(header, new Color(0.12f, 0.16f, 0.15f, 0.96f));
            var title = CreateText(
                "Title", header, "模型原生命令测试", 12, Color.white);
            Anchor(title.rectTransform, 0.2f, 0f, 0.65f, 1f, 0f, 0f, 0f, 0f);
            title.alignment = TextAnchor.MiddleCenter;
            CreateButton(
                "Back", header, "返回",
                0f, 0.12f, 0.2f, 0.88f, 6f, 0f, -2f, 0f,
                close);
            CreateButton(
                "Toggle Command Controls", header, "参数",
                0.66f, 0.12f, 0.82f, 0.88f, 1f, 0f, -1f, 0f,
                ToggleCommandControls);
            CreateButton(
                "Reference Preset", header, "复现",
                0.83f, 0.12f, 1f, 0.88f, 1f, 0f, -6f, 0f,
                RunReferencePreset);

            var characterRow = CreateRect("Character Selector", root);
            Anchor(characterRow, 0f, 1f, 1f, 1f, 8f, -70f, -8f, -39f);
            var characterLabels = new[] { "爱花 0", "凛子 1", "宁宁 2" };
            for (var index = 0; index < characterButtons.Length; index++)
            {
                var captured = index;
                var left = index / 3f;
                var right = (index + 1) / 3f;
                characterButtons[index] = CreateButton(
                    $"Girl {index}",
                    characterRow,
                    characterLabels[index],
                    left,
                    0f,
                    right,
                    1f,
                    index == 0 ? 0f : 2f,
                    0f,
                    0f,
                    0f,
                    () => SelectGirl(captured));
            }

            var status = CreateRect("Runtime Status", root);
            Anchor(status, 0f, 1f, 1f, 1f, 8f, -140f, -8f, -74f);
            AddImage(status, new Color(0.965f, 0.995f, 0.995f, 0.86f));
            statusText = CreateText(
                "Status Text", status, string.Empty, 7, Ink);
            Anchor(statusText.rectTransform, 0f, 0.28f, 1f, 1f, 6f, 2f, -6f, -2f);
            statusText.alignment = TextAnchor.UpperLeft;
            statusText.horizontalOverflow = HorizontalWrapMode.Wrap;
            statusText.verticalOverflow = VerticalWrapMode.Truncate;
            noticeText = CreateText(
                "Notice", status, string.Empty, 7, Muted);
            Anchor(noticeText.rectTransform, 0f, 0f, 1f, 0.3f, 6f, 0f, -6f, 0f);
            noticeText.alignment = TextAnchor.MiddleLeft;
            noticeText.horizontalOverflow = HorizontalWrapMode.Wrap;

            var controlPanel = CreateRect("Command Controls", root);
            Anchor(controlPanel, 0f, 0f, 1f, 0f, 0f, 42f, 0f, 178f);
            AddImage(controlPanel, new Color(Paper.r, Paper.g, Paper.b, 0.97f));
            commandControlsRoot = controlPanel.gameObject;

            var panelTitle = CreateText(
                "Control Title",
                controlPanel,
                "选择器与参数",
                9,
                Ink);
            Anchor(panelTitle.rectTransform, 0f, 1f, 1f, 1f, 10f, -28f, -10f, 0f);
            panelTitle.alignment = TextAnchor.MiddleLeft;

            var viewport = CreateRect("Command Scroll", controlPanel);
            Anchor(viewport, 0f, 0f, 1f, 1f, 7f, 3f, -7f, -30f);
            AddImage(viewport, Color.clear).raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 22f;

            var content = CreateRect("Command Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 292f);
            scroll.content = content;

            var y = 0f;
            clothInput = AddSelectorRow(
                content,
                ref y,
                "衣装",
                "0x4e",
                ("应用", ApplyCloth),
                ("清 item", ClearItems),
                OpenClothSelectorPicker);
            itemInput = AddSelectorRow(
                content,
                ref y,
                "ITEM",
                "8",
                ("添加", AddItem),
                ("移除", RemoveItem),
                OpenItemSelectorPicker);
            motionInput = AddSelectorRow(
                content,
                ref y,
                "动作",
                "0x212",
                ("播放", PlayMotion),
                ("排队", QueueMotion),
                OpenMotionSelectorPicker);
            faceInput = AddSelectorRow(
                content,
                ref y,
                "表情",
                "0",
                ("应用", ApplyFace),
                ("排队", QueueFace),
                OpenFaceSelectorPicker);
            AddVisibilityRow(content, ref y);
            AddRegionRow(
                content,
                ref y,
                "上身控制",
                "1500",
                "9",
                out upperTransitionInput,
                out upperModeInput,
                ApplyUpperControl);
            AddRegionRow(
                content,
                ref y,
                "下身控制",
                "700",
                "0",
                out lowerTransitionInput,
                out lowerModeInput,
                ApplyLowerControl);
            AddPresetRow(content, ref y);
            BuildQuickSelectorBar(root);
            clothInput.onValueChanged.AddListener(_ => RefreshQuickStepLabels());
            motionInput.onValueChanged.AddListener(_ => RefreshQuickStepLabels());
            faceInput.onValueChanged.AddListener(_ => RefreshQuickStepLabels());
            RefreshQuickStepLabels();
            BuildSelectorPicker(root);
            commandControlsRoot.SetActive(false);
        }

        public void ToggleCommandControls()
        {
            if (IsCommandControlsVisible)
            {
                HideCommandControls();
                return;
            }
            CloseSelectorPicker();
            commandControlsRoot?.SetActive(true);
        }

        private void HideCommandControls()
        {
            CloseSelectorPicker();
            commandControlsRoot?.SetActive(false);
        }

        private InputField AddSelectorRow(
            RectTransform parent,
            ref float y,
            string label,
            string initialValue,
            (string Label, Action Action) primary,
            (string Label, Action Action) secondary,
            Action chooseAction = null)
        {
            var row = AddRow(parent, y, 34f);
            y += 36f;
            var rowLabel = CreateText("Label", row, label, 8, Ink);
            Anchor(rowLabel.rectTransform, 0f, 0f, 0.22f, 1f, 3f, 0f, 0f, 0f);
            rowLabel.alignment = TextAnchor.MiddleLeft;
            var input = CreateInput("Value", row, initialValue);
            Anchor(
                input.GetComponent<RectTransform>(),
                0.22f, 0.12f, chooseAction == null ? 0.51f : 0.43f, 0.88f,
                0f, 0f, -2f, 0f);
            if (chooseAction != null)
            {
                CreateButton(
                    "Choose Selector", row, "选择",
                    0.44f, 0.12f, 0.59f, 0.88f, 0f, 0f, -2f, 0f,
                    chooseAction);
            }
            CreateButton(
                "Primary", row, primary.Label,
                chooseAction == null ? 0.52f : 0.6f,
                0.12f,
                chooseAction == null ? 0.75f : 0.79f,
                0.88f,
                0f, 0f, -2f, 0f,
                primary.Action);
            CreateButton(
                "Secondary", row, secondary.Label,
                chooseAction == null ? 0.76f : 0.8f,
                0.12f,
                1f,
                0.88f,
                0f, 0f, -2f, 0f,
                secondary.Action);
            return input;
        }

        private void BuildQuickSelectorBar(RectTransform parent)
        {
            var bar = CreateRect("Quick Selector Bar", parent);
            Anchor(bar, 0f, 0f, 1f, 0f, 7f, 6f, -7f, 42f);
            AddImage(bar, new Color(0.12f, 0.16f, 0.15f, 0.96f));

            clothStepText = AddQuickSelectorGroup(
                bar,
                "Cloth",
                "衣装",
                0f,
                1f / 3f,
                () => StepClothSelector(-1),
                () => StepClothSelector(1));
            motionStepText = AddQuickSelectorGroup(
                bar,
                "Motion",
                "动作",
                1f / 3f,
                2f / 3f,
                () => StepMotionSelector(-1),
                () => StepMotionSelector(1));
            faceStepText = AddQuickSelectorGroup(
                bar,
                "Face",
                "表情",
                2f / 3f,
                1f,
                () => StepFaceSelector(-1),
                () => StepFaceSelector(1));
        }

        private Text AddQuickSelectorGroup(
            RectTransform parent,
            string name,
            string label,
            float minX,
            float maxX,
            Action previous,
            Action next)
        {
            var group = CreateRect($"Quick {name}", parent);
            Anchor(
                group,
                minX,
                0f,
                maxX,
                1f,
                minX == 0f ? 0f : 1f,
                3f,
                maxX == 1f ? 0f : -1f,
                -3f);
            CreateButton(
                $"Previous {name} Selector",
                group,
                "<",
                0f,
                0f,
                0.24f,
                1f,
                0f,
                0f,
                -1f,
                0f,
                previous);
            var value = CreateText(
                $"{name} Step Value",
                group,
                label,
                6,
                Color.white);
            Anchor(value.rectTransform, 0.25f, 0f, 0.75f, 1f, 0f, 0f, 0f, 0f);
            value.alignment = TextAnchor.MiddleCenter;
            value.horizontalOverflow = HorizontalWrapMode.Wrap;
            CreateButton(
                $"Next {name} Selector",
                group,
                ">",
                0.76f,
                0f,
                1f,
                1f,
                1f,
                0f,
                0f,
                0f,
                next);
            return value;
        }

        public void StepClothSelector(int direction)
        {
            if (!TryStepSelector(
                    SelectorPickerKind.Cloth,
                    clothInput,
                    direction,
                    out var selector))
            {
                return;
            }
            ApplyCloth();
            ExecuteGuarded(33, "on", (uint)selectedGirl);
            characterRoot.SetActive(true);
            externalSession?.SetVisible(true);
            LastAction = $"衣装顺序切换并应用: 0x{selector:x}";
            SetNotice(LastAction, false);
            RefreshStatus();
        }

        public void StepMotionSelector(int direction)
        {
            if (!TryStepSelector(
                    SelectorPickerKind.Motion,
                    motionInput,
                    direction,
                    out var selector))
            {
                return;
            }
            PlayMotion();
            LastAction = $"动作顺序切换并播放: 0x{selector:x}";
            SetNotice(LastAction, false);
            RefreshStatus();
        }

        public void StepFaceSelector(int direction)
        {
            if (!TryStepSelector(
                    SelectorPickerKind.Face,
                    faceInput,
                    direction,
                    out var selector))
            {
                return;
            }
            ApplyFace();
            LastAction = $"表情顺序切换并应用: 0x{selector:x}";
            SetNotice(LastAction, false);
            RefreshStatus();
        }

        private bool TryStepSelector(
            SelectorPickerKind kind,
            InputField input,
            int direction,
            out uint selected)
        {
            selected = 0;
            CloseSelectorPicker();
            if (direction == 0)
            {
                return false;
            }
            var selectors = SelectorValues(kind);
            if (selectors.Length == 0)
            {
                SetNotice($"{kind} 没有可切换的 selector", true);
                return false;
            }

            var hasCurrent = TryParseSearchSelector(input?.text, out var current);
            var exactIndex = hasCurrent
                ? Array.IndexOf(selectors, current)
                : -1;
            int selectedIndex;
            if (exactIndex >= 0)
            {
                selectedIndex =
                    (exactIndex + Math.Sign(direction) + selectors.Length) %
                    selectors.Length;
            }
            else if (!hasCurrent)
            {
                selectedIndex = direction > 0 ? 0 : selectors.Length - 1;
            }
            else if (direction > 0)
            {
                selectedIndex = Array.FindIndex(
                    selectors,
                    value => value > current);
                if (selectedIndex < 0)
                {
                    selectedIndex = 0;
                }
            }
            else
            {
                selectedIndex = Array.FindLastIndex(
                    selectors,
                    value => value < current);
                if (selectedIndex < 0)
                {
                    selectedIndex = selectors.Length - 1;
                }
            }

            selected = selectors[selectedIndex];
            input.text = $"0x{selected:x}";
            RefreshQuickStepLabels();
            return true;
        }

        private uint[] SelectorValues(SelectorPickerKind kind)
        {
            switch (kind)
            {
                case SelectorPickerKind.Cloth:
                {
                    var characterAxis =
                        LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                            (uint)selectedGirl);
                    return fashionDatabase.characters
                        .First(value => value.character_axis == characterAxis)
                        .records
                        .Where(value => value.family == "cloth")
                        .Select(value => (uint)value.selector)
                        .Distinct()
                        .OrderBy(value => value)
                        .ToArray();
                }
                case SelectorPickerKind.Motion:
                {
                    var characterAxis =
                        LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                            (uint)selectedGirl);
                    return presentationDatabase.motion_selectors
                        .Where(value => presentationDatabase.TryGetMotionTarget(
                            value.selector,
                            characterAxis,
                            0,
                            out _))
                        .Select(value => value.selector)
                        .Distinct()
                        .OrderBy(value => value)
                        .ToArray();
                }
                case SelectorPickerKind.Face:
                    return presentationDatabase.face_presets
                        .Select(value => value.selector)
                        .Distinct()
                        .OrderBy(value => value)
                        .ToArray();
                default:
                    return Array.Empty<uint>();
            }
        }

        private void RefreshQuickStepLabels()
        {
            if (clothStepText != null)
            {
                clothStepText.text =
                    $"衣装\n{CompactSelectorValue(clothInput?.text)}";
            }
            if (motionStepText != null)
            {
                motionStepText.text =
                    $"动作\n{CompactSelectorValue(motionInput?.text)}";
            }
            if (faceStepText != null)
            {
                faceStepText.text =
                    $"表情\n{CompactSelectorValue(faceInput?.text)}";
            }
        }

        private static string CompactSelectorValue(string value) =>
            string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();

        public void OpenClothSelectorPicker()
        {
            OpenSelectorPicker(
                SelectorPickerKind.Cloth,
                clothInput,
                "衣装",
                BuildClothChoices());
        }

        public void OpenMotionSelectorPicker()
        {
            OpenSelectorPicker(
                SelectorPickerKind.Motion,
                motionInput,
                "动作",
                BuildMotionChoices());
        }

        public void OpenItemSelectorPicker()
        {
            OpenSelectorPicker(
                SelectorPickerKind.Item,
                itemInput,
                "ITEM",
                BuildItemChoices());
        }

        public void OpenFaceSelectorPicker()
        {
            OpenSelectorPicker(
                SelectorPickerKind.Face,
                faceInput,
                "表情",
                BuildFaceChoices());
        }

        private List<SelectorChoice> BuildClothChoices()
        {
            var characterAxis =
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)selectedGirl);
            var character = fashionDatabase.characters.First(
                value => value.character_axis == characterAxis);
            var readySelectors = new HashSet<int>(
                fashionDatabase.demo_variants
                    .Where(value =>
                        value.character_axis == characterAxis &&
                        value.variant == 0)
                    .Select(value => value.selector));
            return character.records
                .Where(value => value.family == "cloth")
                .GroupBy(value => value.selector)
                .OrderBy(value => value.Key)
                .Select(group =>
                {
                    var record = group
                        .OrderBy(value => value.variant == 0 ? 0 : 1)
                        .ThenBy(value => value.variant)
                        .First();
                    fashionDatabase.TryGetResource(
                        (uint)record.selector, out var resource);
                    var model = resource?.model_bases?.FirstOrDefault() ?? "-";
                    var variants = group.Select(value => value.variant).Distinct().Count();
                    var detail =
                        $"PKG {resource?.physical_package.ToString(CultureInfo.InvariantCulture) ?? "-"}" +
                        $"  {model}  variants={variants}";
                    if (record.linked_leg_selector >= 0)
                    {
                        detail += $"  leg=0x{record.linked_leg_selector:x}";
                    }
                    if (externalSession?.ExternalContentReady == true)
                    {
                        detail += "  " + externalSession.DescribeCloth(
                            (uint)record.selector,
                            0,
                            selectedGirl);
                    }
                    return new SelectorChoice(
                        (uint)record.selector,
                        externalSession?.CanLoadCloth(
                            (uint)record.selector,
                            0,
                            selectedGirl) ??
                        readySelectors.Contains(record.selector),
                        detail);
                })
                .ToList();
        }

        private List<SelectorChoice> BuildItemChoices()
        {
            return (fashionDatabase.item_selectors ??
                    Array.Empty<LovePlusFashionItemSelectorData>())
                .OrderByDescending(value =>
                    value.story_girl_axes.Contains(selectedGirl))
                .ThenByDescending(value => value.observed_call_count > 0)
                .ThenBy(value => value.selector)
                .Select(value =>
                {
                    var observed = value.observed_call_count == 0
                        ? "原版脚本未观察到调用"
                        : $"原版调用={value.observed_call_count}  " +
                          $"girl=[{string.Join(",", value.story_girl_axes)}]";
                    var ready = externalSession?.ExternalContentReady == true
                        ? externalSession.CanResolveItemAsset(
                            value.selector,
                            selectedGirl)
                        : true;
                    var external = externalSession?.ExternalContentReady == true
                        ? "  " + externalSession.DescribeItem(
                            value.selector,
                            selectedGirl)
                        : string.Empty;
                    return new SelectorChoice(
                        value.selector,
                        ready,
                        $"{observed}  FSP " +
                        $"link02={value.field_02_s16} link04={value.field_04_s16} " +
                        $"girl={value.field_06_signed} " +
                        $"item={value.fields_07_to_10[0]} " +
                        $"class={value.fields_07_to_10[1]} " +
                        $"slot={value.field_11_signed}" +
                        external);
                })
                .ToList();
        }

        private List<SelectorChoice> BuildMotionChoices()
        {
            var characterAxis =
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)selectedGirl);
            return presentationDatabase.motion_selectors
                .Select(row =>
                {
                    presentationDatabase.TryGetMotionTarget(
                        row.selector, characterAxis, 0, out var target);
                    var primary = target?.phase_groups?.FirstOrDefault()?.primary;
                    var ready =
                        externalSession?.CanPlayMotion(row.selector, selectedGirl) ??
                        (!string.IsNullOrWhiteSpace(primary) &&
                         presentation.HasImportedBodyClip(primary));
                    var detail = target == null
                        ? "该角色轴无映射"
                        : $"PKG {target.package_id}  {EmptyAsDash(primary)}  " +
                          $"phases={target.phase_groups.Length} mode={target.property_mode}";
                    return new SelectorChoice(row.selector, ready, detail);
                })
                .ToList();
        }

        private List<SelectorChoice> BuildFaceChoices()
        {
            var character = LovePlusCharacterAxes.CharacterNameFromPresentationAxis(
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                    (uint)selectedGirl));
            return presentationDatabase.face_presets
                .OrderBy(value => value.selector)
                .Select(value =>
                {
                    var ready =
                        externalSession?.CanApplyFace(value.selector, selectedGirl) ??
                        presentation.HasImportedFacePreset(value.selector);
                    value.assets_by_character.TryGetValue(
                        character,
                        out var assets);
                    var eye = assets?.eye_pose_pair == null
                        ? "-"
                        : string.Join("/", assets.eye_pose_pair);
                    var mouth = assets?.mouth_open_type_0_to_5?
                        .FirstOrDefault() ?? "-";
                    return new SelectorChoice(
                        value.selector,
                        ready,
                        $"MOT brow={assets?.brow ?? "-"}  eye={eye}  mouth={mouth}  " +
                        $"blink={value.blink_profile_raw}" +
                        (value.special_face_flag ? "  special" : string.Empty));
                })
                .ToList();
        }

        private void BuildSelectorPicker(RectTransform parent)
        {
            var drawer = CreateRect("Selector Picker", parent);
            Stretch(drawer);
            selectorPickerRoot = drawer.gameObject;

            var panel = CreateRect("Selector Picker Panel", drawer);
            Anchor(panel, 0.52f, 0.19f, 0.985f, 0.965f, 0f, 0f, 0f, 0f);
            AddImage(panel, new Color(0.97f, 0.99f, 0.99f, 1f));

            selectorPickerTitle = CreateText(
                "Picker Title", panel, string.Empty, 8, Ink);
            Anchor(
                selectorPickerTitle.rectTransform,
                0f, 1f, 0.69f, 1f, 8f, -39f, 0f, -4f);
            selectorPickerTitle.alignment = TextAnchor.MiddleLeft;
            CreateButton(
                "Close Selector Picker", panel, "关闭",
                0.7f, 1f, 1f, 1f, 0f, -36f, -7f, -6f,
                CloseSelectorPicker);

            selectorPickerSearch = CreateInput("Picker Search", panel, string.Empty);
            var placeholder = CreateText(
                "Placeholder",
                selectorPickerSearch.GetComponent<RectTransform>(),
                "hex / 十进制 / PKG / 资源名",
                6,
                new Color(Muted.r, Muted.g, Muted.b, 0.7f));
            Stretch(placeholder.rectTransform);
            placeholder.rectTransform.offsetMin = new Vector2(5f, 0f);
            selectorPickerSearch.placeholder = placeholder;
            Anchor(
                selectorPickerSearch.GetComponent<RectTransform>(),
                0f, 1f, 0.72f, 1f, 8f, -72f, -2f, -43f);
            selectorPickerSearch.onEndEdit.AddListener(_ => ApplyPickerSearch());
            CreateButton(
                "Search Selectors", panel, "搜索",
                0.73f, 1f, 1f, 1f, 0f, -72f, -7f, -43f,
                ApplyPickerSearch);

            selectorPickerSummary = CreateText(
                "Picker Summary", panel, string.Empty, 6, Muted);
            Anchor(
                selectorPickerSummary.rectTransform,
                0f, 1f, 1f, 1f, 10f, -97f, -10f, -75f);
            selectorPickerSummary.alignment = TextAnchor.MiddleLeft;

            selectorPickerRows = CreateRect("Picker Rows", panel);
            Anchor(selectorPickerRows, 0f, 0f, 1f, 1f, 7f, 42f, -7f, -99f);

            CreateButton(
                "Previous Selector Page", panel, "<",
                0f, 0f, 0.28f, 0f, 8f, 7f, -2f, 36f,
                () => ChangePickerPage(-1));
            selectorPickerPageText = CreateText(
                "Picker Page", panel, string.Empty, 8, Ink);
            Anchor(
                selectorPickerPageText.rectTransform,
                0.29f, 0f, 0.71f, 0f, 0f, 7f, 0f, 36f);
            selectorPickerPageText.alignment = TextAnchor.MiddleCenter;
            selectorPickerPrevious = panel.Find("Previous Selector Page")
                .GetComponent<Button>();
            selectorPickerNext = CreateButton(
                "Next Selector Page", panel, ">",
                0.72f, 0f, 1f, 0f, 2f, 7f, -8f, 36f,
                () => ChangePickerPage(1));

            selectorPickerRoot.SetActive(false);
        }

        private void OpenSelectorPicker(
            SelectorPickerKind kind,
            InputField targetInput,
            string title,
            List<SelectorChoice> choices)
        {
            if (IsSelectorPickerVisible && selectorPickerKind == kind)
            {
                CloseSelectorPicker();
                return;
            }
            selectorPickerKind = kind;
            selectorPickerTargetInput = targetInput;
            pickerChoices.Clear();
            pickerChoices.AddRange(choices);
            selectorPickerTitle.text =
                $"{title}  {CharacterDisplayName(selectedGirl)}";
            selectorPickerSearch.text = string.Empty;
            selectorPickerPage = 0;
            selectorPickerRoot.SetActive(true);
            selectorPickerRoot.transform.SetAsLastSibling();
            ApplyPickerSearch();
        }

        private void CloseSelectorPicker()
        {
            if (selectorPickerRoot != null)
            {
                selectorPickerRoot.SetActive(false);
            }
            selectorPickerTargetInput = null;
        }

        private void ApplyPickerSearch()
        {
            filteredPickerChoices.Clear();
            var query = selectorPickerSearch?.text?.Trim() ?? string.Empty;
            var hasExactSelector = TryParseSearchSelector(query, out var exactSelector);
            var matches = pickerChoices.Where(choice =>
                string.IsNullOrEmpty(query) ||
                choice.SearchText.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            if (hasExactSelector)
            {
                matches = matches
                    .OrderBy(choice => choice.Selector == exactSelector ? 0 : 1)
                    .ThenBy(choice => choice.Selector);
            }
            foreach (var choice in matches)
            {
                filteredPickerChoices.Add(choice);
            }
            selectorPickerPage = 0;
            RenderPickerPage();
        }

        private void ChangePickerPage(int delta)
        {
            var pageCount = Math.Max(
                1,
                (filteredPickerChoices.Count + PickerPageSize - 1) /
                    PickerPageSize);
            selectorPickerPage = Mathf.Clamp(
                selectorPickerPage + delta, 0, pageCount - 1);
            RenderPickerPage();
        }

        private void RenderPickerPage()
        {
            for (var index = selectorPickerRows.childCount - 1; index >= 0; index--)
            {
                var child = selectorPickerRows.GetChild(index).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
            var start = selectorPickerPage * PickerPageSize;
            var count = Math.Min(
                PickerPageSize,
                Math.Max(0, filteredPickerChoices.Count - start));
            for (var index = 0; index < count; index++)
            {
                AddPickerChoiceRow(
                    selectorPickerRows,
                    index,
                    filteredPickerChoices[start + index]);
            }

            var pageCount = Math.Max(
                1,
                (filteredPickerChoices.Count + PickerPageSize - 1) /
                    PickerPageSize);
            var readyCount = pickerChoices.Count(value => value.Ready);
            selectorPickerSummary.text =
                $"结果 {filteredPickerChoices.Count}/{pickerChoices.Count}  " +
                $"{ReadyLabel(selectorPickerKind)} {readyCount}  " +
                "点击条目只回填，不执行";
            selectorPickerPageText.text =
                $"{selectorPickerPage + 1} / {pageCount}";
            selectorPickerPrevious.interactable = selectorPickerPage > 0;
            selectorPickerNext.interactable = selectorPickerPage + 1 < pageCount;
        }

        private void AddPickerChoiceRow(
            RectTransform parent,
            int rowIndex,
            SelectorChoice choice)
        {
            var top = 1f - rowIndex / (float)PickerPageSize;
            var bottom = 1f - (rowIndex + 1) / (float)PickerPageSize;
            var row = CreateRect($"Selector Choice {choice.Selector}", parent);
            Anchor(row, 0f, bottom, 1f, top, 0f, 2f, 0f, -2f);
            var image = AddImage(
                row,
                choice.Ready
                    ? new Color(0.83f, 0.96f, 0.91f, 1f)
                    : new Color(0.93f, 0.95f, 0.95f, 1f));
            var selector = CreateText(
                "Selector",
                row,
                $"0x{choice.Selector:x}\n{choice.Selector}",
                6,
                Ink);
            Anchor(selector.rectTransform, 0f, 0f, 0.34f, 1f, 5f, 2f, 0f, -2f);
            selector.alignment = TextAnchor.MiddleLeft;
            var state = CreateText(
                "State",
                row,
                choice.Ready
                    ? ReadyLabel(selectorPickerKind)
                    : MissingLabel(selectorPickerKind),
                7,
                choice.Ready ? new Color(0.08f, 0.48f, 0.36f) : Muted);
            Anchor(state.rectTransform, 0.34f, 0.54f, 1f, 1f, 0f, 0f, -5f, -1f);
            state.alignment = TextAnchor.MiddleLeft;
            var detail = CreateText("Detail", row, choice.Detail, 6, Muted);
            Anchor(detail.rectTransform, 0.34f, 0f, 1f, 0.58f, 0f, 1f, -5f, 0f);
            detail.alignment = TextAnchor.MiddleLeft;
            detail.horizontalOverflow = HorizontalWrapMode.Wrap;
            detail.verticalOverflow = VerticalWrapMode.Truncate;
            var button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => SelectPickerChoice(choice.Selector));
        }

        private void SelectPickerChoice(uint selector)
        {
            if (selectorPickerTargetInput == null)
            {
                return;
            }
            selectorPickerTargetInput.text = $"0x{selector:x}";
            LastAction =
                $"已选择 {selectorPickerKind.ToString().ToLowerInvariant()} " +
                $"selector 0x{selector:x} ({selector})，尚未执行";
            SetNotice(LastAction, false);
            CloseSelectorPicker();
        }

        private static string CharacterDisplayName(int storyGirl)
        {
            switch (storyGirl)
            {
                case 0:
                    return "爱花";
                case 1:
                    return "凛子";
                case 2:
                    return "宁宁";
                default:
                    return $"girl {storyGirl}";
            }
        }

        private static string ReadyLabel(SelectorPickerKind kind)
        {
            switch (kind)
            {
                case SelectorPickerKind.Cloth:
                    return "模型可加载";
                case SelectorPickerKind.Item:
                    return "手机配件候选";
                case SelectorPickerKind.Motion:
                    return "MOT 可播放";
                case SelectorPickerKind.Face:
                    return "面部 MOT 可用";
                default:
                    return "可用";
            }
        }

        private static string MissingLabel(SelectorPickerKind kind)
        {
            switch (kind)
            {
                case SelectorPickerKind.Cloth:
                    return "FSP 有效 / 手机模型缺失";
                case SelectorPickerKind.Item:
                    return "FSP 有效 / 手机配件候选缺失";
                case SelectorPickerKind.Motion:
                    return "selector 有效 / 手机 MOT 缺失";
                case SelectorPickerKind.Face:
                    return "preset 有效 / 手机面部 MOT 缺失";
                default:
                    return "资源缺失";
            }
        }

        private static bool TryParseSearchSelector(string value, out uint selector)
        {
            selector = 0;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }
            var hex = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            var digits = hex ? value.Substring(2) : value;
            return uint.TryParse(
                digits,
                hex ? NumberStyles.AllowHexSpecifier : NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out selector);
        }

        private void AddVisibilityRow(RectTransform parent, ref float y)
        {
            var row = AddRow(parent, y, 34f);
            y += 36f;
            var label = CreateText("Label", row, "显示", 8, Ink);
            Anchor(label.rectTransform, 0f, 0f, 0.22f, 1f, 3f, 0f, 0f, 0f);
            label.alignment = TextAnchor.MiddleLeft;
            CreateButton(
                "Character On", row, "ON",
                0.22f, 0.12f, 0.46f, 0.88f, 0f, 0f, -2f, 0f,
                () => SetCharacterVisible(true));
            CreateButton(
                "Character Off", row, "OFF",
                0.47f, 0.12f, 0.71f, 0.88f, 0f, 0f, -2f, 0f,
                () => SetCharacterVisible(false));
            CreateButton(
                "Reload Character", row, "重载",
                0.72f, 0.12f, 1f, 0.88f, 0f, 0f, -2f, 0f,
                () => SelectGirl(selectedGirl));
        }

        private void SetCharacterVisible(bool value)
        {
            if (value)
            {
                ExecuteGuarded(33, "on", (uint)selectedGirl);
            }
            else
            {
                ExecuteGuarded(34, "off");
            }
            characterRoot.SetActive(value);
            externalSession?.SetVisible(value);
        }

        private void AddRegionRow(
            RectTransform parent,
            ref float y,
            string labelValue,
            string initialTransition,
            string initialMode,
            out InputField transition,
            out InputField mode,
            Action action)
        {
            var row = AddRow(parent, y, 34f);
            y += 36f;
            var label = CreateText("Label", row, labelValue, 8, Ink);
            Anchor(label.rectTransform, 0f, 0f, 0.26f, 1f, 3f, 0f, 0f, 0f);
            label.alignment = TextAnchor.MiddleLeft;
            transition = CreateInput("Transition", row, initialTransition);
            Anchor(
                transition.GetComponent<RectTransform>(),
                0.26f, 0.12f, 0.5f, 0.88f, 0f, 0f, -2f, 0f);
            mode = CreateInput("Mode", row, initialMode);
            Anchor(
                mode.GetComponent<RectTransform>(),
                0.51f, 0.12f, 0.68f, 0.88f, 0f, 0f, -2f, 0f);
            CreateButton(
                "Apply Region Control", row, "应用",
                0.69f, 0.12f, 1f, 0.88f, 0f, 0f, -2f, 0f,
                action);
        }

        private void AddPresetRow(RectTransform parent, ref float y)
        {
            var row = AddRow(parent, y, 34f);
            y += 36f;
            var label = CreateText("Label", row, "预设", 8, Ink);
            Anchor(label.rectTransform, 0f, 0f, 0.22f, 1f, 3f, 0f, 0f, 0f);
            label.alignment = TextAnchor.MiddleLeft;
            CreateButton(
                "Exact Reference Sequence", row, "4E + ON + 212",
                0.22f, 0.12f, 0.68f, 0.88f, 0f, 0f, -2f, 0f,
                RunReferencePreset);
            CreateButton(
                "Motion 18", row, "MOTION 0x18",
                0.69f, 0.12f, 1f, 0.88f, 0f, 0f, -2f, 0f,
                () => ExecuteGuarded(50, "motion", 0, 0x18));
        }

        private void SelectGirl(int girl, bool reloadExternal = true)
        {
            if (girl < 0 || girl >= characterButtons.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(girl));
            }
            CloseSelectorPicker();
            selectedGirl = girl;
            selectCharacter(girl);
            characterRoot.SetActive(true);
            if (reloadExternal && externalSession?.IsActive == true)
            {
                _ = externalSession.SelectGirlAsync(girl);
            }
            for (var index = 0; index < characterButtons.Length; index++)
            {
                SetButtonSelected(characterButtons[index], index == girl);
            }
            LastAction = $"角色切换: story girl {girl}";
            SetNotice(LastAction, false);
            RefreshStatus();
        }

        private async void ApplyCloth()
        {
            var arguments = ExecuteParsed(
                36,
                "fashionSetCloth",
                (clothInput, "衣装 selector"),
                ((InputField)null, null));
            if (arguments != null && externalSession?.IsActive == true)
            {
                await externalSession.ApplyClothAsync(arguments[0], 0);
            }
        }

        private void AddItem()
        {
            var arguments = ExecuteParsed(
                37,
                "fashionAddItem",
                (itemInput, "item selector"));
            if (arguments != null)
            {
                externalSession?.AddItem(arguments[0]);
            }
        }

        private void RemoveItem()
        {
            var arguments = ExecuteParsed(
                38,
                "fashionRemoveItem",
                (itemInput, "item selector"));
            if (arguments != null)
            {
                externalSession?.RemoveItem(arguments[0]);
            }
        }

        private void ClearItems()
        {
            ExecuteGuarded(39, "fashionClearItem", (uint)selectedGirl);
            externalSession?.ClearItems();
        }

        private void PlayMotion()
        {
            var arguments = ExecuteParsed(
                50,
                "motion",
                (motionInput, "动作 selector"),
                includeLeadingZero: true);
            if (arguments != null && externalSession?.IsActive == true)
            {
                externalSession.PlayMotion(arguments[arguments.Length - 1], false);
            }
        }

        private void QueueMotion()
        {
            var arguments = ExecuteParsed(
                592,
                "nextMotionQueue",
                (motionInput, "动作 selector"));
            if (arguments != null && externalSession?.IsActive == true)
            {
                externalSession.PlayMotion(arguments[0], true);
            }
        }

        private void ApplyFace()
        {
            var arguments = ExecuteParsed(
                53,
                "setFace",
                (faceInput, "表情 selector"));
            if (arguments != null && externalSession?.IsActive == true)
            {
                externalSession.ApplyFace(arguments[0], false);
            }
        }

        private void QueueFace()
        {
            var arguments = ExecuteParsed(
                54,
                "setNextFace",
                (faceInput, "表情 selector"));
            if (arguments != null && externalSession?.IsActive == true)
            {
                externalSession.ApplyFace(arguments[0], true);
            }
        }

        private void ApplyUpperControl() =>
            ExecuteParsed(
                594,
                "motionUpper",
                (upperTransitionInput, "上身 transition"),
                (upperModeInput, "上身 mode"),
                appendGirl: false);

        private void ApplyLowerControl() =>
            ExecuteParsed(
                595,
                "motionLower",
                (lowerTransitionInput, "下身 transition"),
                (lowerModeInput, "下身 mode"),
                appendGirl: false);

        private uint[] ExecuteParsed(
            uint functionId,
            string function,
            (InputField Input, string Name) first,
            (InputField Input, string Name)? second = null,
            bool includeLeadingZero = false,
            bool appendGirl = true)
        {
            try
            {
                CloseSelectorPicker();
                var arguments = new List<uint>();
                if (includeLeadingZero)
                {
                    arguments.Add(0);
                }
                arguments.Add(ParseSelector(first.Input, first.Name));
                if (second.HasValue && second.Value.Input != null)
                {
                    arguments.Add(ParseSelector(second.Value.Input, second.Value.Name));
                }
                if (appendGirl && functionId >= 36 && functionId <= 49)
                {
                    arguments.Add((uint)selectedGirl);
                }
                Execute(functionId, function, arguments.ToArray());
                LastAction =
                    $"{function}({string.Join(", ", arguments.Select(FormatValue))})";
                SetNotice(LastAction, false);
                RefreshStatus();
                return arguments.ToArray();
            }
            catch (Exception exception)
            {
                ReportFailure(function, exception);
                return null;
            }
        }

        private void ExecuteGuarded(uint functionId, string function, params uint[] arguments)
        {
            try
            {
                CloseSelectorPicker();
                Execute(functionId, function, arguments);
                LastAction =
                    $"{function}({string.Join(", ", arguments.Select(FormatValue))})";
                SetNotice(LastAction, false);
                RefreshStatus();
            }
            catch (Exception exception)
            {
                ReportFailure(function, exception);
            }
        }

        private void Execute(uint functionId, string function, params uint[] arguments)
        {
            var operation = new ScenarioOperation
            {
                op = "call_native",
                function_id = functionId,
                function = function,
                argument_count = arguments.Length
            };
            commands.Execute(new NativeCommandContext(runtime, operation, arguments));
            Debug.Log(
                $"LOVEPLUS_MODEL_COMMAND_TEST_EXECUTED: id={functionId}, " +
                $"function={function}, arguments=[{string.Join(",", arguments)}]",
                this);
        }

        private void RefreshStatus()
        {
            if (statusText == null || presentation == null || avatar == null)
            {
                return;
            }
            if (externalSession?.HasLoadedExternalModel == true)
            {
                var externalPresentation = externalSession.ActivePresentation;
                statusText.text =
                    $"外部资源 model={externalSession.FullModelCount} " +
                    $"MOT={externalSession.FullAnimationCount}  " +
                    $"显示={characterRoot.activeSelf}\n" +
                    $"MODEL {EmptyAsDash(externalSession.CurrentVariantId)}\n" +
                    $"MOT {EmptyAsDash(externalSession.CurrentMotion)}  " +
                    $"FACE {externalPresentation.CurrentFaceSelector}\n" +
                    externalSession.Status;
                return;
            }
            statusText.text =
                $"APK 兜底角色 {selectedGirl}  显示={characterRoot.activeSelf}  " +
                $"骨架覆盖={avatar.OverrideRoleCount}  配件=" +
                $"{(string.IsNullOrWhiteSpace(avatar.ActiveAccessoryPath) ? "无" : "有")}\n" +
                $"BASE {ResourceLeaf(avatar.ActiveResourcePath)}  " +
                $"CLOTH {ResourceLeaf(avatar.ActiveFashionResourcePath)}\n" +
                $"MOT 0x{presentation.CurrentMotionSelector:x}  " +
                $"clip={EmptyAsDash(presentation.CurrentBodyClipName)}  " +
                $"FACE {presentation.CurrentFaceSelector}\n" +
                (externalSession?.Status ?? "外部资源会话未初始化");
        }

        private void SetNotice(string value, bool error)
        {
            if (noticeText == null)
            {
                return;
            }
            noticeText.text = value ?? string.Empty;
            noticeText.color = error ? Error : Muted;
        }

        private void ReportFailure(string action, Exception exception)
        {
            LastAction = $"{action} 失败: {exception.Message}";
            SetNotice(LastAction, true);
            Debug.LogException(exception, this);
            RefreshStatus();
        }

        private static uint ParseSelector(InputField input, string name)
        {
            var value = input?.text?.Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new FormatException($"{name} 不能为空。");
            }
            var hex = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            var digits = hex ? value.Substring(2) : value;
            if (!uint.TryParse(
                    digits,
                    hex ? NumberStyles.AllowHexSpecifier : NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var parsed))
            {
                throw new FormatException($"{name} 不是有效数值: {value}");
            }
            return parsed;
        }

        private InputField CreateInput(
            string name,
            RectTransform parent,
            string initialValue)
        {
            var root = CreateRect(name, parent);
            var image = AddImage(root, Color.white);
            var text = CreateText("Text", root, initialValue, 8, Ink);
            Anchor(text.rectTransform, 0f, 0f, 1f, 1f, 4f, 0f, -4f, 0f);
            text.alignment = TextAnchor.MiddleLeft;
            var input = root.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.textComponent = text;
            input.text = initialValue;
            input.characterLimit = 10;
            input.lineType = InputField.LineType.SingleLine;
            return input;
        }

        private Button CreateButton(
            string name,
            RectTransform parent,
            string label,
            float minX,
            float minY,
            float maxX,
            float maxY,
            float left,
            float bottom,
            float right,
            float top,
            Action action)
        {
            var rect = CreateRect(name, parent);
            Anchor(rect, minX, minY, maxX, maxY, left, bottom, right, top);
            var image = AddImage(rect, new Color(0.88f, 0.96f, 0.94f, 1f));
            var text = CreateText("Label", rect, label, 8, Ink);
            Stretch(text.rectTransform);
            text.alignment = TextAnchor.MiddleCenter;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.92f, 1f, 0.98f);
            colors.pressedColor = Mint;
            colors.selectedColor = new Color(0.72f, 0.92f, 0.88f);
            button.colors = colors;
            button.onClick.AddListener(() =>
            {
                if (EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(null);
                }
                action();
            });
            return button;
        }

        private static void SetButtonSelected(Button button, bool selected)
        {
            if (button == null)
            {
                return;
            }
            button.GetComponent<Image>().color = selected
                ? new Color(0.62f, 0.9f, 0.84f)
                : new Color(0.88f, 0.96f, 0.94f);
        }

        private Text CreateText(
            string name,
            RectTransform parent,
            string value,
            int size,
            Color color)
        {
            var rect = CreateRect(name, parent);
            var text = rect.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.fontSize = size;
            text.color = color;
            text.text = value;
            return text;
        }

        private static RectTransform AddRow(
            RectTransform parent,
            float y,
            float height)
        {
            var row = CreateRect("Command Row", parent);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.anchoredPosition = new Vector2(0f, -y);
            row.sizeDelta = new Vector2(0f, height);
            AddImage(row, new Color(1f, 1f, 1f, 0.42f));
            return row;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var result = new GameObject(name, typeof(RectTransform));
            result.transform.SetParent(parent, false);
            return (RectTransform)result.transform;
        }

        private static Image AddImage(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void Anchor(
            RectTransform rect,
            float minX,
            float minY,
            float maxX,
            float maxY,
            float left,
            float bottom,
            float right,
            float top)
        {
            rect.anchorMin = new Vector2(minX, minY);
            rect.anchorMax = new Vector2(maxX, maxY);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }

        private static string FormatValue(uint value) =>
            value >= 16
                ? $"0x{value:x}"
                : value.ToString(CultureInfo.InvariantCulture);

        private static string EmptyAsDash(string value) =>
            string.IsNullOrWhiteSpace(value) ? "-" : value;

        private static string ResourceLeaf(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "-";
            }
            var separator = value.LastIndexOf('/');
            return separator < 0 || separator == value.Length - 1
                ? value
                : value.Substring(separator + 1);
        }

        private enum SelectorPickerKind
        {
            Cloth,
            Item,
            Motion,
            Face
        }

        private sealed class SelectorChoice
        {
            public SelectorChoice(uint selector, bool ready, string detail)
            {
                Selector = selector;
                Ready = ready;
                Detail = detail ?? string.Empty;
                SearchText =
                    $"0x{selector:x} 0x{selector:x3} {selector} {Detail} " +
                    (ready ? "ready loadable 资源可加载" : "resource missing 资源缺失");
            }

            public uint Selector { get; }
            public bool Ready { get; }
            public string Detail { get; }
            public string SearchText { get; }
        }
    }
}
