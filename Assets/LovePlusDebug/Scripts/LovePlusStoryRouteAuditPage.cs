using System;
using System.Linq;
using LovePlus.Content;
using LovePlus.StoryReview;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Debugging
{
    [DisallowMultipleComponent]
    public sealed class LovePlusStoryRouteAuditPage : MonoBehaviour
    {
        private enum ReviewTab
        {
            Audit,
            Text,
            Route
        }

        private static readonly Color CanvasColor = Hex("F4F5F2");
        private static readonly Color HeaderColor = Hex("202522");
        private static readonly Color InkColor = Hex("1A1E1C");
        private static readonly Color MutedColor = Hex("626A66");
        private static readonly Color GoodColor = Hex("137A52");
        private static readonly Color WarningColor = Hex("AA6A00");
        private static readonly Color ErrorColor = Hex("B72D37");

        private readonly Button[] tabButtons = new Button[3];
        private Font font;
        private Action close;
        private Action<int> openObject;
        private LovePlusStoryRouteAuditLibrary library;
        private int candidateIndex;
        private ReviewTab selectedTab;
        private Text candidateLabel;
        private Button openObjectButton;
        private RectTransform panelContent;
        private ScrollRect panelScroll;
        private Text notice;
        private bool scenarioPackageAvailable;

        public void Initialize(
            Font uiFont,
            Action closeAction,
            Action<int> openObjectAction)
        {
            font = uiFont != null ? uiFont : throw new ArgumentNullException(nameof(uiFont));
            close = closeAction ?? throw new ArgumentNullException(nameof(closeAction));
            openObject = openObjectAction ?? throw new ArgumentNullException(nameof(openObjectAction));
            BuildInterface();
        }

        public void Show(LovePlusContentScanResult scan)
        {
            if (!LovePlusStoryRouteAuditLibrary.TryCreate(scan, out library, out var error))
            {
                notice.text = "M9 ROUTE AUDIT UNAVAILABLE  " + error;
                notice.color = ErrorColor;
                ClearChildren(panelContent);
                AddInfoRow("CONTENT ERROR", error, ErrorColor, 80f);
                return;
            }
            scenarioPackageAvailable = scan.FindPackage(
                LovePlusStoryRouteAuditLibrary.ScenarioPackageId)?.Status ==
                LovePlusContentPackageStatus.Available;
            candidateIndex = 0;
            SetTab(ReviewTab.Audit);
            notice.text = scenarioPackageAvailable
                ? "READY  10 candidates + 5 playable approved objects"
                : "REVIEW READY  APPROVED SBIN2 OBJECTS NOT PACKED";
            notice.color = scenarioPackageAvailable ? GoodColor : WarningColor;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                close();
            }
        }

        private void BuildInterface()
        {
            var root = (RectTransform)transform;
            var backdrop = CreateRect("Backdrop", root);
            Stretch(backdrop);
            AddImage(backdrop.gameObject, CanvasColor);
            backdrop.SetAsFirstSibling();

            var header = CreateRect("Header", root);
            Anchor(header, 0f, 1f, 1f, 1f, 0f, -64f, 0f, 0f);
            AddImage(header.gameObject, HeaderColor);
            var title = CreateText("Title", header, "SBIN2 ROUTE REVIEW", 15, Color.white, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0f, 0.72f, 1f, 18f, 4f, 0f, -18f);
            title.alignment = TextAnchor.MiddleLeft;
            var subtitle = CreateText("Milestone", header, "M9  NON-ROMANTIC AUDIT", 9, Hex("9ED6BD"), FontStyle.Bold);
            Anchor(subtitle.rectTransform, 0f, 0f, 0.72f, 1f, 18f, 34f, 0f, -5f);
            subtitle.alignment = TextAnchor.MiddleLeft;
            CreateButton("Back", header, "FILES", 0.72f, 0.18f, 1f, 0.82f, false, () => close());

            var candidateRow = TopRect("Candidate", root, 70f, 44f);
            CreateButton("Previous Candidate", candidateRow, "<", 0f, 0f, 0.12f, 1f, false, () => ChangeCandidate(-1));
            candidateLabel = CreateText("Candidate Label", candidateRow, "NO CANDIDATE", 10, InkColor, FontStyle.Bold);
            Anchor(candidateLabel.rectTransform, 0.14f, 0f, 0.64f, 1f, 0f, 0f, 0f, 0f);
            candidateLabel.alignment = TextAnchor.MiddleCenter;
            candidateLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            openObjectButton = CreateButton(
                "Open SBIN2 Object", candidateRow, "OPEN", 0.66f, 0f, 0.84f, 1f,
                true, OpenCandidateObject);
            CreateButton("Next Candidate", candidateRow, ">", 0.86f, 0f, 1f, 1f, false, () => ChangeCandidate(1));

            var tabs = TopRect("Tabs", root, 120f, 36f);
            var labels = new[] { "AUDIT", "TEXT", "ROUTE" };
            for (var index = 0; index < labels.Length; index++)
            {
                var captured = (ReviewTab)index;
                tabButtons[index] = CreateButton(
                    "Tab " + labels[index],
                    tabs,
                    labels[index],
                    index / 3f,
                    0f,
                    (index + 1f) / 3f,
                    1f,
                    index == 0,
                    () => SetTab(captured));
            }

            var panel = CreateRect("Panel", root);
            Anchor(panel, 0f, 0f, 1f, 1f, 18f, 50f, -18f, -164f);
            var panelImage = AddImage(panel.gameObject, Color.clear);
            panelImage.raycastTarget = true;
            panel.gameObject.AddComponent<RectMask2D>();
            panelScroll = panel.gameObject.AddComponent<ScrollRect>();
            panelScroll.viewport = panel;
            panelScroll.horizontal = false;
            panelScroll.vertical = true;
            panelScroll.movementType = ScrollRect.MovementType.Clamped;
            panelScroll.scrollSensitivity = 34f;
            panelContent = CreateRect("Rows", panel);
            panelContent.anchorMin = new Vector2(0f, 1f);
            panelContent.anchorMax = new Vector2(1f, 1f);
            panelContent.pivot = new Vector2(0.5f, 1f);
            panelContent.anchoredPosition = Vector2.zero;
            panelContent.sizeDelta = Vector2.zero;
            panelScroll.content = panelContent;

            var footer = CreateRect("Footer", root);
            Anchor(footer, 0f, 0f, 1f, 0f, 18f, 0f, -18f, 45f);
            notice = CreateText("Notice", footer, "M9 CONTENT NOT LOADED", 9, WarningColor, FontStyle.Bold);
            Stretch(notice.rectTransform);
            notice.alignment = TextAnchor.MiddleLeft;
            notice.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void ChangeCandidate(int delta)
        {
            if (library == null)
            {
                return;
            }
            candidateIndex = (candidateIndex + delta + library.Audit.candidates.Length) %
                library.Audit.candidates.Length;
            RenderPanel();
        }

        private void SetTab(ReviewTab tab)
        {
            selectedTab = tab;
            for (var index = 0; index < tabButtons.Length; index++)
            {
                SetButtonSelected(tabButtons[index], index == (int)tab);
            }
            RenderPanel();
        }

        private void RenderPanel()
        {
            ClearChildren(panelContent);
            panelContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0f);
            panelScroll.verticalNormalizedPosition = 1f;
            if (library == null)
            {
                candidateLabel.text = "NO CANDIDATE";
                return;
            }
            var candidate = library.Audit.candidates[candidateIndex];
            candidateLabel.text = $"OBJECT {candidate.object_index}  {candidateIndex + 1}/10\n{candidate.title_zh}";
            var playable = scenarioPackageAvailable && candidate.decision == "approved";
            openObjectButton.interactable = playable;
            openObjectButton.GetComponentInChildren<Text>().text = playable ? "OPEN" : "LOCKED";
            switch (selectedTab)
            {
                case ReviewTab.Audit:
                    RenderAudit(candidate);
                    break;
                case ReviewTab.Text:
                    RenderText(candidate);
                    break;
                case ReviewTab.Route:
                    RenderRoute();
                    break;
            }
        }

        private void OpenCandidateObject()
        {
            if (library == null)
            {
                return;
            }
            var candidate = library.Audit.candidates[candidateIndex];
            if (!scenarioPackageAvailable || candidate.decision != "approved")
            {
                return;
            }
            openObject(candidate.object_index);
        }

        private void RenderAudit(LovePlusStoryCandidate candidate)
        {
            var decisionColor = candidate.decision == "approved"
                ? GoodColor
                : candidate.decision == "hold" ? WarningColor : ErrorColor;
            var routeIndex = library.Graph.nodes
                .Where(value => value.scene_id == candidate.scene_id)
                .Select(value => value.object_index)
                .ToList()
                .IndexOf(candidate.object_index);
            AddInfoRow(
                candidate.decision.ToUpperInvariant(),
                candidate.manual_review + (routeIndex >= 0 ? $"\nROUTE POSITION  {routeIndex + 1} / 5" : "\nNOT IN DEMO ROUTE"),
                decisionColor,
                76f);
            AddInfoRow(
                "ESTIMATE",
                $"text={candidate.text_count}  dialogue={candidate.dialogue_count}  choices={candidate.choice_count}\n" +
                $"voices={candidate.voice_reference_count}  native calls={candidate.native_call_count}  " +
                $"resource references={library.ResourceEvidence(candidate.object_index).Count}",
                InkColor,
                68f);
            var risks = candidate.risk_evidence == null || candidate.risk_evidence.Length == 0
                ? "No flagged romantic or relationship terms in this object."
                : string.Join("\n", candidate.risk_evidence.Select(value =>
                    value.category + "  " + string.Join(", ", value.hits.Select(hit => hit.Key + " x" + hit.Value))));
            AddInfoRow(
                "RISK EVIDENCE",
                risks,
                candidate.risk_evidence == null || candidate.risk_evidence.Length == 0 ? GoodColor : WarningColor,
                HeightFor(risks, 58f));
            AddInfoRow(
                "TEXT PREVIEW",
                string.Join("\n", candidate.preview ?? Array.Empty<string>()),
                InkColor,
                HeightFor(string.Join("\n", candidate.preview ?? Array.Empty<string>()), 92f));
            var commands = string.Join("  ", (candidate.release_blockers ?? Array.Empty<LovePlusStoryCommand>())
                .Select(value => value.id + ":" + value.name));
            AddInfoRow("NATIVE COMMANDS", commands, WarningColor, HeightFor(commands, 100f));
            var gaps = string.Join("  ", (candidate.development_blockers ?? Array.Empty<LovePlusStoryCommand>())
                .Select(value => value.id + ":" + value.name));
            AddInfoRow(
                "M9 AUDIT-TIME GAPS",
                string.IsNullOrEmpty(gaps) ? "None" : gaps,
                string.IsNullOrEmpty(gaps) ? GoodColor : WarningColor,
                HeightFor(gaps, 72f));
            var resources = library.ResourceEvidence(candidate.object_index);
            var resourceText = resources.Count == 0
                ? "No explicit resource comments in readable source."
                : string.Join("\n", resources.Take(18));
            AddInfoRow(
                "RESOURCE EVIDENCE",
                resourceText + (resources.Count > 18 ? $"\n... {resources.Count - 18} more" : string.Empty),
                InkColor,
                HeightFor(resourceText, 120f));
            var dispatch = candidate.dispatch_tokens == null || candidate.dispatch_tokens.Length == 0
                ? "None; no token64 dispatch dependency."
                : string.Join("  ", candidate.dispatch_tokens);
            AddInfoRow("TOKEN64", dispatch, candidate.dispatch_tokens == null || candidate.dispatch_tokens.Length == 0
                ? GoodColor : ErrorColor, 58f);
        }

        private void RenderText(LovePlusStoryCandidate candidate)
        {
            AddInfoRow(
                "READABLE SOURCE",
                library.ReadableFile.RelativePath + $"\nobject {candidate.object_index}  original Japanese dialogue and choices",
                GoodColor,
                64f);
            var lines = library.ReviewLines(candidate.object_index);
            if (lines.Count == 0)
            {
                AddInfoRow("NO TEXT", "No dialogue or choice lines were extracted.", ErrorColor, 60f);
                return;
            }
            foreach (var line in lines)
            {
                AddInfoRow(
                    line.Kind,
                    line.Text,
                    line.PortableEffect ? WarningColor : InkColor,
                    HeightFor(line.Text, line.PortableEffect ? 62f : 48f));
            }
        }

        private void RenderRoute()
        {
            var graph = library.Graph;
            AddInfoRow(
                graph.route_id,
                $"character={graph.character}  non-romantic={graph.non_romantic}\n" +
                $"status={graph.status}",
                GoodColor,
                70f);
            AddInfoRow(
                "MANUAL ORDER",
                "This is an authored Demo sequence; it does not claim the original event chronology.",
                WarningColor,
                64f);
            var order = 0;
            foreach (var node in graph.nodes)
            {
                var label = node.kind == "portable_ending"
                    ? "PORTABLE ENDING"
                    : string.IsNullOrEmpty(node.title_zh) ? node.id : node.title_zh;
                var detail = node.kind == "portable_ending"
                    ? "Demo-only ending after the approved friendship events"
                    : $"{node.scene_id} / object {node.object_index}";
                AddInfoRow($"{++order}. {label}", detail, node.kind == "portable_ending" ? GoodColor : InkColor, 54f);
            }
            AddInfoRow(
                "SAVE BOUNDARY",
                $"{graph.save_boundary}\nEvent completion advances and automatically saves main-route progress.",
                GoodColor,
                64f);
            AddInfoRow(
                "REPLAY ISOLATION",
                $"updates story progress = {graph.replay_updates_story_progress}\nReplay runs outside the main-route progress state.",
                GoodColor,
                64f);
            foreach (var exclusion in library.Audit.explicit_exclusions)
            {
                AddInfoRow(
                    "EXCLUDED  " + exclusion.scene_id + "/object" + exclusion.object_index,
                    exclusion.reason,
                    ErrorColor,
                    62f);
            }
            AddInfoRow(
                "USER DECISION PENDING",
                "Route remains unfrozen until the five approved objects and their manual order are accepted.",
                WarningColor,
                64f);
        }

        private void AddInfoRow(string titleValue, string detail, Color accent, float height)
        {
            var y = panelContent.sizeDelta.y;
            var row = CreateRect("Info " + titleValue, panelContent);
            PlaceTop(row, y, height, 0f, 0f);
            AddImage(row.gameObject, Color.white);
            var stripe = CreateRect("Stripe", row);
            Anchor(stripe, 0f, 0f, 0f, 1f, 0f, 0f, 4f, 0f);
            AddImage(stripe.gameObject, accent);
            var title = CreateText("Title", row, titleValue, 10, accent, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 1f, 1f, 1f, 11f, -24f, -8f, -2f);
            title.alignment = TextAnchor.MiddleLeft;
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            var description = CreateText("Detail", row, detail, 8, InkColor);
            Anchor(description.rectTransform, 0f, 0f, 1f, 1f, 11f, 5f, -8f, -26f);
            description.alignment = TextAnchor.UpperLeft;
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            description.verticalOverflow = VerticalWrapMode.Truncate;
            panelContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y + height + 2f);
        }

        private Button CreateButton(
            string name,
            Transform parent,
            string label,
            float minX,
            float minY,
            float maxX,
            float maxY,
            bool selected,
            UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(name, parent);
            Anchor(rect, minX, minY, maxX, maxY, minX == 0f ? 0f : 2f, 0f, maxX == 1f ? 0f : -2f, 0f);
            var image = AddImage(rect.gameObject, Color.white);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            var text = CreateText("Label", rect, label, 10, InkColor, FontStyle.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAnchor.MiddleCenter;
            SetButtonSelected(button, selected);
            return button;
        }

        private static void SetButtonSelected(Button button, bool selected)
        {
            if (button == null)
            {
                return;
            }
            var colors = button.colors;
            colors.normalColor = selected ? HeaderColor : Hex("E0E5E1");
            colors.highlightedColor = selected ? Hex("343C38") : Hex("CED5D0");
            colors.pressedColor = selected ? Hex("111411") : Hex("BAC3BD");
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = Hex("C7CBC8");
            button.colors = colors;
            var label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.color = selected ? Color.white : InkColor;
            }
        }

        private Text CreateText(
            string name,
            Transform parent,
            string value,
            int size,
            Color color,
            FontStyle style = FontStyle.Normal)
        {
            var rect = CreateRect(name, parent);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.raycastTarget = false;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private static float HeightFor(string text, float minimum)
        {
            var lineBreaks = string.IsNullOrEmpty(text) ? 1 : text.Count(value => value == '\n') + 1;
            var wrappedLines = string.IsNullOrEmpty(text) ? 1 : Mathf.CeilToInt(text.Length / 35f);
            return Mathf.Clamp(Mathf.Max(minimum, 34f + Mathf.Max(lineBreaks, wrappedLines) * 13f), minimum, 220f);
        }

        private static RectTransform TopRect(string name, Transform parent, float y, float height)
        {
            var rect = CreateRect(name, parent);
            PlaceTop(rect, y, height, 18f, 18f);
            return rect;
        }

        private static void PlaceTop(RectTransform rect, float y, float height, float left, float right)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2((left - right) * 0.5f, -y);
            rect.sizeDelta = new Vector2(-left - right, height);
        }

        private static Image AddImage(GameObject target, Color color)
        {
            var image = target.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var target = new GameObject(name, typeof(RectTransform));
            var rect = target.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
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

        private static void ClearChildren(Transform parent)
        {
            for (var index = parent.childCount - 1; index >= 0; index--)
            {
                Destroy(parent.GetChild(index).gameObject);
            }
        }

        private static Color Hex(string value)
        {
            ColorUtility.TryParseHtmlString("#" + value, out var color);
            return color;
        }
    }
}
