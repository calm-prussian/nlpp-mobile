using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using LovePlus.AI;

namespace LovePlus.Demo
{
    public sealed class LovePlusAiPanel : IDisposable
    {
        private readonly Font font;
        private readonly LovePlusTitleBar title;
        private readonly Text date, transcript, status;
        private readonly ScrollRect scroll;
        private readonly RectTransform history, composer;
        private readonly LovePlusTexturedButton send, back, settings;
        private readonly List<string> lines = new List<string>();
        private readonly Action submit, cancel;
        private GameObject modal;
        private RectTransform modalFrame;
        private float modalHeight;
        private Text logText;
        private Func<string> logSource;
        private bool busy, ready, disposed;
        public InputField Input { get; }
        public GameObject Root { get; }
        public bool Busy => busy;
        public bool HasModal => modal != null;
        public string Transcript => transcript.text;
        public string Status => status.text;

        public LovePlusAiPanel(RectTransform parent, Transform titleParent, Font font,
            Action submit, Action cancel, Action exit, Action configure)
        {
            this.font = font; this.submit = submit; this.cancel = cancel;
            var root = Rect(parent, "AI Page"); Stretch(root, Vector2.zero, Vector2.zero); Root = root.gameObject;
            title = LovePlusTitleBar.Create(titleParent ?? root, font, "AI Title Bar", "AI");
            title.ShowShadow = false; title.ThinShadowPixels = 2;
            title.Label.rectTransform.anchoredPosition = new Vector2(74, 0);
            title.Label.rectTransform.sizeDelta = new Vector2(80, 27); title.Label.alignment = TextAnchor.MiddleRight;
            date = Label(title.transform, "AI Date", 11);
            date.rectTransform.anchoredPosition = new Vector2(-37, 0); date.rectTransform.sizeDelta = new Vector2(156, 27);
            date.alignment = TextAnchor.MiddleLeft;
            back = LovePlusTexturedButton.Create(root, font, "AI Back", "返回", Vector2.zero, new Vector2(46, 25), exit, fontSize: 11);
            Anchor((RectTransform)back.transform, new Vector2(0, 1), new Vector2(31, -43));
            settings = LovePlusTexturedButton.Create(root, font, "AI Settings", "配置", Vector2.zero, new Vector2(46, 25), configure, fontSize: 11);
            Anchor((RectTransform)settings.transform, Vector2.one, new Vector2(-31, -43));
            status = Label(root, "AI Status", 8);
            Anchor(status.rectTransform, new Vector2(.5f, 1), new Vector2(0, -43));
            status.rectTransform.sizeDelta = new Vector2(128, 22); status.alignment = TextAnchor.MiddleCenter; Outline(status);

            history = Rect(root, "AI Conversation");
            var viewport = Rect(history, "AI Conversation Viewport"); Stretch(viewport, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            transcript = Label(viewport, "AI Transcript", 9); Outline(transcript);
            transcript.alignment = TextAnchor.UpperLeft; transcript.verticalOverflow = VerticalWrapMode.Overflow;
            transcript.lineSpacing = 1.08f;
            transcript.rectTransform.anchorMin = new Vector2(0, 1); transcript.rectTransform.anchorMax = Vector2.one;
            transcript.rectTransform.pivot = new Vector2(.5f, 1); transcript.rectTransform.sizeDelta = Vector2.zero;
            transcript.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll = history.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = transcript.rectTransform;
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped;

            composer = Rect(root, "AI Composer");
            var input = Rect(composer, "AI Text Input"); Stretch(input, Vector2.zero, new Vector2(-54, 0));
            var border = input.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            border.ConfigureBorder(4, 1, new Color32(169, 213, 214, 255)); border.color = new Color(1, 1, 1, .94f);
            input.gameObject.AddComponent<RectMask2D>();
            Input = input.gameObject.AddComponent<InputField>(); Input.targetGraphic = border; Input.transition = Selectable.Transition.None;
            Input.textComponent = Label(input, "AI Input Text", 11);
            Stretch(Input.textComponent.rectTransform, new Vector2(6, 3), new Vector2(-6, -3));
            Input.textComponent.alignment = TextAnchor.MiddleLeft;
            var placeholder = Label(input, "AI Placeholder", 10); Stretch(placeholder.rectTransform, new Vector2(6, 3), new Vector2(-6, -3));
            placeholder.text = "想和她说些什么？"; placeholder.color = new Color(.4f, .45f, .45f); placeholder.alignment = TextAnchor.MiddleLeft;
            Input.placeholder = placeholder; Input.characterLimit = LovePlusAiConversation.InputLimit; Input.lineType = InputField.LineType.MultiLineNewline;
            Input.selectionColor = new Color(.25f, .9f, .95f, .3f); Input.onValueChanged.AddListener(_ => RefreshSend());
            send = LovePlusTexturedButton.Create(composer, font, "AI Send", "发送", Vector2.zero, new Vector2(48, 30), () =>
            { if (!disposed) { if (busy) this.cancel(); else if (!string.IsNullOrWhiteSpace(Input.text)) this.submit(); } }, fontSize: 11);
            var sendRect = (RectTransform)send.transform; Anchor(sendRect, new Vector2(1, .5f), Vector2.zero); sendRect.pivot = new Vector2(1, .5f);
            SetBottom(0); RefreshSend();
        }
        public void SetStatus(string value) { if (!disposed) status.text = value; }
        public void SetReady(bool value) { if (disposed) return; ready = value; RefreshSend(); }
        public void SetBusy(bool value) { if (disposed) return; busy = value; RefreshSend(); }
        private void RefreshSend()
        {
            if (send == null) return;
            send.Label.text = busy ? "停止" : "发送"; send.interactable = busy || ready && !string.IsNullOrWhiteSpace(Input.text);
            Input.interactable = ready && !busy;
        }
        public void ResetConversation(string greeting) { lines.Clear(); Input.text = string.Empty; Append(null, greeting); }
        public void Append(string speaker, string value)
        {
            if (disposed) return;
            lines.Add((string.IsNullOrEmpty(speaker) ? "" : speaker + "：") + value);
            if (lines.Count > 26) lines.RemoveAt(0);
            transcript.text = string.Join("\n", lines);
            LayoutRebuilder.ForceRebuildLayoutImmediate(transcript.rectTransform);
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 0;
            LayoutRebuilder.ForceRebuildLayoutImmediate(transcript.rectTransform);
            scroll.verticalNormalizedPosition = 0;
        }
        public LovePlusAiTouchSurface AttachTouchSurface(Func<Vector2, byte> regionResolver,
            Action<LovePlusAiTouchKind, byte> handler) =>
            disposed ? null : LovePlusAiTouchSurface.Attach(Root.transform, regionResolver, handler);

        public void ShowOptions(string caption, IReadOnlyList<(string label, Action select)> choices, Action returnTo = null,
            int page = 0, Func<string, IReadOnlyList<(string label, Action select)>> lookup = null, string query = "")
        {
            var singlePageSeven = lookup == null && choices.Count == 7 && page == 0;
            var pageSize = singlePageSeven ? 7 : 6;
            var modalH = lookup != null ? 330 : singlePageSeven ? 318 : 285;
            var frame = OpenModal(caption, modalH);
            if (lookup != null)
            {
                var search = Rect(frame, "AI Performance Search");
                search.anchoredPosition = new Vector2(-26, 113);
                search.sizeDelta = new Vector2(176, 24);
                var background = search.gameObject.AddComponent<Image>();
                background.color = new Color(1, 1, 1, .92f);
                var field = search.gameObject.AddComponent<InputField>();
                field.targetGraphic = background;
                field.textComponent = Label(search, "AI Search Text", 11);
                field.textComponent.alignment = TextAnchor.MiddleLeft;
                Stretch(field.textComponent.rectTransform, new Vector2(5, 0), new Vector2(-5, 0));
                var placeholder = Label(search, "AI Search Hint", 10);
                placeholder.text = "搜索名称或编号";
                placeholder.color = new Color(.4f, .45f, .45f);
                placeholder.alignment = TextAnchor.MiddleLeft;
                Stretch(placeholder.rectTransform, new Vector2(5, 0), new Vector2(-5, 0));
                field.placeholder = placeholder;
                field.characterLimit = 48;
                field.text = query;
                void Filter()
                {
                    var value = field.text.Trim();
                    ShowOptions(caption, lookup(value), returnTo, lookup: lookup, query: value);
                }
                LovePlusTexturedButton.Create(frame, font, "AI Search Apply", "搜索",
                    new Vector2(91, 113), new Vector2(47, 24), Filter, fontSize: 10);
            }
            var count = Mathf.Min(pageSize, choices.Count - page * pageSize);
            var startY = singlePageSeven ? 96f : 82f;
            var stepY = singlePageSeven ? 28f : 29f;
            var btnH = singlePageSeven ? 24f : 25f;
            for (var i = 0; i < count; i++)
            {
                var choice = choices[page * pageSize + i];
                LovePlusTexturedButton.Create(frame, font, "AI Option " + (page * pageSize + i), choice.label,
                    new Vector2(0, startY - i * stepY), new Vector2(228, btnH), () => { CloseModal(); choice.select?.Invoke(); }, fontSize: 11);
            }
            if (choices.Count == 0) ModalLabel(frame, "当前没有可用项目", new Vector2(0, 40), new Vector2(220, 40), 11);
            if (choices.Count > pageSize)
            {
                var prev = LovePlusTexturedButton.Create(frame, font, "AI Previous", "上一页", new Vector2(-80, -103), new Vector2(64, 24),
                    () => ShowOptions(caption, choices, returnTo, page - 1, lookup, query), fontSize: 10); prev.interactable = page > 0;
                ModalLabel(frame, (page + 1) + "/" + ((choices.Count + pageSize - 1) / pageSize), new Vector2(0, -103), new Vector2(60, 20), 10);
                var next = LovePlusTexturedButton.Create(frame, font, "AI Next", "下一页", new Vector2(80, -103), new Vector2(64, 24),
                    () => ShowOptions(caption, choices, returnTo, page + 1, lookup, query), fontSize: 10); next.interactable = (page + 1) * pageSize < choices.Count;
            }
            LovePlusTexturedButton.Create(frame, font, "AI Modal Close", returnTo == null ? "关闭" : "返回",
                new Vector2(0, singlePageSeven ? -136 : -125), new Vector2(84, 25),
                () => { CloseModal(); returnTo?.Invoke(); }, fontSize: 11);
        }
        public void ShowLog(Func<string> source, Action returnTo)
        {
            var frame = OpenModal("会话日志", 340); logSource = source;
            var area = Rect(frame, "AI Log Scroll"); Stretch(area, new Vector2(14, 45), new Vector2(-14, -37));
            area.gameObject.AddComponent<Image>().color = Color.clear; area.gameObject.AddComponent<RectMask2D>();
            logText = Label(area, "AI Log Details", 9); logText.alignment = TextAnchor.UpperLeft;
            logText.rectTransform.anchorMin = new Vector2(0, 1); logText.rectTransform.anchorMax = Vector2.one;
            logText.rectTransform.pivot = new Vector2(.5f, 1); logText.rectTransform.sizeDelta = Vector2.zero;
            logText.verticalOverflow = VerticalWrapMode.Overflow; logText.text = source();
            logText.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var view = area.gameObject.AddComponent<ScrollRect>(); view.viewport = area; view.content = logText.rectTransform; view.horizontal = false;
            view.movementType = ScrollRect.MovementType.Clamped;
            LovePlusTexturedButton.Create(frame, font, "AI Modal Close", "返回", new Vector2(0, -149), new Vector2(84, 25),
                () => { CloseModal(); returnTo(); }, fontSize: 11);
        }
        private RectTransform OpenModal(string caption, float height)
        {
            CloseModal(); Input.DeactivateInputField();
            var blocker = Rect(Root.transform, "AI Modal"); Stretch(blocker, Vector2.zero, Vector2.zero); modal = blocker.gameObject;
            blocker.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .18f);
            var frame = LovePlusWindowFrame.Create(blocker, "AI Telephone Dialog", LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(268, height)).rectTransform;
            modalFrame = frame; modalHeight = height; FitModal();
            ModalLabel(frame, caption, new Vector2(0, height / 2 - 23), new Vector2(236, 25), 13);
            return frame;
        }
        private void ModalLabel(Transform parent, string text, Vector2 position, Vector2 size, int fontSize)
        { var label = Label(parent, "AI Modal Label", fontSize); label.text = text; label.alignment = TextAnchor.MiddleCenter; label.rectTransform.anchoredPosition = position; label.rectTransform.sizeDelta = size; }
        private void FitModal()
        {
            if (modalFrame == null) return;
            var available = ((RectTransform)Root.transform).rect.size - new Vector2(16, 70);
            modalFrame.localScale = Vector3.one * Mathf.Clamp(Mathf.Min(1, available.x / 268, available.y / modalHeight), .1f, 1);
        }
        public void CloseModal()
        {
            if (modal == null) return;
            modal.SetActive(false); UnityEngine.Object.Destroy(modal); modal = null; modalFrame = null; logText = null; logSource = null;
        }
        private void SetBottom(float lift)
        {
            composer.anchorMin = history.anchorMin = Vector2.zero; composer.anchorMax = history.anchorMax = new Vector2(1, 0);
            composer.offsetMin = new Vector2(8, 7 + lift); composer.offsetMax = new Vector2(-8, 39 + lift);
            history.offsetMin = new Vector2(10, 46 + lift); history.offsetMax = new Vector2(-10, 104 + lift);
        }
        public void Tick(DateTime now, int girl, string scheduleTag = null)
        {
            if (disposed) return;
            title.Label.text = "AI · " + new[] { "爱花", "凛子", "宁宁" }[girl];
            var compactTag = string.IsNullOrEmpty(scheduleTag) ? null :
                scheduleTag.Length <= 6 ? scheduleTag : scheduleTag.Substring(0, 5) + "…";
            date.text = string.IsNullOrEmpty(compactTag)
                ? now.ToString("MM/dd HH:mm")
                : now.ToString("MM/dd HH:mm") + " · " + compactTag;
            var rect = (RectTransform)Root.transform; var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var safeBottom = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(new Vector3(0, rect.rect.yMin, 0))).y;
            var keyboard = TouchScreenKeyboard.visible ? TouchScreenKeyboard.area.height : 0;
            SetBottom(modal == null && keyboard > 0 ? Mathf.Max(0, keyboard - safeBottom) / Mathf.Max(.01f, canvas.scaleFactor) : 0);
            FitModal();
            if (logText != null && logSource != null) { var text = logSource(); if (logText.text != text) logText.text = text; }
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; CloseModal(); Input.DeactivateInputField();
            Input.onValueChanged.RemoveAllListeners(); send.onClick.RemoveAllListeners(); back.onClick.RemoveAllListeners(); settings.onClick.RemoveAllListeners();
            Root.SetActive(false); title.gameObject.SetActive(false); UnityEngine.Object.Destroy(Root); UnityEngine.Object.Destroy(title.gameObject);
        }
        private static void Outline(Text text)
        { var outline = text.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(1, 1, 1, .8f); outline.effectDistance = new Vector2(.45f, -.45f); }
        private static void Anchor(RectTransform rect, Vector2 anchor, Vector2 position)
        { rect.anchorMin = rect.anchorMax = anchor; rect.anchoredPosition = position; }
        private static RectTransform Rect(Transform parent, string name)
        { var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.SetParent(parent, false); return rect; }
        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = min; rect.offsetMax = max; }
        private Text Label(Transform parent, string name, int size)
        {
            var text = Rect(parent, name).gameObject.AddComponent<Text>(); LovePlusFonts.Bind(text, font);
            text.fontSize = size; text.color = LovePlusTitleBar.TitleColor; text.supportRichText = false; text.raycastTarget = false; return text;
        }
    }
}
