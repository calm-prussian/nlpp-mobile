using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Two rows of original-inspired diary cards below the calendar.</summary>
    public sealed class LovePlusLoverDiaryView : MonoBehaviour
    {
        public const float Height = 156;
        public static float HeightFor(LovePlusLoverDiaryPresentation day) => day.OutsideSlots.Count > 0 ? 176 : Height;
        public static float ContentBottomFor(LovePlusLoverDiaryPresentation day) => day.OutsideSlots.Count > 0 ? 172 : 152;
        private bool initialized;
        public void Initialize(Font font, LovePlusLoverDiaryPresentation day,
            Action<LovePlusLoverDiaryPresentation.Event> selected = null)
        {
            if (day == null) throw new ArgumentNullException(nameof(day));
            if (initialized) throw new InvalidOperationException("Diary view is already initialized.");
            initialized = true;
            var art = gameObject.AddComponent<LovePlusOriginalLayoutUi>();
            art.ResourceRoot = "LovePlusDemo/UI/Calendar/Diary/";
            foreach (var slot in day.Slots)
                LovePlusDiarySlotCard.Create(transform, new Vector2(slot.Index % 2 == 0 ? -64 : 64,
                    -2 - slot.Index / 2 * 78), font, art, slot, selected);
            if (day.OutsideSlots.Count > 0)
            {
                LovePlusDiarySlotCard.CreateText(transform, "Outside period records", "时段外记录", font,
                    new Vector2(-99, -163), new Vector2(56, 16), 7, TextAnchor.MiddleLeft);
                LovePlusDiarySlotCard.CreateEventRow(transform, new Vector2(-65, -163), 188, day.OutsideSlots, font, art, selected);
            }
        }
    }
}
