using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverClockSynchronizationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_CLOCK_SYNC_FLAGS_OK:512 reset combinations and48 complete4d10b8 flag-owner branches; 9 original monthly Diary boundaries; full synchronization UI remains separate.");
        }
        public static void RunAll(string root)
        {
            VerifyDiary(root);
            var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_sync_flags_native.json")));
            var inputs = data["input_bits"].ToObject<uint[]>();
            foreach (var full in new[] { false, true })
            {
                var bits = data[full ? "full_bit_ids" : "bit_ids"].ToObject<uint[]>();
                var bytes = data[full ? "full_byte_ids" : "byte_ids"].ToObject<uint[]>();
                foreach (var row in data[full ? "full_rows" : "rows"])
                {
                    var state = new ScenarioGameState();
                    foreach (var flag in bits) state.WriteBitFlag(flag, full || (int)row["fill"] == 255 ? (byte)1 : (byte)0);
                    foreach (var flag in bytes) state.WriteU8Flag(flag, 5);
                    for (var i = 0; i < inputs.Length; ++i) state.WriteBitFlag(inputs[i], (byte)(((int)row["mask"] >> i) & 1));
                    for (uint i = 0; i < 3 && full; ++i) state.WriteBitFlag((i + 1) * 0x01000000 + 0x12, (byte)(((int)row["preserved"] >> (int)i) & 1));
                    uint seed = 1;
                    while (ScenarioGameState.NativeDateSeededRandom(seed, 3) != (uint)row["draw"]) ++seed;
                    state.ReseedRandom(seed);
                    var reference = new ScenarioGameState(); reference.ReseedRandom(seed); reference.NextRandom(3);
                    state.WriteBitFlag(0x04003fff, 1); state.WriteU8Flag(0x04000fff, 77);
                    LovePlusLoverClockSynchronizationFlags.Apply(state, full ? row["target"].ToObject<DateTime>() : new DateTime(2026, 1, 1));
                    if (full)
                    {
                        for (uint quest = 0; quest < 179; ++quest)
                        {
                            state.WriteNativeValue(0xa5f20000 + quest, (uint)row["quest_before"][(int)quest]);
                            state.WriteNativeValue(0xa5f26000 + quest, 1);
                            state.WriteNativeValue(LovePlusFriendQuestState.ActionCountKey(quest), quest * 13);
                        }
                        LovePlusFriendQuestState.ClearActiveForClockSynchronization(state);
                        for (var quest = 0; quest < 179; ++quest)
                        {
                            Need(LovePlusFriendQuestState.ReadRecordBits(state, quest) == (uint)row["quest_after"][quest], "Sync Quest flags differ.");
                            Need(LovePlusFriendQuestState.ReadActionCount(state, quest) == quest * 13, "Sync changed Quest count.");
                        }
                    }
                    var packed = (string)row["bits"];
                    for (var i = 0; i < bits.Length; ++i)
                    {
                        var expected = (Convert.ToByte(packed.Substring((i / 8) * 2, 2), 16) >> (i % 8)) & 1;
                        Need(state.ReadBitFlag(bits[i]) == expected, "Original sync bit differs: " + bits[i].ToString("x") + " mask=" + row["mask"] + " full=" + full);
                    }
                    for (var i = 0; i < bytes.Length; ++i) Need(state.ReadU8Flag(bytes[i]) == (byte)row["bytes"][i], "Original sync byte differs: " + bytes[i].ToString("x"));
                    Need(state.CaptureRandomState().SequenceEqual(reference.CaptureRandomState()), "Sync consumed an incorrect number of RNG draws.");
                    Need(state.ReadBitFlag(0x04003fff) == 1 && state.ReadU8Flag(0x04000fff) == 77, "Sync reset an unrelated flag.");
                    var restored = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                    Need(restored.CaptureRandomState().SequenceEqual(state.CaptureRandomState()), "Saved sync RNG differs.");
                    foreach (var flag in bits) Need(restored.ReadBitFlag(flag) == state.ReadBitFlag(flag), "Saved sync flag differs.");
                }
            }
        }
        private static void VerifyDiary(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_sync_diary_native.json")));
            var context = new LovePlusLoverDiaryContextSnapshot { girl = 0, abilities = new[] { 1, 2, 3, 4 } };
            var plan = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot();
            foreach (var row in proof["rows"])
            {
                var cursor = row["cursor"].ToObject<DateTime>(); var target = row["target"].ToObject<DateTime>();
                var month = new DateTime(cursor.Year, cursor.Month, 1);
                var archive = new LovePlusLoverDiaryArchive();
                for (var i = 0; i < DateTime.DaysInMonth(cursor.Year, cursor.Month); ++i)
                {
                    var date = month.AddDays(i); var day = archive.GetOrCreate(date);
                    for (var slot = 0; slot < 4; ++slot) day.RecordOutcome(slot, (byte)(3 + slot), (byte)((i + slot) % 5));
                    day.RecordEvent(date.AddHours(12), 10, 1, context, plan);
                }
                archive.GetOrCreate(month.AddDays(-1)).RecordOutcome(0, 8, 4);
                archive.GetOrCreate(month.AddMonths(1)).RecordOutcome(0, 9, 3);
                archive.BeginCurrentDay(target); archive.Current.RecordOutcome(0, 7, 2);
                var live = JToken.FromObject(archive.CaptureCurrentSnapshot());
                archive.ResetMonthForExplicitSynchronization(cursor, target);
                foreach (var expected in row["days"])
                {
                    var date = month.AddDays((int)expected["day"] - 1);
                    var actual = archive.FindArchivedDay(date) ?? LovePlusLoverDiaryDay.Create(date).CaptureSnapshot();
                    Need(actual.events.Length == ((int)expected["last_event"] == 65535 ? 0 : (int)expected["last_event"] + 1), "Original monthly event deletion differs: " + date);
                    for (var slot = 0; slot < 4; ++slot)
                    {
                        var a = actual.slots[slot]; var e = expected["slots"][slot];
                        Need(a.category == (byte)e["category"] && a.grade == (byte)e["grade"] &&
                            a.event_index == (ushort)e["index"] && a.present == (byte)e["present"], "Original monthly slot reset differs: " + date + " slot=" + slot);
                    }
                }
                Need(JToken.DeepEquals(live, JToken.FromObject(archive.CaptureCurrentSnapshot())), "Explicit monthly synchronization replaced the separate live Diary.");
                Need(archive.FindArchivedDay(month.AddDays(-1)).slots[0].category == 8 &&
                    archive.FindArchivedDay(month.AddMonths(1)).slots[0].category == 9, "Monthly reset crossed its actual archive cursor.");
                var before = JToken.FromObject(archive.CaptureArchivedSnapshot());
                archive = LovePlusLoverDiaryArchive.Restore(archive.CaptureArchivedSnapshot(), archive.CaptureCurrentSnapshot());
                archive.ResetMonthForExplicitSynchronization(cursor, target);
                Need(JToken.DeepEquals(before, JToken.FromObject(archive.CaptureArchivedSnapshot())) &&
                    JToken.DeepEquals(live, JToken.FromObject(archive.CaptureCurrentSnapshot())), "Saved monthly reset is not idempotent or aliases the current Diary.");
            }
        }
        private static void Need(bool result, string label) { if (!result) throw new InvalidOperationException(label); }
    }
}
