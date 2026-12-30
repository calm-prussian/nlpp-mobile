using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Full Communication -> Meishi (通信 -> 名刺, 0x09 / 0x0e..0x11) UI:
    /// - 161 / 156 / 158 heroine card base mounts (with animated 30-frame Kira/Foil holographic shine)
    /// - 5-tab .sealdat sticker palette (T / P / C / H / A), 50%/75%/100% scale, free drag-and-drop (25 budget)
    /// - Front/Back card flip with favorite photo attachment from LovePlusPhotoAlbum
    /// - 200-card Friend Binder (max 100 locked) & 47-Prefecture collection tracker ("I Love 日本！")
    /// - LPC1:... Base64 share-code / .lpcard exchange & read-only 3DS ExtData (LP_NET_MY_CARD / LP_NET_CARD) import.
    /// </summary>
    public sealed class LovePlusMeishiUi : MonoBehaviour
    {
        private enum Page
        {
            CommHub = 0,
            CardEditor = 1,
            CardBinder = 2,
            PrefectureMap = 3,
            CardExchange = 4,
        }

        [Serializable]
        private sealed class PackedImageEntry
        {
            public string id;
            public string pack;
            public long offset;
            public int length;
            [NonSerialized] public string folder;
        }

        [Serializable]
        private sealed class PackedImageIndex
        {
            public PackedImageEntry[] entries;
        }

        private static readonly string[] GirlNames = { "高嶺 愛花", "小早川 凛子", "姉ヶ崎 寧々" };
        private static readonly string[] BloodLabels = { "A型", "B型", "O型", "AB型" };
        private static readonly string[] TabLabels = { "T:文字", "P:图标", "C:Q版", "H:立绘", "A:追加" };
        private static readonly int[] ScaleChoices = { 75, 50, 100 };

        private static readonly object ImageIndexLock = new object();
        private static string indexedRomRoot;
        private static Dictionary<string, PackedImageEntry> subpathEntries;

        private readonly Dictionary<string, Texture2D> loadedTextures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private Font uiFont;
        private LovePlusMeishiStore store;
        private LovePlusJsonSaveStore saveStore;
        private Func<string, LovePlusPhotoAlbum> resolveSlotAlbum;
        private Action onSyncSpecialItems;
        private Action onBackToTitle;

        private RectTransform contentRoot;
        private Page currentPage = Page.CommHub;
        private string statusMessage = string.Empty;

        // Editor state
        private int activeSlotIndex; // 0..5 -> save01..save06
        private LovePlusMeishiCard editingCard;
        private byte[] editingPhotoBytes;
        private bool showingBackSide;
        private int activePaletteTab;
        private int activePalettePage;
        private int activeScaleChoiceIndex;
        private int selectedPlacedStickerIndex = -1;

        // Binder state
        private int binderSelectedIndex;
        private bool binderShowingBackSide;
        private int prefecturePage;
        private string shareCodeInputValue = string.Empty;

        // Kira holographic 30-frame sparkle animation
        private RawImage activeKiraOverlay;
        private float kiraAnimTimer;
        private int kiraFrame = 1;

        public bool IsVisible => gameObject.activeSelf;
        public LovePlusMeishiStore Store => store;

        public static LovePlusMeishiUi Create(
            Transform parent,
            Font font,
            LovePlusMeishiStore meishiStore,
            LovePlusJsonSaveStore jsonSaveStore,
            Func<string, LovePlusPhotoAlbum> slotAlbumResolver,
            Action syncSpecialItems,
            Action backToTitle)
        {
            var root = new GameObject("Meishi Communication UI", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(parent, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color(0.94f, 0.96f, 0.99f, 0.97f);

            var ui = root.AddComponent<LovePlusMeishiUi>();
            ui.uiFont = font;
            ui.store = meishiStore;
            ui.saveStore = jsonSaveStore;
            ui.resolveSlotAlbum = slotAlbumResolver;
            ui.onSyncSpecialItems = syncSpecialItems;
            ui.onBackToTitle = backToTitle;

            var panelObj = new GameObject("Meishi Content", typeof(RectTransform));
            panelObj.transform.SetParent(root.transform, false);
            ui.contentRoot = (RectTransform)panelObj.transform;
            ui.contentRoot.anchorMin = new Vector2(0.5f, 0.5f);
            ui.contentRoot.anchorMax = new Vector2(0.5f, 0.5f);
            ui.contentRoot.sizeDelta = new Vector2(228f, 350f);

            root.SetActive(false);
            return ui;
        }

        public void ShowHub(string initialStatus = null)
        {
            currentPage = Page.CommHub;
            if (!string.IsNullOrEmpty(initialStatus))
                statusMessage = initialStatus;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Render();
        }

        public void Hide()
        {
            activeKiraOverlay = null;
            ReleaseLoadedTextures();
            gameObject.SetActive(false);
        }

        public void CloseToTitle()
        {
            Hide();
            onBackToTitle?.Invoke();
        }

        private void OnDestroy()
        {
            ReleaseLoadedTextures();
        }

        private void Update()
        {
            if (activeKiraOverlay == null || !activeKiraOverlay.gameObject.activeInHierarchy)
                return;
            kiraAnimTimer += Time.unscaledDeltaTime;
            if (kiraAnimTimer < 0.08f)
                return;
            kiraAnimTimer = 0f;
            kiraFrame = (kiraFrame % 30) + 1;
            var tex = TryLoadRomExCardTexture(LovePlusMeishiCatalog.GetKiraSparkleFrameSubpath(kiraFrame));
            if (tex != null)
                activeKiraOverlay.texture = tex;
        }

        private void Render()
        {
            if (contentRoot == null) return;
            activeKiraOverlay = null;
            for (var i = contentRoot.childCount - 1; i >= 0; i--)
                Destroy(contentRoot.GetChild(i).gameObject);

            var frame = LovePlusWindowFrame.Create(
                contentRoot,
                "Meishi Main Frame",
                LovePlusWindowStyle.TelephonePlus,
                Vector2.zero,
                new Vector2(226f, 344f));
            var body = frame.transform;

            switch (currentPage)
            {
                case Page.CommHub:
                    RenderCommHub(body);
                    break;
                case Page.CardEditor:
                    RenderCardEditor(body);
                    break;
                case Page.CardBinder:
                    RenderCardBinder(body);
                    break;
                case Page.PrefectureMap:
                    RenderPrefectureMap(body);
                    break;
                case Page.CardExchange:
                    RenderCardExchange(body);
                    break;
            }
        }

        private void RenderCommHub(Transform body)
        {
            CreateLabel(body, "Header", "通信・名刺ホーム (0x09 / 0x0e)",
                new Vector2(0f, 152f), new Vector2(210f, 20f), 11, FontStyle.Bold);

            var binderCount = store.GetFriendBinder().Count;
            var prefCount = store.CollectedPrefectureCount;
            CreateLabel(body, "Summary",
                $"名刺帳：{binderCount}/{LovePlusMeishiStore.MaxBinderCards} 枚　全国都道府県：{prefCount}/47" +
                (prefCount >= 47 ? " ★I Love 日本！" : string.Empty),
                new Vector2(0f, 128f), new Vector2(210f, 18f), 8, FontStyle.Bold);

            CreateButton(body, "Open Card Editor", "名刺作成・シール編集 (155+台紙・25枚予算)",
                new Vector2(0f, 92f), new Vector2(198f, 28f), () =>
                {
                    LoadOrInitSlotSelfCard(activeSlotIndex);
                    showingBackSide = false;
                    currentPage = Page.CardEditor;
                    Render();
                });

            CreateButton(body, "Open Card Binder", $"名刺帳を見る ({binderCount} / {LovePlusMeishiStore.MaxBinderCards})",
                new Vector2(0f, 56f), new Vector2(198f, 28f), () =>
                {
                    binderSelectedIndex = 0;
                    binderShowingBackSide = false;
                    currentPage = Page.CardBinder;
                    Render();
                });

            CreateButton(body, "Open Card Exchange", "名刺交換・コード共有・3DSインポート",
                new Vector2(0f, 20f), new Vector2(198f, 28f), () =>
                {
                    LoadOrInitSlotSelfCard(activeSlotIndex);
                    currentPage = Page.CardExchange;
                    Render();
                });

            CreateButton(body, "Open Prefecture Collection", $"全国47都道府県コレクション ({prefCount} / 47)",
                new Vector2(0f, -16f), new Vector2(198f, 26f), () =>
                {
                    prefecturePage = 0;
                    currentPage = Page.PrefectureMap;
                    Render();
                });

            // Explicitly unsupported local wireless modes per project scope
            CreateButton(body, "Girl Talk Notice", "カノジョ通信 (非対応案内)",
                new Vector2(-50f, -52f), new Vector2(96f, 22f), () =>
                {
                    statusMessage = "「カノジョ通信」はモバイル版では非対応です。名刺作成・交換をご利用ください。";
                    Render();
                });
            CreateButton(body, "Puzzle Vs Notice", "通信対戦 (非対応案内)",
                new Vector2(50f, -52f), new Vector2(96f, 22f), () =>
                {
                    statusMessage = "「通信対戦」はモバイル版では非対応です。一人用ぱずるだまはゲーム内から遊べます。";
                    Render();
                });

            if (!string.IsNullOrWhiteSpace(statusMessage))
                CreateLabel(body, "Status", statusMessage, new Vector2(0f, -90f), new Vector2(204f, 34f), 8);

            CreateButton(body, "Meishi Back Title", "返回标题",
                new Vector2(0f, -126f), new Vector2(110f, 22f), CloseToTitle);
        }

        private void RenderCardEditor(Transform body)
        {
            var slotId = $"save{activeSlotIndex + 1:00}";
            var totalMounts = LovePlusMeishiCatalog.GetTotalMountCount(editingCard.GirlId);
            var mount = LovePlusMeishiCatalog.GetMount(editingCard.GirlId, editingCard.MountNumber);

            CreateButton(body, "Cycle Slot", $"槽:{activeSlotIndex + 1}",
                new Vector2(-84f, 152f), new Vector2(44f, 18f), () =>
                {
                    activeSlotIndex = (activeSlotIndex + 1) % LovePlusJsonSaveStore.StorySlotCount;
                    LoadOrInitSlotSelfCard(activeSlotIndex);
                    Render();
                });
            CreateLabel(body, "Editor Header",
                $"{GirlNames[editingCard.GirlId]} 台紙 {mount.Code} ({editingCard.PlacedStickers.Count}/{LovePlusMeishiStore.MaxStickersPerCard})",
                new Vector2(-4f, 152f), new Vector2(112f, 18f), 8, FontStyle.Bold);
            CreateButton(body, "Flip Side", showingBackSide ? "裏面▶表面" : "表面▶裏面",
                new Vector2(78f, 152f), new Vector2(54f, 18f), () =>
                {
                    showingBackSide = !showingBackSide;
                    Render();
                });

            // 152 x 152 card preview (maps -200..+200 -> -76..+76)
            RenderCardVisual(body, editingCard, editingPhotoBytes, new Vector2(0f, 62f), 152f, showingBackSide, editable: !showingBackSide);

            if (!showingBackSide)
            {
                // Mount switcher & Heroine switcher
                CreateButton(body, "Prev Mount", "◀台紙", new Vector2(-78f, -24f), new Vector2(48f, 18f), () =>
                {
                    editingCard.MountNumber = (ushort)(editingCard.MountNumber <= 1 ? totalMounts : editingCard.MountNumber - 1);
                    Render();
                });
                CreateButton(body, "Jump Kira Mount", mount.IsKiraFoil ? "キラ台紙★" : "通常→キラ",
                    new Vector2(-24f, -24f), new Vector2(56f, 18f), () =>
                    {
                        var normalCount = LovePlusMeishiCatalog.GetNormalMountCount(editingCard.GirlId);
                        editingCard.MountNumber = (ushort)(mount.IsKiraFoil ? 1 : normalCount + 1);
                        Render();
                    });
                CreateButton(body, "Next Mount", "台紙▶", new Vector2(30f, -24f), new Vector2(48f, 18f), () =>
                {
                    editingCard.MountNumber = (ushort)(editingCard.MountNumber >= totalMounts ? 1 : editingCard.MountNumber + 1);
                    Render();
                });
                CreateButton(body, "Cycle Girl", "彼女切替", new Vector2(82f, -24f), new Vector2(48f, 18f), () =>
                {
                    editingCard.GirlId = (editingCard.GirlId + 1) % 3;
                    editingCard.MountNumber = 1;
                    Render();
                });

                // 5-tab .sealdat sticker palette
                for (var t = 0; t < TabLabels.Length; t++)
                {
                    var tabIdx = t;
                    CreateButton(body, $"Seal Tab {t}", TabLabels[t],
                        new Vector2(-82f + t * 41f, -45f), new Vector2(40f, 17f), () =>
                        {
                            activePaletteTab = tabIdx;
                            activePalettePage = 0;
                            Render();
                        }, activePaletteTab == tabIdx);
                }

                // Unique seal keys for active tab
                var targetScale = ScaleChoices[activeScaleChoiceIndex];
                var tabItems = LovePlusMeishiCatalog.GetPaletteForGirl(editingCard.GirlId)
                    .Where(e => e.CategoryTab == activePaletteTab)
                    .Select(e => e.SealKey)
                    .Distinct()
                    .ToArray();
                const int pageSize = 4;
                var totalPages = Math.Max(1, (tabItems.Length + pageSize - 1) / pageSize);
                activePalettePage = Math.Clamp(activePalettePage, 0, totalPages - 1);

                CreateButton(body, "Prev Seal Page", "◀", new Vector2(-92f, -72f), new Vector2(22f, 28f), () =>
                {
                    activePalettePage = (activePalettePage - 1 + totalPages) % totalPages;
                    Render();
                });

                for (var s = 0; s < pageSize; s++)
                {
                    var itemIdx = activePalettePage * pageSize + s;
                    if (itemIdx >= tabItems.Length) break;
                    var sealKey = tabItems[itemIdx];
                    var label = sealKey <= 4 ? $"P{sealKey + 1}" : $"#{sealKey % 1000:00}";
                    var btn = CreateButton(body, $"Add Seal {sealKey}", label,
                        new Vector2(-54f + s * 36f, -72f), new Vector2(34f, 28f), () => PlaceStickerOnCard(sealKey, targetScale));
                    var subpath = LovePlusMeishiCatalog.ResolveStickerImageSubpath(sealKey);
                    var tex = !string.IsNullOrEmpty(subpath) ? TryLoadRomExCardTexture(subpath) : null;
                    if (tex != null)
                    {
                        var iconGo = new GameObject("Sticker Thumb", typeof(RectTransform), typeof(RawImage));
                        iconGo.transform.SetParent(btn.transform, false);
                        ((RectTransform)iconGo.transform).sizeDelta = new Vector2(24f, 22f);
                        var ri = iconGo.GetComponent<RawImage>();
                        ri.texture = tex;
                        ri.raycastTarget = false;
                    }
                }

                CreateButton(body, "Next Seal Page", "▶", new Vector2(92f, -72f), new Vector2(22f, 28f), () =>
                {
                    activePalettePage = (activePalettePage + 1) % totalPages;
                    Render();
                });

                // Scale & Delete Selected Sticker controls
                CreateButton(body, "Cycle Scale", $"倍率:{targetScale}%",
                    new Vector2(-66f, -101f), new Vector2(68f, 18f), () =>
                    {
                        activeScaleChoiceIndex = (activeScaleChoiceIndex + 1) % ScaleChoices.Length;
                        if (selectedPlacedStickerIndex >= 0 && selectedPlacedStickerIndex < editingCard.PlacedStickers.Count)
                            editingCard.PlacedStickers[selectedPlacedStickerIndex].ScalePercent = ScaleChoices[activeScaleChoiceIndex];
                        Render();
                    });
                CreateButton(body, "Remove Selected Sticker", "選択削除",
                    new Vector2(4f, -101f), new Vector2(62f, 18f), () =>
                    {
                        if (selectedPlacedStickerIndex >= 0 && selectedPlacedStickerIndex < editingCard.PlacedStickers.Count)
                        {
                            editingCard.PlacedStickers.RemoveAt(selectedPlacedStickerIndex);
                            selectedPlacedStickerIndex = editingCard.PlacedStickers.Count - 1;
                            Render();
                        }
                    });
                CreateButton(body, "Clear All Stickers", "全剥がし",
                    new Vector2(70f, -101f), new Vector2(60f, 18f), () =>
                    {
                        editingCard.PlacedStickers.Clear();
                        selectedPlacedStickerIndex = -1;
                        Render();
                    });
            }
            else
            {
                // Back-side profile, prefecture, and favorite photo controls
                var prefName = LovePlusMeishiCatalog.PrefectureNamesJa[Math.Clamp((int)editingCard.PrefectureIndex, 0, 46)];
                CreateButton(body, "Prev Pref", "◀県", new Vector2(-80f, -26f), new Vector2(42f, 19f), () =>
                {
                    editingCard.PrefectureIndex = (byte)((editingCard.PrefectureIndex + 46) % 47);
                    Render();
                });
                CreateLabel(body, "Pref Label", $"出身:{prefName}", new Vector2(-12f, -26f), new Vector2(88f, 19f), 9, FontStyle.Bold);
                CreateButton(body, "Next Pref", "県▶", new Vector2(54f, -26f), new Vector2(42f, 19f), () =>
                {
                    editingCard.PrefectureIndex = (byte)((editingCard.PrefectureIndex + 1) % 47);
                    Render();
                });
                CreateButton(body, "Toggle HN", editingCard.UseHandleName ? "HN表示" : "氏名表示",
                    new Vector2(92f, -26f), new Vector2(32f, 19f), () =>
                    {
                        editingCard.UseHandleName = !editingCard.UseHandleName;
                        Render();
                    });

                CreateButton(body, "Attach Album Photo", "お気に入り写真添付",
                    new Vector2(-46f, -52f), new Vector2(108f, 20f), () => AttachFavoritePhotoFromSlot(slotId));
                CreateButton(body, "Clear Photo", "写真解除",
                    new Vector2(60f, -52f), new Vector2(80f, 20f), () =>
                    {
                        editingPhotoBytes = null;
                        editingCard.HasAttachedPhoto = false;
                        Render();
                    });

                CreateInputField(body, "Self Intro Input", editingCard.SelfIntroduction,
                    new Vector2(0f, -80f), new Vector2(202f, 20f),
                    val => editingCard.SelfIntroduction = val ?? string.Empty);
            }

            CreateButton(body, "Save Meishi", "名刺を保存",
                new Vector2(-52f, -126f), new Vector2(96f, 22f), () =>
                {
                    store.SaveSelfCard(slotId, editingCard, editingPhotoBytes);
                    onSyncSpecialItems?.Invoke();
                    statusMessage = $"已保存存档 {activeSlotIndex + 1} 的名片（贴纸 {editingCard.PlacedStickers.Count}/25）。";
                    currentPage = Page.CommHub;
                    Render();
                });
            CreateButton(body, "Cancel Editor", "戻る",
                new Vector2(54f, -126f), new Vector2(92f, 22f), () =>
                {
                    currentPage = Page.CommHub;
                    Render();
                });
        }

        private void RenderCardBinder(Transform body)
        {
            var cards = store.GetFriendBinder();
            CreateLabel(body, "Header", $"名刺帳 ({cards.Count} / {LovePlusMeishiStore.MaxBinderCards} 枚)",
                new Vector2(0f, 152f), new Vector2(210f, 20f), 11, FontStyle.Bold);

            if (cards.Count == 0)
            {
                CreateLabel(body, "Empty Binder",
                    "名刺帳にはまだお友達の名刺がありません。\n「名刺交換・コード共有」から LPC1 コードや .lpcard、\nまたは 3DS ExtData (LP_NET_CARD) を取り込めます！",
                    new Vector2(0f, 30f), new Vector2(200f, 80f), 9);
            }
            else
            {
                binderSelectedIndex = Math.Clamp(binderSelectedIndex, 0, cards.Count - 1);
                var current = cards[binderSelectedIndex];
                var photo = store.ReadAttachedPhotoBytes(current);
                var pref = LovePlusMeishiCatalog.PrefectureNamesJa[Math.Clamp((int)current.PrefectureIndex, 0, 46)];

                CreateLabel(body, "Card Meta",
                    $"[{binderSelectedIndex + 1}/{cards.Count}] {current.DisplayOwnerName} ({pref}){(current.IsLocked ? " 🔒" : "")}",
                    new Vector2(0f, 132f), new Vector2(206f, 16f), 9, FontStyle.Bold);

                RenderCardVisual(body, current, photo, new Vector2(0f, 44f), 152f, binderShowingBackSide, editable: false);

                CreateButton(body, "Prev Binder Card", "◀ 前へ", new Vector2(-72f, -48f), new Vector2(60f, 20f), () =>
                {
                    binderSelectedIndex = (binderSelectedIndex - 1 + cards.Count) % cards.Count;
                    Render();
                });
                CreateButton(body, "Flip Binder Card", binderShowingBackSide ? "表面を見る" : "裏面を見る",
                    new Vector2(0f, -48f), new Vector2(74f, 20f), () =>
                    {
                        binderShowingBackSide = !binderShowingBackSide;
                        Render();
                    });
                CreateButton(body, "Next Binder Card", "次へ ▶", new Vector2(72f, -48f), new Vector2(60f, 20f), () =>
                {
                    binderSelectedIndex = (binderSelectedIndex + 1) % cards.Count;
                    Render();
                });

                CreateButton(body, "Toggle Lock Card", current.IsLocked ? "ロック解除" : "保護ロック",
                    new Vector2(-48f, -76f), new Vector2(88f, 20f), () =>
                    {
                        try { store.ToggleFriendCardLock(current.CardUid, out _); }
                        catch (Exception ex) { statusMessage = ex.Message; }
                        Render();
                    });
                var delBtn = CreateButton(body, "Delete Friend Card", "この名刺を削除",
                    new Vector2(48f, -76f), new Vector2(88f, 20f), () =>
                    {
                        store.DeleteFriendCard(current.CardUid);
                        Render();
                    });
                delBtn.interactable = !current.IsLocked;
            }

            CreateButton(body, "Back From Binder", "通信ホームへ戻る",
                new Vector2(0f, -126f), new Vector2(130f, 22f), () =>
                {
                    currentPage = Page.CommHub;
                    Render();
                });
        }

        private void RenderPrefectureMap(Transform body)
        {
            var collected = store.CollectedPrefectureCount;
            CreateLabel(body, "Header",
                $"全国47都道府県名刺収集 ({collected}/47)" + (collected >= 47 ? " ★制覇！" : ""),
                new Vector2(0f, 152f), new Vector2(212f, 20f), 10, FontStyle.Bold);

            const int perPage = 16;
            const int totalPages = 3;
            prefecturePage = Math.Clamp(prefecturePage, 0, totalPages - 1);
            var start = prefecturePage * perPage;
            var end = Math.Min(47, start + perPage);

            for (var idx = start; idx < end; idx++)
            {
                var local = idx - start;
                var col = local % 2;
                var row = local / 2;
                var pos = new Vector2(col == 0 ? -52f : 52f, 114f - row * 25f);
                var has = store.IsPrefectureCollected(idx);
                var chip = CreateCardPanel(body, $"Pref {idx}", pos, new Vector2(98f, 21f),
                    has ? new Color(1f, 0.89f, 0.94f, 0.96f) : new Color(0.90f, 0.91f, 0.93f, 0.85f));
                CreateLabel(chip.transform, "Text",
                    $"{(has ? "★" : "・")} {idx + 1:00} {LovePlusMeishiCatalog.PrefectureNamesJa[idx]}",
                    Vector2.zero, new Vector2(92f, 19f), 8, has ? FontStyle.Bold : FontStyle.Normal, TextAnchor.MiddleLeft);
            }

            CreateButton(body, "Prev Pref Page", "◀ 前頁", new Vector2(-64f, -96f), new Vector2(64f, 20f), () =>
            {
                prefecturePage = (prefecturePage - 1 + totalPages) % totalPages;
                Render();
            });
            CreateLabel(body, "Page Indicator", $"{prefecturePage + 1} / {totalPages}",
                new Vector2(0f, -96f), new Vector2(52f, 20f), 9);
            CreateButton(body, "Next Pref Page", "次頁 ▶", new Vector2(64f, -96f), new Vector2(64f, 20f), () =>
            {
                prefecturePage = (prefecturePage + 1) % totalPages;
                Render();
            });

            CreateButton(body, "Back From Prefs", "通信ホームへ戻る",
                new Vector2(0f, -126f), new Vector2(130f, 22f), () =>
                {
                    currentPage = Page.CommHub;
                    Render();
                });
        }

        private void RenderCardExchange(Transform body)
        {
            CreateLabel(body, "Header", "名刺交換・コード共有・3DS読込",
                new Vector2(0f, 152f), new Vector2(212f, 20f), 10, FontStyle.Bold);

            CreateLabel(body, "Export Section", $"自分の名刺（存档 {activeSlotIndex + 1}: {editingCard.DisplayOwnerName}）を共有：",
                new Vector2(0f, 126f), new Vector2(204f, 16f), 8, FontStyle.Bold);

            CreateButton(body, "Copy Share Code", "共有コード(LPC1)コピー",
                new Vector2(-52f, 102f), new Vector2(98f, 22f), () =>
                {
                    var code = store.ExportShareCode(editingCard);
                    GUIUtility.systemCopyBuffer = code;
                    shareCodeInputValue = code;
                    statusMessage = "已将名片分享码 (LPC1:...) 复制到剪贴板！";
                    Render();
                });
            CreateButton(body, "Export Lpcard File", "ファイル(.lpcard)出力",
                new Vector2(52f, 102f), new Vector2(98f, 22f), () =>
                {
                    var dir = Path.Combine(store.RootDirectory, "shared");
                    Directory.CreateDirectory(dir);
                    var path = Path.Combine(dir, $"mycard_slot{activeSlotIndex + 1}.lpcard");
                    File.WriteAllBytes(path, store.ExportCardPackageBytes(editingCard, includeAttachedPhoto: true));
                    statusMessage = $"已导出含照片的名片文件：{Path.GetFileName(path)}（meishi/shared/）";
                    Render();
                });

            CreateLabel(body, "Import Code Label", "お友達の LPC1 共有コードを貼り付けて受信：",
                new Vector2(0f, 70f), new Vector2(204f, 16f), 8, FontStyle.Bold);
            CreateInputField(body, "Share Code Input", shareCodeInputValue,
                new Vector2(0f, 46f), new Vector2(202f, 22f), val => shareCodeInputValue = val ?? string.Empty);

            CreateButton(body, "Paste From Clipboard", "クリップボード貼付",
                new Vector2(-52f, 18f), new Vector2(98f, 21f), () =>
                {
                    shareCodeInputValue = GUIUtility.systemCopyBuffer ?? string.Empty;
                    Render();
                });
            CreateButton(body, "Receive Share Code", "コードから名刺受信",
                new Vector2(52f, 18f), new Vector2(98f, 21f), () =>
                {
                    try
                    {
                        var card = store.ImportCardFromShareCode(shareCodeInputValue);
                        onSyncSpecialItems?.Invoke();
                        var pref = LovePlusMeishiCatalog.PrefectureNamesJa[card.PrefectureIndex];
                        statusMessage = $"已接收「{card.DisplayOwnerName}」（{pref}）的名片！都道府県：{store.CollectedPrefectureCount}/47";
                    }
                    catch (Exception ex)
                    {
                        statusMessage = "分享码解析失败：" + ex.Message;
                    }
                    Render();
                });

            CreateButton(body, "Import Files Or 3DS", ".lpcard / 3DS ExtData (LP_NET_CARD) 一括読込",
                new Vector2(0f, -14f), new Vector2(200f, 24f), ImportCardsFromDiskOr3ds);

            if (!string.IsNullOrWhiteSpace(statusMessage))
                CreateLabel(body, "Exchange Status", statusMessage, new Vector2(0f, -66f), new Vector2(204f, 48f), 8);

            CreateButton(body, "Back From Exchange", "通信ホームへ戻る",
                new Vector2(0f, -126f), new Vector2(130f, 22f), () =>
                {
                    currentPage = Page.CommHub;
                    Render();
                });
        }

        private void RenderCardVisual(
            Transform parent,
            LovePlusMeishiCard card,
            byte[] attachedPhoto,
            Vector2 centerPos,
            float sizePx,
            bool backSide,
            bool editable)
        {
            var cardFrame = CreateCardPanel(parent, "Meishi Card Canvas", centerPos, new Vector2(sizePx + 4f, sizePx + 4f),
                new Color(0.84f, 0.78f, 0.88f, 1f));
            var surface = new GameObject("Card Surface", typeof(RectTransform), typeof(RawImage), typeof(RectMask2D));
            surface.transform.SetParent(cardFrame.transform, false);
            var surfRt = (RectTransform)surface.transform;
            surfRt.sizeDelta = new Vector2(sizePx, sizePx);
            var surfImg = surface.GetComponent<RawImage>();

            var coordScale = sizePx / 400f;

            if (!backSide)
            {
                var mount = LovePlusMeishiCatalog.GetMount(card.GirlId, card.MountNumber);
                var mountTex = TryLoadRomExCardTexture(mount.ImageSubpath);
                if (mountTex != null)
                {
                    surfImg.texture = mountTex;
                    surfImg.color = Color.white;
                }
                else
                {
                    surfImg.color = mount.IsKiraFoil
                        ? new Color(1f, 0.93f, 0.72f, 1f)
                        : card.GirlId == 0 ? new Color(1f, 0.89f, 0.94f, 1f)
                        : card.GirlId == 1 ? new Color(0.88f, 0.98f, 0.90f, 1f)
                        : new Color(0.93f, 0.89f, 1f, 1f);
                }

                // Placed stickers (0..25)
                var sizes = LovePlusMeishiCatalog.GetStickerSizes();
                for (var i = 0; i < card.PlacedStickers.Count; i++)
                {
                    var idx = i;
                    var st = card.PlacedStickers[i];
                    sizes.TryGetValue(st.SealKey, out var sizeInfo);
                    var baseW = sizeInfo.Width > 0 ? sizeInfo.Width : 128;
                    var baseH = sizeInfo.Height > 0 ? sizeInfo.Height : 128;
                    var w = baseW * (st.ScalePercent / 100f) * coordScale;
                    var h = baseH * (st.ScalePercent / 100f) * coordScale;
                    var localPos = new Vector2(st.PosX * coordScale, st.PosY * coordScale);

                    GameObject stickerObj;
                    if (st.SealKey >= 0 && st.SealKey <= 4)
                    {
                        stickerObj = CreateCardPanel(surface.transform, $"Profile Plate {i}", localPos, new Vector2(Math.Max(48f, w), Math.Max(14f, h)),
                            new Color(1f, 1f, 1f, 0.90f));
                        CreateLabel(stickerObj.transform, "Plate Text", ResolveDynamicProfilePlateText(card, st.SealKey),
                            Vector2.zero, new Vector2(Math.Max(46f, w - 2f), Math.Max(14f, h)), 7, FontStyle.Bold);
                    }
                    else
                    {
                        var subpath = LovePlusMeishiCatalog.ResolveStickerImageSubpath(st.SealKey);
                        var stTex = TryLoadRomExCardTexture(subpath);
                        if (stTex != null)
                        {
                            stickerObj = new GameObject($"Sticker {i}", typeof(RectTransform), typeof(RawImage));
                            stickerObj.transform.SetParent(surface.transform, false);
                            var rt = (RectTransform)stickerObj.transform;
                            rt.anchoredPosition = localPos;
                            rt.sizeDelta = new Vector2(w, h);
                            stickerObj.GetComponent<RawImage>().texture = stTex;
                        }
                        else
                        {
                            stickerObj = CreateCardPanel(surface.transform, $"Sticker Badge {i}", localPos, new Vector2(Math.Max(24f, w * 0.6f), Math.Max(18f, h * 0.6f)),
                                new Color(1f, 0.84f, 0.91f, 0.92f));
                            CreateLabel(stickerObj.transform, "Badge", $"★{st.SealKey % 1000}",
                                Vector2.zero, new Vector2(36f, 16f), 7, FontStyle.Bold);
                        }
                    }

                    if (editable)
                    {
                        var drag = stickerObj.AddComponent<StickerDragHandle>();
                        drag.Bind(this, surfRt, idx, coordScale);
                    }
                }

                // Kira/Foil holographic animated sparkle overlay
                if (mount.IsKiraFoil)
                {
                    var kiraGo = new GameObject("Kira Holo Sparkle", typeof(RectTransform), typeof(RawImage));
                    kiraGo.transform.SetParent(surface.transform, false);
                    var kiraRt = (RectTransform)kiraGo.transform;
                    kiraRt.anchorMin = Vector2.zero;
                    kiraRt.anchorMax = Vector2.one;
                    kiraRt.offsetMin = Vector2.zero;
                    kiraRt.offsetMax = Vector2.zero;
                    activeKiraOverlay = kiraGo.GetComponent<RawImage>();
                    activeKiraOverlay.color = new Color(1f, 1f, 0.88f, 0.28f);
                    activeKiraOverlay.uvRect = new Rect(0f, 0f, 3f, 3f);
                    activeKiraOverlay.raycastTarget = false;
                    var kiraTex = TryLoadRomExCardTexture(LovePlusMeishiCatalog.GetKiraSparkleFrameSubpath(kiraFrame));
                    if (kiraTex != null)
                        activeKiraOverlay.texture = kiraTex;
                }
            }
            else
            {
                var backTex = TryLoadRomExCardTexture(LovePlusMeishiCatalog.GetCardBackSubpath(card.GirlId));
                if (backTex != null)
                {
                    surfImg.texture = backTex;
                    surfImg.color = Color.white;
                }
                else
                {
                    surfImg.color = new Color(0.98f, 0.95f, 0.98f, 1f);
                }

                // Favorite photo frame on upper-left of back side
                var photoBox = CreateCardPanel(surface.transform, "Attached Photo Frame",
                    new Vector2(-40f, 36f), new Vector2(58f, 58f), new Color(1f, 1f, 1f, 0.95f));
                if (card.HasAttachedPhoto && attachedPhoto != null && attachedPhoto.Length > 4)
                {
                    var pTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (pTex.LoadImage(attachedPhoto, false))
                    {
                        loadedTextures[$"__inline_{Guid.NewGuid():N}"] = pTex;
                        var pGo = new GameObject("Photo", typeof(RectTransform), typeof(RawImage));
                        pGo.transform.SetParent(photoBox.transform, false);
                        ((RectTransform)pGo.transform).sizeDelta = new Vector2(52f, 52f);
                        pGo.GetComponent<RawImage>().texture = pTex;
                    }
                    else
                    {
                        Destroy(pTex);
                    }
                }
                else
                {
                    CreateLabel(photoBox.transform, "No Photo", "NO\nPHOTO", Vector2.zero, new Vector2(50f, 40f), 7);
                }

                var pref = LovePlusMeishiCatalog.PrefectureNamesJa[Math.Clamp((int)card.PrefectureIndex, 0, 46)];
                var blood = BloodLabels[Math.Clamp((int)card.BloodType, 0, 3)];
                var profileInfo =
                    $"{card.DisplayOwnerName}\n" +
                    $"彼女: {GirlNames[card.GirlId]}\n" +
                    $"交際: {card.RelationshipDays}日\n" +
                    $"出身: {pref}\n" +
                    $"誕生: {card.BirthMonth}/{card.BirthDay} ({blood})";
                CreateLabel(surface.transform, "Back Profile", profileInfo,
                    new Vector2(28f, 34f), new Vector2(82f, 66f), 7, FontStyle.Bold, TextAnchor.UpperLeft);

                var introBox = CreateCardPanel(surface.transform, "Intro Plate",
                    new Vector2(0f, -38f), new Vector2(138f, 52f), new Color(1f, 1f, 1f, 0.86f));
                CreateLabel(introBox.transform, "Intro Text", card.SelfIntroduction,
                    Vector2.zero, new Vector2(130f, 46f), 7, FontStyle.Normal, TextAnchor.UpperLeft);
            }
        }

        private static string ResolveDynamicProfilePlateText(LovePlusMeishiCard card, int key)
        {
            var pref = LovePlusMeishiCatalog.PrefectureNamesJa[Math.Clamp((int)card.PrefectureIndex, 0, 46)];
            return key switch
            {
                0 => card.DisplayOwnerName,
                1 => $"{card.BirthMonth}月{card.BirthDay}日生",
                2 => $"出身: {pref}",
                3 => $"{BloodLabels[Math.Clamp((int)card.BloodType, 0, 3)]}・交際{card.RelationshipDays}日",
                _ => $"カノジョ: {GirlNames[card.GirlId]}",
            };
        }

        private void PlaceStickerOnCard(int sealKey, int scalePercent)
        {
            if (editingCard.PlacedStickers.Count >= LovePlusMeishiStore.MaxStickersPerCard)
            {
                statusMessage = $"シール予算上限（{LovePlusMeishiStore.MaxStickersPerCard}枚）に達しています。";
                return;
            }
            var jitter = (editingCard.PlacedStickers.Count % 5 - 2) * 18f;
            editingCard.PlacedStickers.Add(new LovePlusMeishiPlacedSticker
            {
                SealKey = sealKey,
                PosX = jitter,
                PosY = -jitter,
                ScalePercent = scalePercent,
            });
            selectedPlacedStickerIndex = editingCard.PlacedStickers.Count - 1;
            Render();
        }

        internal void SelectAndMoveSticker(int index, Vector2 cardSpacePos)
        {
            if (editingCard == null || index < 0 || index >= editingCard.PlacedStickers.Count)
                return;
            selectedPlacedStickerIndex = index;
            editingCard.PlacedStickers[index].PosX = Mathf.Clamp(cardSpacePos.x, -185f, 185f);
            editingCard.PlacedStickers[index].PosY = Mathf.Clamp(cardSpacePos.y, -185f, 185f);
        }

        private void LoadOrInitSlotSelfCard(int slotIdx)
        {
            var slotId = $"save{slotIdx + 1:00}";
            var existing = store.GetSelfCard(slotId);
            if (existing != null)
            {
                editingCard = existing;
                editingPhotoBytes = store.ReadAttachedPhotoBytes(existing);
                selectedPlacedStickerIndex = editingCard.PlacedStickers.Count - 1;
                return;
            }

            var card = new LovePlusMeishiCard();
            if (saveStore != null && saveStore.TryLoad(slotId, out var doc) && doc != null)
            {
                try
                {
                    var restored = LovePlusSaveCodec.Restore(doc);
                    var profile = restored.StoryMode.Profile;
                    if (!string.IsNullOrWhiteSpace(profile.FamilyName)) card.FamilyName = profile.FamilyName;
                    if (!string.IsNullOrWhiteSpace(profile.GivenName)) card.GivenName = profile.GivenName;
                    if (!string.IsNullOrWhiteSpace(profile.HandleName)) card.HandleName = profile.HandleName;
                    card.BirthMonth = (byte)Math.Clamp(profile.BirthMonth, 1, 12);
                    card.BirthDay = (byte)Math.Clamp(profile.BirthDay, 1, 31);
                    card.BloodType = (byte)Math.Clamp((int)profile.BloodType, 0, 3);
                    if (restored.Progression.LoverMode.IsActive)
                        card.GirlId = Math.Clamp(restored.Progression.LoverMode.GirlId, 0, 2);
                }
                catch
                {
                    // Keep clean default values if slot is empty or friend-only.
                }
            }
            editingCard = card;
            editingPhotoBytes = null;
            selectedPlacedStickerIndex = -1;
        }

        private void AttachFavoritePhotoFromSlot(string slotId)
        {
            try
            {
                var album = resolveSlotAlbum?.Invoke(slotId);
                var entries = album?.Read()?.Where(e => e.IsAvailable && string.IsNullOrEmpty(e.ResourcePath) && File.Exists(e.ImagePath)).ToArray();
                if (entries == null || entries.Length == 0)
                {
                    statusMessage = "该存档相册暂无可附加的拍摄照片。";
                    return;
                }
                var preferred = entries.FirstOrDefault(e => e.Record?.favorite == true) ?? entries[0];
                editingPhotoBytes = File.ReadAllBytes(preferred.ImagePath);
                editingCard.HasAttachedPhoto = true;
                Render();
            }
            catch (Exception ex)
            {
                statusMessage = "读取相册照片失败：" + ex.Message;
            }
        }

        private void ImportCardsFromDiskOr3ds()
        {
            var slotId = $"save{activeSlotIndex + 1:00}";
#if UNITY_EDITOR
            var selected = UnityEditor.EditorUtility.OpenFilePanel("选择 .lpcard 名片或 3DS LP_NET_CARD 文件", "", "lpcard,00,01,02,bin");
            if (!string.IsNullOrWhiteSpace(selected) && File.Exists(selected))
            {
                if (selected.EndsWith(".lpcard", StringComparison.OrdinalIgnoreCase))
                {
                    var card = store.ImportCardFromPackageBytes(File.ReadAllBytes(selected));
                    onSyncSpecialItems?.Invoke();
                    statusMessage = $"已导入「{card.DisplayOwnerName}」的名片！";
                }
                else if (store.TryImport3dsExtData(selected, slotId, out _, out _, out var msg))
                {
                    onSyncSpecialItems?.Invoke();
                    statusMessage = msg;
                }
                else
                {
                    statusMessage = msg;
                }
                Render();
                return;
            }
#endif
            var shareDir = Path.Combine(store.RootDirectory, "shared");
            Directory.CreateDirectory(shareDir);
            var lpcards = Directory.GetFiles(shareDir, "*.lpcard");
            if (lpcards.Length > 0)
            {
                foreach (var file in lpcards)
                    store.ImportCardFromPackageBytes(File.ReadAllBytes(file));
                onSyncSpecialItems?.Invoke();
                statusMessage = $"已从 meishi/shared/ 导入 {lpcards.Length} 张名片（都道府県：{store.CollectedPrefectureCount}/47）。";
                Render();
                return;
            }

            if (store.TryImport3dsExtData(shareDir, slotId, out _, out _, out var extMsg))
            {
                onSyncSpecialItems?.Invoke();
                statusMessage = extMsg;
                Render();
                return;
            }

            statusMessage = "可将 .lpcard 文件或 3DS LP_NET_CARD / LP_NET_MY_CARD 放入 meishi/shared/ 后点击读取。";
            Render();
        }

        private Texture2D TryLoadRomExCardTexture(string subpath)
        {
            if (string.IsNullOrWhiteSpace(subpath)) return null;
            if (loadedTextures.TryGetValue(subpath, out var hit) && hit != null)
                return hit;

            try
            {
                var romRoot = LovePlusResources.ResolveRomRoot(LovePlusResources.MountedRoot);
                if (string.IsNullOrWhiteSpace(romRoot) || !Directory.Exists(romRoot))
                    return null;

                PackedImageEntry entry = null;
                lock (ImageIndexLock)
                {
                    if (subpathEntries == null || !string.Equals(indexedRomRoot, romRoot, StringComparison.Ordinal))
                    {
                        var indexPath = Path.Combine(romRoot, "images/all/index.json");
                        if (!File.Exists(indexPath))
                            return null;
                        var parsed = JsonConvert.DeserializeObject<PackedImageIndex>(File.ReadAllText(indexPath));
                        var map = new Dictionary<string, PackedImageEntry>(StringComparer.Ordinal);
                        if (parsed?.entries != null)
                        {
                            foreach (var item in parsed.entries)
                            {
                                if (string.IsNullOrEmpty(item?.id)) continue;
                                item.folder = "images/all";
                                map[item.id] = item;
                                var slash = item.id.IndexOf('/');
                                if (slash > 0 && slash + 1 < item.id.Length)
                                    map[item.id.Substring(slash + 1)] = item;
                            }
                        }
                        var overlayPath = Path.Combine(romRoot, "images/patch-overlay/index.json");
                        if (File.Exists(overlayPath))
                        {
                            var overlay = JsonConvert.DeserializeObject<PackedImageIndex>(File.ReadAllText(overlayPath));
                            if (overlay?.entries != null)
                            {
                                foreach (var ov in overlay.entries)
                                {
                                    if (string.IsNullOrEmpty(ov?.id)) continue;
                                    ov.folder = "images/patch-overlay";
                                    map[ov.id] = ov;
                                    var slash = ov.id.IndexOf('/');
                                    if (slash > 0 && slash + 1 < ov.id.Length)
                                        map[ov.id.Substring(slash + 1)] = ov;
                                }
                            }
                        }
                        subpathEntries = map;
                        indexedRomRoot = romRoot;
                    }
                    subpathEntries.TryGetValue(subpath, out entry);
                }

                if (entry == null || entry.length <= 0 || entry.length > 8 * 1024 * 1024)
                    return null;
                var packPath = Path.Combine(romRoot, entry.folder ?? "images/all", Path.GetFileName(entry.pack));
                if (!File.Exists(packPath))
                    return null;

                var bytes = new byte[entry.length];
                using (var fs = File.OpenRead(packPath))
                {
                    fs.Position = entry.offset;
                    var read = 0;
                    while (read < bytes.Length)
                    {
                        var n = fs.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                }

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, false))
                {
                    Destroy(tex);
                    return null;
                }
                loadedTextures[subpath] = tex;
                return tex;
            }
            catch
            {
                return null;
            }
        }

        private void ReleaseLoadedTextures()
        {
            foreach (var tex in loadedTextures.Values)
                if (tex != null) Destroy(tex);
            loadedTextures.Clear();
        }

        private GameObject CreateCardPanel(Transform parent, string name, Vector2 pos, Vector2 size, Color? color = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = color ?? new Color(1f, 1f, 1f, 0.90f);
            return go;
        }

        private Text CreateLabel(
            Transform parent,
            string name,
            string text,
            Vector2 pos,
            Vector2 size,
            int fontSize,
            FontStyle style = FontStyle.Normal,
            TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var label = go.GetComponent<Text>();
            label.font = uiFont;
            label.fontSize = fontSize;
            label.fontStyle = style;
            label.alignment = anchor;
            label.color = new Color(0.18f, 0.16f, 0.24f, 1f);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.text = text;
            return label;
        }

        private Button CreateButton(
            Transform parent,
            string name,
            string label,
            Vector2 pos,
            Vector2 size,
            Action onClick,
            bool highlighted = false)
        {
            var btn = LovePlusTexturedButton.Create(parent, uiFont, name, label, pos, size, onClick, fontSize: 8);
            if (highlighted && btn.targetGraphic != null)
                btn.targetGraphic.color = new Color(0.84f, 0.92f, 1f, 1f);
            return btn;
        }

        private InputField CreateInputField(
            Transform parent,
            string name,
            string initialValue,
            Vector2 pos,
            Vector2 size,
            Action<string> onChanged)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = Color.white;

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var txtRt = (RectTransform)txtGo.transform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(4f, 1f);
            txtRt.offsetMax = new Vector2(-4f, -1f);
            var txt = txtGo.GetComponent<Text>();
            txt.font = uiFont;
            txt.fontSize = 8;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.color = new Color(0.18f, 0.15f, 0.22f, 1f);

            var input = go.GetComponent<InputField>();
            input.textComponent = txt;
            input.text = initialValue ?? string.Empty;
            input.onEndEdit.AddListener(v => onChanged?.Invoke(v));
            input.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return input;
        }

        private sealed class StickerDragHandle : MonoBehaviour, IPointerDownHandler, IDragHandler
        {
            private LovePlusMeishiUi owner;
            private RectTransform cardSurface;
            private RectTransform selfRect;
            private int stickerIndex;
            private float coordScale;

            public void Bind(LovePlusMeishiUi ui, RectTransform surface, int index, float scale)
            {
                owner = ui;
                cardSurface = surface;
                selfRect = (RectTransform)transform;
                stickerIndex = index;
                coordScale = Math.Max(0.01f, scale);
            }

            public void OnPointerDown(PointerEventData eventData)
            {
                transform.SetAsLastSibling();
                UpdatePosition(eventData);
            }

            public void OnDrag(PointerEventData eventData)
            {
                UpdatePosition(eventData);
            }

            private void UpdatePosition(PointerEventData eventData)
            {
                if (cardSurface == null || selfRect == null) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        cardSurface, eventData.position, eventData.pressEventCamera, out var local))
                    return;
                var cardPos = local / coordScale;
                owner?.SelectAndMoveSticker(stickerIndex, cardPos);
                selfRect.anchoredPosition = new Vector2(
                    Mathf.Clamp(cardPos.x, -185f, 185f) * coordScale,
                    Mathf.Clamp(cardPos.y, -185f, 185f) * coordScale);
            }
        }
    }
}
