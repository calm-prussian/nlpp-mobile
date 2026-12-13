using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDiaryContextSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_diary_context_native.json"));
            foreach (var row in proof["names"])
            {
                var source = new LovePlusPlayerCallingNameArchive
                {
                    codes = row["codes"].ToObject<uint[]>(), kind = (uint)row["kind"],
                    daily = new byte[] { (byte)row["days"], 99, 3, 200, (byte)row["active"] },
                    custom_24 = 2, custom_28 = 0xaabbccdd, custom_2c = 3, custom_2d = 4
                };
                var actual = LovePlusLoverPlayerNameSession.CopyArchive(source, null);
                Require(actual.codes.SequenceEqual(row["copied_codes"].ToObject<uint[]>()) && actual.kind == (uint)row["copied_kind"] &&
                    actual.daily.SequenceEqual(row["daily"].ToObject<byte[]>()) &&
                    new uint[] { actual.custom_24.Value, actual.custom_28.Value, actual.custom_2c.Value, actual.custom_2d.Value }
                        .SequenceEqual(row["custom"].ToObject<uint[]>()), "Original Diary calling-name copy differs.");
                actual.codes[0] = 99;
                Require(source.codes[0] == 0, "Diary name codes alias the current owner.");
            }
            foreach (var row in proof["types"])
            {
                var actual = LovePlusLoverDiaryPlayerType.CopyCurrent((int)row["first"], (int)row["second"], (int)row["kind"], (byte)row["change"]);
                Require(new[] { actual.first, actual.previous_first, 0, 255, actual.second, actual.previous_second, 0, 255,
                    actual.kind.Value, actual.change.Value }.SequenceEqual(row["copied"].ToObject<int[]>()), "Original Diary player-type copy differs.");
            }
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.FriendMode.Complete(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), date);
            var profile = new LovePlusPlayerProfile("高", "一", "たか", "いち", 1, 1);
            var state = new ScenarioGameState();
            var context = LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state);
            Require(context.calling_names == null, "Absent legacy name data was fabricated.");
            Require(context.player_type.first == progression.FriendMode.MailCallbacks.Value10 &&
                context.player_type.kind == progression.FriendMode.MailCallbacks.PersonalityKind, "Diary did not capture live player type.");
            progression.FriendMode.MailCallbacks.Add10(42);
            Require(context.player_type.first != progression.FriendMode.MailCallbacks.Value10, "Diary player type aliases the current owner.");
            LovePlusLoverPlayerNameSession.InitializeNewPlayer(state, profile);
            context = LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state);
            Require(context.calling_names != null && context.calling_names.codes.Length == 5 &&
                context.calling_names.daily.SequenceEqual(new byte[] { 0, 0, 0, 20, 0 }) &&
                context.calling_names.custom_28 == uint.MaxValue, "Diary missed initialized name owner.");
            var diary = LovePlusLoverDiaryDay.Create(new DateTime(2012, 4, 9));
            diary.RecordEvent(diary.Date.AddHours(9), 10, 0x10005b000a000000, context, LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot());
            var restored = LovePlusLoverDiaryDay.Restore(diary.CaptureSnapshot());
            Require(restored.CaptureSnapshot().events[0].context.player_type.first == context.player_type.first, "Diary player-type roundtrip differs.");
            var invalid = diary.CaptureSnapshot(); invalid.events[0].context.player_type.kind = 4;
            try { LovePlusLoverDiaryDay.Restore(invalid); throw new Exception("Invalid Diary type accepted."); }
            catch (FormatException) { }
            invalid = diary.CaptureSnapshot(); invalid.events[0].context.calling_names.codes = new uint[4];
            try { LovePlusLoverDiaryDay.Restore(invalid); throw new Exception("Invalid Diary names accepted."); }
            catch (FormatException) { }
            var old = JObject.FromObject(diary.CaptureSnapshot());
            ((JObject)old["events"][0]["context"]).Remove("player_type");
            ((JObject)old["events"][0]["context"]).Remove("calling_names");
            var legacy = LovePlusLoverDiaryDay.Restore(old.ToObject<LovePlusLoverDiaryDaySnapshot>()).CaptureSnapshot().events[0].context;
            Require(legacy.player_type == null && legacy.calling_names == null, "Legacy Diary must preserve unknown historical fields.");
            LoverDiarySmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_DIARY_CONTEXT_OK names=60 player_types=192 capture/isolation/roundtrip/legacy");
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
