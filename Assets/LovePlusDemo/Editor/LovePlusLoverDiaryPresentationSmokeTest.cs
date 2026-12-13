using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoverDiaryPresentationSmokeTest
    {
        private static readonly DateTime Date = new DateTime(2026, 10, 5);

        [MenuItem("LovePlus/Tests/Lover Diary Portrait Projection")]
        public static void Run()
        {
            var empty = new LovePlusLoverDiaryPresentation(Date, null);
            Require(empty.Slots.Count == 4 && empty.Slots.All(slot => slot.BadgeStateKnown && !slot.HasAction && slot.Events.Count == 0), "Known empty history");
            var unknown = Day(Record(9, 9));
            Require(new LovePlusLoverDiaryPresentation(Date, unknown).Slots.All(slot => !slot.BadgeStateKnown && slot.Events.Count == 0), "Missing entry context remains unknown");
            unknown.native_flags = null;
            Require(new LovePlusLoverDiaryPresentation(Date, unknown, Date.AddDays(1)).Slots.All(slot => !slot.BadgeStateKnown), "Missing stored native header remains unknown");
            unknown.native_flags = 0;
            Require(new LovePlusLoverDiaryPresentation(Date, unknown, Date.AddDays(1)).Slots.All(slot => slot.BadgeStateKnown && slot.Events.Count == 0), "Known absent stored header");
            Require(new LovePlusLoverDiaryPresentation(Date, unknown, Date).Slots.All(slot => !slot.BadgeStateKnown), "Current entry requires the live plan owner");

            var proof = JObject.Parse(File.ReadAllText("tools/data/diary_badge_native.json"));
            Require((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Verified original identity");
            foreach (var sample in proof["collector_samples"])
            {
                var snapshot = Day(Record(9, (byte)sample["subtype"], (uint)sample["flags"]));
                var before = JsonConvert.SerializeObject(snapshot);
                var view = new LovePlusLoverDiaryPresentation(Date, snapshot, Date, Plan(8, 0));
                Require(view.Slots[0].Events.Select(value => value.BadgeIndex).SequenceEqual(sample["badges"].ToObject<int[]>()), "Original collector and flag2 override " + sample);
                Require(JsonConvert.SerializeObject(snapshot) == before, "Projection does not modify stored flags or records");
            }
            foreach (var sample in proof["hour_samples"])
            {
                var view = new LovePlusLoverDiaryPresentation(Date, Day(Record((int)sample["hour"], 9, 0)), Date.AddDays(1));
                for (var slot = 0; slot < 4; slot++)
                    Require(view.Slots[slot].Events.Select(value => value.BadgeIndex).SequenceEqual(sample["badges"][slot].ToObject<int[]>()), "Original time assignment " + sample["hour"]);
                Require(view.OutsideSlots.Count == 0, "Original dawn/late-night assignment has no duplicate outside row");
            }
            foreach (var sample in proof["projection_samples"])
            {
                var snapshot = Day(Record(9, (byte)sample["subtype"]));
                foreach (var slot in snapshot.slots) slot.category = (byte)sample["category"];
                var view = new LovePlusLoverDiaryPresentation(Date, snapshot, Date.AddDays(1));
                Require(view.Slots[0].Events.Select(value => value.BadgeIndex).SequenceEqual(sample["badges"].ToObject<int[]>().Where(value => value != 0)), "Original stored projection remap/gates " + sample);
            }
            foreach (var sample in proof["current_projection_samples"])
            {
                var snapshot = Day(Record(9, (byte)sample["subtype"], (uint)sample["flags"]));
                if ((bool)sample["linked"]) snapshot.slots[0].event_index = 0;
                // present deliberately remains0: original3aaad8 uses the index alone.
                var view = new LovePlusLoverDiaryPresentation(Date, snapshot, Date, Plan(8, (byte)sample["grade"]));
                Require(view.Slots[0].Events.Select(value => value.BadgeIndex).SequenceEqual(sample["badges"].ToObject<int[]>().Where(value => value != 0)), "Original current live-grade/link gate " + sample);
            }
            foreach (var sample in proof["entry_routes"])
            {
                var selected = new DateTime(2026, 10, (int)sample["selected_day"]);
                var view = new LovePlusLoverDiaryPresentation(selected, null, Date);
                var expected = (string)sample["projection"] == "0x4a9f0c" ? LovePlusLoverDiaryPresentation.ProjectionContext.CurrentDay : LovePlusLoverDiaryPresentation.ProjectionContext.StoredDay;
                Require(view.Context == expected, "Original entry date route " + sample);
            }
            var mixed = Day(proof["capacity_sort"]["insertion"].Select(sample => Record(9, (byte)sample["subtype"], 0)).ToArray());
            var collected = new LovePlusLoverDiaryPresentation(Date, mixed, Date, Plan(8, 0)).Slots[0].Events;
            Require(collected.Select(value => value.BadgeIndex).SequenceEqual(proof["capacity_sort"]["result"]["badges"].ToObject<int[]>()) &&
                collected.Select(value => value.Index).SequenceEqual(proof["capacity_sort"]["result"]["event_indices"].ToObject<int[]>()), "Keep latest six before native sort, not first six or sort then truncate");
            foreach (var item in collected)
            {
                var native = proof["table"][item.BadgeIndex];
                Require(item.BaseTexture == (string)native["base"] && item.OverlayTexture == (string)native["overlay"], "Complete original base/overlay mapping");
            }
            var linkedElsewhere = Day(Record(9, 9, 0)); linkedElsewhere.slots[3].event_index = 0; linkedElsewhere.slots[3].present = 1;
            var occurrence = new LovePlusLoverDiaryPresentation(Date, linkedElsewhere, Date.AddDays(1));
            Require(occurrence.Slots[0].Events.Count == 1 && occurrence.Slots[3].Events.Count == 0, "Explicit link never relocates occurrence time");
            var live = new LovePlusLoverDiaryPresentation(Date, Day(Record(9, 1)), Date, Plan(25, 0));
            Require(live.Slots[0].Category == 25 && live.Slots[0].Grade == 5 && live.Slots[0].Events[0].BadgeIndex == 7,
                "Current presentation reads live category and raw evaluation before special evaluation suppression");
            var rejected = false;
            try { new LovePlusLoverDiaryPresentation(Date.AddDays(1), mixed, Date); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected, "Reject a snapshot belonging to another date");
            Debug.Log("LOVEPLUS_LOVER_DIARY_PORTRAIT_PROJECTION_OK: native contexts, 24 hours, all badge identities, raw flags, newest-six capacity, link gates and live evaluation");
        }

        private static LovePlusLoverDiaryDaySnapshot Day(params LovePlusLoverDiaryEventSnapshot[] events) => new LovePlusLoverDiaryDaySnapshot
        {
            date = Date.ToString("yyyy-MM-dd"), native_flags = 1,
            slots = Enumerable.Range(0, 4).Select(slot => new LovePlusLoverDiarySlotSnapshot { category = 8, grade = 2 }).ToArray(), events = events
        };
        private static LovePlusLoverSchedulePlanState Plan(byte category, byte grade) => LovePlusLoverSchedulePlanState.Restore(new LovePlusLoverSchedulePlanSnapshot
        {
            slots = Enumerable.Range(0, 4).Select(slot => new LovePlusLoverSchedulePlanSlotSnapshot { category = category, grade = grade }).ToArray()
        });
        private static LovePlusLoverDiaryEventSnapshot Record(int hour, byte subtype, uint flags = 1) => new LovePlusLoverDiaryEventSnapshot
        {
            date = Date.AddHours(hour).ToString("O"), subtype = subtype, token = 1, flags = flags,
            context = new LovePlusLoverDiaryContextSnapshot(), plan = new LovePlusLoverSchedulePlanSnapshot()
        };
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
