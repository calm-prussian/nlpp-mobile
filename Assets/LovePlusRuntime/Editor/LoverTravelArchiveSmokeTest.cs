#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelArchiveSmokeTest
    {
        public static int Verify(string root)
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_travel_archive_native.json")));
            var count = 0;
            foreach (var fixture in (JArray)doc["records"])
            {
                var snapshot = LovePlusLoverTravelState.CreateNew().CaptureSnapshot();
                var record = snapshot.records[0]; record.status = (byte)fixture["status"];
                record.started = DateTime.Parse((string)fixture["start"]).ToString("O"); record.kind = 1;
                record.context = new LovePlusLoverDiaryContextSnapshot { girl = 0, record_50 = 0 };
                var outfit = new LovePlusCoordinateAppearance { Hair = 340 }; outfit.Cloth[0] = 389;
                record.outfits = new[] { outfit.Copy(), outfit.Copy() };
                var owner = LovePlusLoverTravelState.Restore(snapshot);
                var tokens = fixture["tokens"].ToObject<ulong[]>();
                foreach (var step in (JArray)fixture["steps"])
                {
                    owner.RecordCompletedScript(0, 0, DateTime.Parse((string)step["now"]), (ulong)step["token"], tokens, null,
                        step["locations"].ToObject<byte[]>());
                    var actual = owner.Record(0, 0);
                    Require(JToken.DeepEquals(JArray.FromObject(actual.events), step["events"]), "Travel event fields/capacity differ from original ARM.");
                    Require(actual.locations.SequenceEqual(step["recorded_locations"].ToObject<byte[]>()) && actual.flags == (byte)step["flags"],
                        "Travel location count/flags differ from original ARM.");
                    var restored = LovePlusLoverTravelState.Restore(owner.CaptureSnapshot());
                    Require(JToken.DeepEquals(JObject.FromObject(owner.CaptureSnapshot()), JObject.FromObject(restored.CaptureSnapshot())), "Travel archive roundtrip changed.");
                    actual.locations = Array.Empty<byte>();
                    Require(owner.Record(0, 0).locations.Length == step["recorded_locations"].Count(), "Archive getter leaked writable state.");
                    count++;
                }
            }
            foreach (var row in (JArray)doc["flags"])
            {
                var state = new ScenarioGameState();
                foreach (var flag in doc["flags"].SelectMany(r => r["writes"]).Select(w => (uint)w["id"]).Distinct())
                { state.WriteBitFlag(flag, 1); state.WriteU8Flag(flag, 27); }
                state.WriteU8Flag(0x04000886, (uint)row["trips"]);
                var expected = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                foreach (var write in row["writes"])
                {
                    if ((string)write["bank"] == "bit") expected.WriteBitFlag((uint)write["id"], (uint)write["value"]);
                    else expected.WriteU8Flag((uint)write["id"], (uint)write["value"]);
                }
                LovePlusLoverTravelFlags.ResetForDeparture(state, (int)row["girl"], (int)row["kind"]);
                Require(JToken.DeepEquals(JObject.FromObject(state.CaptureSnapshot()), JObject.FromObject(expected.CaptureSnapshot())), "Travel reset modified wrong flags.");
                count++;
            }
            foreach (var row in (JArray)doc["names"])
            {
                var source = new LovePlusPlayerCallingNameArchive { codes = new uint[] { 100, 200, 300, 400, 500 }, kind = 3,
                    daily = new byte[] { (byte)row["current"], 77, 33, 88, 1 }, custom_24 = 1, custom_28 = uint.MaxValue, custom_2c = 2, custom_2d = 3 };
                var old = new LovePlusPlayerCallingNameArchive { daily = new byte[] { (byte)row["previous"], 9, (byte)row["lower"], (byte)row["upper"], 0 } };
                var actual = LovePlusLoverPlayerNameSession.CopyArchive(source, old);
                Require(actual.daily.SequenceEqual(row["daily"].ToObject<byte[]>()) && actual.codes.SequenceEqual(row["codes"].ToObject<uint[]>()) && actual.kind == (uint)row["kind"] &&
                    actual.custom_24 == (uint)row["custom"][0] && actual.custom_28 == (uint)row["custom"][1] && actual.custom_2c == (uint)row["custom"][2] && actual.custom_2d == (uint)row["custom"][3],
                    "3e54e8 calling-name archive copy differs from original ARM.");
                count++;
            }
            LovePlusVisibleFashion.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeVisibleFashion.json")));
            var clock = new DateTime(2026, 7, 15, 12, 0, 0);
            var bank = LovePlusLoverTravelState.CreateNew();
            var swimsuit = new LovePlusCoordinateAppearance { Hair = 340 }; swimsuit.Cloth[0] = 398;
            var uniform = swimsuit.Copy(); uniform.Cloth[0] = 77;
            var missingHair = swimsuit.Copy(); missingHair.Hair = -1;
            var rowIndex = bank.Begin(0, 1, clock, new LovePlusLoverDiaryContextSnapshot { girl = 0 },
                null, uniform, uniform);
            var index = new[] { 1ul };
            var observations = Array.Empty<byte>();
            bank.RecordCompletedScript(0, rowIndex, clock, 1, index, uniform, observations);
            Require(bank.Record(0, rowIndex).primary == null, "Trip recorder published a valid non-swimsuit Fashion.");
            bank.RecordCompletedScript(0, rowIndex, clock, 1, index, swimsuit, observations);
            bank.RecordCompletedScript(0, rowIndex, clock, 1, index, missingHair, observations);
            bank.RecordCompletedScript(0, rowIndex, clock, 1, index, uniform, observations);
            var recorded = bank.Record(0, rowIndex);
            Require(recorded.primary?.Cloth[0] == 398 && recorded.primary.Hair == 340 &&
                recorded.outfits.All(outfit => outfit.Cloth[0] == 77),
                "Trip recorder lost a qualified swimsuit after later clothes, or changed departure outfits.");
            count += 2;
            return count;
        }
        public static void RunFromCommandLine() => Debug.Log("LOVER_TRAVEL_ARCHIVE_SMOKE_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
