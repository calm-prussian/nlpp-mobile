using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    // The native menu owners request type9 pages directly, outside the script
    // VM's 1021 handle. They use the same per-slot Tutorial history.
    internal sealed class LovePlusFirstTutorialDialog : IDisposable
    {
        private static readonly int[] TodoPages = { 1, 2, 3, 5 };
        private static readonly int[] AbilityPages = { 1, 2, 3, 4, 5 };
        private static readonly int[] YouthPages = { 1, 2, 3 };
        private static readonly int[] FriendSchedulePages = { 1, 2, 3 };
        private static readonly int[] EventRecordPages = { 1, 2, 3, 4, 5 };
        private static readonly (string Label, string Base, string Symbol)[] EventRecordLegend =
        {
            ("特别事件", "Base01", "Btn03_Obj03"),
            ("纪念日事件", "Base01", "Btn03_Obj04"),
            ("实时事件", "Base01", "Btn03_Obj01"),
            ("学校事件", "Base01", "Btn03_Obj02"),
            ("其他事件", "Base02", "Btn02_Obj01"),
            ("高级约会", "Base01", "Btn01_Obj03"),
            ("约会", "Base01", "Btn01_Obj01")
        };
        private static readonly int[] TelephonePages = { 1, 2, 3, 4 };
        private readonly LovePlusPersistentSession slot;
        private readonly RectTransform root;
        private readonly Font font;
        private readonly LovePlusFriendMailTextCatalog texts;
        private readonly int titleIndex;
        private readonly string subtitle;
        private readonly int[] pages;
        private readonly bool showEventRecordLegend;
        private readonly bool stopOnSeenPage;
        private readonly Action<uint> playSound;
        private RectTransform legendPage;
        private LovePlusInformationDialog dialog;
        private bool disposed;

        public bool IsVisible => !disposed && root != null && root.gameObject.activeInHierarchy;

        public static LovePlusFirstTutorialDialog ShowTodo(Transform parent, Font font, LovePlusPersistentSession slot,
            Action<uint> playSound = null) =>
            Show(parent, font, slot, "ToDo Tutorial", 5, TodoPages, stopOnSeenPage: true, playSound: playSound);

        public static LovePlusFirstTutorialDialog ShowDateAbility(Transform parent, Font font, LovePlusPersistentSession slot,
            Action<uint> playSound = null) =>
            Show(parent, font, slot, "Date Ability Tutorial", 14, AbilityPages, stopOnSeenPage: false, playSound: playSound);

        public static LovePlusFirstTutorialDialog ShowYouth(Transform parent, Font font, LovePlusPersistentSession slot,
            Action<uint> playSound = null) =>
            Show(parent, font, slot, "Youth Tutorial", 22, YouthPages, stopOnSeenPage: true, playSound: playSound);

        public static LovePlusFirstTutorialDialog ShowFriendIntroduction(Transform parent, Font font, LovePlusPersistentSession slot,
            Action<uint> playSound = null) =>
            Show(parent, font, slot, "Friend Introduction Tutorial", 0, FriendSchedulePages, stopOnSeenPage: false, playSound: playSound);

        public static LovePlusFirstTutorialDialog ShowFriendSchedule(Transform parent, Font font, LovePlusPersistentSession slot,
            Action<uint> playSound = null) =>
            Show(parent, font, slot, "Friend Schedule Tutorial", 1, FriendSchedulePages, stopOnSeenPage: false, playSound: playSound);

        public static LovePlusFirstTutorialDialog ShowEventRecords(Transform parent, Font font, LovePlusPersistentSession slot,
            Action<uint> playSound = null) =>
            Show(parent, font, slot, "Event Records Tutorial", 2, EventRecordPages, stopOnSeenPage: false,
                showEventRecordLegend: true, playSound: playSound);

        public static LovePlusFirstTutorialDialog ShowTelephone(Transform parent, Font font, LovePlusPersistentSession slot,
            bool extraDateEligible, Action<uint> playSound = null)
        {
            var telephone = Show(parent, font, slot, "Telephone Tutorial", 11, TelephonePages, stopOnSeenPage: false,
                playSound: playSound);
            // TelephoneSequence tests ExtraDate only when group 11 did not
            // start. Closing group 11 goes directly to the selector.
            return telephone ?? (extraDateEligible
                ? Show(parent, font, slot, "Extra Date Tutorial", 15, TelephonePages, stopOnSeenPage: false,
                    playSound: playSound)
                : null);
        }

        private static LovePlusFirstTutorialDialog Show(Transform parent, Font font, LovePlusPersistentSession slot,
            string name, int group, int[] pages, bool stopOnSeenPage, bool showEventRecordLegend = false,
            Action<uint> playSound = null)
        {
            var titleIndex = LovePlusLplusPresentation.GuideTextIndex(group, 0);
            // The original owner releases its sequence if the opening
            // question has already been seen.
            if (slot == null || slot.Guide?.HasSeenTutorial(titleIndex + pages[0]) == true)
                return null;
            var tutorial = new LovePlusFirstTutorialDialog(parent, font, slot, name, titleIndex, pages, stopOnSeenPage,
                showEventRecordLegend, playSound);
            tutorial.ShowPage(0);
            return tutorial;
        }

        private LovePlusFirstTutorialDialog(Transform parent, Font font, LovePlusPersistentSession slot, string name,
            int titleIndex, int[] pages, bool stopOnSeenPage, bool showEventRecordLegend, Action<uint> playSound)
        {
            this.font = font;
            this.slot = slot;
            this.titleIndex = titleIndex;
            this.pages = pages;
            this.showEventRecordLegend = showEventRecordLegend;
            this.stopOnSeenPage = stopOnSeenPage;
            this.playSound = playSound;
            texts = LovePlusFriendMailTextCatalog.LoadFromResources();
            subtitle = texts.Resolve(0x1900, titleIndex);
            root = LovePlusInformationDialog.CreateModalLayer(parent, name);
        }

        private void ShowPage(int page)
        {
            while (page < pages.Length && slot.Guide?.HasSeenTutorial(titleIndex + pages[page]) == true)
            {
                // ToDo and Youth end on an absent handle. The other native
                // owners advance past missing handles after the question.
                if (stopOnSeenPage) { Dispose(); return; }
                page++;
            }
            if (page == pages.Length) { Dispose(); return; }

            RetirePage();
            var index = titleIndex + pages[page];
            var body = texts.Resolve(0x1900, index);
            var parent = root;
            var position = Vector2.zero;
            if (showEventRecordLegend && pages[page] == 2)
            {
                parent = CreateEventRecordLegend();
                position.y = -102f;
            }
            var opened = LovePlusInformationDialog.Create(parent, font, "Tutorial Page " + pages[page],
                position, "T U T O R I A L", subtitle);
            opened.ConfigureSysPopupSounds(playSound);
            dialog = opened;
            slot.MarkTutorialSeen(index);

            void Advance()
            {
                if (IsVisible && ReferenceEquals(dialog, opened)) ShowPage(page + 1);
            }
            void Decline()
            {
                if (IsVisible && ReferenceEquals(dialog, opened)) Dispose();
            }

            if (page == 0) opened.ShowConfirmation(body, Advance, Decline);
            else opened.ShowAcknowledgement(body, Advance, page == pages.Length - 1 ? "O K" : "下一步");
        }

        private void RetirePage()
        {
            if (dialog == null) return;
            DestroyUi(legendPage != null ? legendPage.gameObject : dialog.gameObject);
            legendPage = null;
            dialog = null;
        }

        private RectTransform CreateEventRecordLegend()
        {
            legendPage = LovePlusOriginalLayoutUi.Rect("Event Record Legend Page", root, Vector2.zero,
                new Vector2(LovePlusInformationDialog.ReferenceSize.x, 402));
            var panel = LovePlusWindowFrame.Create(legendPage, "Event Record Legend", LovePlusWindowStyle.TelephonePlus,
                new Vector2(0, 102), new Vector2(186, 178));
            var art = legendPage.gameObject.AddComponent<LovePlusOriginalLayoutUi>();
            art.ConfigureResourceRoot("LovePlusDemo/UI/Calendar/Diary");

            for (var row = 0; row < EventRecordLegend.Length; row++)
            {
                var entry = EventRecordLegend[row];
                var y = (3 - row) * 24f;
                var iconPosition = new Vector2(-49, y);
                var iconSize = new Vector2(28, 28);
                art.Picture("Event badge", panel.transform, "Scd_TimeLine_Btn_" + entry.Base, iconPosition, iconSize);
                art.Picture("Event symbol", panel.transform, "Scd_TimeLine_" + entry.Symbol, iconPosition, iconSize);
                LovePlusDiarySlotCard.CreateText(panel.transform, "Event type", entry.Label, font, new Vector2(26, y),
                    new Vector2(104, 24), 15, TextAnchor.MiddleLeft);
            }

            root.gameObject.AddComponent<EventRecordLegendLayout>().Fit(legendPage);
            return legendPage;
        }

        private sealed class EventRecordLegendLayout : MonoBehaviour
        {
            private RectTransform content;

            public void Fit(RectTransform page)
            {
                content = page;
                OnRectTransformDimensionsChange();
            }

            private void OnRectTransformDimensionsChange()
            {
                if (content == null) return;
                var available = ((RectTransform)transform).rect.size;
                var reference = content.sizeDelta;
                var scale = Mathf.Clamp(Mathf.Min((available.x - 8) / reference.x,
                    (available.y - 12) / reference.y), .1f, 1f);
                content.localScale = Vector3.one * scale;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            dialog = null;
            if (root != null) DestroyUi(root.gameObject);
        }

        private static void DestroyUi(GameObject target)
        {
            target.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
