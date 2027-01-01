using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RtcConditionReadersSmokeTest
    {
        private sealed class Input : ILovePlusLoverDreamConditionInput
        {
            public readonly Dictionary<(LovePlusLoverDreamField, int), long> Values = new Dictionary<(LovePlusLoverDreamField, int), long>();
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value) => Values.TryGetValue((field, index), out value);
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value) { Values[(field, index)] = value; return true; }
            public void Set(LovePlusLoverDreamField field, long value, int index = 0) => Values[(field, index)] = value;
        }
        public static void RunFromCommandLine()
        {
            var count = 0;
            const string proofPath = "tools/data/rtc_condition_native.json";
            if (File.Exists(proofPath))
            {
                var proof = JObject.Parse(File.ReadAllText(proofPath));
                foreach (var row in proof["rows"])
                {
                    var state = new ScenarioGameState(); var input = new Input();
                    var selector = (short)row["selector"];
                    input.Set(LovePlusLoverDreamField.U8FlagsAvailable, 1);
                    input.Set(LovePlusLoverDreamField.CurrentDateTicks, new DateTime(2026, 10, 30).Ticks);
                    if (row["date"] != null) input.Set(LovePlusLoverDreamField.CurrentDateTicks, DateTime.Parse((string)row["date"]).Ticks);
                    switch (selector)
                    {
                        case 118: input.Set(LovePlusLoverDreamField.Owner28ClockTotal10, (bool)row["present"] ? (uint)row["value"] : 0); break;
                        case 191:
                            var values = row["values"].Values<uint>().ToArray();
                            var flags = new uint[] { 0x04000886, 0x04000887, 0x04000888, 0x04000892 };
                            for (var index = 0; index < 4; index++) state.WriteU8Flag(flags[index], values[index]);
                            break;
                        case 193:
                            input.Set(LovePlusLoverDreamField.AppointmentSlot3Status, (int)row["status"]);
                            input.Set(LovePlusLoverDreamField.AppointmentSlot3DateTicks, DateTime.Parse((string)row["appointment"]).Ticks); break;
                        case 209: case 210: case 211:
                            input.Set(LovePlusLoverDreamField.CurrentDateTicks, new DateTime((int)row["year"], 10, 30).Ticks);
                            input.Set(LovePlusLoverDreamField.PlayerBirthdayMonthDaySum,
                                row["birthday"].Type == JTokenType.Null ? 0 : row["birthday"].Values<int>().Sum()); break;
                        case 218:
                            var spots = row["spots"].Type == JTokenType.Null ? Array.Empty<int>() : row["spots"].Values<int>().ToArray();
                            foreach (var spot in new[] { 201, 403, 204, 306, 402, 203 }) input.Set(LovePlusLoverDreamField.DownloadedSpotEventMatch, spots.Contains(spot) ? 1 : 0, spot);
                            break;
                        case 295:
                            input.Set(LovePlusLoverDreamField.StorageTaskPresent, (bool)row["present"] ? 1 : 0);
                            input.Set(LovePlusLoverDreamField.StorageTaskError, (int)row["flag"]); break;
                        case 299:
                            var stored = row["stored"].Values<uint>().ToArray();
                            for (var index = 0; index < 3; index++) state.WriteU8Flag(0x0400088a + (uint)index, stored[index]); break;
                    }
                    var context = new LovePlusLoverDreamConditionContext(state, input);
                    Need(context.Evaluate(selector, (uint)row["argument"], (uint)row["auxiliary"], (short)row["operand"]) == (bool)row["result"],
                        "RTC native reader differs: " + row);
                    count++;
                }
            }
            else
            {
                Debug.Log("RTC_CONDITION_READERS_SKIP_FIXTURE: omitted " + proofPath);
            }
            VerifyDownloadedSource();
            var empty = new Input(); var unknown = new LovePlusLoverDreamConditionContext(new ScenarioGameState(), empty);
            foreach (var selector in new short[] { 118, 191, 193, 209, 210, 211, 218, 291, 295, 299 })
                Need(!unknown.TryEvaluate(selector, 0, 0, 0, out _, out var diagnostic) && !string.IsNullOrEmpty(diagnostic), "Unbound RTC owner became a default: " + selector);
            Debug.Log("RTC_CONDITION_READERS_OK original=" + count + " + downloaded source/partial/history/save/atomicity and unknown owners");
        }
        private static void VerifyDownloadedSource()
        {
            var state = new ScenarioGameState();
            Need(!new LovePlusDownloadedSpotEventState(state).TryHasEvent(201, out _), "Old source was initialized by a read.");
            LovePlusDownloadedSpotEventState.InitializeNewPlayer(state);
            Need(new LovePlusDownloadedSpotEventState(state).TryHasEvent(201, out var result) && !result, "New original calloc source is unavailable.");
            var source = new byte[LovePlusDownloadedSpotEventState.SourceSize];
            source[0x1e4] = 2; source[0x1e8] = 201; source[0x1ea] = 0;
            source[0x1ec] = 147; source[0x1ed] = 1; source[0x1ee] = 255; //403, both payload extremes are ignored by3613b8.
            new LovePlusDownloadedSpotEventState(state).ImportOriginalSource(source);
            var snapshot = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(snapshot));
            Need(new LovePlusDownloadedSpotEventState(restored).TryHasEvent(201, out result) && result &&
                new LovePlusDownloadedSpotEventState(restored).TryHasEvent(403, out result) && result, "Raw immutable source did not survive disk format.");
            for (uint index = 0; index <= LovePlusDownloadedSpotEventState.SourceSize / 4; index++)
            {
                var partial = state.CaptureSnapshot();
                partial.native_values = partial.native_values.Where(value => value.id != LovePlusDownloadedSpotEventState.KnownKey + index).ToArray();
                var old = ScenarioGameState.FromSnapshot(partial);
                Need(!new LovePlusDownloadedSpotEventState(old).TryHasEvent(201, out _), "Partial source fabricated an event/empty list: " + index);
                Need(JsonConvert.SerializeObject(old.CaptureSnapshot()) == JsonConvert.SerializeObject(partial), "Unavailable source mutated partial history.");
            }
            source[0x1e4] = 14;
            try { new LovePlusDownloadedSpotEventState(state).ImportOriginalSource(source); throw new Exception("Invalid source accepted."); }
            catch (FormatException) { }
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == snapshot, "Invalid import partially replaced the source.");
        }
        private static void Need(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }
    }
}
