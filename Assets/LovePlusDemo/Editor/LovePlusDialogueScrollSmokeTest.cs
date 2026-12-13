using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Exercises actual font metrics with the reported t084 object88 line.</summary>
    public static class LovePlusDialogueScrollSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var output = Path.GetFullPath("build/dialogue-scroll-ui");
            Directory.CreateDirectory(output);
            var rows = new List<object>();
            var fonts = new[] { "chill-round-f.ttf", "lxgw-wenkai.ttf", "NotoSansCJKjp-Regular.otf" };
            foreach (var file in fonts)
            {
                var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/LovePlusDemo/Fonts/" + file);
                Require(font != null, "Missing actual dialogue font " + file);
                var root = new GameObject("Dialogue Scroll Metric Fixture", typeof(RectTransform), typeof(RectMask2D));
                try
                {
                    var viewport = (RectTransform)root.transform;
                    viewport.sizeDelta = new Vector2(224, 53);
                    var label = new GameObject("Line", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                    label.transform.SetParent(root.transform, false);
                    var text = label.GetComponent<Text>();
                    text.font = font;
                    text.fontSize = 11;
                    text.alignment = TextAnchor.UpperLeft;
                    var scroller = root.AddComponent<LovePlusDialogueTextScroller>();
                    scroller.Initialize(text, 8);
                    Verify(text, scroller);
                    VerifyClosingPunctuation(text, scroller);
                    rows.Add(new { font = file, passed = true, offset = scroller.ScrollOffset });
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            File.WriteAllText(Path.Combine(output, "result.json"), JsonConvert.SerializeObject(new
            {
                passed = true, source = "t084 object88 record2", fonts = rows,
                checks = "actual four-line content, prefix typing, clipping, reset, width/font-size changes"
            }, Formatting.Indented));
            Debug.Log("LOVEPLUS_DIALOGUE_SCROLL_OK: " + output);
        }

        public static void Verify(Text text, LovePlusDialogueTextScroller scroller)
        {
            var original = XDocument.Load(Path.Combine(Application.dataPath, "..", "extracted/patch/script/t084.xml"))
                .Descendants("Dialog").Select(x => x.Value.Replace("\r\n", "\n"))
                .Single(x => x.StartsWith("嗯。\n说真的，要是那个尺码的话，", StringComparison.Ordinal));
            var savedText = text.text;
            var savedFontSize = text.fontSize;
            var savedSpacing = text.lineSpacing;
            var viewport = (RectTransform)scroller.transform;
            var savedWidth = viewport.sizeDelta.x;
            try
            {
                scroller.SetText(original);
                Populate(text);
                var count = text.cachedTextGenerator.lineCount;
                Require(count >= 4, "The reported t084 fixture did not lay out at least four lines.");
                VerifyMask(text, scroller);

                // The real presenter submits these prefixes while typing, then
                // submits the full line on an early pointer click.
                foreach (var length in new[] { 1, original.IndexOf('\n') + 1, original.Length - 1, original.Length })
                {
                    scroller.SetText(original.Substring(0, length));
                    Populate(text);
                    VerifyMask(text, scroller);
                }
                scroller.SetText("嗯。");
                Require(Mathf.Approximately(scroller.ScrollOffset, 0), "A new short line retained the previous scroll.");
                scroller.SetText(string.Empty);
                Require(Mathf.Approximately(scroller.ScrollOffset, 0), "Clearing a line retained the previous scroll.");

                foreach (var fontSize in new[] { 11, 15 })
                foreach (var width in new[] { 224f, 112f })
                {
                    text.fontSize = fontSize;
                    viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                    text.lineSpacing = 1.15f;
                    scroller.SetText(original);
                    Populate(text);
                    VerifyMask(text, scroller);
                    Require(scroller.ScrollOffset > 0, "Wrapped or resized long dialogue did not scroll.");
                }
                // Font/width changes can occur without another typewriter
                // character (e.g. changing the shared font or fitting a clone).
                scroller.SetText(original);
                text.fontSize = 11;
                text.lineSpacing = 1;
                viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 224);
                scroller.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
                Populate(text);
                VerifyMask(text, scroller);
                Require(Mathf.Abs(scroller.ScrollOffset - Mathf.Max(0f, text.preferredHeight -
                    (viewport.rect.height - viewport.GetComponent<RectMask2D>().padding.y - scroller.TopPadding))) < .1f,
                    "A font/width change without another character left stale scroll geometry.");
            }
            finally
            {
                text.fontSize = savedFontSize;
                text.lineSpacing = savedSpacing;
                viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, savedWidth);
                scroller.SetText(savedText);
            }
        }

        private static void Populate(Text text)
        {
            text.cachedTextGenerator.Populate(text.text, text.GetGenerationSettings(text.rectTransform.rect.size));
        }

        private static void VerifyClosingPunctuation(Text text, LovePlusDialogueTextScroller scroller)
        {
            const string sentence = "这个世界上，只有一个人，会喜欢上凛子的人。";
            var viewport = (RectTransform)scroller.transform;
            var originalWidth = viewport.rect.width;
            var fixtureWidth = Enumerable.Range(44, 180).FirstOrDefault(width =>
            {
                var settings = text.GetGenerationSettings(new Vector2(width, 53));
                var baseline = text.cachedTextGenerator;
                baseline.Populate(sentence, settings);
                return baseline.lines.Any(row => row.startCharIdx == sentence.Length - 1);
            });
            Require(fixtureWidth != 0, "Unity's baseline must reproduce the orphaned full stop.");
            try
            {
                viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, fixtureWidth);
                scroller.SetText(sentence);
                Populate(text);
                Require(text.text.Contains("\n人。") && text.text.Replace("\n", "") == sentence &&
                    !text.cachedTextGenerator.lines.Any(row =>
                        row.startCharIdx < text.text.Length && "，。".IndexOf(text.text[row.startCharIdx]) >= 0),
                    "Closing punctuation must stay with the preceding glyph.");
                viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 512);
                scroller.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
                Require(text.text == sentence, "A wider viewport must remove temporary line breaks.");
                scroller.SetText("第一句\n第二句。");
                Require(text.text == "第一句\n第二句。", "An authored line break must survive layout.");
            }
            finally
            {
                viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, originalWidth);
                scroller.SetText(string.Empty);
            }
        }

        private static void VerifyMask(Text text, LovePlusDialogueTextScroller scroller)
        {
            var viewport = (RectTransform)scroller.transform;
            var mask = viewport.GetComponent<RectMask2D>();
            Require(mask != null && Mathf.Approximately(mask.padding.w, scroller.TopPadding),
                "Scrolled dialogue can draw into the top inset.");
            var lines = text.cachedTextGenerator.lines;
            if (lines.Count == 0) return;

            // UILineInfo.height excludes the space between rows. For example,
            // three 11-unit rows at 13-unit advances occupy 37, not 33 units.
            // Count intersections with the actual, scrolled row rectangles so
            // even a partially visible fourth row fails this check.
            const float epsilon = .01f;
            var ppu = text.pixelsPerUnit;
            var available = viewport.rect.height - mask.padding.y - mask.padding.w;
            var visibleTop = scroller.ScrollOffset;
            var visibleBottom = visibleTop + available;
            var firstTop = lines[0].topY;
            var visibleRows = 0;
            foreach (var line in lines)
            {
                var top = (firstTop - line.topY) / ppu;
                var bottom = top + line.height / ppu;
                if (line.height > 0 && bottom > visibleTop + epsilon && top < visibleBottom - epsilon)
                    visibleRows++;
            }
            var details = "font=" + text.font.name + ", fontSize=" + text.fontSize +
                ", spacing=" + text.lineSpacing + ", width=" + viewport.rect.width +
                ", mask=" + available + ", scroll=" + visibleTop + ", ppu=" + ppu +
                ", rows=" + string.Join(";", lines.Select(l =>
                    l.startCharIdx + ":height=" + l.height + ":top=" + l.topY));
            Require(visibleRows <= 3,
                "More than three actual font rows intersect the dialogue mask: " + details);
            if (lines.Count > 3)
            {
                Require(visibleTop >= lines[0].height / ppu - epsilon,
                    "Long dialogue retained part of its first row: " + details);
                var fourthTop = (firstTop - lines[3].topY) / ppu;
                Require(available <= fourthTop + epsilon,
                    "The dialogue mask admits the start of a fourth unscrolled row: " + details);
            }
        }

        private static void Require(bool value, string detail)
        {
            if (!value) throw new InvalidOperationException(detail);
        }
    }
}
