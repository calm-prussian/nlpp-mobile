using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Shared read-only diary card: authored icons, compact portrait
    /// geometry, period tint, gray heading and one scrollable row of badges.</summary>
    public static class LovePlusDiarySlotCard
    {
        public const float Width = 124;
        public const float Height = 72;
        private static readonly string[] Periods = { "MORNING", "AFTERNOON", "EVENING", "NIGHT" };
        private static readonly Color32[] Tones =
        {
            new Color32(184, 222, 239, 255), new Color32(255, 235, 158, 255),
            new Color32(255, 169, 139, 255), new Color32(157, 176, 221, 255)
        };
        private static readonly Color Ink = new Color32(67, 74, 77, 255);

        public static RectTransform Create(Transform parent, Vector2 topCenter, Font font,
            LovePlusOriginalLayoutUi art, LovePlusLoverDiaryPresentation.Slot slot,
            Action<LovePlusLoverDiaryPresentation.Event> selected = null)
        {
            var root = LovePlusOriginalLayoutUi.Rect("Diary slot " + slot.Index, parent, topCenter, new Vector2(Width, Height));
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, 1);
            var tone = Tones[slot.Index];
            Surface(root, "Period border", new Vector2(0, -36), new Vector2(Width, Height), tone, 6);
            Surface(root, "Card face", new Vector2(0, -34), new Vector2(Width-2, Height-6), Color.Lerp(Color.white, tone, .18f), 5);
            // Full-width title strip with only the card's top corners rounded.
            // Clip a taller rounded surface so the lower edge stays square.
            var heading = AtOrigin(LovePlusOriginalLayoutUi.Rect("Gray heading", root,
                new Vector2(0, -10.5f), new Vector2(Width-2, 19)));
            heading.gameObject.AddComponent<RectMask2D>();
            Surface(heading, "Gray fill", new Vector2(0, -9.5f), new Vector2(Width-2, 38),
                new Color32(223, 224, 224, 255), 5);
            CreateText(root, "Period", Periods[slot.Index], font, new Vector2(-30, -10), new Vector2(58, 17), 7, TextAnchor.MiddleLeft);
            CreateText(root, "Action title", slot.Title, font, new Vector2(30, -10), new Vector2(56, 17), 9, TextAnchor.MiddleCenter);
            var empty = slot.BadgeStateKnown && !slot.HasAction && slot.Events.Count == 0;
            var iconId = slot.HasAction
                ? LovePlusStoryScheduleIconPlayer.StaticDiaryIconIdFor(slot.Category)
                : slot.Events.Count > 0 ? 30 : empty ? 38 : 0;
            // Diary stores a category, not the historical action variant. Use
            // native 0x545c90(category, 0) directly against Package_05246 static icons.
            var picture = iconId >= 0 ? "Scd_Acticon_L_" + iconId.ToString("00") : "Scd_Acticon_L_00";
            AtOrigin(art.Picture("Schedule icon", root, picture, new Vector2(-34, -44), new Vector2(44, 44)));
            if (slot.HasAction && slot.Grade < 5)
                // Native 0x3108d8 -> 0x7c4c18 maps grade 0..4 (worst..best) to EvaluationIcon05..01.
                AtOrigin(art.Picture("Recorded evaluation", root, "EvaluationIcon" + (5 - slot.Grade).ToString("00"),
                    new Vector2(-18, -34), new Vector2(28, 28)));
            if (!slot.BadgeStateKnown)
                CreateText(root, "Incomplete record", "记录不完整", font, new Vector2(25, -44), new Vector2(60, 24), 8, TextAnchor.MiddleCenter);
            else CreateEventRow(root, new Vector2(-7, -44), 65, slot.Events, font, art, selected);
            return root;
        }

        public static void CreateEventRow(Transform parent, Vector2 position, float width,
            IReadOnlyList<LovePlusLoverDiaryPresentation.Event> events, Font font, LovePlusOriginalLayoutUi art,
            Action<LovePlusLoverDiaryPresentation.Event> selected = null)
        {
            if (events.Count == 0) return;
            const float size = 28, pitch = 30;
            var viewport = AtOrigin(LovePlusOriginalLayoutUi.Rect("Event row", parent, position, new Vector2(width, 34)));
            viewport.pivot = new Vector2(0, .5f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit = viewport.gameObject.AddComponent<Image>(); hit.color = new Color(1, 1, 1, .001f);
            var content = LovePlusOriginalLayoutUi.Rect("Event row content", viewport, Vector2.zero,
                new Vector2(Mathf.Max(width, events.Count*pitch-2), 34));
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0, .5f);
            for (var index = 0; index < events.Count; index++)
            {
                var item = events[index];
                var root = LovePlusOriginalLayoutUi.Rect("Recorded event " + item.Index, content,
                    new Vector2(size/2+index*pitch, 0), new Vector2(size, size));
                root.anchorMin = root.anchorMax = new Vector2(0, .5f);
                var target = root.gameObject.AddComponent<Image>();
                target.color = Color.clear;
                var button = root.gameObject.AddComponent<Button>();
                button.targetGraphic = target;
                button.transition = Selectable.Transition.None;
                button.interactable = selected != null && item.SummaryIndex.HasValue;
                button.onClick.AddListener(() => selected?.Invoke(item));
                art.Picture("Event badge", root, item.BaseTexture,
                    Vector2.zero, new Vector2(size, size));
                art.Picture("Event symbol", root, item.OverlayTexture, Vector2.zero, new Vector2(size, size));
            }
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = content;
            scroll.horizontal = true; scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false; scroll.scrollSensitivity = pitch;
        }

        private static void Surface(Transform parent, string name, Vector2 position, Vector2 size, Color color, float radius)
        {
            var root = AtOrigin(LovePlusOriginalLayoutUi.Rect(name, parent, position, size));
            root.gameObject.AddComponent<CanvasRenderer>();
            var graphic = root.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            graphic.Configure(radius); graphic.color = color; graphic.raycastTarget = false;
        }

        public static Text CreateText(Transform parent, string name, string value, Font font, Vector2 position,
            Vector2 size, int pointSize, TextAnchor alignment, Color? color = null)
        {
            var root = AtOrigin(LovePlusOriginalLayoutUi.Rect(name, parent, position, size));
            var text = root.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font); text.text = value; text.fontSize = pointSize;
            text.alignment = alignment; text.color = color ?? Ink; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = Mathf.Max(4, pointSize-2); text.resizeTextMaxSize = pointSize;
            return text;
        }

        private static RectTransform AtOrigin(RectTransform rect)
        {
            rect.anchorMin = rect.anchorMax = ((RectTransform)rect.parent).pivot;
            return rect;
        }
    }
}
