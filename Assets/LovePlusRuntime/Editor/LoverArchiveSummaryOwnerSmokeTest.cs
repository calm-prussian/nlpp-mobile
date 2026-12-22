using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class LoverArchiveSummaryOwnerSmokeTest
    {
        private static int checks;
        public static string RunChecks(string root)
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_archive_summary_owner_native.json")));
            CheckCapacity((JArray)proof["capacity"]);
            CheckDeletion((JArray)proof["deletion"]);
            CheckClocks((JObject)proof["clocks"]);
            CheckDailyOwners();
            CheckCapturedContext();
            CheckTypedJsonRequired();
            return "LOVEPLUS_ARCHIVE_SUMMARY_OWNER_OK checks=" + checks + " capacity=288 deletion=8 required_json=58";
        }

        private static LovePlusLoverDiaryContextSnapshot Context() => new LovePlusLoverDiaryContextSnapshot
        { girl = 0, abilities = new[] { 1, 2, 3, 4 }, summary_record_30 = 0xf5000003u };

        private static void CheckCapacity(JArray cases)
        {
            foreach (JObject row in cases)
            {
                var summaries = LovePlusLoverArchiveSummaryState.CreateNew();
                var archive = LovePlusLoverDateArchive.CreateNew();
                foreach (JObject step in row["steps"])
                {
                    var first = archive.BeginRecord();
                    Require(first == (ushort)step["root"], "Original root allocation changed.");
                    var pools = archive.CaptureSnapshot(); pools.event_cursor.enabled = 0;
                    archive = LovePlusLoverDateArchive.FromSnapshot(pools);
                    var clock = (ulong)step["clock"];
                    var captured = LovePlusLoverArchiveSummaryState.CreateCaptured(clock, clock ^ 0x1234,
                        1, first, 0xa5000000, Context());
                    var success = summaries.TryCommitCaptured(captured, archive, out var commit);
                    Require(success == ((ushort)step["index"] != ushort.MaxValue), "Original capacity result changed.");
                    if (success)
                    {
                        Require(commit.Index == (ushort)step["index"], "Original first-free summary index changed.");
                        summaries = commit.Summaries; archive = commit.Archive;
                        var snapshot = summaries.CaptureSnapshot();
                        snapshot.entries[commit.Index].locked = (byte)step["pin"];
                        Require(LovePlusLoverArchiveSummaryState.TryRestore(snapshot, out summaries), "Pin observation lost owner.");
                    }
                    CompareSummary(summaries.CaptureSnapshot(), (JObject)step["after"]);
                }
            }
        }

        private static void CompareSummary(LovePlusLoverArchiveSummaryState.Snapshot actual, JObject expected)
        {
            Require(actual.count == (int)expected["count"] && actual.head == (ushort)expected["head"], "Original summary head/count changed.");
            for (var i = 0; i < 20; i++)
            {
                var entry = actual.entries[i]; var row = expected["entries"][i];
                Require(entry.used == (byte)row["used"] && entry.locked == (byte)row["locked"] &&
                    entry.prefetch == (byte)row["prefetch"] && entry.subtype == (byte)row["subtype"] &&
                    entry.clock == (ulong)row["clock"] && entry.observed_clock == (ulong)row["observed_clock"] &&
                    entry.root == (ushort)row["root"] && entry.flags == (uint)row["flags"] &&
                    entry.previous == (ushort)row["previous"] && entry.next == (ushort)row["next"], "Original summary row changed at" + i);
            }
        }

        private static void CheckDeletion(JArray cases)
        {
            foreach (JObject row in cases)
            {
                var summaries = LovePlusLoverArchiveSummaryState.CreateNew();
                var archive = LovePlusLoverDateArchive.CreateNew();
                for (var i = 0; i < 20; i++)
                {
                    var first = archive.BeginRecord();
                    var pools = archive.CaptureSnapshot(); pools.event_cursor.enabled = 0;
                    archive = LovePlusLoverDateArchive.FromSnapshot(pools);
                    Require(summaries.TryCommitCaptured(LovePlusLoverArchiveSummaryState.CreateCaptured(
                        (ulong)(i * 1000), (ulong)(i * 1000) ^ 0x1234, 1, first, 0xa5000000, Context()), archive, out var commit), "Setup summary failed.");
                    summaries = commit.Summaries; archive = commit.Archive;
                }
                var source = archive.CaptureSnapshot();
                source.events[0].next = 40; source.events[0].descriptor = 2; source.events[0].word = 5;
                source.events[40].used = 1; source.events[40].token = 0x1403840012345678;
                source.events[40].descriptor = 2; source.events[40].word = 7; source.events[40].ordinal = 1;
                source.words[5] = new LovePlusLoverDateArchive.Word { sequence = (ushort)row["word_sequence"], value = 55, next = 6 };
                source.words[6] = new LovePlusLoverDateArchive.Word { sequence = 1, value = 66 };
                source.words[7] = new LovePlusLoverDateArchive.Word { sequence = 0, value = 77 };
                source.descriptors[2].references = 3;
                source.event_cursor.enabled = (byte)row["enabled"];
                source.events[source.event_cursor.current].ordinal = (ushort)row["current_ordinal"];
                source.events[20].used = 1; source.events[20].ordinal = 0;
                archive = LovePlusLoverDateArchive.FromSnapshot(source);
                var before = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                Require(summaries.TryCommitCaptured(LovePlusLoverArchiveSummaryState.CreateCaptured(
                    20000, 20000 ^ 0x1234, 1, 20, 0xa5000000, Context()), archive, out var result), "Reclamation commit failed.");
                Require(result.ReclaimedTypedRecord == ((int)row["result"] != 0), "Original deletion guard changed.");
                Require(before == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Reclamation mutated the input owner.");
                var after = result.Archive.CaptureSnapshot();
                foreach (var expected in row["events"])
                {
                    var actual = after.events[(int)expected["index"]];
                    Require(actual.used == (byte)expected["used"] && actual.token == (ulong)expected["token"] &&
                        actual.background == (ushort)expected["background"] && actual.descriptor == (ushort)expected["descriptor"] &&
                        actual.word == (ushort)expected["word"] && actual.ordinal == (ushort)expected["ordinal"] &&
                        actual.next == (ushort)expected["next"] && actual.weather == (uint)expected["weather"] &&
                        actual.lighting == (uint)expected["lighting"], "Reclaimed event differs from ARM.");
                }
                foreach (var expected in row["words"])
                {
                    var actual = after.words[(int)expected["index"]];
                    Require(actual.sequence == (ushort)expected["sequence"] && actual.value == (ushort)expected["value"] &&
                        actual.next == (ushort)expected["next"], "Reclaimed word differs from ARM.");
                }
                Require(after.descriptors[2].references == (uint)row["descriptor_references"], "Descriptor references differ from ARM.");
                Require(JsonConvert.SerializeObject(after.event_cursor) == JsonConvert.SerializeObject(source.event_cursor) &&
                    JsonConvert.SerializeObject(after.word_cursor) == JsonConvert.SerializeObject(source.word_cursor), "Deletion altered pool cursors.");
            }
        }

        private static void CheckClocks(JObject proof)
        {
            foreach (var row in proof["appointment"])
            {
                var owner = new LovePlusLoverAppointmentState().CaptureSnapshot();
                owner.records[0].status = (byte)row["first"]; owner.records[1].status = (byte)row["second"];
                owner.records[0].date = new DateTime(2000, 1, 1).AddMilliseconds(1234567890123).ToString("O"); owner.records[0].native_empty_date_known=false;
                owner.records[1].date = new DateTime(2000, 1, 1).AddMilliseconds(987654321000).ToString("O"); owner.records[1].native_empty_date_known=false;
                Require(LovePlusLoverArchiveSummaryState.ReadRealtimeMainAppointmentClock(LovePlusLoverAppointmentState.Restore(owner)) ==
                    (ulong)row["clock"], "Summary appointment selection differs from731240.");
            }
            foreach (var row in proof["normalized"])
            {
                var clock = (DateTime)row["input"];
                Require(LovePlusLoverArchiveSummaryState.EncodeClock(LovePlusLoverArchiveSummaryState.NormalizeObservedHour(clock)) ==
                    (ulong)row["clock"], "Summary8-hour normalization lost sub-hour time.");
            }
        }

        private static void CheckDailyOwners()
        {
            var date = new DateTime(2026, 10, 30, 15, 23, 45, 678);
            var archive = new LovePlusLoverDiaryArchive(); archive.BeginCurrentDay(date);
            var day = archive.RequireCurrent(date);
            for (var i = 0; i < 3; i++)
            {
                Require(day.TryGetArchiveOwners(out _, out var typed, out _), "New daily owners unavailable.");
                var first = typed.BeginRecord();
                var captured = LovePlusLoverArchiveSummaryState.CreateCaptured((ulong)(1000 + i), (ulong)(2000 + i),
                    1, first, 0x02000000, Context());
                Require(day.TryCommitCapturedSummary(captured, typed, out var index) && index == i, "Date summary publication changed.");
            }
            archive.ArchiveCurrentDay();
            var saved = archive.FindArchivedDay(date);
            Require(saved.archive_summary_indices.SequenceEqual(new ushort[] { 0, 1, 2 }), "Original18-ID list not stored.");
            archive.BeginCurrentDay(date.AddDays(1));
            Require(archive.Current.TryGetArchiveOwners(out var next, out var nextPools, out var nextIndices) &&
                next.Count == 0 && nextIndices.Length == 0 && nextPools.CaptureSnapshot().events.All(item => item.used == 0), "Next day reused yesterday's pools.");
            Require(JsonConvert.SerializeObject(saved) == JsonConvert.SerializeObject(archive.FindArchivedDay(date)), "New day changed archived owners.");
            var restored = LovePlusLoverDiaryDay.Restore(JsonConvert.DeserializeObject<LovePlusLoverDiaryDaySnapshot>(JsonConvert.SerializeObject(saved)));
            Require(restored.TryGetArchiveOwners(out var summaries, out _, out var indices) && summaries.Count == 3 && indices.Length == 3,
                "Daily archive JSON round trip lost ownership.");
            var context = summaries.Get(0).context; context.abilities[0] = 255;
            Require(summaries.Get(0).context.abilities[0] == 1, "Summary context clone aliases its saved owner.");
            Require(summaries.Get(0).prefetch == 0 && summaries.Get(0).record_30 == 0xf5000003u,
                "New capture forged prefetch or lost its observed raw owner field.");

            var ordinary = LovePlusLoverDiaryDay.Create(date);
            ordinary.RecordEvent(date, 10, 0x1403840012345678, Context(), new LovePlusLoverSchedulePlanSnapshot());
            Require(ordinary.TryGetArchiveOwners(out var ordinarySummaries, out var ordinaryPools, out var ordinaryIndices), "Ordinary record has no day owners.");
            var originalId = ordinary.CaptureSnapshot().slots[2].archive_summary_index.Value;
            Require(ordinaryIndices.Length == 1 && ordinarySummaries.Get(originalId).flags == 1 &&
                ordinaryPools.CaptureSnapshot().events[ordinarySummaries.Get(originalId).root.Value].token == 0x1403840012345678,
                "Ordinary event did not produce its actual token root/summary.");
            ordinary.ClearSlot(2);
            Require(ordinary.TryGetArchiveOwners(out ordinarySummaries, out _, out _) && ordinarySummaries.Get(originalId).flags == 0,
                "ClearSlot did not clear the actual linked summary bit.");

            var legacy = ordinary.CaptureSnapshot();
            legacy.archive_summaries = null; legacy.typed_archive = null; legacy.archive_summary_indices = null;
            foreach (var slot in legacy.slots) slot.archive_summary_index = null;
            var old = LovePlusLoverDiaryDay.Restore(legacy);
            Require(!old.TryGetArchiveOwners(out _, out _, out _), "Old day received a fabricated archive owner.");
            old.RecordEvent(date, 10, 0x1403840012345679, Context(), new LovePlusLoverSchedulePlanSnapshot());
            var oldSaved = old.CaptureSnapshot();
            Require(oldSaved.archive_summaries == null && oldSaved.typed_archive == null && oldSaved.archive_summary_indices == null,
                "Recording a legacy projection backfilled old native archive owners.");

            foreach (var field in new[] { "schema", "count", "head" })
            {
                var partial = JObject.FromObject(saved); ((JObject)partial["archive_summaries"]).Remove(field);
                var partialDay = LovePlusLoverDiaryDay.Restore(partial.ToObject<LovePlusLoverDiaryDaySnapshot>());
                Require(!partialDay.TryGetArchiveOwners(out _, out _, out _), "Partial summary owner became complete.");
                Require(JObject.FromObject(partialDay.CaptureSnapshot())["archive_summaries"][field].Type == JTokenType.Null,
                    "Partial summary owner acquired a default field.");
            }
            foreach (var field in new[] { "used", "locked", "prefetch", "subtype", "clock", "observed_clock", "root", "previous", "next", "flags" })
            {
                var partial = JObject.FromObject(saved); ((JObject)partial["archive_summaries"]["entries"][0]).Remove(field);
                var partialDay = LovePlusLoverDiaryDay.Restore(partial.ToObject<LovePlusLoverDiaryDaySnapshot>());
                Require(!partialDay.TryGetArchiveOwners(out _, out _, out _), "Partial summary metadata became complete.");
                Require(JObject.FromObject(partialDay.CaptureSnapshot())["archive_summaries"]["entries"][0][field].Type == JTokenType.Null,
                    "Missing summary metadata acquired zero.");
            }

            var full = LovePlusLoverDiaryDay.Create(date);
            for (var i = 0; i < 18; i++) full.RecordEvent(date, 10, 0x1403840012345600uL + (ulong)i,
                Context(), new LovePlusLoverSchedulePlanSnapshot(), false);
            var beforeFull = JsonConvert.SerializeObject(full.CaptureSnapshot());
            var declined = full.RecordEvent(date, 10, 0x1403840012345699uL, Context(), new LovePlusLoverSchedulePlanSnapshot());
            Require(declined == ushort.MaxValue && beforeFull == JsonConvert.SerializeObject(full.CaptureSnapshot()),
                "Original caught capacity failure must decline without partially publishing owners.");
        }

        private static void CheckCapturedContext()
        {
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), date,
                new LovePlusLoverTransitionSource { character_type = 0, byte_40 = 19 });
            var profile = new LovePlusPlayerProfile("高嶺", "太郎", "たかね", "たろう", 1, 1);
            var state = new ScenarioGameState();
            var unknown = LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state);
            Require(unknown.abilities == null && unknown.ability_flags == null && unknown.summary_record_30 == null,
                "Capture inferred missing ability or room-style history.");
            var raw = new uint[] { 65535, 0, 255, 32767 };
            for (uint axis = 0; axis < 4; axis++) state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(axis), raw[axis]);
            var flags = new byte[] { 0, 1, 127, 128, 255, 0, 255, 1 };
            for (var index = 0; index < flags.Length; index++)
                state.WriteNativeValue(LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(index / 2, index % 2), flags[index]);
            progression.OpeningProfile.SetRoomStyle(2);
            var known = LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state);
            Require(known.abilities.SequenceEqual(new[] { 0, 0, 255, 255 }) && known.ability_flags.SequenceEqual(flags) &&
                known.summary_record_30 == 2, "Captured original scalar/flag/room context differs.");
            state.CopyNativeValue(0xff001234, LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(2, 0));
            var partial = LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state);
            Require(partial.ability_flags == null && partial.abilities.SequenceEqual(known.abilities) && partial.summary_record_30 == 2,
                "Partial growth flags changed independent known context.");
        }

        private static void CheckTypedJsonRequired()
        {
            var actualDate = new DateTime(2012, 4, 9, 8, 23, 45, 678);
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), date,
                new LovePlusLoverTransitionSource { character_type = 0, byte_40 = 19 });
            var day = LovePlusLoverDiaryDay.Create(actualDate).CaptureSnapshot();
            day.slots[0].category = 3; day.slots[0].grade = 2;
            day.typed_archive.events[1].weather = 7;
            day.typed_archive.events[1].lighting = 0x12345678;
            day.typed_archive.descriptors[1].semantic[3] = 255;
            var document = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 17);
            document.story_mode.phase = (int)LovePlusStoryModePhase.LoverHome;
            document.story_mode.opening_completed = true;
            document.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(actualDate).CaptureSnapshot();
            document.story_mode.lover_current_diary = day;
            document.story_mode.lover_diary = Array.Empty<LovePlusLoverDiaryDaySnapshot>();
            document.story_mode.lover_diary_separated = true;
            var baseline = ParseSaveJson(LovePlusSaveCodec.Serialize(document));
            var baselineText = baseline.ToString(Formatting.None);
            var compactPaths = new[] { "v", "e", "w", "d", "ec", "wc" };
            foreach (var path in compactPaths)
                foreach (var explicitNull in new[] { false, true })
                {
                    var damaged = (JObject)baseline.DeepClone();
                    var target = (JProperty)damaged["story_mode"]["lover_current_diary"]["typed_archive"].SelectToken(path).Parent;
                    if (explicitNull) target.Value = JValue.CreateNull(); else target.Remove();
                    var rejected = false;
                    try { LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(damaged.ToString(Formatting.None))); }
                    catch (FormatException exception) { rejected = exception.InnerException is JsonException; }
                    Require(rejected, "Present v2 typed owner accepted " + path + (explicitNull ? "=null." : " missing."));
                    Require(baseline.ToString(Formatting.None) == baselineText,
                        "Rejected v2 typed JSON mutated independent known save fields.");
                }
            // Legacy v1 full-pool format must remain readable and still reject missing/null required fields.
            var legacyFull = (JObject)baseline.DeepClone();
            var legacyTyped = new JObject
            {
                ["events"] = JArray.FromObject(day.typed_archive.events),
                ["words"] = JArray.FromObject(day.typed_archive.words),
                ["descriptors"] = JArray.FromObject(day.typed_archive.descriptors),
                ["event_cursor"] = JObject.FromObject(day.typed_archive.event_cursor),
                ["word_cursor"] = JObject.FromObject(day.typed_archive.word_cursor)
            };
            legacyFull["story_mode"]["lover_current_diary"]["typed_archive"] = legacyTyped;
            CheckKnownTypedSiblings(RestoreCurrentDay(legacyFull).CaptureSnapshot());
            var legacyPaths = new[] { "events", "words", "descriptors", "event_cursor", "word_cursor" }
                .Concat(new[] { "used", "token", "background", "descriptor", "word", "ordinal", "next", "weather", "lighting" }
                    .Select(field => "events[0]." + field))
                .Concat(new[] { "sequence", "value", "next" }.Select(field => "words[0]." + field))
                .Concat(new[] { "references", "semantic" }.Select(field => "descriptors[0]." + field))
                .Concat(new[] { "event_cursor", "word_cursor" }.SelectMany(cursor =>
                    new[] { "previous", "current", "search", "ordinal", "enabled" }.Select(field => cursor + "." + field)))
                .ToArray();
            Require(legacyPaths.Length == 29, "Legacy typed JSON required-member matrix changed.");
            foreach (var path in legacyPaths)
                foreach (var explicitNull in new[] { false, true })
                {
                    var damaged = (JObject)legacyFull.DeepClone();
                    var target = (JProperty)damaged["story_mode"]["lover_current_diary"]["typed_archive"].SelectToken(path).Parent;
                    if (explicitNull) target.Value = JValue.CreateNull(); else target.Remove();
                    var rejected = false;
                    try { LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(damaged.ToString(Formatting.None))); }
                    catch (FormatException exception) { rejected = exception.InnerException is JsonException; }
                    Require(rejected, "Present legacy typed owner accepted " + path + (explicitNull ? "=null." : " missing."));
                }
            var known = RestoreCurrentDay(baseline);
            Require(known.TryGetArchiveOwners(out var summaries, out var pools, out var indices) &&
                summaries.Count == 0 && indices.Length == 0, "Complete zero typed owner became unknown.");
            var knownPools = pools.CaptureSnapshot();
            Require(knownPools.events[0].used == 0 && knownPools.words[0].value == 0 &&
                knownPools.descriptors[0].references == 0 && knownPools.event_cursor.search == 0 &&
                knownPools.event_cursor.enabled == 0, "Known primitive zero was not preserved.");
            CheckKnownTypedSiblings(known.CaptureSnapshot());
            foreach (var explicitNull in new[] { false, true })
            {
                var legacy = (JObject)baseline.DeepClone();
                var owner = (JObject)legacy["story_mode"]["lover_current_diary"];
                if (explicitNull) owner["typed_archive"] = JValue.CreateNull(); else owner.Remove("typed_archive");
                var restored = RestoreCurrentDay(legacy);
                var saved = restored.CaptureSnapshot();
                Require(saved.typed_archive == null && !restored.TryGetArchiveOwners(out _, out _, out _),
                    "Absent old typed owner was fabricated.");
                Require(saved.archive_summaries.count == 0 && saved.archive_summary_indices.Length == 0 &&
                    saved.slots[0].category == 3 && saved.slots[0].grade == 2,
                    "Unknown typed owner erased known sibling metadata.");
            }
            //The actual save-read-write path must retain both zero and nonzero
            //members, rather than just proving DTO deserialization succeeds.
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(baselineText));
            var rewritten = LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, 18,
                storyMode: loaded.StoryMode);
            CheckKnownTypedSiblings(RestoreCurrentDay(ParseSaveJson(LovePlusSaveCodec.Serialize(rewritten))).CaptureSnapshot());
        }

        private static JObject ParseSaveJson(string json)
        {
            //Saved RTC strings use the exact round-trip format. A test's
            //JObject manipulation must not reformat them as date tokens.
            using (var input = new StringReader(json))
            using (var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(reader);
        }

        private static LovePlusLoverDiaryDay RestoreCurrentDay(JObject document) =>
            LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(document.ToString(Formatting.None)))
                .StoryMode.LoverDiary.Current;

        private static void CheckKnownTypedSiblings(LovePlusLoverDiaryDaySnapshot day)
        {
            Require(day.slots[0].category == 3 && day.slots[0].grade == 2 &&
                day.typed_archive.events[1].weather == 7 && day.typed_archive.events[1].lighting == 0x12345678 &&
                day.typed_archive.descriptors[1].semantic[3] == 255,
                "Typed save round trip lost an independent known sibling field.");
        }

        private static void Require(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }

        public static void RunCompactArchiveRoundTripFromCommandLine()
        {
            checks = 0;
            CheckDailyOwners();
            CheckCapturedContext();
            CheckTypedJsonRequired();

            // Verify synthetic populated typed_archive (including wind=null vs wind!=null,
            // non-default events/words/descriptors, cursors) round-trips bit-for-bit via
            // LovePlusJsonSaveStore + LovePlusPersistentSession (TryLoad and TryPrepareLoad/ApplyLoadedSave).
            var tempRoot = Path.Combine(Path.GetTempPath(), "LovePlusCompactArchiveTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(tempRoot);
                var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
                var prog = new LovePlusProgressionState(originalDate: date);
                prog.LoverMode.CompleteConfession(1, prog.Relationship(1), date,
                    new LovePlusLoverTransitionSource { character_type = 0, byte_40 = 19 });
                var day = LovePlusLoverDiaryDay.Create(new DateTime(2026, 4, 19)).CaptureSnapshot();
                day.typed_archive.events[0].used = 1;
                day.typed_archive.events[0].token = 0x0103a90007010002UL;
                day.typed_archive.events[0].background = 85;
                day.typed_archive.events[0].descriptor = 0;
                day.typed_archive.events[0].word = 0;
                day.typed_archive.events[0].ordinal = 1;
                day.typed_archive.events[0].next = 2;
                day.typed_archive.events[0].weather = 2;
                day.typed_archive.events[0].lighting = 0x11223344u;
                day.typed_archive.events[0].wind = 3u;
                day.typed_archive.events[2].used = 1;
                day.typed_archive.events[2].wind = null;
                day.typed_archive.words[0].sequence = 0;
                day.typed_archive.words[0].value = 0xf002;
                day.typed_archive.words[0].next = 1;
                day.typed_archive.descriptors[0].references = 2;
                day.typed_archive.descriptors[0].semantic[0] = 0x42;
                day.typed_archive.descriptors[0].semantic[41] = 0x99;
                day.typed_archive.event_cursor = new LovePlusLoverDateArchive.Cursor
                    { previous = 0, current = 2, search = 3, ordinal = 1, enabled = 1 };
                day.typed_archive.word_cursor = new LovePlusLoverDateArchive.Cursor
                    { previous = 0, current = 1, search = 2, ordinal = 1, enabled = 1 };

                var doc = LovePlusSaveCodec.Capture(prog, new ScenarioGameState(), 5);
                doc.story_mode.phase = (int)LovePlusStoryModePhase.LoverHome;
                doc.story_mode.opening_completed = true;
                doc.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 4, 19)).CaptureSnapshot();
                doc.story_mode.lover_current_diary = day;
                doc.story_mode.lover_diary = new[] { day };
                doc.story_mode.lover_diary_separated = true;
                store.Save("save01", doc);

                var savedText = File.ReadAllText(Path.Combine(tempRoot, "save01.json"));
                Require(!savedText.Contains("\n  "), "Save JSON should use compact Formatting.None.");
                Require(savedText.Contains("\"v\":2"), "Save JSON should use v2 compact typed_archive.");

                var s1 = new LovePlusPersistentSession(store, "save01");
                Require(s1.TryLoad(), "Single-pass TryLoad failed on compact v2 save.");
                var s2 = new LovePlusPersistentSession(store, "save01");
                Require(s2.TryPrepareLoad(out var prepDoc, out var prepLoaded), "TryPrepareLoad failed on compact v2 save.");
                s2.ApplyLoadedSave(prepDoc, prepLoaded);

                CompareTypedArchive(day.typed_archive, s1.StoryMode.LoverDiary.Current.CaptureSnapshot().typed_archive, "synthetic-current-TryLoad");
                CompareTypedArchive(day.typed_archive, s2.StoryMode.LoverDiary.Current.CaptureSnapshot().typed_archive, "synthetic-current-TryPrepareLoad");

                var legacyPath = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_LEGACY_SAVE_PATH");
                var extra = string.Empty;
                if (!string.IsNullOrWhiteSpace(legacyPath) && File.Exists(legacyPath))
                {
                    var origBytes = new FileInfo(legacyPath).Length;
                    var swOld = System.Diagnostics.Stopwatch.StartNew();
                    var origJson = File.ReadAllText(legacyPath);
                    var origLoaded = LovePlusSaveCodec.DeserializeAndRestore(origJson, out var origDoc);
                    swOld.Stop();

                    var swWrite = System.Diagnostics.Stopwatch.StartNew();
                    var compactJson = LovePlusSaveCodec.Serialize(origDoc);
                    swWrite.Stop();

                    var swNew = System.Diagnostics.Stopwatch.StartNew();
                    var compactLoaded = LovePlusSaveCodec.DeserializeAndRestore(compactJson, out var compactDoc);
                    swNew.Stop();

                    var origStory = LovePlusSaveCodec.Capture(origLoaded.Progression, origLoaded.ScenarioState,
                        origDoc.revision, storyMode: origLoaded.StoryMode).story_mode;
                    var newStory = LovePlusSaveCodec.Capture(compactLoaded.Progression, compactLoaded.ScenarioState,
                        compactDoc.revision, storyMode: compactLoaded.StoryMode).story_mode;
                    var origDays = origStory.lover_diary ?? Array.Empty<LovePlusLoverDiaryDaySnapshot>();
                    var newDays = newStory.lover_diary ?? Array.Empty<LovePlusLoverDiaryDaySnapshot>();
                    Require(origDays.Length == newDays.Length, "Diary day count mismatch after compact roundtrip.");
                    for (var i = 0; i < origDays.Length; i++)
                        CompareTypedArchive(origDays[i].typed_archive, newDays[i].typed_archive, "legacy-day-" + i);
                    CompareTypedArchive(
                        origStory.lover_current_diary?.typed_archive,
                        newStory.lover_current_diary?.typed_archive,
                        "legacy-current");
                    Require(JsonConvert.SerializeObject(origDoc.progression) == JsonConvert.SerializeObject(compactDoc.progression),
                        "Progression changed during compact roundtrip.");
                    Require(JsonConvert.SerializeObject(origDoc.scenario_state) == JsonConvert.SerializeObject(compactDoc.scenario_state),
                        "ScenarioState changed during compact roundtrip.");

                    extra = $" legacyBytes={origBytes} compactBytes={compactJson.Length} days={origDays.Length} oldMs={swOld.ElapsedMilliseconds} writeMs={swWrite.ElapsedMilliseconds} newMs={swNew.ElapsedMilliseconds}";
                }

                UnityEngine.Debug.Log("LOVEPLUS_COMPACT_ARCHIVE_ROUNDTRIP_OK checks=" + checks + extra);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        private static void CompareTypedArchive(LovePlusLoverDateArchive.Snapshot expected,
            LovePlusLoverDateArchive.Snapshot actual, string label)
        {
            if (expected == null && actual == null) return;
            Require(expected != null && actual != null, label + ": null mismatch.");
            Require(expected.events.Length == 192 && actual.events.Length == 192, label + ": events length.");
            for (var i = 0; i < 192; i++)
            {
                var a = expected.events[i]; var b = actual.events[i];
                if (a.used != b.used || a.token != b.token || a.background != b.background ||
                    a.descriptor != b.descriptor || a.word != b.word || a.ordinal != b.ordinal ||
                    a.next != b.next || a.weather != b.weather || a.lighting != b.lighting || a.wind != b.wind)
                    throw new InvalidOperationException($"{label}: event[{i}] mismatch.");
            }
            Require(expected.words.Length == 1024 && actual.words.Length == 1024, label + ": words length.");
            for (var i = 0; i < 1024; i++)
            {
                var a = expected.words[i]; var b = actual.words[i];
                if (a.sequence != b.sequence || a.value != b.value || a.next != b.next)
                    throw new InvalidOperationException($"{label}: word[{i}] mismatch.");
            }
            Require(expected.descriptors.Length == 32 && actual.descriptors.Length == 32, label + ": descriptors length.");
            for (var i = 0; i < 32; i++)
            {
                var a = expected.descriptors[i]; var b = actual.descriptors[i];
                if (a.references != b.references || !a.semantic.SequenceEqual(b.semantic))
                    throw new InvalidOperationException($"{label}: descriptor[{i}] mismatch.");
            }
            CompareCursor(expected.event_cursor, actual.event_cursor, label + ".event_cursor");
            CompareCursor(expected.word_cursor, actual.word_cursor, label + ".word_cursor");
            checks++;
        }

        private static void CompareCursor(LovePlusLoverDateArchive.Cursor a, LovePlusLoverDateArchive.Cursor b, string label)
        {
            if (a.previous != b.previous || a.current != b.current || a.search != b.search ||
                a.ordinal != b.ordinal || a.enabled != b.enabled)
                throw new InvalidOperationException(label + " mismatch.");
        }
    }
}
