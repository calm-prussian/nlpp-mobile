using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusTravelStaffRoll : MonoBehaviour
    {
        private const float BaseFontUnits = 12f; // Leaves comfortable vertical leading inside the 20-unit LineHeight pitch.
        private const float EdgeMarginUnits = 8f;
        private const float OutlinePaddingPixels = 4f;

        private ScenarioRuntime runtime;
        private LovePlusLoverScriptProcessState process;
        private RectTransform artwork;
        private Font font;
        private Func<ushort, int, string> resolveText;
        private Action<Exception> failed;
        private LovePlusTravelStaffRollPlayback playback;
        private RectTransform viewport;
        private ulong previousTick;
        private float previousScale;
        private float previousViewportHeight;
        private readonly RectTransform[] strips = new RectTransform[LovePlusTravelStaffRollPlayback.StripCount];
        private readonly Text[,] labels = new Text[LovePlusTravelStaffRollPlayback.StripCount, 3];
        private readonly int[] shownRows = new int[LovePlusTravelStaffRollPlayback.StripCount];

        public void Configure(ScenarioRuntime owner, NativeCommandRegistry commands, RectTransform artworkRoot,
            Font uiFont, Func<ushort, int, string> text, Action<Exception> onFailure)
        {
            runtime = owner ?? throw new ArgumentNullException(nameof(owner));
            process = owner.LoverScriptProcess;
            artwork = artworkRoot;
            font = uiFont;
            resolveText = text;
            failed = onFailure;
            commands.Register(1130, context =>
            {
                RequireOwner(context);
                if (context.Arguments.Count == 2)
                {
                    Release();
                    playback = new LovePlusTravelStaffRollPlayback(context.RequireLastArgument(),
                        unchecked((byte)context.RequireArgument(0)));
                }
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(1131, context =>
            {
                RequireOwner(context);
                Release();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            if (commands.TryGetHandler(1132, out var wait))
            {
                commands.Register(1132, context =>
                {
                    RequireOwner(context);
                    return wait(context);
                }, replace: true);
            }
        }

        public bool IsPending(ScenarioRuntime owner) =>
            Owns(owner) && playback != null && !playback.IsComplete;
        public bool IsDisplaying => IsPending(runtime);

        private bool Owns(ScenarioRuntime owner) => runtime != null && ReferenceEquals(owner, runtime) &&
            ReferenceEquals(owner.LoverScriptProcess, process) && process?.Kvs.IsDisposed != true;

        private void RequireOwner(NativeCommandContext context)
        {
            if (!Owns(context.Runtime))
                throw new InvalidOperationException("Travel credits belong to a retired script.");
        }

        private void Update()
        {
            if (!Owns(runtime) || playback == null || playback.IsComplete) return;
            try
            {
                var now = unchecked((ulong)(Time.realtimeSinceStartupAsDouble * 1_000_000_000.0));
                if (viewport == null)
                {
                    CreateView();
                    previousTick = now;
                    return;
                }
                playback.Tick(now - previousTick);
                previousTick = now;
                if (playback.IsComplete) ReleaseView();
                else RefreshView();
            }
            catch (Exception error)
            {
                var onFailure = failed;
                Retire();
                onFailure?.Invoke(error);
            }
        }

        private void CreateView()
        {
            viewport = new GameObject("Travel Staff Roll", typeof(RectTransform), typeof(RectMask2D))
                .GetComponent<RectTransform>();
            viewport.SetParent(artwork, false);
            viewport.SetAsLastSibling();
            viewport.anchorMin = viewport.anchorMax = new Vector2(.5f, .5f);
            previousScale = -1f;
            previousViewportHeight = -1f;
            for (var strip = 0; strip < strips.Length; strip++)
            {
                var row = new GameObject("Credit strip", typeof(RectTransform)).GetComponent<RectTransform>();
                row.SetParent(viewport, false);
                row.sizeDelta = Vector2.zero;
                row.gameObject.SetActive(false);
                strips[strip] = row;
                shownRows[strip] = -1;
                for (var column = 0; column < 3; column++)
                {
                    var label = new GameObject("Credit column", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                    label.rectTransform.SetParent(row, false);
                    label.rectTransform.pivot = new Vector2(column == 0 ? .5f : column == 1 ? 1f : 0f, 1f);
                    label.alignment = column == 0 ? TextAnchor.UpperCenter :
                        column == 1 ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
                    label.font = font;
                    label.color = Color.white;
                    label.supportRichText = false;
                    label.horizontalOverflow = HorizontalWrapMode.Overflow;
                    label.verticalOverflow = VerticalWrapMode.Overflow;
                    label.raycastTarget = false;
                    var outline = label.gameObject.AddComponent<Outline>();
                    outline.effectColor = new Color(0f, 0f, 0f, .85f);
                    outline.effectDistance = new Vector2(1.2f, -1.2f);
                    var shadow = label.gameObject.AddComponent<Shadow>();
                    shadow.effectColor = new Color(0f, 0f, 0f, .7f);
                    shadow.effectDistance = new Vector2(1f, -1f);
                    labels[strip, column] = label;
                }
            }
        }

        private void RefreshView()
        {
            // The retail text is rotated inside the 400×240 viewport. Project
            // that scroll span across the full portrait artwork height so rows
            // enter from below the bottom screen edge and clear the top edge.
            var artworkHeight = artwork.rect.height;
            var scale = Mathf.Min(artwork.rect.width / 240f, artworkHeight / 400f);
            if (scale <= 0f || artworkHeight <= 0f) return;
            var yScale = Mathf.Max(scale, artworkHeight / 400f);
            var resized = scale != previousScale || artworkHeight != previousViewportHeight;
            if (resized) viewport.sizeDelta = new Vector2(240f * scale, artworkHeight);
            previousScale = scale;
            previousViewportHeight = artworkHeight;
            for (var strip = 0; strip < strips.Length; strip++)
            {
                var row = playback.StripRow(strip);
                if (row < 0)
                {
                    if (shownRows[strip] >= 0) strips[strip].gameObject.SetActive(false);
                    shownRows[strip] = -1;
                    continue;
                }
                var rowHeight = playback.RowHeight(row);
                strips[strip].anchoredPosition = new Vector2(
                    0f,
                    playback.StripPosition(strip) * yScale - rowHeight * 0.5f * (yScale - scale));
                var changed = shownRows[strip] != row;
                if (!changed && !resized) continue;
                shownRows[strip] = row;
                for (var column = 0; column < 3; column++)
                {
                    var label = labels[strip, column];
                    if (changed) label.text = playback.ColumnText(row, column, resolveText);
                    var maxWidth = (column == 0 ? 240f - EdgeMarginUnits * 2f : 110f - EdgeMarginUnits) * scale;
                    label.rectTransform.sizeDelta = new Vector2(maxWidth, 400f * scale);
                    label.rectTransform.anchoredPosition = new Vector2(column == 0 ? 0 : column == 1 ? -10 : 10,
                        playback.ColumnOffset(row, column)) * scale;
                    var targetFontSize = Mathf.Max(1, Mathf.RoundToInt(BaseFontUnits * scale));
                    label.fontSize = targetFontSize;
                    if (label.font != null && !string.IsNullOrEmpty(label.text) && maxWidth > OutlinePaddingPixels)
                    {
                        var limit = maxWidth - OutlinePaddingPixels;
                        var width = label.preferredWidth;
                        if (width > limit)
                        {
                            label.fontSize = Mathf.Max(1, Mathf.FloorToInt(targetFontSize * (limit / width)));
                            while (label.fontSize > 1 && label.preferredWidth > limit)
                                label.fontSize--;
                        }
                    }
                    if (font != null && font.lineHeight > 0 && font.fontSize > 0)
                        label.lineSpacing = LovePlusTravelStaffRollPlayback.LineHeight * scale * font.fontSize /
                            (font.lineHeight * label.fontSize);
                }
                if (changed) strips[strip].gameObject.SetActive(true);
            }
        }

        private void ReleaseView()
        {
            if (viewport == null) return;
            viewport.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(viewport.gameObject);
            else DestroyImmediate(viewport.gameObject);
            viewport = null;
        }

        private void Release()
        {
            ReleaseView();
            playback = null;
        }

        public void Retire()
        {
            Release();
            runtime = null;
            process = null;
            artwork = null;
            resolveText = null;
            failed = null;
            enabled = false;
        }

        private void OnDestroy() => Release();
    }
}
