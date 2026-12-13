using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusCapsuleStaffRoll : MonoBehaviour
    {
        private Canvas canvas;
        private Font font;
        private LovePlusFriendMailTextCatalog text;
        private LovePlusDialogueTextResolver dialogueTextResolver;
        private LovePlusStaffRollCaptionBank captionBank;
        private RectTransform travelArtwork;
        private ScenarioRuntime ownerRuntime;
        private LovePlusLoverScriptProcessState ownerProcess;
        private bool showOnPortableScreen;
        private RectTransform portraitDialogueWindow;
        private bool PortraitOverlay => portraitDialogueWindow != null;
        private bool fitScrollRows;
        private LovePlusHardwarePositionState hardwarePosition;
        private byte? childLcd;
        private bool retired;
        private LovePlusStaffRollPlayback child;
        private bool hasOwner, requestedAlternate;
        private int requestedGirl, requestedMode, childPhase;
        private Action<Exception> failed;
        private GameObject root;
        private RectTransform viewport;
        private Text caption;
        private readonly Text[,] strips = new Text[4, 3];
        private readonly RectTransform[] portraitStrips = new RectTransform[4];
        private readonly Text[,,] portraitRows = new Text[4, LovePlusStaffRollContent.ScrollRowsPerPage, 2];
        private (string center, string left, string right)[][] portraitPages;
        private float portraitScale;
        private readonly int[] shownPages = { -1, -1, -1, -1 };
        private string[] captions;
        private (string center, string left, string right)[] pages;
        public bool IsDisplaying => !retired && hasOwner && child?.IsComplete != true;

        public void Configure(Canvas owner, Font uiFont, LovePlusFriendMailTextCatalog catalog,
            NativeCommandRegistry commands, LovePlusStaffRollCaptionBank sharedCaptions, Action<Exception> onFailure,
            RectTransform travelRoot = null, ScenarioRuntime runtime = null, bool showOnPortableScreen = true,
            LovePlusHardwarePositionState hardwarePosition = null, RectTransform portraitDialogueWindow = null,
            LovePlusDialogueTextResolver dialogueTextResolver = null, bool fitScrollRows = false)
        {
            canvas = owner;
            font = uiFont;
            text = catalog;
            this.dialogueTextResolver = dialogueTextResolver;
            travelArtwork = travelRoot;
            ownerRuntime = runtime;
            ownerProcess = runtime?.LoverScriptProcess;
            this.showOnPortableScreen = showOnPortableScreen;
            this.portraitDialogueWindow = portraitDialogueWindow;
            this.fitScrollRows = fitScrollRows || PortraitOverlay;
            if(this.hardwarePosition!=null)this.hardwarePosition.Changed-=ObserveLcd;
            this.hardwarePosition=hardwarePosition;
            if(hardwarePosition!=null)hardwarePosition.Changed+=ObserveLcd;
            retired = false;
            enabled = true;
            captionBank = travelArtwork == null
                ? sharedCaptions ?? throw new ArgumentNullException(nameof(sharedCaptions))
                : null;
            failed = onFailure ?? throw new ArgumentNullException(nameof(onFailure));
            commands.Register(498, StartRoll, replace: true);
            commands.Register(499, context =>
            {
                var result = Arity(context);
                if (child?.IsComplete == true) Release();
                return result;
            }, replace: true);
            commands.Register(500, context =>
            {
                var result = Arity(context);
                // 3b7c48 clears readiness in phase0; it only pauses/resumes
                // active phases1/2. 498 itself has not constructed a child.
                if (child != null && (childPhase == 1 || childPhase == 2))
                {
                    child.TogglePause();
                    childPhase = childPhase == 1 ? 2 : 1;
                    RefreshView();
                }
                return result;
            }, replace: true);
            commands.Register(501, Arity, replace: true);
            commands.Register(502, context =>
            {
                var result = Arity(context);
                Release();
                return result;
            }, replace: true);
        }

        public void BindRuntime(ScenarioRuntime runtime)
        {
            if(runtime==null||retired||ownerRuntime!=null&&!ReferenceEquals(ownerRuntime,runtime))
                throw new InvalidOperationException("Credits cannot change their Process owner.");
            ownerRuntime=runtime;
            ownerProcess=runtime.LoverScriptProcess;
        }
        private void ObserveLcd(byte value) { if(child!=null&&!retired)childLcd=value; }
        public LovePlusStaffRollLcdObservation ReadNativeLcd(ScenarioRuntime runtime)
        {
            RequireOwnerRuntime(runtime);
            return new LovePlusStaffRollLcdObservation(hasOwner,childLcd);
        }
        private void RequireOwnerRuntime(ScenarioRuntime runtime)
        {
            if (retired || (ownerRuntime != null && !Owns(runtime)))
                throw new InvalidOperationException("Credits LCD belongs to a retired or foreign Process.");
        }

        internal bool OwnsTravel(ScenarioRuntime runtime) =>
            travelArtwork != null && Owns(runtime);

        internal bool Owns(ScenarioRuntime runtime) =>
            !retired && ownerRuntime != null && ReferenceEquals(runtime, ownerRuntime) &&
            ReferenceEquals(runtime.LoverScriptProcess, ownerProcess) && ownerProcess?.Kvs.IsDisposed != true;

        private ScenarioCommandResult Arity(NativeCommandContext context)
        {
            RequireOwner(context);
            return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
        }

        private void RequireOwner(NativeCommandContext context)
        {
            if (retired || (ownerRuntime != null && !Owns(context.Runtime)))
                throw new InvalidOperationException("Staff roll belongs to another script.");
        }

        private ScenarioCommandResult StartRoll(NativeCommandContext context)
        {
            var result = Arity(context);
            if (hasOwner) return result;
            var count = context.Arguments.Count;
            var girl = count == 0 ? 0 : unchecked((int)context.RequireArgument(count - 1));
            if (girl < 0 || girl > 2) girl = 0;
            var mode = count < 2 ? 0u : context.RequireArgument(count - 2);
            if (mode > 2) mode = 0;
            if ((mode == 2) != (travelArtwork != null))
                throw new NotSupportedException($"Staff roll mode {mode} does not belong to this scene.");
            requestedAlternate = count >= 3 && context.RequireArgument(count - 3) == 1;
            requestedGirl = girl;
            requestedMode = (int)mode;
            hasOwner = true;
            return result;
        }

        private void PrepareText(int girl, int mode)
        {
            if (mode != 1)
            {
                if (mode == 0) captionBank.ObserveInitialization(girl);
                captions = new string[mode == 0 ? LovePlusStaffRollContent.CaptionCount : LovePlusStaffRollContent.TravelCaptionCount];
                for (var page = 0; page < captions.Length; page++)
                    captions[page] = mode == 0 ? captionBank.Caption(page, text.Resolve) :
                        LovePlusStaffRollContent.TravelCaption(girl, page, text.Resolve);
                return;
            }

            if (fitScrollRows)
            {
                portraitPages = new (string center, string left, string right)[LovePlusStaffRollContent.ScrollPageCount][];
                for (var page = 0; page < portraitPages.Length; page++)
                    portraitPages[page] = LovePlusStaffRollContent.ScrollRows(page, ResolveScrollText);
                return;
            }

            pages = new (string center, string left, string right)[LovePlusStaffRollContent.ScrollPageCount];
            for (var page = 0; page < pages.Length; page++)
                pages[page] = LovePlusStaffRollContent.ScrollPage(page, ResolveScrollText);
        }

        private string ResolveScrollText(ushort category, int index)
        {
            var value = text.Resolve(category, index);
            return dialogueTextResolver != null && value.IndexOf('▲') >= 0
                ? dialogueTextResolver.Resolve(value, richText: false).Text
                : value;
        }

        private void CreateView(int mode)
        {
            var name = mode == 2 ? "Travel Preface" : PortraitOverlay ? "Memory Gallery Staff Roll" : "Capsule Staff Roll";
            root = new GameObject(name, typeof(RectTransform), typeof(RectMask2D));
            viewport = (RectTransform)root.transform;
            viewport.SetParent(mode == 2 ? travelArtwork : canvas.transform, false);
            viewport.anchorMin = mode == 2 ? new Vector2(0, .5f) : Vector2.zero;
            viewport.anchorMax = mode == 2 || PortraitOverlay ? Vector2.one :
                mode == 1 ? new Vector2(1, .85f) : new Vector2(1, .5f);
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            if (mode != 2)
            {
                var overlay = root.AddComponent<Canvas>();
                overlay.overrideSorting = true;
                overlay.sortingOrder = canvas.sortingOrder + 1;
            }

            if (mode != 1)
            {
                caption = CreateText("Credit caption", .5f, TextAnchor.MiddleCenter);
                if (PortraitOverlay) caption.rectTransform.pivot = new Vector2(.5f, 0f);
                return;
            }

            for (var strip = 0; strip < strips.GetLength(0); strip++)
            {
                shownPages[strip] = -1;
                if (fitScrollRows)
                {
                    var group = new GameObject($"Credit rows {strip}", typeof(RectTransform));
                    var rect = (RectTransform)group.transform;
                    rect.SetParent(viewport, false);
                    rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                    rect.pivot = new Vector2(.5f, 1f);
                    rect.sizeDelta = Vector2.zero;
                    portraitStrips[strip] = rect;
                    for (var row = 0; row < LovePlusStaffRollContent.ScrollRowsPerPage; row++)
                    for (var column = 0; column < 2; column++)
                        portraitRows[strip, row, column] = CreateText($"Credit row {row}:{column}", .5f,
                            TextAnchor.MiddleCenter, rect);
                    continue;
                }
                strips[strip, 0] = CreateText($"Credit strip {strip}", .5f, TextAnchor.UpperCenter);
                strips[strip, 1] = CreateText($"Credit left {strip}", .26f, TextAnchor.UpperLeft);
                strips[strip, 2] = CreateText($"Credit right {strip}", .74f, TextAnchor.UpperLeft);
            }
        }

        private Text CreateText(string name, float x, TextAnchor alignment, RectTransform parent = null)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            var rect = label.rectTransform;
            rect.SetParent(parent ?? viewport, false);
            rect.anchorMin = rect.anchorMax = new Vector2(x, .5f);
            rect.pivot = new Vector2(.5f, 1);
            label.font = font;
            label.alignment = alignment;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.supportRichText = false;
            label.raycastTarget = false;
            label.color = Color.white;
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, .85f);
            outline.effectDistance = new Vector2(1f, -1f);
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = Color.black;
            return label;
        }

        private void Update()
        {
            if (!hasOwner || child?.IsComplete == true || (ownerRuntime != null && !Owns(ownerRuntime))) return;
            try
            {
                if (child == null)
                {
                    // 3b9abc first calls3b9bc4; initialization is the shared
                    // caption-header writer and establishes the actual clock.
                    PrepareText(requestedGirl, requestedMode);
                    child = new LovePlusStaffRollPlayback(requestedGirl, requestedMode, requestedAlternate,
                        Time.realtimeSinceStartupAsDouble);
                    //3b7da0 child constructor1, then3b9bc4 observes actual HardwarePosition.
                    childLcd=hardwarePosition?.Current??(byte)1;
                    childPhase = 0;
                    if (showOnPortableScreen) CreateView(requestedMode);
                    RefreshView();
                    var label = requestedMode == 2 ? "LOVEPLUS_TRAVEL_PREFACE_START" : "LOVEPLUS_CAPSULE_STAFF_START";
                    Debug.Log($"{label}: girl={requestedGirl}, mode={requestedMode}");
                    return;
                }
                if (childPhase == 0) childPhase = 1; // Portable text/layout readiness.
                child.Tick(Time.realtimeSinceStartupAsDouble);
                if (child.IsComplete) childPhase = 3;
                RefreshView();
            }
            catch (Exception error)
            {
                Release();
                failed?.Invoke(error);
            }
        }

        private void RefreshView()
        {
            if (root == null) return;
            var visible = childPhase == 1 && !child.IsComplete;
            root.SetActive(visible);
            if (!visible) return;
            var scale = Mathf.Min(viewport.rect.width / 320, viewport.rect.height / 240);
            if (scale <= 0) return;
            if (child.Mode == 1 && !PortraitOverlay && viewport.parent is RectTransform parentRect &&
                parentRect.rect.height > 0f)
            {
                // Strips recycle at native position 800 (bottom edge at 480) after
                // entering at -120, so clamp portrait capsule viewports to 600 native
                // units tall to guarantee every row clears the top mask before recycling.
                var maxHeight = 600f * scale;
                var targetHeight = parentRect.rect.height * (viewport.anchorMax.y - viewport.anchorMin.y);
                var topInset = targetHeight > maxHeight ? maxHeight - targetHeight : 0f;
                if (targetHeight > maxHeight && !Mathf.Approximately(viewport.offsetMax.y, topInset))
                    viewport.offsetMax = new Vector2(viewport.offsetMax.x, topInset);
            }
            var fontSize = Mathf.Max(1, Mathf.RoundToInt(scale * (PortraitOverlay ? 16 : 20)));
            if (child.Mode != 1)
            {
                var height = child.Mode == 2 ? 80 : 44;
                caption.fontSize = fontSize;
                var pageText = child.CaptionPage < 0 ? "" : captions[child.CaptionPage];
                if (pageText != null) caption.text = pageText;
                if (PortraitOverlay)
                {
                    var windowTop = portraitDialogueWindow.TransformPoint(0, portraitDialogueWindow.rect.yMax, 0);
                    var captionBottom = viewport.InverseTransformPoint(windowTop).y + 24f * scale;
                    caption.rectTransform.sizeDelta = new Vector2(304f * scale,
                        Mathf.Max(height * scale, caption.preferredHeight + 2f));
                    caption.rectTransform.anchoredPosition = new Vector2(0f, captionBottom);
                }
                else
                {
                    caption.rectTransform.sizeDelta = new Vector2(320, height) * scale;
                    caption.rectTransform.anchoredPosition = new Vector2(0, height / 2f) * scale;
                }
                return;
            }

            if (fitScrollRows)
            {
                RefreshScrollRows(scale, fontSize);
                return;
            }

            for (var strip = 0; strip < strips.GetLength(0); strip++)
            {
                var page = child.StripPage(strip);
                if (shownPages[strip] != page)
                {
                    var lines = pages[page];
                    strips[strip, 0].text = lines.center;
                    strips[strip, 1].text = lines.left;
                    strips[strip, 2].text = lines.right;
                    shownPages[strip] = page;
                }

                var scrollOrigin = 120f * scale - viewport.rect.height * .5f;
                for (var column = 0; column < strips.GetLength(1); column++)
                {
                    var label = strips[strip, column];
                    label.rectTransform.sizeDelta = new Vector2(column == 0 ? 320 : 150, 320) * scale;
                    label.rectTransform.anchoredPosition =
                        new Vector2(0, scrollOrigin + child.StripPosition(strip) * scale);
                    label.fontSize = fontSize;
                }
            }
        }

        private void RefreshScrollRows(float scale, int fontSize)
        {
            const float rowPitch = 20f; // Original 320-unit strip, 16 authored rows.
            var scrollOrigin = 120f * scale - viewport.rect.height * .5f;
            var resized = !Mathf.Approximately(portraitScale, scale);
            portraitScale = scale;
            for (var strip = 0; strip < portraitStrips.Length; strip++)
            {
                portraitStrips[strip].anchoredPosition = new Vector2(0, scrollOrigin + child.StripPosition(strip) * scale);
                var page = child.StripPage(strip);
                if (!resized && shownPages[strip] == page) continue;
                var rows = portraitPages[page];
                for (var row = 0; row < LovePlusStaffRollContent.ScrollRowsPerPage; row++)
                {
                    var (center, left, right) = row < rows.Length ? rows[row] : default;
                    var y = -row * rowPitch * scale;
                    SetPortraitRow(portraitRows[strip, row, 0], center ?? left,
                        center != null ? 0f : -79f * scale, y,
                        (center != null ? 304f : 146f) * scale, rowPitch * scale, fontSize);
                    SetPortraitRow(portraitRows[strip, row, 1], right,
                        79f * scale, y, 146f * scale, rowPitch * scale, fontSize);
                }
                shownPages[strip] = page;
            }
        }

        private static void SetPortraitRow(Text label, string text,
            float x, float y, float width, float height, int fontSize)
        {
            label.text = text ?? "";
            var visible = !string.IsNullOrWhiteSpace(text);
            label.gameObject.SetActive(visible);
            if (!visible) return;
            label.rectTransform.anchoredPosition = new Vector2(x, y);
            label.rectTransform.sizeDelta = new Vector2(width, height);
            label.fontSize = fontSize;
            // Leave room for the shadow and shrink only the rows that need it.
            while (label.fontSize > 1 &&
                   (label.preferredWidth > width - 2f || label.preferredHeight > height - 1f))
                label.fontSize--;
        }

