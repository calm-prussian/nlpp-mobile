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

            VerifyFutureAndTodayAppointments();
            Debug.Log("LOVEPLUS_LOVER_DIARY_PORTRAIT_PROJECTION_OK: native contexts, 24 hours, all badge identities, raw flags, newest-six capacity, link gates, live evaluation and future/today appointments");
        }

        [MenuItem("LovePlus/Tests/Lover Diary Future Appointment Projection")]
        public static void RunAppointmentProjectionSmoke()
        {
            var empty = new LovePlusLoverDiaryPresentation(Date, null);
            Require(empty.Slots.Count == 4 && empty.Slots.All(slot => slot.BadgeStateKnown && !slot.HasAction && slot.Events.Count == 0), "Known empty history");
            var live = new LovePlusLoverDiaryPresentation(Date, Day(Record(9, 1)), Date, Plan(25, 0));
            Require(live.Slots[0].Category == 25 && live.Slots[0].Grade == 5 && live.Slots[0].Events[0].BadgeIndex == 7,
                "Current presentation reads live category and raw evaluation before special evaluation suppression");
            VerifyFutureAndTodayAppointments();
            Debug.Log("LOVEPLUS_LOVER_DIARY_APPOINTMENT_PROJECTION_OK");
        }

        private static void VerifyFutureAndTodayAppointments()
        {
            var futureDate = Date.AddDays(2); // e.g. Jan 1 -> Jan 3
            var normalDateAppts = AppointmentsWith(0, futureDate.AddHours(13).AddMinutes(30), 1);
            var normalView = new LovePlusLoverDiaryPresentation(futureDate, null, Date, null, normalDateAppts);
            Require(normalView.Slots[1].Category == 0x18 && normalView.Slots[1].Grade == 5 &&
                normalView.Slots[1].Title == "13:30" &&
                normalView.Slots[0].Category == 0 && normalView.Slots[2].Category == 0 && normalView.Slots[3].Category == 0,
                "Future normal date (0x6d10dc) populates matching slot with category 0x18 and HH:mm title");

            var specialDateAppts = AppointmentsWith(1, futureDate.AddHours(16).AddMinutes(0), 2);
            var specialView = new LovePlusLoverDiaryPresentation(futureDate, null, Date, null, specialDateAppts);
            Require(specialView.Slots[2].Category == 0x19 && specialView.Slots[2].Grade == 5 &&
                specialView.Slots[2].Title == "16:00" &&
                specialView.Slots[0].Category == 0 && specialView.Slots[1].Category == 0 && specialView.Slots[3].Category == 0,
                "Future special date (0x6d1158) populates matching slot with category 0x19 and HH:mm title");

            // Calling date (slot 2) must not appear on future diary slots (0x731240).
            var callingDateAppts = AppointmentsWith(2, futureDate.AddHours(14), 1);
            var callingView = new LovePlusLoverDiaryPresentation(futureDate, null, Date, null, callingDateAppts);
            Require(callingView.Slots.All(slot => slot.Category == 0 && !slot.HasAction),
                "Calling date (slot 2) does not populate future diary slots");

            // Future travel (slot 3): day 1 = 0x26/0x27/0x28/0x28 with HH:mm on slot 0;
            // day 2 = 0x28/0x27/0x27/0x26 with blank titles.
            var tripAppts = AppointmentsWith(3, futureDate.AddHours(9).AddMinutes(15), 1);
            var tripDay1 = new LovePlusLoverDiaryPresentation(futureDate, null, Date, null, tripAppts);
            Require(tripDay1.Slots.Select(s => s.Category).SequenceEqual(new byte[] { 0x26, 0x27, 0x28, 0x28 }) &&
                tripDay1.Slots[0].Title == "09:15" &&
                tripDay1.Slots[1].Title == string.Empty && tripDay1.Slots[2].Title == string.Empty && tripDay1.Slots[3].Title == string.Empty,
                "Future travel day 1 (0x6d11b8) populates categories 0x26/0x27/0x28/0x28 and departure time on slot 0");

            var tripDay2 = new LovePlusLoverDiaryPresentation(futureDate.AddDays(1), null, Date, null, tripAppts);
            Require(tripDay2.Slots.Select(s => s.Category).SequenceEqual(new byte[] { 0x28, 0x27, 0x27, 0x26 }) &&
                tripDay2.Slots.All(s => s.Title == string.Empty && s.Grade == 5),
                "Future travel day 2 (0x6d12ec) populates categories 0x28/0x27/0x27/0x26 with blank titles");

            // Today's active date: unprocessed shows HH:mm (0x4aa100), processed keeps action label.
            var todayDateAppts = AppointmentsWith(0, Date.AddHours(14).AddMinutes(45), 1);
            var todayUnstarted = new LovePlusLoverDiaryPresentation(Date, null, Date, Plan(0x02, 5, eventProcessed: 0), todayDateAppts);
            Require(todayUnstarted.Slots[1].Category == 0x18 && todayUnstarted.Slots[1].Title == "14:45",
                "Today's unprocessed date overrides category to 0x18 and shows meeting time HH:mm");

            var todayFinished = new LovePlusLoverDiaryPresentation(Date, null, Date, Plan(0x18, 2, eventProcessed: 1), todayDateAppts);
            Require(todayFinished.Slots[1].Category == 0x18 && todayFinished.Slots[1].Title != "14:45" && todayFinished.Slots[1].Grade == 5,
                "Today's processed date restores action title instead of meeting time");

            // Today's unprocessed travel departure shows HH:mm on MORNING (slot 0) and blank titles on slots 1..3.
            var todayTripAppts = AppointmentsWith(3, Date.AddHours(8).AddMinutes(30), 1);
            var todayTripPlan = LovePlusLoverSchedulePlanState.Restore(new LovePlusLoverSchedulePlanSnapshot
            {
                slots = new[]
                {
                    new LovePlusLoverSchedulePlanSlotSnapshot { category = 0x26, grade = 5, event_processed = 0 },
                    new LovePlusLoverSchedulePlanSlotSnapshot { category = 0x27, grade = 5, event_processed = 0 },
                    new LovePlusLoverSchedulePlanSlotSnapshot { category = 0x28, grade = 5, event_processed = 0 },
                    new LovePlusLoverSchedulePlanSlotSnapshot { category = 0x28, grade = 5, event_processed = 0 }
                }
            });
            var todayTripView = new LovePlusLoverDiaryPresentation(Date, null, Date, todayTripPlan, todayTripAppts);
            Require(todayTripView.Slots[0].Title == "08:30" &&
                todayTripView.Slots[1].Title == string.Empty && todayTripView.Slots[2].Title == string.Empty && todayTripView.Slots[3].Title == string.Empty,
                "Today's unprocessed travel departure shows HH:mm on slot 0 and blank titles on slots 1..3");
        }

        private static LovePlusLoverAppointmentState AppointmentsWith(int slot, DateTime when, byte status)
        {
            var records = Enumerable.Range(0, 4).Select(_ => new LovePlusLoverAppointmentRecordSnapshot
            {
                status = 0,
                spot = -1,
                native_empty_date_known = true
            }).ToArray();
            records[slot] = new LovePlusLoverAppointmentRecordSnapshot
            {
                date = DateTime.SpecifyKind(when, DateTimeKind.Unspecified).ToString("O"),
                spot = 1,
                status = status,
                native_empty_date_known = false
            };
            return LovePlusLoverAppointmentState.Restore(new LovePlusLoverAppointmentSnapshot
            {
                schema = 1,
                records = records,
                draft = new LovePlusLoverAppointmentRecordSnapshot { status = 0, spot = -1, native_empty_date_known = true }
            });
        }

        private static LovePlusLoverDiaryDaySnapshot Day(params LovePlusLoverDiaryEventSnapshot[] events) => new LovePlusLoverDiaryDaySnapshot
        {
            date = Date.ToString("yyyy-MM-dd"), native_flags = 1,
            slots = Enumerable.Range(0, 4).Select(slot => new LovePlusLoverDiarySlotSnapshot { category = 8, grade = 2 }).ToArray(), events = events
        };
        private static LovePlusLoverSchedulePlanState Plan(byte category, byte grade, byte eventProcessed = 0) => LovePlusLoverSchedulePlanState.Restore(new LovePlusLoverSchedulePlanSnapshot
        {
            slots = Enumerable.Range(0, 4).Select(slot => new LovePlusLoverSchedulePlanSlotSnapshot
            {
                category = category,
                grade = grade,
                event_processed = eventProcessed
            }).ToArray()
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
