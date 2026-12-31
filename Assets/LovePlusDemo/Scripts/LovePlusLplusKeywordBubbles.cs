using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Native five-caption / spare-slot presentation, independent of game RNG.</summary>
    public sealed class LovePlusLplusKeywordBubbles : MonoBehaviour
    {
        private sealed class Entry
        {
            public RectTransform Rect;
            public Button Button;
            public Text Label;
            public CanvasGroup Alpha;
            public Vector2 Position;
            public float NormalizedX, OffsetY;
            public float Born, Retired = -1, Selected = -1;
        }
        private readonly List<Entry> entries = new();
        private readonly Stack<Entry> pool = new();
        private readonly List<(int index, string caption)> words = new();
        private readonly System.Random visualRandom = new System.Random(5196);
        private Font font;
        private LovePlusLplusHomeSession session;
        private int revision = -1, nextWord;
        private bool answers;
        private float nextRotation;

        internal bool HasVisibleChoices => session != null && words.Count > 0;

        public void Initialize(Font value) => font = value;
        public void Refresh(LovePlusLplusHomeSession owner, bool show)
        {
            if (!show || owner.Complete)
            { RetireAll(); session = null; revision = -1; return; }
            if (ReferenceEquals(session, owner) && owner.HasPendingKeywordTouch) return;
            if (!owner.CanTouchKeywords)
            { RetireAll(); session = null; revision = -1; return; }
            if (ReferenceEquals(session, owner) && revision == owner.Conversation.ChoiceRevision && answers == owner.ShowingKeywordAnswers) return;
            RetireAll(); session = owner; revision = owner.Conversation.ChoiceRevision; answers = owner.ShowingKeywordAnswers;
            words.Clear();
            if (answers)
                words.AddRange(owner.Conversation.AnswerChoices.Where(x => Caption(x.Caption)).Select(x => (x.Index, x.Caption)));
            else words.AddRange(owner.Conversation.Choices.Where(x => Caption(x.Caption)).Select(x => (x.Index, x.Caption)));
            nextWord = 0;
            for (var i = 0; i < Math.Min(words.Count, 5); i++) Spawn();
            nextRotation = Time.unscaledTime + 2;
        }
        private static bool Caption(string value) => !string.IsNullOrWhiteSpace(value) && !value.StartsWith("NULL", StringComparison.Ordinal);
        private void Spawn()
        {
            if (entries.Count >= 6) return;
            var word = words[nextWord++ % words.Count]; var at = Time.unscaledTime;
            Entry entry;
            if (pool.Count > 0)
            {
                entry = pool.Pop();
                entry.Rect.gameObject.name = "Lplus Keyword Bubble " + word.index;
                entry.Rect.gameObject.SetActive(true);
                entry.Rect.SetAsLastSibling();
                entry.Label.text = word.caption;
                entry.Label.color = Color.black;
                entry.Button.onClick.RemoveAllListeners();
                entry.Button.interactable = true;
                entry.Alpha.blocksRaycasts = true;
                entry.Born = at;
                entry.Retired = -1f;
                entry.Selected = -1f;
            }
            else
            {
                var rect = new GameObject("Lplus Keyword Bubble " + word.index, typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
                rect.SetParent(transform, false); rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0); rect.sizeDelta = new Vector2(128, 32);
                var graphic = rect.gameObject.AddComponent<LovePlusLplusBubbleGraphic>(); graphic.raycastTarget = false;
                var label = new GameObject("Caption", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                label.transform.SetParent(rect, false); label.rectTransform.anchoredPosition = new Vector2(0, 4);
                label.rectTransform.sizeDelta = new Vector2(122, 18); LovePlusFonts.Bind(label, font);
                label.text = word.caption; label.fontSize = 12; label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 8; label.resizeTextMaxSize = 12; label.alignment = TextAnchor.MiddleCenter;
                label.color = Color.black; label.raycastTarget = false; label.supportRichText = false;
                var hit = new GameObject("Bod_Balloon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                hit.transform.SetParent(rect, false); hit.rectTransform.anchoredPosition = new Vector2(0, 4);
                hit.rectTransform.sizeDelta = new Vector2(128, 24); hit.color = Color.clear;
                var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = graphic; button.transition = Selectable.Transition.None;
                entry = new Entry { Rect = rect, Button = button, Label = label, Alpha = rect.GetComponent<CanvasGroup>(), Born = at };
            }
            var y = 0f;
            for (var tries = 0; tries < 100; tries++)
            {
                y = (float)(visualRandom.NextDouble() * 112 - 56);
                var clear = true;
                for (var e = 0; e < entries.Count; e++)
                {
                    if (entries[e].Retired < 0 && Mathf.Abs(entries[e].OffsetY - y) < 20f)
                    {
                        clear = false;
                        break;
                    }
                }
                if (clear) break;
            }
            entry.NormalizedX = (float)(visualRandom.NextDouble() * 2 - 1); entry.OffsetY = y;
            var captured = session; var stamp = revision; var isAnswer = answers;
            entry.Button.onClick.AddListener(() =>
            {
                if (entry.Retired >= 0 || !ReferenceEquals(session, captured) ||
                    !captured.RequestKeywordTouch(word.index, stamp, isAnswer)) return;
                entry.Selected = Time.unscaledTime; entry.Label.color = new Color32(253, 155, 29, 255);
                foreach (var other in entries) if (other != entry) Retire(other);
                entry.Button.interactable = false; entry.Alpha.blocksRaycasts = false;
            });
            entries.Add(entry); Animate(entry, at);
        }
        private void RecycleEntryAt(int index)
        {
            var entry = entries[index];
            entries.RemoveAt(index);
            if (entry.Rect == null) return;
            entry.Button.onClick.RemoveAllListeners();
            entry.Rect.gameObject.SetActive(false);
            if (pool.Count < 8)
                pool.Push(entry);
            else
                Destroy(entry.Rect.gameObject);
        }
        private void Update()
        {
            var at = Time.unscaledTime;
            if (session != null && !session.HasPendingKeywordTouch && session.CanTouchKeywords && words.Count > 0 && at >= nextRotation)
            {
                Entry oldest = null;
                for (var i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Retired < 0) { oldest = entries[i]; break; }
                }
                if (oldest != null) Retire(oldest);
                Spawn(); nextRotation = at + 2;
            }
            var activeUnretired = 0;
            for (var i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (entry.Retired >= 0 && at - entry.Retired >= 15 / 60f)
                { RecycleEntryAt(i); continue; }
                if (entry.Retired < 0) activeUnretired++;
                Animate(entry, at);
            }
            if (session != null && session.CanTouchKeywords && !session.HasPendingKeywordTouch && words.Count > 0)
            {
                var targetActive = Math.Min(words.Count, 5);
                while (entries.Count < 6 && activeUnretired < targetActive)
                {
                    Spawn();
                    activeUnretired++;
                }
            }
        }
        private void Animate(Entry entry, float at)
        {
            var surface = ((RectTransform)transform).rect;
            // Reserve the upper 56% for her head/face. Include the full 1.2x
            // selection pulse and idle bob in the top margin, not just the hit rect.
            var upper = Mathf.Max(64, surface.height * .44f - 22);
            entry.Position = new Vector2(entry.NormalizedX * Mathf.Max(0, (surface.width - 128 * 1.2f) / 2 - 8),
                Mathf.Lerp(64, upper, (entry.OffsetY + 56) / 112));
            var age = at - entry.Born;
            var t = Mathf.Clamp01(age * 60 / 14);
            var alpha = Hermite(0, 1, 1, 0, t);
            var scale = Vector2.one * (.7f + .3f * alpha);
            var tick = Mathf.Repeat(age * 60, 30);
            var bob = tick < 15 ? Mathf.SmoothStep(0, 2, tick / 15) : Mathf.SmoothStep(2, 0, (tick - 15) / 15);
            if (entry.Selected >= 0)
            {
                var ms = (at - entry.Selected) * 1000;
                scale = ms < 100 ? new Vector2(1 + ms * .002f, 1) : ms < 200 ?
                    new Vector2(1.2f - (ms - 100) * .002f, 1 + (ms - 100) * .002f) :
                    new Vector2(1, Mathf.Max(1, 1.2f - (ms - 200) * .002f));
            }
            if (entry.Retired >= 0)
            {
                t = Mathf.Clamp01((at - entry.Retired) * 60 / 14);
                alpha *= Hermite(1, 0, 0, -1, t);
                scale *= Hermite(1, .7f, 0, -.1826087f, t);
            }
            entry.Alpha.alpha = alpha;
            entry.Alpha.blocksRaycasts = entry.Retired < 0 && entry.Selected < 0 && alpha > .25f;
            entry.Rect.localScale = new Vector3(scale.x, scale.y, 1);
            entry.Rect.anchoredPosition = entry.Position + new Vector2(0, bob);
        }
        private static float Hermite(float a, float b, float ta, float tb, float t)
            => (2*t*t*t-3*t*t+1)*a + (t*t*t-2*t*t+t)*ta + (-2*t*t*t+3*t*t)*b + (t*t*t-t*t)*tb;
        private static void Retire(Entry entry)
        {
            if (entry.Retired >= 0) return;
            entry.Retired = Time.unscaledTime; entry.Button.onClick.RemoveAllListeners();
            entry.Button.interactable = false; entry.Alpha.blocksRaycasts = false;
        }
        private void RetireAll() { foreach (var entry in entries) Retire(entry); }
        private void OnRectTransformDimensionsChange()
        {
            if (!isActiveAndEnabled) return;
            foreach (var entry in entries) if (entry.Rect != null) Animate(entry, Time.unscaledTime);
        }
        private void OnDisable() { RetireAll(); session = null; revision = -1; }
    }
}
