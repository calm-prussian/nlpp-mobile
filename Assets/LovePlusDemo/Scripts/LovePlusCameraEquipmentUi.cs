using System;
using System.Collections.Generic;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Camera configuration, choice and performance presentation. State and saving belong to the host.</summary>
    public sealed class LovePlusCameraEquipmentUi : MonoBehaviour
    {
        private static readonly Color Frame = new Color32(186, 186, 186, 255);
        private static readonly Color Blue = new Color32(0, 149, 190, 255);
        private static readonly int[] Order = { 3, 1, 4, 2, 0 };
        private static readonly string[] Names = { "更换零件", "镜头", "特殊效果", "存储卡", "稳定器" };
        private readonly List<GameObject> originalHeadings = new List<GameObject>();
        private readonly List<GameObject> hdHeadings = new List<GameObject>();
        private readonly Dictionary<int, RectTransform> equipmentRows = new Dictionary<int, RectTransform>();
        private Font font;
        private ScrollRect pageScroll;
        private GameObject overlay;
        private Text status;
        private Action<uint> playSound;

        private long buildGeneration, dialogGeneration;

        private Action GuardPage(Action action)
        {
            var generation = buildGeneration;
            return () =>
            {
                if (this != null && isActiveAndEnabled && generation == buildGeneration) action?.Invoke();
            };
        }

        private Action GuardDialog(Action action)
        {
            var generation = dialogGeneration;
            var owner = overlay;
            return GuardPage(() =>
            {
                if (generation == dialogGeneration && owner != null && owner.activeInHierarchy && ReferenceEquals(owner, overlay))
                    action?.Invoke();
            });
        }

        public float ScrollPosition
        {
            get => pageScroll != null ? pageScroll.verticalNormalizedPosition : 1f;
            set
            {
                if (pageScroll == null) return;
                Canvas.ForceUpdateCanvases();
                pageScroll.StopMovement();
                pageScroll.verticalNormalizedPosition = Mathf.Clamp01(value);
            }
        }

        public void Build(Font fallback, IReadOnlyList<string> equippedNames, bool[] canConfigure,
            int[] statistics, int bodyKind, int effectKind, Action<int> configure, Action back,
            Action<uint> sound = null, Action<Button> bindPressSound = null)
        {
            buildGeneration++;
            playSound = sound;
            font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/LovePlusMailSC-Regular") ?? fallback;
            var viewport = Rect("Camera Page Viewport", transform, Vector2.zero, Vector2.zero);
            viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(0, 47); viewport.offsetMax = new Vector2(0, -42);
            viewport.gameObject.AddComponent<RectMask2D>();
            var touch = viewport.gameObject.AddComponent<Image>(); touch.color = Color.clear;
            var content = Box(viewport, "Camera Combined Content", Vector2.zero,
                new Vector2(224, 383), 4, 2, Color.white);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.GetComponent<Graphic>().raycastTarget = false;
            pageScroll = viewport.gameObject.AddComponent<ScrollRect>();
            pageScroll.content = content; pageScroll.viewport = viewport;
            pageScroll.horizontal = false; pageScroll.movementType = ScrollRect.MovementType.Clamped;

            var performance = Rect("Camera Performance", content, new Vector2(0, -96), new Vector2(216, 232));
            performance.anchorMin = performance.anchorMax = new Vector2(.5f, 1);
            BuildPerformance(performance, statistics, bodyKind, effectKind);

            var divider = Box(content, "Section Divider", new Vector2(0, -194), new Vector2(210, 1), 0, 0, Frame);
            divider.anchorMin = divider.anchorMax = new Vector2(.5f, 1);
            var configuration = Rect("Camera Configuration", content, new Vector2(0, -288.5f), new Vector2(216, 187));
            configuration.anchorMin = configuration.anchorMax = new Vector2(.5f, 1);
            var top = 88.5f;
            foreach (var slot in Order)
            {
                const float height = 35f;
                var section = Box(configuration, "Camera Section " + slot, new Vector2(0, top - height / 2), new Vector2(210, height), 2, 1, Color.white);
                Heading(section, slot, new Vector2(-104, height / 2 - 8));
                var position = new Vector2(0, -height / 2 + 10.5f);
                var row = Item(section, "Camera Equipment " + slot, equippedNames[slot], position, new Vector2(196, 18), GuardPage(() =>
                {
                    if (slot == 3 || overlay != null) return;
                    if (canConfigure[slot])
                    {
                        playSound?.Invoke(0x0100031au);
                        configure?.Invoke(slot);
                    }
                    else SetStatus("尚未持有可设定的组件");
                }));
                equipmentRows[slot] = (RectTransform)row.transform;
                if (slot == 3)
                {
                    row.GetComponent<Button>().interactable = false;
                    row.GetComponent<Graphic>().color = new Color32(232, 232, 232, 255);
                }
                else bindPressSound?.Invoke(row.GetComponent<Button>());
                top -= height + 1;
            }
            status = Label(transform, "Camera Status", "", new Vector2(0, 38), new Vector2(220, 16), 10);
            status.rectTransform.anchorMin = status.rectTransform.anchorMax = new Vector2(.5f, 0);
            var backButton = LovePlusMyroomBackButton.Create(transform, font, GuardPage(() =>
            {
                playSound?.Invoke(0x0100031bu);
                back?.Invoke();
            }), "Camera Equipment Back");
            bindPressSound?.Invoke(backButton);
            RefreshHeadings();
            ScrollPosition = 1f;
        }

        public void SetStatus(string value) { if (status != null) status.text = value; }

        public void ShowChoices(int slot, IReadOnlyList<string> choices, int equipped, Action<int> confirm)
        {
            if (choices.Count == 0 || slot == 3 || !equipmentRows.TryGetValue(slot, out var anchor)) return;
            CloseDialog();
            pageScroll.StopMovement();
            Canvas.ForceUpdateCanvases();

            var page = (RectTransform)transform;
            var viewport = pageScroll.viewport;
            var min = page.InverseTransformPoint(viewport.TransformPoint(viewport.rect.min));
            var max = page.InverseTransformPoint(viewport.TransformPoint(viewport.rect.max));
            var anchorMin = page.InverseTransformPoint(anchor.TransformPoint(anchor.rect.min));
            var anchorMax = page.InverseTransformPoint(anchor.TransformPoint(anchor.rect.max));
            const float gap = 3, rowHeight = 25, pitch = 28, padding = 6;
            var desired = choices.Count * pitch + padding * 2 - (pitch - rowHeight);
            var below = Mathf.Clamp(anchorMin.y, min.y, max.y) - gap;
            var above = Mathf.Clamp(anchorMax.y, min.y, max.y) + gap;
            var belowSpace = below - min.y;
            var aboveSpace = max.y - above;
            var opensAbove = belowSpace < desired && aboveSpace > belowSpace;
            var height = Mathf.Min(desired, opensAbove ? aboveSpace : belowSpace);
            var width = anchorMax.x - anchorMin.x;
            var center = new Vector2((anchorMin.x + anchorMax.x) / 2,
                opensAbove ? above + height / 2 : below - height / 2);

            var root = Rect("Camera Choice Overlay", page, Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one; root.offsetMin = root.offsetMax = Vector2.zero;
            overlay = root.gameObject;
            root.gameObject.AddComponent<Image>().color = Color.clear;
            root.gameObject.AddComponent<Button>().onClick.AddListener(GuardDialog(CloseDialog).Invoke);
            var panel = Rect("Camera Choice List", root, center, new Vector2(width, height));
            LovePlusMyroomActionList.Frame(panel);
            panel.gameObject.AddComponent<Button>();
            var list = Rect("Camera Choice Viewport", panel, Vector2.zero, new Vector2(width - 12, height - padding * 2));
            list.gameObject.AddComponent<Image>().color = Color.clear;
            list.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Camera Choice Rows", list, Vector2.zero, new Vector2(list.rect.width, desired - padding * 2));
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1);
            content.anchoredPosition = Vector2.zero;
            var scroll = list.gameObject.AddComponent<ScrollRect>();
            scroll.content = content; scroll.viewport = list;
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped;
            for (var i = 0; i < choices.Count; i++)
            {
                var index = i;
                var row = LovePlusMyroomActionList.Row(content, font, "Camera Choice " + i, choices[i],
                    new Vector2(0, -i * pitch), new Vector2(list.rect.width, rowHeight), GuardDialog(() =>
                    {
                        if (index == equipped) CloseDialog();
                        else
                        {
                            playSound?.Invoke(0x01000319u);
                            confirm(index);
                        }
                    }));
                if (i == equipped) row.GetComponentInChildren<Text>().color = Blue;
            }
            Canvas.ForceUpdateCanvases();
            var overflow = desired - height;
            if (overflow > 0 && equipped >= 0)
                scroll.verticalNormalizedPosition = 1 - Mathf.Clamp01((equipped * pitch - (list.rect.height - rowHeight) / 2) / overflow);
        }

        private void BuildPerformance(RectTransform performance, int[] values, int bodyKind, int effectKind)
        {
            var names = new[] { "摄影张数", "变焦倍率", "防抖幅度", "隐身幅度", "快门音量", "变焦音量" };
            var low = new[] { "少", "小", "弱", "小", "小", "小" };
            var high = new[] { "多", "大", "强", "大", "大", "大" };
            for (var i = 0; i < names.Length; i++)
            {
                var row = Box(performance, "Camera Statistic " + i, new Vector2(0, 82 - i * 18),
                    new Vector2(210, 16), 3, .65f, Color.white);
                DrawPerformanceHeading(row, names[i], 76);
                AddGaugeEnd(row, "Low", low[i], -17);
                AddGaugeEnd(row, "High", high[i], 62);
                var track = Rect("Gauge Track", row, new Vector2(22.5f, 0), new Vector2(59, 10));
                var gauge = track.gameObject.AddComponent<LovePlusCameraGaugeGraphic>();
                gauge.Configure(LovePlusCameraWork.PerformanceGaugePosition(i, values[i]));
                if (i < 2)
                {
                    var value = Box(row, "Value Plate", new Vector2(85, 0), new Vector2(32, 12), 1.5f, 0,
                        new Color32(234, 234, 234, 255));
                    Label(value, "Value", i == 0 ? $"{values[i]:00}张" : $"×{values[i]:00}",
                        Vector2.zero, new Vector2(32, 13), 9);
                }
            }

            var effect = Box(performance, "Body Effect", new Vector2(0, -29), new Vector2(210, 17), 3, .65f, Color.white);
            DrawPerformanceHeading(effect, "更换零件效果", 106);
            // CamSet_Info_00..05 use body kind + 1. Draw the translated labels at screen resolution.
            var effects = new[] { "没有", "减少视线·消音", "减少视线", "紧张", "放松", "暂时提振情绪" };
            var effectIndex = bodyKind + 1;
            if (effectIndex >= 0 && effectIndex < effects.Length)
                Label(effect, "Body Effect Info", effects[effectIndex], new Vector2(46, 0), new Vector2(108, 15), 10);

            var frame = Box(performance, "Filter Preview Frame", new Vector2(0, -66), new Vector2(198, 46), 5, 1.5f, new Color32(224, 230, 232, 255));
            var clip = Rect("Preview Clip", frame, Vector2.zero, new Vector2(195, 43));
            var shape = clip.gameObject.AddComponent<LovePlusRoundedMaskGraphic>();
            shape.Radius = 3.5f; shape.raycastTarget = false;
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            // Original textures have a transparent inset. Retain their aspect and cover the new rounded frame.
            var preview = Rect("Filter Preview", clip, Vector2.zero, new Vector2(216, 51.84f)).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            preview.texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/CameraSetting/CamSet_Fil_" + (effectKind + 1).ToString("00"));
            preview.raycastTarget = false;
            var previewLabel = Label(clip, "Preview Label", "PREV", new Vector2(-75, 13), new Vector2(34, 14), 10);
            previewLabel.color = Color.white; previewLabel.fontStyle = FontStyle.Bold; previewLabel.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = previewLabel.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(43, 56, 62, 255); outline.effectDistance = new Vector2(.65f, -.65f);

        }

        private void DrawPerformanceHeading(RectTransform row, string caption, float width)
        {
            var heading = Rect("Grid Heading", row, new Vector2(-104 + width / 2, 0), new Vector2(width, row.sizeDelta.y - 2));
            heading.gameObject.AddComponent<LovePlusCameraSectionGraphic>().raycastTarget = false;
            var text = Label(heading, "Name", caption, new Vector2(5, 0), new Vector2(width - 10, 14), 10);
            text.color = Blue; text.fontStyle = FontStyle.Bold; text.verticalOverflow = VerticalWrapMode.Overflow; text.alignment = TextAnchor.MiddleLeft;
        }

        private void AddGaugeEnd(Transform row, string name, string caption, float x)
        {
            var chip = Box(row, name, new Vector2(x, 0), new Vector2(12, 12), 2, 0, new Color32(111, 115, 116, 255));
            Label(chip, "Label", caption, Vector2.zero, new Vector2(12, 13), 9).color = Color.white;
        }

        public void CloseDialog()
        {
            dialogGeneration++;
            if (overlay == null) return;
            overlay.SetActive(false);
            if (Application.isPlaying) Destroy(overlay); else DestroyImmediate(overlay);
            overlay = null;
        }

        private void Heading(Transform parent, int slot, Vector2 position)
        {
            var heading = Rect("Section Heading", parent, position, new Vector2(128, 15));
            heading.pivot = new Vector2(0, .5f);
            heading.gameObject.AddComponent<LovePlusCameraSectionGraphic>().raycastTarget = false;
            // Keep the original title atlas identity for the shared HD setting's original mode.
            var original = Rect("Original Heading", heading, new Vector2(-25, 0), new Vector2(76, 15)).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            original.texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/CameraSetting/CamSet_Tit03"); original.raycastTarget = false;
            var row = Array.IndexOf(Order, slot);
            var starts = new[] { 0f, 35f, 82f, 128f, 175f };
            if (original.texture != null) original.uvRect = new Rect(0, 1 - (starts[row] + 22) / original.texture.height, 1f, 22f / original.texture.height);
            originalHeadings.Add(original.gameObject);
            var hd = Rect("HD Heading", heading, Vector2.zero, heading.sizeDelta);
            hdHeadings.Add(hd.gameObject);
            var icon = Rect("Blue Icon", hd, new Vector2(-54, 0), new Vector2(15, 15)).gameObject.AddComponent<LovePlusCameraSectionGraphic>();
            icon.Configure(slot); icon.raycastTarget = false;
            var label = Label(hd, "Blue Label", Names[slot], new Vector2(-5, 0), new Vector2(78, 15), 11);
            label.color = Blue; label.fontStyle = FontStyle.Bold; label.verticalOverflow = VerticalWrapMode.Overflow; label.alignment = TextAnchor.MiddleLeft;
        }

        private GameObject Item(Transform parent, string name, string value, Vector2 position, Vector2 size, Action click)
        {
            var row = Box(parent, name, position, size, 5, 2, Color.white);
            var label = Label(row, "Item Name", value, Vector2.zero, size - new Vector2(12, 3), 11);
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 8; label.resizeTextMaxSize = 11;
            var button = row.gameObject.AddComponent<Button>(); button.targetGraphic = row.GetComponent<Graphic>();
            button.transition = Selectable.Transition.None; button.onClick.AddListener(() => click?.Invoke());
            return row.gameObject;
        }

        private Text Label(Transform parent, string name, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var text = Rect(name, parent, position, size).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font); text.text = value; text.fontSize = fontSize; text.color = new Color32(50, 50, 50, 255);
            text.alignment = TextAnchor.MiddleCenter; text.alignByGeometry = true; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private static RectTransform Box(Transform parent, string name, Vector2 position, Vector2 size, float radius, float width, Color color)
        {
            var rect = Rect(name, parent, position, size);
            var graphic = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            graphic.ConfigureBorder(radius, width, Frame); graphic.color = color;
            return rect;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchoredPosition = position; rect.sizeDelta = size;
            return rect;
        }

        private void RefreshHeadings()
        {
            foreach (var heading in originalHeadings) if (heading != null) heading.SetActive(!LovePlusHighDefinitionUi.Enabled);
            foreach (var heading in hdHeadings) if (heading != null) heading.SetActive(LovePlusHighDefinitionUi.Enabled);
        }
        private void OnEnable() { LovePlusHighDefinitionUi.Changed += RefreshHeadings; RefreshHeadings(); }
        private void OnDisable() { LovePlusHighDefinitionUi.Changed -= RefreshHeadings; CloseDialog(); }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusCameraChoiceGridGraphic : MaskableGraphic
    {
        private Color gridColor = new Color32(242, 242, 242, 255);
        public void Configure(Color value) { gridColor = value; SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var rect = rectTransform.rect;
            for (var y = rect.yMin; y < rect.yMax; y += 4)
                for (var x = rect.xMin; x < rect.xMax; x += 4)
                {
                    var first = mesh.currentVertCount; var color = gridColor;
                    mesh.AddVert(new Vector2(x,y), color, Vector2.zero); mesh.AddVert(new Vector2(x,y+2), color, Vector2.zero);
                    mesh.AddVert(new Vector2(x+2,y+2), color, Vector2.zero); mesh.AddVert(new Vector2(x+2,y), color, Vector2.zero);
                    mesh.AddTriangle(first,first+1,first+2); mesh.AddTriangle(first,first+2,first+3);
                }
        }
    }

    /// <summary>Read-only scale, ticks and cursor drawn at the canvas resolution.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusCameraGaugeGraphic : MaskableGraphic
    {
        private float position;

        public void Configure(float value)
        {
            position = value;
            raycastTarget = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var ink = new Color32(137, 144, 147, 255);
            LovePlusRoundedMesh.Fill(mesh, new Rect(rect.xMin, -.4f, rect.width, .8f), .35f, ink);
            foreach (var x in new[] { rect.xMin, rect.center.x, rect.xMax })
                LovePlusRoundedMesh.Fill(mesh, new Rect(x - .4f, 0, .8f, 2.2f), .3f, ink);
            var cursor = Mathf.Lerp(rect.xMin, rect.xMax, position);
            LovePlusRoundedMesh.Fill(mesh, new Rect(cursor - 3.5f, -3.5f, 7, 7), 3.5f,
                new Color32(0, 166, 211, 255), .45f);
        }
    }
}
