using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Portrait input for original p900 selectors135/968. The panel
    /// changes only the supplied preparation transaction, then releases the
    /// host's actual suspended ticket through its completion callback.</summary>
    public sealed class LovePlusLoverDateSelectionPanel : IDisposable
    {
        private static readonly Color Paper = new Color(1f, .98f, .91f);
        private static readonly Color Ink = new Color(.23f, .18f, .19f);
        private readonly LovePlusLoverDatePreparation preparation;
        private readonly Action completed;
        private readonly Font font;
        private LovePlusDatePreparationView abilityView;
        private LovePlusFirstTutorialDialog abilityTutorial;
        private LovePlusGiftSelectionPanel sharedGiftView;
        private bool ownsAbilitySelection;
        private int page;
        private int? selectedGift;
        private Func<int, string> itemName;
        private Func<IReadOnlyList<int>> giftCandidates;
        private Action<int?> selectGift;
        private Func<bool> abilitySelectionCurrent;
        private Func<int[], bool> submitAbility;
        private bool closed;
        public GameObject Root { get; }

        private LovePlusLoverDateSelectionPanel(Transform parent, Font font,
            LovePlusLoverDatePreparation preparation, Action completed)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            this.font = font ?? throw new ArgumentNullException(nameof(font));
            this.preparation = preparation;
            this.completed = completed ?? throw new ArgumentNullException(nameof(completed));
            Root = new GameObject("Lover Date Selection", typeof(RectTransform), typeof(Image));
            Root.transform.SetParent(parent, false);
            var rect = (RectTransform)Root.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Root.GetComponent<Image>().color = Paper;
            Root.transform.SetAsLastSibling();
        }

        public static LovePlusLoverDateSelectionPanel ShowAbility(Transform parent, Font font,
            LovePlusLoverDatePreparation preparation, Action completed, Func<bool> current = null,
            Func<int[], bool> submit = null, LovePlusPersistentSession tutorialSlot = null)
        {
            if (preparation == null || preparation.AbilitySelected)
                throw new InvalidOperationException("Ability selection needs an unselected preparation owner.");
            var panel = new LovePlusLoverDateSelectionPanel(parent, font, preparation, completed)
                { abilitySelectionCurrent = current, submitAbility = submit ?? (selection =>
                    { preparation.SelectAbility(selection); return true; }) };
            if (!preparation.AbilitySelectionActive)
            {
                panel.ownsAbilitySelection = preparation.BeginAbilitySelection();
            }
            panel.Root.GetComponent<Image>().color = Color.clear;
            LovePlusUiOverlayLayer.Apply(panel.Root);
            panel.BuildAbility();
            panel.abilityTutorial = LovePlusFirstTutorialDialog.ShowDateAbility(panel.Root.transform, font, tutorialSlot);
            return panel;
        }

        public static LovePlusLoverDateSelectionPanel ShowGift(Transform parent, Font font,
            Func<IReadOnlyList<int>> candidates, LovePlusLoverItemInventory inventory,
            Func<bool> current, Action<int?> select, Action completed)
        {
            if (candidates == null || inventory == null || current == null || select == null)
                throw new ArgumentNullException();
            var panel = new LovePlusLoverDateSelectionPanel(parent, font, null, completed);
            panel.Root.GetComponent<Image>().color = Color.clear;
            bool IsCurrent() => !panel.closed && panel.Root != null && panel.Root.activeInHierarchy && current();
            panel.sharedGiftView = new LovePlusGiftSelectionPanel(panel.Root.transform, font, candidates(), inventory,
                IsCurrent, item => { if (!IsCurrent()) return; select(item); panel.Complete(); });
            return panel;
        }

        public static LovePlusLoverDateSelectionPanel ShowGift(Transform parent, Font font,
            LovePlusLoverDatePreparation preparation, Func<int, string> itemName, Action completed)
        {
            if (preparation == null) throw new ArgumentNullException(nameof(preparation));
            return ShowGift(parent, font, preparation.GiftCandidates, preparation.SelectGift, itemName, completed);
        }

        public static LovePlusLoverDateSelectionPanel ShowGift(Transform parent, Font font,
            Func<IReadOnlyList<int>> candidates, Action<int?> select, Func<int, string> itemName, Action completed)
        {
            if (candidates == null || select == null) throw new ArgumentNullException();
            if (itemName == null) throw new ArgumentNullException(nameof(itemName));
            //BeginGiftSelection is performed by the native968 preparation
            //binding before requesting this input; do not create gifts here.
            var panel = new LovePlusLoverDateSelectionPanel(parent, font, null, completed)
                { itemName = itemName, giftCandidates = candidates, selectGift = select };
            LovePlusUiOverlayLayer.Apply(panel.Root);
            panel.BuildGifts();
            return panel;
        }

        private void BuildAbility()
        {
            ClearRows();
            bool Current() => !closed && Root != null && Root.activeInHierarchy &&
                abilityTutorial?.IsVisible != true && abilitySelectionCurrent?.Invoke() != false;
            abilityView = LovePlusDatePreparationView.Create(Root.transform, font, preparation, Current, selection =>
                { if (Current() && submitAbility(selection)) Complete(); });
        }

        private void BuildGifts()
        {
            ClearRows();
            var candidates = giftCandidates();
            const int pageSize = 4;
            var pages = Math.Max(1, (candidates.Count + pageSize - 1) / pageSize);
            page = Math.Min(page, pages - 1);
            Label("Title", "携带的礼物", 18, 181, 230, 32);
            Label("Gift Selection", selectedGift.HasValue ? itemName(selectedGift.Value) : "选择想带给她的礼物", 12, 143, 230, 38);
            if (candidates.Count == 0) Label("Empty", "没有可携带的礼物。", 12, 68, 225, 46);
            var start = page * pageSize;
            for (var i = start; i < Math.Min(start + pageSize, candidates.Count); i++)
            {
                var item = candidates[i];
                Button("Gift Item " + item, (selectedGift == item ? "✓ " : "") + itemName(item),
                    0, 96 - (i - start) * 41, 225, 35, true, () =>
                    { selectedGift = item; BuildGifts(); });
            }
            if (pages > 1)
            {
                Button("Gift Previous", "上一页", -78, -79, 70, 30, page > 0, () => { page--; BuildGifts(); });
                Label("Page", (page + 1) + " / " + pages, 11, -79, 70, 30);
                Button("Gift Next", "下一页", 78, -79, 70, 30, page + 1 < pages, () => { page++; BuildGifts(); });
            }
            Button("Gift Confirm", "决定", 0, -128, 160, 36, selectedGift.HasValue, () =>
            {
                selectGift(selectedGift);
                Complete();
            });
            Button("Gift Cancel", "返回", 0, -172, 160, 32, true, () =>
            {
                //Original cancellation writes globals[513,1]. p900 decides
                //whether to ask again; the panel does not end the date.
                selectGift(null);
                Complete();
            });
        }

        private void Complete()
        {
            if (closed) return;
            Dispose();
            completed();
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            abilityTutorial?.Dispose();
            abilityTutorial = null;
            sharedGiftView?.Dispose(); sharedGiftView = null;
            if (ownsAbilitySelection) preparation.RetireAbilitySelection();
            if (Root != null)
            {
                Root.SetActive(false);
                DestroyObject(Root);
            }
        }

        private void ClearRows()
        {
            for (var i = Root.transform.childCount - 1; i >= 0; i--)
            {
                var child = Root.transform.GetChild(i).gameObject;
                child.SetActive(false);
                DestroyObject(child);
            }
        }

        private Text Label(string name, string value, int size, float y, float width, float height)
        {
            var node = Rect(name, 0, y, width, height);
            var text = node.AddComponent<Text>();
            LovePlusFonts.Bind(text, font); text.text = value; text.fontSize = size; text.color = Ink;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false; text.supportRichText = false;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 9; text.resizeTextMaxSize = size;
            return text;
        }

        private void Button(string name, string value, float x, float y, float width, float height, bool enabled, Action action)
        {
            var node = Rect(name, x, y, width, height);
            var background = node.AddComponent<Image>(); background.color = new Color(.94f, .88f, .77f);
            var button = node.AddComponent<Button>(); button.targetGraphic = background; button.interactable = enabled;
            var caption = new GameObject("Label", typeof(RectTransform), typeof(Text));
            caption.transform.SetParent(node.transform, false);
            var rect = (RectTransform)caption.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(5, 2); rect.offsetMax = new Vector2(-5, -2);
            var text = caption.GetComponent<Text>(); LovePlusFonts.Bind(text, font); text.text = value; text.fontSize = 12;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 9; text.resizeTextMaxSize = 12;
            text.color = Ink; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false; text.supportRichText = false;
            button.onClick.AddListener(() =>
            {
                //A callback from an old page or disposed panel is harmless.
                if (closed || node == null || !node.activeInHierarchy || !button.interactable) return;
                action();
            });
        }

        private GameObject Rect(string name, float x, float y, float width, float height)
        {
            var node = new GameObject(name, typeof(RectTransform)); node.transform.SetParent(Root.transform, false);
            var rect = (RectTransform)node.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(width, height);
            return node;
        }

        private static void DestroyObject(GameObject value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
