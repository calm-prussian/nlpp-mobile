using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace LovePlus.Demo
{
    /// <summary>Reusable full-screen map surface, selection plates, safe controls and anchored information card.
    /// Callers provide labels, coordinates, information and navigation; this view never owns gameplay state.</summary>
    public sealed partial class LovePlusTownMapView : MonoBehaviour, IPointerClickHandler
    {
        private static readonly Color Border = new Color32(186, 186, 186, 255);
        private static readonly Color Blue = new Color32(35, 181, 220, 255);
        private readonly Dictionary<Button, LovePlusRoundedRectGraphic> plates = new Dictionary<Button, LovePlusRoundedRectGraphic>();
        private readonly Dictionary<Button, Color> plateBorders = new Dictionary<Button, Color>();
        private readonly Dictionary<Button, Text> plateCosts = new Dictionary<Button, Text>();
        private readonly Dictionary<Button, RawImage> neighbourPlates = new Dictionary<Button, RawImage>();
        private readonly Dictionary<Button, int> neighbourDirections = new Dictionary<Button, int>();
        private readonly List<RectTransform> controls = new List<RectTransform>();
        private Font font;
        private RectTransform chrome;
        private RectTransform information;
        private ScrollRect informationScroll;
        private float informationFullHeight;
        private float informationMinimumHeight = InformationHeaderHeight + 30;
        private static readonly Color InformationInk = Color.black;
        private static readonly Color InformationTitleBorder = new Color32(147, 147, 147, 255);
        private const float InformationHeaderHeight = 42f;
        // Top 10% compact weather title banner; middle 80% 3D district map with soft horizon transition; bottom 10% black footer.
        public const float RegionalMapBottomAnchor = 0.10f;
        public const float RegionalMapTopAnchor = 0.90f;
        private const float HeaderSeamUnderlapUnits = 2.5f;
        private const float HeaderSeamFeatherUnits = 13.5f;
        private const float MapSeamFeatherUnits = 26f;
        private RectTransform weatherBackground;
        private RectTransform weatherForeground;
        private RectTransform weatherSeamTransition;
        private Texture2D headerSeamTexture;
        private Texture2D mapSeamTexture;
        private Button selected;
        private Rect firstTapScreenRect;
        private float lastLabelTap;
        public LovePlusTownMapPresentation Presentation { get; private set; }
        public RectTransform Surface { get; private set; }
        public event Action BlankClicked;
        public RectTransform SelectedLabel => selected != null ? (RectTransform)selected.transform : null;
        public event Action LayoutChanged;
        public bool HasInformation => information != null;

        public void CreateRegionalWeather(DateTime date, int weather, int wind)
        {
            if (weatherBackground != null) Destroy(weatherBackground.gameObject);
            if (weatherForeground != null) Destroy(weatherForeground.gameObject);
            if (weatherSeamTransition != null) Destroy(weatherSeamTransition.gameObject);
            DestroySeamTextures();
            Surface.anchorMin = new Vector2(0f, RegionalMapBottomAnchor);
            Surface.anchorMax = new Vector2(1f, RegionalMapTopAnchor);
            Surface.offsetMin = Surface.offsetMax = Vector2.zero;
            var background = weatherBackground = Rect("Regional Weather Background", transform, Vector2.zero, Vector2.zero);
            background.anchorMin = new Vector2(0f, RegionalMapTopAnchor);
            background.anchorMax = Vector2.one;
            // Extend 2.5 units behind Surface's top edge so RectMask2D subpixel anti-aliasing blends against SeamColor instead of black.
            background.offsetMin = new Vector2(0f, -HeaderSeamUnderlapUnits);
            background.offsetMax = Vector2.zero;
            background.SetAsFirstSibling();
            background.gameObject.AddComponent<RectMask2D>();
            // Parent weather foreground as child 0 of Surface so Surface's RectMask2D clips rain/snow strictly
            // to the 3D map bounds [0.10, 0.90] and keeps place pills/NPC bubbles crisp above precipitation.
            var effects = weatherForeground = Rect("Regional Weather Foreground", Surface, Vector2.zero, Vector2.zero);
            Stretch(effects);
            effects.SetAsFirstSibling();
            var cg = effects.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;
            Canvas.ForceUpdateCanvases();
            var animation = background.gameObject.AddComponent<LovePlusTownMapWeatherUi>();
            animation.Build(date, weather, wind, effects);
            CreateWeatherSeamTransitions(background, animation.SeamColor);
            EnsureWeatherForegroundOrder();
            Canvas.ForceUpdateCanvases();
            animation.Resize();
            Presentation.SetBackdropColor(Color.black);
            Presentation.ApplyAtmosphere(date, weather != 0);
        }

        public void EnsureWeatherForegroundOrder()
        {
            if (weatherForeground != null && weatherForeground.parent == Surface)
                weatherForeground.SetSiblingIndex(0);
            if (weatherSeamTransition != null && weatherSeamTransition.parent == Surface)
                weatherSeamTransition.SetSiblingIndex(weatherForeground != null && weatherForeground.parent == Surface ? 1 : 0);
        }

        private void CreateWeatherSeamTransitions(RectTransform headerRoot, Color seamColor)
        {
            // Upper feather at bottom of weather banner dissolves header clouds/rain smoothly into SeamColor,
            // holding solid SeamColor across the 2.5-unit underlap behind Surface's top subpixel edge.
            headerSeamTexture = CreateVerticalSeamTexture(seamColor, opaqueAtTop: false,
                solidSeamFraction: (HeaderSeamUnderlapUnits + 0.5f) / HeaderSeamFeatherUnits);
            var upper = Rect("Regional Weather Header Seam", headerRoot, Vector2.zero, new Vector2(0f, HeaderSeamFeatherUnits));
            upper.anchorMin = Vector2.zero;
            upper.anchorMax = new Vector2(1f, 0f);
            upper.pivot = new Vector2(0.5f, 0f);
            upper.SetAsLastSibling();
            var upperImg = upper.gameObject.AddComponent<RawImage>();
            upperImg.texture = headerSeamTexture;
            upperImg.raycastTarget = false;

            // Lower feather at top of 3D map viewport blends SeamColor softly into distant 3D rooftops
            // while remaining underneath place pills, neighbour arrows, and NPC speech bubbles.
            // Disable RectMask2D clipping on this internal top gradient so Surface's subpixel top edge never dims SeamColor.
            mapSeamTexture = CreateVerticalSeamTexture(seamColor, opaqueAtTop: true, solidSeamFraction: 0.08f);
            var lower = weatherSeamTransition = Rect("Regional Weather Map Seam", Surface, Vector2.zero, new Vector2(0f, MapSeamFeatherUnits));
            lower.anchorMin = new Vector2(0f, 1f);
            lower.anchorMax = Vector2.one;
            lower.pivot = new Vector2(0.5f, 1f);
            lower.anchoredPosition = new Vector2(0f, 1.5f);
            lower.gameObject.SetActive(false);
            var lowerImg = lower.gameObject.AddComponent<RawImage>();
            lowerImg.texture = mapSeamTexture;
            lowerImg.raycastTarget = false;
            lowerImg.maskable = false;
            lower.gameObject.SetActive(true);
            lowerImg.RecalculateClipping();
        }

        private static Texture2D CreateVerticalSeamTexture(Color seamColor, bool opaqueAtTop, float solidSeamFraction)
        {
            const int steps = 64;
            var tex = new Texture2D(1, steps, TextureFormat.RGBA32, false)
            {
                name = opaqueAtTop ? "TownMapSeamLower" : "TownMapSeamUpper",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var rampSpan = Mathf.Max(0.01f, 1f - solidSeamFraction);
            var pixels = new Color[steps];
            for (var y = 0; y < steps; y++)
            {
                var v = y / (float)(steps - 1);
                var distFromOuter = opaqueAtTop ? v : 1f - v;
                var towardSeam = Mathf.Clamp01(distFromOuter / rampSpan);
                var c = seamColor;
                c.a = Mathf.Pow(towardSeam, 1.85f);
                pixels[y] = c;
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private void DestroySeamTextures()
        {
            if (headerSeamTexture != null) { Destroy(headerSeamTexture); headerSeamTexture = null; }
            if (mapSeamTexture != null) { Destroy(mapSeamTexture); mapSeamTexture = null; }
        }

        public void Build(Font fallbackFont, Action back, Action continueReview = null)
        {
            var background = GetComponent<Image>() ?? gameObject.AddComponent<Image>();
            background.color = Color.black;
            font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/LovePlusMailSC-Regular") ?? fallbackFont;
            Surface = Rect("Town Map Viewport", transform, Vector2.zero, Vector2.zero);
            Stretch(Surface); Surface.gameObject.AddComponent<RectMask2D>();
            Surface.gameObject.AddComponent<RawImage>().color = Color.black;
            Presentation = Surface.gameObject.AddComponent<LovePlusTownMapPresentation>();
            Presentation.BlankClicked += ClearSelection;
            chrome = Rect("Map Safe Controls", transform, Vector2.zero, Vector2.zero);
            Stretch(chrome); chrome.gameObject.AddComponent<LovePlusSafeArea>();
            var button = LovePlusTexturedButton.CreateArced(chrome, font, "Town Map Back", "返回",
                Vector2.zero, arcOnRight: true, onClick: back);
            var backRect = (RectTransform)button.transform;
            backRect.anchorMin = backRect.anchorMax = backRect.pivot = Vector2.zero;
            controls.Add((RectTransform)button.transform);
            if (continueReview != null)
            {
                var next = LovePlusTexturedButton.CreateArced(chrome, font, "Continue Place", "继续",
                    Vector2.zero, arcOnRight: false, onClick: continueReview);
                var rect = (RectTransform)next.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
                rect.anchoredPosition = Vector2.zero;
                controls.Add(rect);
            }
        }

        public Button CreateLabel(Transform parent, string title, bool isNew, bool area, Action action,
            int placeKind = 0, int? activeCost = null)
        {
            var size = new Vector2(94, 18);
            var border = area ? Border : (Color)NativePlaceBorders[placeKind];
            var root = Rect("Town Map Label", parent, Vector2.zero, size + new Vector2(4, 10));
            var hit = root.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            var face = Rect("Label Plate", root, Vector2.zero, size).gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            face.color = Color.white; face.ConfigureBorder(size.y / 2, 2, border); face.raycastTarget = false;
            var label = Label(root, "Label", title, new Vector2(isNew ? -8 : 0, 0), new Vector2(size.x - (isNew ? 25 : 10), size.y - 3), 9);
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 7; label.resizeTextMaxSize = 9;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (isNew)
            {
                var badge = Label(root, "New", "NEW", new Vector2(size.x / 2 - 13, 0), new Vector2(22, 14), 6);
                badge.color = new Color32(219, 83, 78, 255);
            }
            var button = root.gameObject.AddComponent<Button>(); button.targetGraphic = face;
            button.transition = Selectable.Transition.None; plates.Add(button, face); plateBorders.Add(button, border);
            if (activeCost.HasValue)
            {
                var cost = LovePlusMyroomListStyle.Label(root, font, "Outing Active Cost",
                    $"{-activeCost.Value:+0;-0;0}", new Vector2(size.x / 2 - 9, size.y / 2),
                    new Vector2(23, 16), 11, new Color32(63, 141, 208, 255));
                cost.fontStyle = FontStyle.Bold;
                cost.gameObject.SetActive(false);
                plateCosts.Add(button, cost);
            }
            var relay = root.gameObject.AddComponent<LovePlusTownMapTouchRelay>(); relay.Presentation = Presentation;
            button.onClick.AddListener(() =>
            {
                if (button == null || !button.IsActive() || !Presentation.CanActivate) return;
                Select(button); action?.Invoke();
            });
            return button;
        }

        public Button CreateNeighbourLabel(Transform parent, string title, int direction, Action action)
        {
            if (direction < 0 || direction > 3) throw new ArgumentOutOfRangeException(nameof(direction));
            var root = Rect("Town Map Neighbour " + direction, parent, Vector2.zero, new Vector2(94, 28));
            var hit = root.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            // Full original canvas keeps all four directional tips and their text baseline.
            var art = MapTexture(root, "Neighbour Plate", "B_M_AreaChange_Off0" + (direction + 1), Vector2.zero, new Vector2(94, 54));
            var text = Label(root, "Neighbour Name", title, Vector2.zero, new Vector2(66, 16), 9);
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 7; text.resizeTextMaxSize = 9;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var button = root.gameObject.AddComponent<Button>(); button.transition = Selectable.Transition.None;
            neighbourPlates.Add(button, art);
            neighbourDirections.Add(button, direction);
            var relay = root.gameObject.AddComponent<LovePlusTownMapTouchRelay>(); relay.Presentation = Presentation;
            button.onClick.AddListener(() =>
            {
                if (button == null || !button.IsActive() || !Presentation.CanActivate) return;
                Select(button); action?.Invoke();
            });
            return button;
        }

        private void Select(Button button)
        {
            selected = button;
            if (button != null)
            {
                var corners = new Vector3[4]; ((RectTransform)button.transform).GetWorldCorners(corners);
                var canvas = GetComponentInParent<Canvas>();
                var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                var min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
                var max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
                firstTapScreenRect = UnityEngine.Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                lastLabelTap = Time.unscaledTime;
            }
            foreach (var pair in plates)
                if (pair.Value != null) pair.Value.ConfigureBorder(pair.Value.rectTransform.rect.height / 2, 2, pair.Key == button ? Blue : plateBorders[pair.Key]);
            foreach (var pair in plateCosts)
                if (pair.Value != null) pair.Value.gameObject.SetActive(pair.Key == button);
            foreach (var pair in neighbourPlates)
                if (pair.Value != null)
                {
                    var direction = neighbourDirections[pair.Key];
                    pair.Value.texture = LovePlusResources.Load<Texture2D>(MapArt + "B_M_AreaChange_" + (pair.Key == button ? "On0" : "Off0") + (direction + 1));
                }
        }

        public void ShowInformation(string title, IReadOnlyList<string> names)
            => BuildInformation(title, names, false, 0, 0, null, -1, false);

        public void ShowPlaceInformation(string title, IReadOnlyList<string> descriptions, int? level, int progress, int[] attributes,
            int recommendedAbility = -1, bool specialMood = false)
            => BuildInformation(title, descriptions, true, level, progress, attributes, recommendedAbility, specialMood);

        private void BuildInformation(string title, IReadOnlyList<string> names, bool place, int? level, int progress, int[] attributes,
            int recommendedAbility, bool specialMood)
        {
            RemoveInformation();
            var width = Mathf.Min(224, chrome.rect.width - 12);
            var bodyWidth = width - 20;
            const float lineHeight = 18;
            var footerHeight = place ? 82 : 0;
            informationMinimumHeight = InformationHeaderHeight + footerHeight + 30;
            information = Rect("Town Map Information Card", chrome, Vector2.zero, new Vector2(width, 100));
            var background = information.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            background.ConfigureBorder(6, 3, Border); background.color = Color.white;
            information.gameObject.AddComponent<CanvasGroup>().alpha = 1;
            var patternRect = Rect("Information Grid", information, Vector2.zero, Vector2.zero);
            Stretch(patternRect); patternRect.offsetMin = new Vector2(4, 4); patternRect.offsetMax = new Vector2(-4, -InformationHeaderHeight);
            var pattern = patternRect.gameObject.AddComponent<LovePlusCameraChoiceGridGraphic>();
            pattern.Configure(new Color32(232, 232, 232, 255)); pattern.raycastTarget = false;
            var heading = Rect("Information Title Frame", information, new Vector2(0, -21), new Vector2(width - 24, 26));
            heading.anchorMin = heading.anchorMax = new Vector2(.5f, 1);
            var headingFrame = heading.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            headingFrame.ConfigureBorder(10, 2, InformationTitleBorder); headingFrame.color = Color.white; headingFrame.raycastTarget = false;
            Label(heading, "Information Title", title, Vector2.zero, new Vector2(width - 38, 22), 11).color = InformationInk;
            var viewport = Rect("Information Viewport", information, Vector2.zero, Vector2.zero);
            Stretch(viewport); viewport.offsetMin = new Vector2(10, 8 + footerHeight); viewport.offsetMax = new Vector2(-10, -InformationHeaderHeight - (place ? 8 : 4));
            viewport.gameObject.AddComponent<RectMask2D>();
            var touch = viewport.gameObject.AddComponent<Image>(); touch.color = Color.clear;
            var content = Rect("Information Items", viewport, Vector2.zero, new Vector2(bodyWidth, lineHeight));
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1); content.anchoredPosition = Vector2.zero;
            var bodyHeight = 0f;
            foreach (var name in names)
            {
                var value = place ? name : "【" + name.Replace("\r", "").Replace("\n", "") + "】";
                var text = Label(content, "Place " + name, value, Vector2.zero, new Vector2(bodyWidth, lineHeight), 10);
                text.color = InformationInk; text.horizontalOverflow = place ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
                var tokenWidth = text.preferredWidth;
                if (!place && tokenWidth > bodyWidth)
                {
                    text.fontSize = Mathf.Max(6, Mathf.FloorToInt(10 * bodyWidth / tokenWidth));
                }
                var rowHeight = place ? Mathf.Max(lineHeight, text.preferredHeight + 4) : lineHeight;
                var rect = text.rectTransform; rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
                rect.anchoredPosition = new Vector2(0, -bodyHeight); rect.sizeDelta = new Vector2(bodyWidth, rowHeight);
                text.alignment = place ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
                bodyHeight += rowHeight;
            }
            if (recommendedAbility >= 0)
            {
                var label = Label(content, "Recommended Ability", "推荐男友力", new Vector2(-bodyWidth / 2 + 44, 24),
                    new Vector2(88, 16), 11);
                label.color = InformationInk; label.alignment = TextAnchor.MiddleLeft;
                LovePlusTownMapStatusUi.CreateRecommendedAbility(content, font, new Vector2(-bodyWidth / 2 + 21, -10), recommendedAbility);
                bodyHeight = 64;
            }
            bodyHeight = Mathf.Max(place ? 64 : lineHeight, bodyHeight);
            content.sizeDelta = new Vector2(bodyWidth, bodyHeight);
            informationFullHeight = InformationHeaderHeight + (place ? 16 : 12) + bodyHeight + footerHeight;
            if (place) CreatePlaceFooter(information, width, level, progress, attributes, specialMood);
            informationScroll = viewport.gameObject.AddComponent<ScrollRect>();
            informationScroll.content = content; informationScroll.viewport = viewport;
            informationScroll.horizontal = false; informationScroll.movementType = ScrollRect.MovementType.Clamped;
            Canvas.ForceUpdateCanvases();
            PositionInformation(); LayoutChanged?.Invoke();
        }

        private void PositionInformation()
        {
            if (information == null || selected == null) return;
            var face = plates.TryGetValue(selected, out var plate) ? plate.rectTransform : (RectTransform)selected.transform;
            var anchor = RectIn(face, chrome);
            var safe = chrome.rect;
            var bounds = UnityEngine.Rect.MinMaxRect(safe.xMin + 6, safe.yMin + 34, safe.xMax - 6, safe.yMax - 6);
            const float gap = 6;
            var below = anchor.yMin - gap - bounds.yMin;
            var above = bounds.yMax - anchor.yMax - gap;
            var useBelow = informationFullHeight <= below || (informationFullHeight > above && below >= above);
            var available = Mathf.Max(informationMinimumHeight, useBelow ? below : above);
            var height = Mathf.Min(informationFullHeight, available, bounds.height);
            information.sizeDelta = new Vector2(Mathf.Min(224, bounds.width), height);
            var y = useBelow ? anchor.yMin - gap - height / 2 : anchor.yMax + gap + height / 2;
            var half = information.sizeDelta / 2;
            information.anchoredPosition = new Vector2(Mathf.Clamp(anchor.center.x, bounds.xMin + half.x, bounds.xMax - half.x),
                Mathf.Clamp(y, bounds.yMin + half.y, bounds.yMax - half.y));
            // Only an unusually long card in a short viewport needs its own body scroll; the map stays fixed.
            informationScroll.enabled = height + .1f < informationFullHeight;
        }

        private void LateUpdate()
        {
            UpdateRegionControlMotion();
            if (information == null) return;
            if (selected != null && !selected.gameObject.activeInHierarchy && Presentation.IsFocusing)
            { information.gameObject.SetActive(false); return; }
            if (selected == null || !selected.gameObject.activeInHierarchy) { RemoveInformation(); return; }
            information.gameObject.SetActive(true);
            PositionInformation();
        }

        public void ClearSelection()
        {
            RemoveInformation(); Select(null); LayoutChanged?.Invoke(); BlankClicked?.Invoke();
        }

        public void Highlight(Button button)
        {
            RemoveInformation(); Select(button); LayoutChanged?.Invoke();
        }

        private void RemoveInformation()
        {
            if (information == null) return;
            information.gameObject.SetActive(false);
            Destroy(information.gameObject); information = null; informationScroll = null;
        }

        public Rect MarkerBounds
        {
            get
            {
                var safe = Relative(chrome);
                var surf = Surface.rect;
                return UnityEngine.Rect.MinMaxRect(
                    Mathf.Max(safe.xMin, surf.xMin) + 4f,
                    Mathf.Max(safe.yMin + 34f, surf.yMin + 5f),
                    Mathf.Min(safe.xMax, surf.xMax) - 4f,
                    Mathf.Min(safe.yMax, surf.yMax) - 5f);
            }
        }
        public IReadOnlyList<Rect> ReservedAreas()
        {
            var result = new List<Rect>();
            var surf = Surface.rect;
            foreach (var control in controls)
            {
                if (control == null || !control.gameObject.activeInHierarchy) continue;
                var rel = Relative(control);
                if (rel.Overlaps(surf)) result.Add(rel);
            }
            // The card overlays the map; opening it must not move the region under a double tap.
            return result;
        }
        private Rect Relative(RectTransform rect) => RectIn(rect, Surface);
        private static Rect RectIn(RectTransform rect, RectTransform parent)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var corner in corners)
            {
                var point = (Vector2)parent.InverseTransformPoint(corner);
                min = Vector2.Min(min, point); max = Vector2.Max(max, point);
            }
            return UnityEngine.Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
        private Text Label(Transform parent, string name, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var text = Rect(name, parent, position, size).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font); text.text = value; text.fontSize = fontSize; text.color = new Color32(51, 57, 58, 255);
            text.alignment = TextAnchor.MiddleCenter; text.alignByGeometry = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate; text.raycastTarget = false;
            return text;
        }
        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchoredPosition = position; rect.sizeDelta = size;
            return rect;
        }
        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        public void OnPointerClick(PointerEventData data)
        {
            // If the first tap opens a card over the same label, its second tap still enters that region.
            if (information != null && selected != null && Time.unscaledTime - lastLabelTap < .5f &&
                firstTapScreenRect.Contains(data.position) && Presentation.CanActivate)
                selected.onClick.Invoke();
        }
        private void OnEnable()
        {
            if (Presentation != null) Presentation.BlankClicked += ClearSelection;
        }
        private void OnDisable()
        {
            StopRegionControlMotion();
            ClosePlaceList();
            if (Presentation != null) Presentation.BlankClicked -= ClearSelection;
        }

        private void OnDestroy()
        {
            DestroySeamTextures();
        }
    }
}
