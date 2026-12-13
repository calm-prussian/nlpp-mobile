using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverArchiveReplayDataSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            JObject fixture;
            using (var input = new StringReader(File.ReadAllText("tools/data/lover_date_archive_replay_native.json")))
            using (var json = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None })
                fixture = JObject.Load(json);
            Need((string)fixture["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Unexpected original code identity.");
            var count = 0;
            var prefetched = 0;
            foreach (var row in fixture["rows"])
            foreach (var marker in new byte[] { 0, 1, 255 })
            {
                var source = marker == 0 ? CreateArchive(row) : WithPrefetch(row);
                var before = JsonConvert.SerializeObject(source.CaptureSnapshot());
                var raw = Convert.FromBase64String((string)row["restored"]["date"]);
                var context = Convert.FromBase64String((string)row["restored"]["context"]);
                using (var reader = new LovePlusLoverDateArchiveReader(source))
                {
                    Need(reader.Select(0, marker), "Real saved head could not be selected.");
                    if (marker != 0)
                    {
                        Need(reader.RecordEnabled == marker, "Prefetch marker was not retained.");
                        for (uint i = 0; i < 4; i++)
                            Need(reader.ReadPresent(i) == 0xa100 + i && reader.ReadSecondary(i) == 0xa104 + i,
                                "Date replay consumed the wrong prefetch words.");
                    }
                    var data = LovePlusLoverDateArchiveReplayData.Decode(source, reader, Context(row));
                    var state = data.Date.CaptureSnapshot();
                    Need(data.Date.IsReplay && data.Entry.SourceSlot == -1 && data.GirlId == (int)row["girl"],
                        "Replay identity selected or consumed a live appointment.");
                    Need(data.Entry.DateType == BitConverter.ToUInt32(context, 0x3c) &&
                        data.Entry.MainMap == BitConverter.ToInt16(context, 0x40), "Recorded Date context differs.");
                    var clock = data.Entry.ExecutedAt;
                    Need(clock.Year == BitConverter.ToUInt32(context, 0x44) && clock.Month == context[0x48] &&
                        clock.Day == context[0x49] && clock.Hour == context[0x4b] && clock.Minute == context[0x4c] &&
                        clock.Second == context[0x4d] && clock.Millisecond == BitConverter.ToUInt16(context, 0x4e) &&
                        data.NativeWeekday == context[0x4a] && data.Entry.ScheduledAt.Hour == context[0x42] &&
                        data.Entry.ScheduledAt.Minute == context[0x43] && data.ContextClockMode == context[0x6c],
                        "Recorded original and scheduled clocks differ: row=" + count + " execution=" + clock.ToString("O") +
                        " raw=" + BitConverter.ToString(context, 0x42, 14) + " weekday=" + data.NativeWeekday + " mode=" + data.ContextClockMode);
                    Need(state.flags.SequenceEqual(raw.Skip(0x41f).Take(41)) &&
                        state.random_cache.SequenceEqual(raw.Skip(0x4e2).Take(10)) &&
                        state.feeling_cache.SequenceEqual(Enumerable.Range(0, 9).Select(i => BitConverter.ToUInt32(raw, 0x340 + i * 4))),
                        "Recorded flags/random/feeling cache differs from original ARM.");
                    Need(state.choice_replay.cursor == unchecked((sbyte)raw[0x41e]) &&
                        state.choice_replay.choices.SequenceEqual(Enumerable.Range(0, 16).Select(i => BitConverter.ToUInt16(raw, 0x3fe + i * 2))),
                        "Original replay choices differ.");
                    Need(state.event_recording.known && state.event_recording.index == BitConverter.ToUInt16(raw, 0x328) &&
                        state.event_recording.pending == raw[0x32c] && state.event_recording.records.SequenceEqual(raw.Skip(0x68).Take(8 * 0x58)) &&
                        state.loaded_record_count_32a == BitConverter.ToUInt16(raw, 0x32a), "Recorded event pool/count differs.");
                    Need(state.main_map == BitConverter.ToInt16(raw, 8) && state.hunger == BitConverter.ToInt16(raw, 0x3f0) &&
                        state.hunger_previous == BitConverter.ToInt16(raw, 0x3f2) && state.hunger_lower == BitConverter.ToInt16(raw, 0x3f4) &&
                        state.hunger_upper == BitConverter.ToInt16(raw, 0x3f6) && state.byte_4ec == raw[0x4ec] &&
                        state.carried_present_484 == BitConverter.ToUInt16(raw, 0x484) && state.context_umbrella == context[0x6d],
                        "Replay entry initialization differs.");
                    Need(state.action_plan.SequenceEqual(raw.Skip(0x48c).Take(18)) &&
                        state.selected_skills.SequenceEqual(row["restored"]["skills"].Select(v => (int)v)),
                        "Recorded power refresh differs.");
                    Need(data.InitialFashionDescriptor.SequenceEqual(raw.Skip(0x28).Take(0x3c)) &&
                        data.SelectedGrades.SequenceEqual(Enumerable.Range(0, 4).Select(i => (int)BitConverter.ToUInt16(raw, 0x46c + i * 2))) &&
                        data.BiorhythmGrades.SequenceEqual(Enumerable.Range(0, 4).Select(i => (int)BitConverter.ToUInt16(raw, 0x47c + i * 2))) &&
                        data.OriginalAbilityGrades.SequenceEqual(Enumerable.Range(0, 4).Select(i => (int)BitConverter.ToUInt16(raw, 0x474 + i * 2))) &&
                        data.ReplayAbilityValues.SequenceEqual(row["restored"]["player_values"].Select(v => (short)v)),
                        "Archived ability/initial Fashion context differs.");
                    Need(data.Parameters.SequenceEqual(Enumerable.Range(0, 8).Select(i => BitConverter.ToUInt16(raw, 0x32e + i * 2))) &&
                        data.Qualifications.SequenceEqual(raw.Skip(0x500).Take(10)) && data.AppearanceEvent == raw[0x4f8] &&
                        data.AppearanceType == BitConverter.ToUInt32(raw, 0x4fc) &&
                        data.InitialWeather == BitConverter.ToUInt32(raw, 0x454) &&
                        data.ReplayBaselineWeather == BitConverter.ToUInt32(raw, 0x458) &&
                        data.RecordedEnvironment460 == BitConverter.ToUInt32(raw, 0x460), "Archived selectors/parameters differ.");
                    var evaluation = data.Evaluation.CaptureSnapshot();
                    Need(evaluation.replay && evaluation.points == BitConverter.ToInt32(raw, 0x3c8) &&
                        evaluation.previous_points == BitConverter.ToInt32(raw, 0x3cc) &&
                        evaluation.possible_points == BitConverter.ToInt32(raw, 0x3dc) &&
                        evaluation.previous_possible_points == BitConverter.ToInt32(raw, 0x3e0), "Recorded evaluation differs.");
                    foreach (var index in Enumerable.Range(0, data.RecordedEvents.Count))
                    {
                        var recorded = data.RecordedEvents[index]; var offset = 0x68 + index * 0x58;
                        Need(recorded.Token == BitConverter.ToUInt64(raw, offset) &&
                            recorded.Background == BitConverter.ToInt16(raw, offset + 8) &&
                            recorded.Weather == BitConverter.ToUInt32(raw, offset + 12) &&
                            recorded.Lighting == BitConverter.ToUInt32(raw, offset + 16) &&
                            recorded.ChoiceCursor == BitConverter.ToUInt16(raw, offset + 20) &&
                            recorded.FashionDescriptor.SequenceEqual(raw.Skip(offset + 0x18).Take(0x3c)), "Loaded event descriptor differs.");
                    }
                    Need(JsonConvert.SerializeObject(state) == JsonConvert.SerializeObject(
                        LovePlusLoverDateScriptState.Restore(state).CaptureSnapshot()), "Restored replay state is not serializable.");
                    var clone = data.InitialFashionDescriptor; clone[12] ^= 255;
                    Need(!clone.SequenceEqual(data.InitialFashionDescriptor), "Replay exposes shared Fashion bytes.");
                }
                Need(before == JsonConvert.SerializeObject(source.CaptureSnapshot()), "Replay decoding modified the actual saved archive.");
                if (marker == 0) count++;
                else prefetched++;
            }
            var rejected = VerifyMissingRecords(fixture["rows"][1]);
            var setters = VerifySetterDispatch(fixture["rows"][0]);
            return "LOVEPLUS_ARCHIVE_REPLAY_DATA_OK native=" + count + " prefetched=" + prefetched +
                " rejected=" + rejected + " setters=" + setters;
        }

        private static int VerifySetterDispatch(JToken row)
        {
            var checks = 0;
            foreach (var native in new[] { 1027, 1030 })
            foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { 1 },
                new uint[] { 1, 0 }, new uint[] { 0, 1 }, new uint[] { 0xffff0001, 7 },
                new uint[] { 255, 15 }, new uint[] { 1, 16 }, new uint[] { 1, uint.MaxValue }, new uint[] { 5, 3, 2 } })
            {
                var source = CreateArchive(row);
                using (var reader = new LovePlusLoverDateArchiveReader(source))
                {
                    Need(reader.Select(0, 0), "Setter fixture lacks its actual head.");
                    var data = LovePlusLoverDateArchiveReplayData.Decode(source, reader, Context(row));
                    var flags = Enumerable.Range(0, 16).Select(i => data.Date.GetArchiveFlag((uint)i)).ToArray();
                    var parameters = data.Parameters.ToArray();
                    var commands = new NativeCommandRegistry(); data.ConfigureCommands(commands);
                    var operation = new ScenarioOperation { op = "call_native", function_id = native,
                        argument_count = arguments.Length, source_offsets = new[] { 0 },
                        arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index,
                            value = new ScenarioExpression { kind = "constant", value = value } }).ToArray() };
                    var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
                    var script = new ScenarioObjectIr { entry_points = new[] {
                        new ScenarioEntryPoint { selector = 0, target = "main" } }, blocks = new[] {
                        new ScenarioBasicBlock { label = "main", operations = new[] { operation },
                            state_out = new ScenarioBlockState { accumulator = result,
                                condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                            terminator = new ScenarioTerminator { op = "return", value = result } } } };
                    var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
                    Need(vm.Start(script) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == arguments.Length,
                        "Replay setter lost the original opcode87 argument-count return: " + native);
                    var index = arguments.Length == 0 ? 0 : arguments[arguments.Length - 1];
                    var value = arguments.Length < 2 ? 0 : arguments[arguments.Length - 2];
                    if (native == 1027 && index < 16) flags[index] = value == 0 ? 0 : 1;
                    if (native == 1030 && index < 8) parameters[index] = unchecked((ushort)value);
                    Need(flags.SequenceEqual(Enumerable.Range(0, 16).Select(i => data.Date.GetArchiveFlag((uint)i))) &&
                        parameters.SequenceEqual(data.Parameters), "Replay setter default/order/width/bounds differ: " + native);
                    checks++;
                }
            }
            return checks;
        }

        private static int VerifyMissingRecords(JToken row)
        {
            var cases = 0;
            for (var position = 0; position < 61; position++)
            {
                var source = CreateArchive(row); var image = source.CaptureSnapshot();
                if (position == 0) image.events[0].word = ushort.MaxValue;
                else image.words[position - 1].next = ushort.MaxValue;
                Reject(LovePlusLoverDateArchive.FromSnapshot(image), row); cases++;
            }
            foreach (var mutation in new Action<LovePlusLoverDateArchive.Snapshot>[] {
                s => s.words[0].next = 0, s => s.events[1].next = 1,
                s => s.events[0].descriptor = ushort.MaxValue, s => s.events[1].word = ushort.MaxValue,
                s => s.words[0].value = 0xf001, s => s.words[6].value = 0x1000,
                s => s.words[60].value = 8, s => s.events[1].descriptor = ushort.MaxValue,
                s => s.words[s.events[1].word].sequence = 1 })
            {
                var image = CreateArchive(row).CaptureSnapshot(); mutation(image);
                //The count8 fixture has8 children. Force one missing only for the saved-count mutation.
                if (image.words[60].value == 8) image.events[0].next = ushort.MaxValue;
                Reject(LovePlusLoverDateArchive.FromSnapshot(image), row); cases++;
            }
            var full = CreateArchive(row);
            Reject(full, row, 1); cases++;
            Reject(WithPrefetch(row), row); cases++;
            var shortened = WithPrefetch(row).CaptureSnapshot();
            shortened.words[shortened.events[0].word + 6].next = 0;
            Reject(LovePlusLoverDateArchive.FromSnapshot(shortened), row, 255); cases++;
            using (var reader = new LovePlusLoverDateArchiveReader(full))
            {
                reader.Select(0, 0);
                MustReject(() => LovePlusLoverDateArchiveReplayData.Decode(full, reader, null)); cases++;
            }
            MustReject(() => new LovePlusLoverDateArchiveReplayData.Context(0, DateTime.Now, null,
                Profile())); cases++;
            var otherImage = full.CaptureSnapshot(); otherImage.events[1].token ^= 1;
            using (var reader = new LovePlusLoverDateArchiveReader(LovePlusLoverDateArchive.FromSnapshot(otherImage)))
            {
                reader.Select(0, 0);
                MustReject(() => LovePlusLoverDateArchiveReplayData.Decode(full, reader, Context(row))); cases++;
            }
            return cases;
        }

        private static void Reject(LovePlusLoverDateArchive source, JToken row, byte marker = 0)
        {
            var before = JsonConvert.SerializeObject(source.CaptureSnapshot());
            using (var reader = new LovePlusLoverDateArchiveReader(source))
            {
                reader.Select(0, marker);
                MustReject(() => LovePlusLoverDateArchiveReplayData.Decode(source, reader, Context(row)));
            }
            Need(before == JsonConvert.SerializeObject(source.CaptureSnapshot()), "Failed replay changed its saved source.");
        }
        private static void MustReject(Action action)
        {
            try { action(); }
            catch (Exception e) when (e is NotSupportedException || e is FormatException ||
                e is ArgumentException || e is InvalidOperationException) { return; }
            throw new Exception("Incomplete archive invented a complete Date replay.");
        }
        private static LovePlusLoverDateArchiveReplayData.Context Context(JToken row) =>
            new LovePlusLoverDateArchiveReplayData.Context((int)row["girl"], DateTime.Parse((string)row["seed_clock"]),
                row["raw_abilities"].Select(v => (short)v).ToArray(), Profile());
        private static LovePlusPlayerProfile Profile() => new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1);
        private static LovePlusLoverDateArchive WithPrefetch(JToken row)
        {
            var snapshot = CreateArchive(row).CaptureSnapshot();
            var start = row["words"].Count();
            snapshot.events[0].word = (ushort)start;
            for (var i = 0; i < 8; i++)
                snapshot.words[start + i] = new LovePlusLoverDateArchive.Word
                {
                    sequence = (ushort)i, value = (ushort)(0xa100 + i),
                    next = i < 7 ? (ushort)(start + i + 1) : (ushort)0
                };
            for (var i = 0; i < 61; i++) snapshot.words[i].sequence = (ushort)(i + 8);
            return LovePlusLoverDateArchive.FromSnapshot(snapshot);
        }

        public static LovePlusLoverDateArchive CreateArchive(JToken row)
        {
            var snapshot = LovePlusLoverDateArchive.CreateNew().CaptureSnapshot();
            var index = 0;
            foreach (var word in row["words"])
                snapshot.words[index++] = new LovePlusLoverDateArchive.Word
                    { sequence = (ushort)word[0], value = (ushort)word[1], next = (ushort)word[2] };
            index = 0;
            foreach (var item in row["events"])
                snapshot.events[index++] = new LovePlusLoverDateArchive.Event { used = (byte)item["used"],
                    token = ulong.Parse((string)item["token"]), background = (ushort)item["background"],
                    descriptor = (ushort)item["descriptor"], word = (ushort)item["word"], ordinal = (ushort)item["ordinal"],
                    next = (ushort)item["next"], weather = (uint)item["weather"], lighting = (uint)item["lighting"] };
            foreach (var descriptor in row["descriptors"])
                snapshot.descriptors[(int)descriptor["index"]] = new LovePlusLoverDateArchive.Descriptor
                    { references = (uint)descriptor["refs"], semantic = Convert.FromBase64String((string)descriptor["semantic"]) };
            return LovePlusLoverDateArchive.FromSnapshot(snapshot);
        }
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
