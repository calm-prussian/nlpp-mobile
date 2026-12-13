using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateRecordingLifecycleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_recording_lifecycle_native.json"));
            var descriptor = Bytes((string)proof["descriptor"]);
            var appearance = new LovePlusCoordinateAppearance();
            Func<int, int> readShort = offset => unchecked((short)(descriptor[offset] | descriptor[offset + 1] << 8));
            for (var i = 0; i < 4; i++)
            {
                appearance.Cloth[i] = readShort(0xc + i * 4);
                appearance.Variants[i] = descriptor[0xe + i * 4];
            }
            for (var i = 0; i < 3; i++) appearance.GeneratedItems[i] = readShort(0x1c + i * 2);
            for (var i = 0; i < 7; i++) appearance.Items[i] = readShort(0x22 + i * 2);
            appearance.Hair = readShort(0x30);
            appearance.HairVariant = unchecked((ushort)readShort(0x32));
            for (var i = 0; i < 3; i++) appearance.Color[i] = descriptor[0x34 + i];
            appearance.SuntanMode = descriptor[0x37];
            appearance.SuntanStrength = descriptor[0x38];
            appearance.ColorKind = descriptor[0x39];
            var encoded = appearance.ToNativeDescriptor();
            var fields = Enumerable.Range(0, 4).SelectMany(slot => Enumerable.Range(0xc + slot * 4, 3))
                .Concat(Enumerable.Range(0x1c, 0x1e)).ToArray();
            Require(fields.All(offset => encoded[offset] == descriptor[offset]), "Visible descriptor semantic byte layout");
            foreach (var row in proof["commits"])
            {
                var source = new LovePlusLoverDateEventRecording.Snapshot
                {
                    known = true, records = Enumerable.Repeat((byte)0x5a, 8 * 0x58).ToArray(),
                    index = (ushort)row["count"], pending = (byte)row["pending"]
                };
                var owner = LovePlusLoverDateEventRecording.FromSnapshot(source);
                owner.CommitAppearance(unchecked((short)(int)row["background"]), (uint)row["weather"],
                    (uint)row["lighting"], descriptor, Replay(row));
                var after = owner.CaptureSnapshot();
                Require(after.records.SequenceEqual(Bytes((string)row["records"])) &&
                    after.index == (ushort)row["index_after"] && after.pending == (byte)row["pending_after"],
                    "Original33 pending appearance commit changed different fields");
                if (row["replay"].Type != JTokenType.Null && (int)row["replay"] == 0)
                {
                    var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                    snapshot.event_recording = source;
                    var dateOwner = LovePlusLoverDateScriptState.Restore(snapshot);
                    var commands = new NativeCommandRegistry();
                    commands.Register(33, _ => ScenarioCommandResult.Completed());
                    var runtime = new ScenarioRuntime(new ScenarioGameState(), commands)
                    { ScriptBackground = (int)row["background"], ScriptWeather = (uint)row["weather"] };
                    using (var binding = new LovePlusLoverDatePresentationRecording(runtime, dateOwner,
                        girl => { Require(girl == 1, "Wrong visible girl"); return appearance; }, () => (uint)row["lighting"]))
                        LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(33, 1));
                    var actual = dateOwner.CaptureSnapshot().event_recording;
                    Require(actual.records.SequenceEqual(after.records) && actual.index == after.index &&
                        actual.pending == after.pending, "Native33 presentation binding differs from original appearance commit");
                    LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(33, 1));
                    Require(dateOwner.CaptureSnapshot().event_recording.index == actual.index, "Disposed presentation binding leaked");
                }
            }
            Require(LovePlusLoverDateChoiceReplay.CreateNewDate().CaptureSnapshot().choices.All(value => value == 0) &&
                (string)proof["choice_reset"] == new string('0', 64), "Original16-choice reset");
            foreach (var row in proof["choices"])
            {
                var source = new LovePlusLoverDateChoiceReplay.Snapshot
                { choices = Enumerable.Repeat((ushort)0x5a5a, 16).ToArray(), cursor = (sbyte)row["cursor"] };
                var owner = LovePlusLoverDateChoiceReplay.FromSnapshot(source);
                owner.Record((ushort)row["value"], (ushort)row["count"], Replay(row));
                var expected = Bytes((string)row["choices"]);
                var after = owner.CaptureSnapshot();
                Require(after.cursor == (sbyte)row["cursor_after"], "Choice cursor write");
                for (var i = 0; i < 16; i++)
                    Require(after.choices[i] == (ushort)(expected[i * 2] | expected[i * 2 + 1] << 8), "Choice stream write");
                var restored = LovePlusLoverDateChoiceReplay.FromSnapshot(after);
                source.choices[0] ^= 255; after.choices[1] ^= 255;
                Require(restored.CaptureSnapshot().choices.SequenceEqual(owner.CaptureSnapshot().choices), "Choice deep copy");
            }
            foreach (var row in proof["reads"])
            {
                var owner = LovePlusLoverDateChoiceReplay.FromSnapshot(new LovePlusLoverDateChoiceReplay.Snapshot
                { choices = Enumerable.Range(0,16).Select(value => (ushort)value).ToArray(), cursor = (sbyte)row["cursor"] });
                Require(owner.Read(Replay(row)) == (ushort)row["result"] && owner.Cursor == (sbyte)row["cursor_after"],
                    "Original replay choice read");
            }
            var date = new LovePlusLoverDateScriptState();
            Require(date.RecordEventChoice(2) && date.RecordEvent(0x1400080046000000ul), "Date recording producers");
            var checkpoint = date.CaptureSnapshot();
            Require(checkpoint.event_recording.index == 0 && checkpoint.event_recording.pending == 1 &&
                checkpoint.event_recording.records[0x14] == 1 && checkpoint.choice_replay.cursor == 1,
                "Event recording must save choice cursor without increasing record index");
            var restoredDate = LovePlusLoverDateScriptState.Restore(checkpoint);
            checkpoint.event_recording.records[0] ^= 255;
            checkpoint.choice_replay.choices[0] = 99;
            Require(restoredDate.CommitEventAppearance(77, 2, 3, descriptor, wind: 2), "Pending33 commit after restore");
            var committed = restoredDate.CaptureSnapshot();
            Require(committed.event_recording.index == 1 && committed.event_recording.pending == 0 &&
                committed.choice_replay.choices[0] == 2 && date.CaptureSnapshot().event_recording.index == 0,
                "Date recording snapshot must isolate commit/source arrays");
            var windRoundTrip = LovePlusLoverDateScriptState.Restore(committed);
            committed.event_recording.wind[0] = 0;
            Require(windRoundTrip.CaptureSnapshot().event_recording.wind[0] == 2,
                "Date recording lost or aliased its saved wind.");
            var old = new LovePlusLoverDateScriptState().CaptureSnapshot();
            old.event_recording = null; old.choice_replay = null;
            var legacy = LovePlusLoverDateScriptState.Restore(old);
            Require(!legacy.CaptureSnapshot().event_recording.known && legacy.CaptureSnapshot().choice_replay.choices == null,
                "Legacy recording must not become an empty fresh date");
            Debug.Log("LOVEPLUS_LOVER_DATE_RECORDING_LIFECYCLE_OK: 240 choice writes,20 reads,144 appearance commits; original raw fields/padding");
        }

        private static byte? Replay(JToken row) => row["replay"].Type == JTokenType.Null ? (byte?)null : (byte)row["replay"];
        private static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2)
            .Select(index => Convert.ToByte(hex.Substring(index * 2, 2), 16)).ToArray();
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
