using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDiarySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_diary_native.json")));
            for (var subtype = 0; subtype < 256; subtype++)
                Require(LovePlusLoverDiaryDay.DiaryGroup((byte)subtype) == (int)proof["groups"][subtype], "Native Diary group differs.");
            var date = new DateTime(2026, 10, 25);
            var context = new LovePlusLoverDiaryContextSnapshot { girl = 0, abilities = new[] { 1, 2, 3, 4 } };
            var plan = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot();
            var steps = 0;
            foreach (var scenario in proof["scenarios"])
            {
                var day = LovePlusLoverDiaryDay.Create(date);
                foreach (var row in scenario)
                {
                    switch ((string)row["op"])
                    {
                        case "outcome": day.RecordOutcome((int)row["slot"], (byte)row["category"], (byte)row["grade"]); break;
                        case "clear": day.ClearSlot((int)row["slot"]); break;
                        case "event":
                            Require(day.RecordEvent(date.AddHours((int)row["hour"]), (byte)row["subtype"],
                                (ulong)row["token"], context, plan, (int)row["link"] != 0) == (int)row["index"], "Native Diary index differs.");
                            break;
                    }
                    var actual = day.CaptureSnapshot();
                    var nativeSlots = actual.slots.Select(slot => new
                        { slot.category, slot.grade, slot.event_index, slot.present }).ToArray();
                    Require(JToken.DeepEquals(JToken.FromObject(nativeSlots), row["slots"]), "Native Diary slots differ: " + row);
                    for (var slot = 0; slot < 4; slot++)
                        Require(actual.slots[slot].archive_summary_index == (ushort)row["slots"][slot]["event_index"],
                            "Original Diary summary linkage differs.");
                    Require(actual.events.Length == ((JArray)row["flags"]).Count, "Native Diary count differs.");
                    for (var index = 0; index < actual.events.Length; index++)
                        Require(actual.events[index].flags == (uint)row["flags"][index], "Native Diary flags differ.");
                    day = LovePlusLoverDiaryDay.Restore(JsonConvert.DeserializeObject<LovePlusLoverDiaryDaySnapshot>(JsonConvert.SerializeObject(actual)));
                    steps++;
                }
                var baseline = JsonConvert.SerializeObject(day.CaptureSnapshot());
                Require(day.RecordEvent(date.AddHours(9), 10, 1, context, plan) == ushort.MaxValue,
                    "Original3aa24c must decline a nineteenth event without aborting its caller.");
                Require(baseline == JsonConvert.SerializeObject(day.CaptureSnapshot()), "Overflow mutated Diary.");
                var copy = day.CaptureSnapshot();
                copy.events[0].context.abilities[0] = 999;
                Require(day.CaptureSnapshot().events[0].context.abilities[0] == 1, "Diary snapshot aliases caller state.");
            }
            Require(LovePlusLoverDiaryArchive.Restore(null) == null, "Legacy save fabricated a Diary owner.");
            var archive = new LovePlusLoverDiaryArchive();
            Require(archive.FindDay(date) == null && archive.CaptureSnapshot().Length == 0,
                "Browsing an unrecorded day created a diary entry.");
            archive.GetOrCreate(date).RecordOutcome(0, 3, 2);
            var viewed = archive.FindDay(date.AddHours(18));
            Require(viewed.slots[0].category == 3 && viewed.slots[0].grade == 2,
                "Diary browsing did not select the persisted calendar day.");
            viewed.slots[0].category = 9;
            Require(archive.FindDay(date).slots[0].category == 3,
                "Diary browsing exposed mutable archive records.");
            var invalid = LovePlusLoverDiaryDay.Create(date).CaptureSnapshot();
            invalid.slots[0].event_index = 0;
            try { LovePlusLoverDiaryDay.Restore(invalid); throw new Exception("Dangling Diary link accepted."); }
            catch (FormatException) { }
            Debug.Log("LOVEPLUS_LOVER_DIARY_OK native_steps=" + steps + " groups=256 overflow/roundtrip/isolation/legacy");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
