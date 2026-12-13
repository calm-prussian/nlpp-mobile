using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Responsive album paper and photo sheets. The host owns filtering and file mutations.</summary>
    public sealed class LovePlusPhotoAlbumView : MonoBehaviour
    {
        private const string Art = "LovePlusDemo/UI/Album/";
        private Font font;
        private RectTransform paper;
        private RectTransform sheet;
        private RectTransform retiring;
        private GameObject turnBlocker;
        private Button previous, next;
        private Action<LovePlusPhotoAlbumEntry> photoClicked;
        private Action<LovePlusPhotoAlbumEntry, RectTransform> moreClicked;
        private Action<Button> bindPhotoPress;
        private readonly Dictionary<string, Sprite> slicedSprites = new Dictionary<string, Sprite>();
        private Coroutine turning;
        private GameObject turnSurface;
        private Vector2 lastSize;
        private bool showPhotoMetadata = true;
        public Button DeleteButton { get; private set; }
        public Button ExportButton { get; private set; }
        public Button SearchButton { get; private set; }
        public Button BackButton { get; private set; }
        public int PageSize { get; private set; }
        public int Page { get; private set; }
        public bool IsTurning => turning != null;
        public event Action LayoutChanged;

        public void Initialize(Font textFont, Action delete, Action export, Action search, Action back,
            Action<int> turn, Action<LovePlusPhotoAlbumEntry> selected, Action<LovePlusPhotoAlbumEntry, RectTransform> actions = null,
            bool showBulkActions = true, bool showSearch = true, bool showMetadata = true, Action<Button> photoPress = null)
        {
            font = textFont; photoClicked = selected; moreClicked = actions; showPhotoMetadata = showMetadata;
            bindPhotoPress = photoPress;
            DeleteButton = Toolbar("Album Delete All", "全部删除", -84, delete);
            ExportButton = Toolbar("Album Export All", "全部导出", -14, export);
            SearchButton = Toolbar("Album Search", "搜索", 92, search, 44);
            DeleteButton.gameObject.SetActive(showBulkActions); ExportButton.gameObject.SetActive(showBulkActions);
            SearchButton.gameObject.SetActive(showSearch);
            paper = Rect("Album Book", transform, Vector2.zero, Vector2.zero);
            paper.anchorMin = Vector2.zero; paper.anchorMax = Vector2.one;
            paper.offsetMin = new Vector2(1, 36); paper.offsetMax = new Vector2(-1, showBulkActions || showSearch ? -74 : -42);
            Paper(paper);
            previous = PageButton("Album Previous Page", "上一页", -56, () => turn(-1));
            next = PageButton("Album Next Page", "下一页", -3, () => turn(1));
            BackButton = LovePlusMyroomBackButton.Create(transform, font, back);
            Canvas.ForceUpdateCanvases(); Measure();
        }

        private Button Toolbar(string name, string label, float x, Action action, float width = 62.4f)
        {
            var button = LovePlusPillButton.Create(transform, font, name, label, new Vector2(x, -54), action, new Vector2(width, 26));
            var rect = (RectTransform)button.transform; rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
            return button;
        }

        private Button PageButton(string name, string label, float right, Action action)
        {
            var button = LovePlusPillButton.Create(transform, font, name, label, new Vector2(right, 3),
                () => { if (!IsTurning) action(); }, new Vector2(50, 28));
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.right;
            rect.anchoredPosition = new Vector2(right, 3);
            return button;
        }

        private void Measure()
        {
            lastSize = ((RectTransform)transform).rect.size;
            var width = paper.rect.width - 24;
            var columns = Mathf.Clamp(Mathf.FloorToInt((width + 6) / 70), 2, 4);
            var cellWidth = (width - (columns - 1) * 6) / columns;
            var cellHeight = cellWidth * 1.12f + 8;
            var rows = Mathf.Max(1, Mathf.FloorToInt((paper.rect.height - 48 + 6) / (cellHeight + 6)));
            PageSize = rows * columns;
        }

        private void Update()
        {
            if (paper == null || IsTurning || lastSize == ((RectTransform)transform).rect.size) return;
            Measure(); LayoutChanged?.Invoke();
        }

        public void Show(IReadOnlyList<LovePlusPhotoAlbumEntry> entries, int page, string caption,
            bool animate = false, int direction = 1)
        {
            if (IsTurning) return;
            Canvas.ForceUpdateCanvases(); Measure();
            var pages = Math.Max(1, (entries.Count + PageSize - 1) / PageSize);
            page = Math.Max(0, Math.Min(page, pages - 1));
            Page = page;
            var incoming = BuildSheet(entries, page, caption);
            var old = sheet; sheet = incoming;
            if (animate && old != null && Application.isPlaying)
            {
                incoming.gameObject.AddComponent<CanvasGroup>().alpha = 0;
                retiring = old;
            }
            previous.interactable = page > 0;
            next.interactable = page < pages - 1;
            previous.transform.SetAsLastSibling(); next.transform.SetAsLastSibling();
            if (animate && old != null && Application.isPlaying)
            {
                turnBlocker = Rect("Album Turn Blocker", paper, Vector2.zero, Vector2.zero).gameObject;
                Stretch((RectTransform)turnBlocker.transform);
                turnBlocker.AddComponent<Image>().color = Color.clear;
                turning = StartCoroutine(Turn(old, incoming, direction));
            }
            else Remove(old?.gameObject);
        }

        private RectTransform BuildSheet(IReadOnlyList<LovePlusPhotoAlbumEntry> entries, int page, string caption)
        {
            var root = Rect("Album Sheet " + page, paper, Vector2.zero, Vector2.zero); Stretch(root);
            Paper(root);
            var owner = root.gameObject.AddComponent<LovePlusAlbumSheet>();
            Label(root, "Album Caption", caption, new Vector2(0, paper.rect.height / 2 - 14), new Vector2(190, 18), 8);
            var width = paper.rect.width - 24;
            var columns = Mathf.Clamp(Mathf.FloorToInt((width + 6) / 70), 2, 4);
            var cellWidth = (width - (columns - 1) * 6) / columns;
            var cellHeight = cellWidth * 1.12f + 8;
            for (var slot = 0; slot < PageSize && page * PageSize + slot < entries.Count; slot++)
            {
                var entry = entries[page * PageSize + slot];
                var center = new Vector2(-width / 2 + cellWidth / 2 + slot % columns * (cellWidth + 6),
                    paper.rect.height / 2 - 27 - cellHeight / 2 - slot / columns * (cellHeight + 6));
                var card = Rect("Album Photo " + (page * PageSize + slot), root, center, new Vector2(cellWidth, cellHeight));
                Slice(card, "Alb_Pnl4_base", new Vector4(10, 10, 10, 10));
                var date = DateTime.TryParse(entry.Record?.taken_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var taken)
                    ? taken.ToString("yyyy/MM/dd") : "日期未记录";
                if (showPhotoMetadata) Label(card, "Photo Date", date, new Vector2(-4, cellHeight / 2 - 7), new Vector2(cellWidth - 22, 11), 7);
                var area = Rect("Photo Area", card, new Vector2(0, -5), new Vector2(cellWidth - 9, cellHeight - 20));
                var loading = Label(area, "Loading", entry.IsAvailable ? "载入中…" : "无法读取", Vector2.zero, area.sizeDelta, 8);
                var image = Rect("Photo Image", area, Vector2.zero, area.sizeDelta).gameObject.AddComponent<RawImage>();
                image.raycastTarget = false; image.color = Color.clear;
                var fit = image.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                if (entry.IsAvailable)
                {
                    if (entry.ResourcePath == null) owner.Load(entry.ImagePath, image, fit, loading);
                    else
                    {
                        var texture = LovePlusResources.Load<Texture2D>(entry.ResourcePath);
                        if (texture != null) { image.texture = texture; image.color = Color.white; fit.aspectRatio = (float)texture.width / texture.height; loading.gameObject.SetActive(false); }
                        else loading.text = "无法读取";
                    }
                }
                if (entry.HasFavoriteState && entry.Record.favorite)
                    Texture("Favorite", card, "Alb_Mark00", new Vector2(-cellWidth / 2 + 3, cellHeight / 2 - 2), new Vector2(10, 15));
                var touch = card.gameObject.AddComponent<Button>(); touch.targetGraphic = card.GetComponent<Image>();
                touch.targetGraphic.raycastTarget = true;
                touch.onClick.AddListener(() => { if (!IsTurning) photoClicked(entry); });
                if (entry.IsAvailable) bindPhotoPress?.Invoke(touch);
                if (entry.Record?.is_new == true)
                {
                    var badge = Rect("Photo NEW", card, new Vector2(cellWidth / 2 - 16, -cellHeight / 2 + 12), new Vector2(30, 14));
                    badge.gameObject.AddComponent<LovePlusAlbumNewBadge>().Initialize(entry.Record.id, font,
                        LovePlusResources.Load<Texture2D>(Art + "common_icon_new_RGBA4"));
                }
                // Grow the target inward over the card, keeping the original icon size and position.
                if (moreClicked != null)
                {
                    var more = Rect("Photo More " + entry.Record?.id, card, new Vector2(cellWidth / 2 - 14, cellHeight / 2 - 14), new Vector2(28, 28));
                    more.gameObject.AddComponent<Image>().color = Color.clear;
                    var iconRect = Rect("More Icon", more, new Vector2(6, 6), new Vector2(14, 14));
                    var icon = iconRect.gameObject.AddComponent<LovePlusAlbumMoreGraphic>(); icon.raycastTarget = false;
                    var menuButton = more.gameObject.AddComponent<Button>(); menuButton.targetGraphic = icon;
                    menuButton.onClick.AddListener(() => { if (!IsTurning) moreClicked?.Invoke(entry, iconRect); });
                }
                var shade = Rect("Photo Selection Shade", card, Vector2.zero, Vector2.zero);
                shade.anchorMin = Vector2.zero;
                shade.anchorMax = Vector2.one;
                shade.offsetMin = shade.offsetMax = Vector2.zero;
                var overlay = shade.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                overlay.Configure(3);
                overlay.raycastTarget = false;
                var colors = touch.colors;
                colors.normalColor = colors.highlightedColor = Color.clear;
                colors.pressedColor = colors.selectedColor = new Color(0, 0, 0, .23f);
                touch.targetGraphic = overlay;
                touch.colors = colors;
                overlay.canvasRenderer.SetColor(Color.clear);
            }
            if (entries.Count == 0)
            {
                Label(root, "Album Empty", "没有符合条件的照片。", new Vector2(0, 0), new Vector2(200, 35), 12);
            }
            var footer = Rect("Album Footer", root, new Vector2(0, -paper.rect.height / 2 + 17), new Vector2(paper.rect.width - 20, 18));
            var blank = footer.gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            blank.texture = LovePlusResources.Load<Texture2D>(Art + "Alb_Book02");
            blank.uvRect = new Rect(50 / 336f, 1 - 80 / 256f, 50 / 336f, 30 / 256f); blank.raycastTarget = false;
            Rect("Footer Dotted Rule", footer, new Vector2(0, 8), new Vector2(paper.rect.width - 28, 1)).gameObject.AddComponent<LovePlusAlbumFooterRule>().raycastTarget = false;
            var counter = Label(footer, "Album Page Number", entries.Count == 0 ? "00 / 00" : (page + 1).ToString("00") + " / " + ((entries.Count + PageSize - 1) / PageSize).ToString("00"),
                new Vector2(0, -6), new Vector2(90, 18), 10);
            counter.color = new Color32(174, 143, 117, 255); counter.fontStyle = FontStyle.Italic;
            foreach (var side in new[] { -1, 1 })
            {
                var dots = Label(footer, "Page Dots " + side, "···", new Vector2(side * 27, -6), new Vector2(19, 18), 10);
                dots.color = counter.color; dots.fontStyle = FontStyle.Italic;
            }
            return root;
        }

        private IEnumerator Turn(RectTransform old, RectTransform incoming, int direction)
        {
            // Keep the complete old page visible until the destination has finished decoding.
            // No live thumbnail may appear part way through a curl.
            yield return null;
            while (!old.GetComponent<LovePlusAlbumSheet>().IsReady || !incoming.GetComponent<LovePlusAlbumSheet>().IsReady)
                yield return null;
            LovePlusAlbumPageTurn curl = null;
            try
            {
                var snapshot = LovePlusAlbumPageTurn.Capture(old, paper.rect.size);
                turnSurface = Rect("Album Page Curl", paper, Vector2.zero, Vector2.zero).gameObject;
                Stretch((RectTransform)turnSurface.transform);
                turnSurface.AddComponent<RectMask2D>();
                var surface = Rect("Curved Page", turnSurface.transform, Vector2.zero, Vector2.zero); Stretch(surface);
                curl = surface.gameObject.AddComponent<LovePlusAlbumPageTurn>();
                curl.Initialize(snapshot, direction);
            }
            catch (Exception error) { Debug.LogException(error); }
            if (curl != null)
            {
                old.gameObject.SetActive(false);
                incoming.GetComponent<CanvasGroup>().alpha = 1;
                turnBlocker.transform.SetAsLastSibling();
                const float duration = .44f;
                for (var elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
                {
                    curl.SetProgress(elapsed / duration); yield return null;
                }
                curl.SetProgress(1);
            }
            incoming.GetComponent<CanvasGroup>().alpha = 1;
            Remove(old.gameObject); retiring = null;
            Remove(turnSurface); turnSurface = null;
            Remove(turnBlocker); turnBlocker = null; turning = null;
        }

        private void Paper(RectTransform parent)
        {
            var background = Rect("Album Paper", parent, Vector2.zero, Vector2.zero); Stretch(background);
            Slice(background, "Alb_Book02", new Vector4(12, 8, 10, 6));
            var center = Rect("Unruled Paper", parent, Vector2.zero, Vector2.zero);
            center.anchorMin = Vector2.zero; center.anchorMax = Vector2.one;
            center.offsetMin = new Vector2(10, 10); center.offsetMax = new Vector2(-10, -10);
            var image = center.gameObject.AddComponent<LovePlusAlbumPaperFill>();
            image.texture = LovePlusResources.Load<Texture2D>(Art + "Alb_Book02");
            image.uvRect = new Rect(50 / 336f, 1 - 80 / 256f, 50 / 336f, 30 / 256f); image.raycastTarget = false;
            var edge = Rect("Original Layered Paper Edge", parent, Vector2.zero, new Vector2(-2, 5));
            edge.anchorMin = new Vector2(0, 0); edge.anchorMax = new Vector2(1, 0); edge.pivot = new Vector2(.5f, 0);
            var texture = edge.gameObject.AddComponent<RawImage>(); texture.texture = LovePlusResources.Load<Texture2D>(Art + "Alb_Book02");
            texture.uvRect = new Rect(0, 0, 1, 8 / 256f); texture.raycastTarget = false;
        }

        private void Slice(RectTransform parent, string resource, Vector4 border)
        {
            if (!slicedSprites.TryGetValue(resource, out var sprite))
            {
                var texture = LovePlusResources.Load<Texture2D>(Art + resource);
                if (texture == null) throw new InvalidOperationException("Missing original album art: " + resource);
                sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, border);
                slicedSprites.Add(resource, sprite);
            }
            var image = resource == "Alb_Pnl4_base"
                ? parent.gameObject.AddComponent<LovePlusAlbumCardImage>()
                : (LovePlusHighDefinitionUiImage)parent.gameObject.AddComponent<LovePlusHighDefinitionUiImage>();
            image.sprite = sprite; if (resource == "Alb_Pnl4_base") image.color = new Color(1, 1, 1, .65f);
            image.type = Image.Type.Sliced; image.pixelsPerUnitMultiplier = 2; image.raycastTarget = false;
        }

        private LovePlusHighDefinitionUiRawImage Texture(string name, Transform parent, string resource, Vector2 position, Vector2 size)
        {
            var image = Rect(name, parent, position, size).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            image.texture = LovePlusResources.Load<Texture2D>(Art + resource); image.raycastTarget = false; return image;
        }
        private Text Label(Transform parent, string name, string text, Vector2 position, Vector2 size, int fontSize)
        {
            var value = Rect(name, parent, position, size).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(value, font); value.text = text; value.fontSize = fontSize;
            value.color = new Color32(70, 68, 64, 255); value.alignment = TextAnchor.MiddleCenter;
            value.raycastTarget = false; value.horizontalOverflow = HorizontalWrapMode.Overflow; return value;
        }
        internal static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchoredPosition = position; rect.sizeDelta = size; return rect;
        }
        public void MarkViewed(string id)
        {
            foreach (var badge in GetComponentsInChildren<LovePlusAlbumNewBadge>(true))
                if (badge.PhotoId == id) Remove(badge.gameObject);
        }
        private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        internal static void Remove(GameObject value)
        {
            if (value == null) return; value.SetActive(false);
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
        private void OnDisable()
        {
            if (turning != null) StopCoroutine(turning);
            turning = null; Remove(turnSurface); turnSurface = null; Remove(turnBlocker); turnBlocker = null;
            Remove(retiring?.gameObject); retiring = null;
            if (sheet != null && sheet.TryGetComponent<CanvasGroup>(out var visibility)) visibility.alpha = 1;
        }
        private void OnDestroy() { foreach (var sprite in slicedSprites.Values) if (sprite != null) { if (Application.isPlaying) Destroy(sprite); else DestroyImmediate(sprite); } }
    }

    /// <summary>Remove the original four-cell guides only in original-art mode.</summary>
    public sealed class LovePlusAlbumPaperFill : RawImage
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (LovePlusHighDefinitionUi.Enabled) mesh.Clear(); else base.OnPopulateMesh(mesh);
        }
        protected override void OnEnable() { base.OnEnable(); LovePlusHighDefinitionUi.Changed += SetAllDirty; }
        protected override void OnDisable() { LovePlusHighDefinitionUi.Changed -= SetAllDirty; base.OnDisable(); }
    }

    /// <summary>Clean HD redraw of the original rounded white card, independent of bitmap scale.</summary>
    public sealed class LovePlusAlbumCardImage : LovePlusHighDefinitionUiImage
    {
        public override UnityEngine.Texture mainTexture => LovePlusHighDefinitionUi.Enabled ? Texture2D.whiteTexture : base.mainTexture;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (!LovePlusHighDefinitionUi.Enabled) { base.OnPopulateMesh(mesh); return; }
            mesh.Clear();
            var rect = rectTransform.rect;
            LovePlusRoundedMesh.Fill(mesh, new Rect(rect.xMin + 1, rect.yMin, rect.width - 1, rect.height - 1), 2.8f, new Color32(173, 159, 147, 45), .5f);
            var edge = new Rect(rect.xMin, rect.yMin + 1, rect.width - 1, rect.height - 1.5f);
            LovePlusRoundedMesh.Fill(mesh, edge, 2.8f, new Color32(221, 216, 210, 255), .3f);
            LovePlusRoundedMesh.Fill(mesh, new Rect(edge.xMin + .65f, edge.yMin + .65f, edge.width - 1.3f, edge.height - 1.3f), 2.3f, Color.white, .2f);
        }
    }

    public sealed class LovePlusAlbumSheet : MonoBehaviour
    {
        private readonly List<Texture2D> textures = new List<Texture2D>();
        private int lastDecodeFrame = -1;
        private sealed class LoadJob
        {
            internal string Path; internal RawImage Image; internal AspectRatioFitter Fit; internal Text Status; internal bool Complete;
        }
        private readonly List<LoadJob> jobs = new List<LoadJob>();
        public bool IsReady => jobs.TrueForAll(job => job.Complete);
        public void Load(string path, RawImage image, AspectRatioFitter fit, Text status)
        {
            if (Application.isPlaying)
            {
                var job = new LoadJob { Path = path, Image = image, Fit = fit, Status = status }; jobs.Add(job);
                if (gameObject.activeInHierarchy) StartCoroutine(ReadTracked(job));
            }
            else
            {
                try { Decode(File.ReadAllBytes(path), image, fit, status); }
                catch (IOException) { status.text = "无法读取"; }
            }
        }
        private IEnumerator ReadTracked(LoadJob job)
        {
            yield return Read(job.Path, job.Image, job.Fit, job.Status);
            job.Complete = true;
        }
        private void OnEnable()
        {
            if (Application.isPlaying) foreach (var job in jobs) if (!job.Complete) StartCoroutine(ReadTracked(job));
        }
        private IEnumerator Read(string path, RawImage image, AspectRatioFitter fit, Text status)
        {
            var pending = Task.Run(() =>
            {
                try { return File.ReadAllBytes(path); }
                catch (IOException) { return null; }
                catch (UnauthorizedAccessException) { return null; }
            });
            while (!pending.IsCompleted) yield return null;
            if (pending.IsFaulted) { _ = pending.Exception; status.text = "无法读取"; yield break; }
            if (pending.Result == null) { status.text = "无法读取"; yield break; }
            // Decode at most one full photograph per frame instead of stalling on an entire grid.
            while (lastDecodeFrame == Time.frameCount) yield return null;
            if (!gameObject.activeInHierarchy || image == null) yield break;
            lastDecodeFrame = Time.frameCount;
            Decode(pending.Result, image, fit, status);
        }
        private void Decode(byte[] bytes, RawImage image, AspectRatioFitter fit, Text status)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (!texture.LoadImage(bytes, true)) { if (Application.isPlaying) Destroy(texture); else DestroyImmediate(texture); status.text = "无法读取"; return; }
            textures.Add(texture); image.texture = texture; image.color = Color.white;
            fit.aspectRatio = (float)texture.width / texture.height; status.gameObject.SetActive(false);
        }
        private void OnDisable() { StopAllCoroutines(); }
        private void OnDestroy() { foreach (var texture in textures) if (texture != null) { if (Application.isPlaying) Destroy(texture); else DestroyImmediate(texture); } }
    }
}