#if UNITY_EDITOR
        public int VisibleModeForCapture()
        {
            if (child == null || child.IsComplete || root == null || !root.activeInHierarchy) return -1;
            if (child.Mode != 1) return string.IsNullOrWhiteSpace(caption.text) ? -1 : child.Mode;
            for (var strip = 0; strip < strips.GetLength(0); strip++)
            {
                var y = child.StripPosition(strip);
                if (y < 0 || y > 160) continue;
                if (fitScrollRows)
                {
                    var rows = portraitPages[child.StripPage(strip)];
                    foreach (var row in rows)
                        if (!string.IsNullOrWhiteSpace(row.center ?? row.left) ||
                            !string.IsNullOrWhiteSpace(row.right)) return 1;
                    continue;
                }
                for (var column = 0; column < strips.GetLength(1); column++)
                    if (!string.IsNullOrWhiteSpace(strips[strip, column].text)) return 1;
            }
            return -1;
        }
#endif

        internal bool PollCompletion(ScenarioRuntime runtime)
        {
            if (!Owns(runtime) || child?.IsComplete != true) return false;
            var label = child.Mode == 2 ? "LOVEPLUS_TRAVEL_PREFACE_COMPLETE" : "LOVEPLUS_CAPSULE_STAFF_COMPLETE";
            Debug.Log($"{label}: mode={child.Mode}");
            Release();
            return true;
        }

        public void Retire()
        {
            if(hardwarePosition!=null)hardwarePosition.Changed-=ObserveLcd;
            failed = null;
            retired = true;
            ownerRuntime = null;
            ownerProcess = null;
            Release();
            enabled = false;
        }

        private void Release()
        {
            hasOwner = false;
            child = null;
            childLcd=null;
            if (root != null)
            {
                root.SetActive(false);
                if (Application.isPlaying) Destroy(root);
                else DestroyImmediate(root);
            }
            root = null;
            captions = null;
            pages = null;
            portraitPages = null;
        }

        private void OnDestroy() => Retire();
    }
}
