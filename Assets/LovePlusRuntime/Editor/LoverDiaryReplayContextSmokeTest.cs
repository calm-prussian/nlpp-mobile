using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDiaryReplayContextSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunNativeBadgeIndexChecks()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/lover_diary_replay_context_native.json"));
            Create(fixture["rows"][0], out var entry, out _, out _, out _);
            var date = new DateTime(2026, 11, 19, 10, 0, 0);
            var day = LovePlusLoverDiaryDay.Create(date);
            day.RecordEvent(date, 10, 12345, entry.context, LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot(), completed: true, linkSlot: false);
            var snapshot = day.CaptureSnapshot();
            var first = snapshot.archive_summaries.entries[0];
            snapshot.archive_summaries.entries[0] = snapshot.archive_summaries.entries[7];
            snapshot.archive_summaries.entries[7] = first;
            snapshot.archive_summaries.head = 7; snapshot.archive_summary_indices[0] = 7;
            snapshot.native_flags = 1;
            var model = new LovePlusLoverDiaryPresentation(date, snapshot, date.AddDays(1));
            var badge = model.Slots.SelectMany(slot => slot.Events).Single();
            Need(badge.Index == 7, "Badge uses legacy projection index 0 instead of actual summary pool index 7.");
            return "LOVEPLUS_DIARY_BADGE_INDEX_OK: sparse native pool ID, independent legacy projection";
        }
        public static string RunNormalBankChecks()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/lover_diary_replay_context_native.json"));
            var root = Path.Combine(Path.GetTempPath(), "loveplus-diary-normal-bank-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (var girl in Enumerable.Range(0, 3))
                {
                    var now = new DateTime(2026, 11, 19, 13, 40, 0);
                    var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(root, girl.ToString())), localNowProvider: () => now);
                    session.StartNewGame(); session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
                    session.Progression.FriendMode.Complete(girl);
                    session.Progression.LoverMode.CompleteConfession(girl, session.Progression.Relationship((uint)girl), session.Progression.Calendar.OriginalDate);
                    session.StoryMode.CompleteFriendMode(); session.Save();
                    session.SelectSavedPlayMode(true, now);
                    session.SelectSavedPlayMode(false, now);
                    Need(session.Progression.LoverMode.NativeMode == 2 && session.Progression.LoverMode.IsActive &&
                        !session.Progression.IsRetrospectActive, "Fixture did not select the restored normal mode2 bank.");
                    var row = fixture["rows"].First(value => (int)value["target_girl"] == girl);
                    Create(row, out var entry, out _, out _, out _);
                    var before = Fingerprint(session.ScenarioState, session.Progression);
                    using (var context = LovePlusLoverDiaryReplayContext.Apply(entry, session.ScenarioState,
                        session.Progression, session.StoryMode.Profile))
                    {
                        var again = LovePlusLoverDiaryReplayContext.CopyProgressionForArchiveReplay(context.Progression);
                        Need(context.Progression.LoverMode.NativeMode == 2 && context.Progression.LoverMode.IsActive &&
                            again.LoverMode.NativeMode == 2 && again.LoverMode.IsActive && !again.IsRetrospectActive,
                            "Archive copies lost the actual selected normal mode2 bank.");
                        // Exercise the subsequent real query-binding boundary,
                        // which must accept the same already-applied owner.
                        var queries = typeof(LovePlusProgressionState).Assembly.GetType("LovePlus.Scenario.LovePlusLoverOrdinaryReadQueries");
                        queries.GetMethod("Configure", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                            .Invoke(null, new object[] { new NativeCommandRegistry(), context.State, context.Progression });
                    }
                    Need(before == Fingerprint(session.ScenarioState, session.Progression), "Mode3 replay changed its source owners.");
                    session.SelectSavedPlayMode(true, now);
                    var rejected = false;
                    try { LovePlusLoverDiaryReplayContext.CopyProgressionForArchiveReplay(session.Progression); }
                    catch (NotSupportedException) { rejected = true; }
                    Need(rejected, "Archive clone accepted the active Friend replay bank.");
                }
                return "LOVEPLUS_DIARY_NORMAL_BANK_OK: three girls, real FileSelect bank switches, two private copies, source unchanged";
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
        public static string RunChecks()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/lover_diary_replay_context_native.json"));
            Need((string)fixture["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong original code.");
            var count = 0;
            foreach (var row in fixture["rows"])
            {
                Create(row, out var entry, out var state, out var progression, out var profile);
                var before = Fingerprint(state, progression);
                using (var applied = LovePlusLoverDiaryReplayContext.Apply(entry, state, progression, profile))
                {
                    var expected = row["applied"];
                    Need(applied.SourceGirlId == (int)row["source_girl"] && applied.TargetGirlId == (int)expected["active_girl"] &&
                        applied.Progression.LoverMode.GirlId == (int)expected["active_girl"], "Replay changed the target top-level girl owner.");
                    var clock = applied.SceneClock; var rawClock = expected["clock"];
                    Need(clock.Year == (int)rawClock[0] && clock.Month == (int)rawClock[1] && clock.Day == (int)rawClock[2] &&
                        (int)clock.DayOfWeek == (int)rawClock[3] && clock.Hour == (int)rawClock[4] && clock.Minute == (int)rawClock[5] &&
                        clock.Second == (int)rawClock[6] && clock.Millisecond == (int)rawClock[7], "Original scene clock expansion differs.");
                    Need(applied.RoomStyle == (int)expected["room"] && applied.Progression.OpeningProfile.RoomStyle == (int)expected["room"],
                        "Native103 room-style copy became another state.");
                    for (var axis = 0; axis < 4; axis++)
                    {
                        Need(new LovePlusPlayerAbilityState(applied.State).Get(axis) == (int)expected["abilities"][axis][0], "Historical ability was not copied.");
                        for (var flag = 0; flag < 2; flag++)
                            Need(applied.State.TryReadNativeValue(LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(axis, flag), out var value) &&
                                value == (uint)expected["abilities"][axis][4 + flag], "Growth flag byte was lost or normalized.");
                    }
                    var names = LovePlusLoverPlayerNameSession.CaptureArchive(applied.State);
                    var nameWords = names.codes.Select(value => (long)value).Concat(new long[] { names.kind.Value,
                        names.custom_24.Value, names.custom_28.Value, names.custom_2c.Value, names.custom_2d.Value })
                        .Concat(names.daily.Select(value => (long)value)).ToArray();
                    Need(nameWords.SequenceEqual(expected["names"].Select(value => (long)value)), "Original calling-name copy or destination bounds differ.");
                    var type = applied.Progression.FriendMode.MailCallbacks; var et = expected["player_type"];
                    Need(type.Value10 == (int)et[0] && type.Previous10 == (int)et[1] && type.Value1C == (int)et[4] &&
                        type.Previous1C == (int)et[5] && type.PersonalityKind == (int)et[8] && type.PersonalityChange == (byte)et[9],
                        "Player type assignment lost the current destination's previous values.");
                    var lover = applied.Progression.LoverMode.CaptureSnapshot(); var es = expected["shared"];
                    var actualShared = lover.shared.native_personality;
                    var sharedWords = new long[] { actualShared.first, actualShared.previous_first, actualShared.first_lower, actualShared.first_upper,
                        actualShared.second, actualShared.previous_second, actualShared.second_lower, actualShared.second_upper,
                        actualShared.kind, actualShared.change, actualShared.girl, actualShared.pending, lover.shared.byte_40.Value };
                    Need(sharedWords.SequenceEqual(es.Select(value => (long)value)), "Original girl reset/copy order differs.");
                    Need(lover.feeling == (int)expected["feeling"][0] && lover.feeling_previous == (int)expected["feeling"][1] &&
                        lover.shared.byte_50 == (byte)expected["record50"], "Recorded feeling/name normalization differs.");
                    Need(ReferenceEquals(applied.ReplayProfile, profile) && applied.ReplayProfile.GivenName == "今名" &&
                        applied.Progression.Calendar.Day == progression.Calendar.Day &&
                        applied.State.CaptureRandomState().SequenceEqual(state.CaptureRandomState()) &&
                        applied.State.ReadNativeValue(0xdeadbeef) == 0x12345678 && applied.State.ReadBitFlag(0x04000022) == 1,
                        "Replay substituted archived data for the current Profile/environment.");
                    var decoder = applied.CreateDateContext();
                    Need(ReferenceEquals(decoder.ReplayProfile, profile) && decoder.OriginalAbilityValues.Select(value => (int)value)
                        .SequenceEqual(Enumerable.Range(0, 4).Select(axis => new LovePlusPlayerAbilityState(applied.State).Get(axis))),
                        "Date context did not use applied historical abilities and the actual current Profile.");
                    applied.State.WriteNativeValue(0xdeadbeef, 99);
                    applied.Progression.LoverMode.AddFriendshipDelta(2);
                }
                Need(before == Fingerprint(state, progression), "Applying, running or exiting replay modified original roots.");
                var disposed = LovePlusLoverDiaryReplayContext.Apply(entry, state, progression, profile);
                disposed.Dispose();
                try { disposed.CreateDateContext(); throw new Exception("Disposed replay accepted a stale callback."); }
                catch (ObjectDisposedException) { }
                count++;
            }
            var missing = MissingChecks(fixture["rows"][0]);
            var captures = CaptureMissingNames(fixture["rows"][0]);
            var sleep = CrossGirlSleepChecks(fixture["rows"]);
            foreach (var row in fixture["room_rows"])
                Need((uint)row["room"] == ((int)row["argc"] != 0 && (byte)row["replay"] == 0 ? (uint)row["value"] : 7u),
                    "The actual native103 room writer no longer matches its replay/arity gate.");
            return "LOVEPLUS_DIARY_REPLAY_CONTEXT_OK native=" + count + " roomVM=40 missing=" + missing + " nameCapture=" + captures + " sleep=" + sleep;
        }

        private static int CrossGirlSleepChecks(JToken rows)
        {
            var count = 0;
            foreach (var row in rows.Where(value => (int)value["variant"] == 0))
            {
                Create(row, out var entry, out var state, out var progression, out var profile);
                var currentSleep = progression.LoverMode.BeginSleep(new DateTime(2012, 4, 2, 23, 0, 0));
                var request = currentSleep.Advance(_ => null);
                currentSleep.CompletePending(request.RequestId);
                var original = JsonConvert.SerializeObject(currentSleep.CreateSnapshot());
                var before = Fingerprint(state, progression);
                using (var context = LovePlusLoverDiaryReplayContext.Apply(entry, state, progression, profile))
                {
                    var copied = context.Progression.LoverMode.CurrentSleep;
                    Need(copied != null && copied.IsComplete && !ReferenceEquals(copied, currentSleep) &&
                        JsonConvert.SerializeObject(copied.CreateSnapshot()) == original, "Replay altered/dropped current Sleep metadata.");
                    var again = LovePlusLoverDiaryReplayContext.CopyProgressionForArchiveReplay(context.Progression);
                    Need(!ReferenceEquals(again.LoverMode.CurrentSleep, copied) &&
                        JsonConvert.SerializeObject(again.LoverMode.CurrentSleep.CreateSnapshot()) == original,
                        "Second replay clone lost the original Sleep owner.");
                    if ((int)row["source_girl"] != (int)row["target_girl"])
                    {
                        var invalidSave = LovePlusSaveCodec.Capture(again, context.State, 0, DateTimeOffset.UnixEpoch);
                        var rejectedSave = false; var rejectedRestore = false; var rejectedJson = false;
                        try { LovePlusSaveCodec.Serialize(invalidSave); } catch (FormatException) { rejectedSave = true; }
                        try { LovePlusSaveCodec.Restore(invalidSave); } catch (FormatException) { rejectedRestore = true; }
                        try { LovePlusSaveCodec.Deserialize(JsonConvert.SerializeObject(invalidSave)); } catch (FormatException) { rejectedJson = true; }
                        Need(rejectedSave && rejectedRestore && rejectedJson, "Transient clone relaxed normal save/restore Sleep checks.");
                    }
                    else Need(Fingerprint(context.State, again).Length > 0, "Matching-girl ordinary save was rejected.");
                }
                Need(before == Fingerprint(state, progression) && JsonConvert.SerializeObject(currentSleep.CreateSnapshot()) == original,
                    "Cross-girl replay exit changed the real current Sleep or roots.");
                count++;
            }
            return count;
        }

        private static int CaptureMissingNames(JToken row)
        {
            var keys = Enumerable.Range(0, 5).Select(i => 0x4c510181u + (uint)i).Concat(new[] { 0x4c510186u })
                .Concat(Enumerable.Range(0, 5).Select(i => 0x4c510191u + (uint)i))
                .Concat(Enumerable.Range(1, 4).Select(i => 0x4c510196u + (uint)i)).ToArray();
            foreach (var key in keys)
            {
                Create(row, out var entry, out var full, out var progression, out var profile);
                var image = full.CaptureSnapshot(); image.native_values = image.native_values.Where(item => item.id != key).ToArray();
                var partial = ScenarioGameState.FromSnapshot(image);
                var before = JsonConvert.SerializeObject(partial.CaptureSnapshot());
                var actual = LovePlusLoverPlayerNameSession.CaptureArchive(partial);
                Need(actual != null, "An independent name owner was discarded with a missing sibling.");
                if (key >= 0x4c510181 && key <= 0x4c510185)
                {
                    Need(actual.codes == null && actual.partial_codes?.Length == 5 &&
                        !actual.partial_codes[key - 0x4c510181].HasValue, "A missing recorded code became known zero.");
                    for (var i = 0; i < 5; i++) if (0x4c510181u + (uint)i != key)
                        Need(actual.partial_codes[i] == full.ReadNativeValue(0x4c510181u + (uint)i), "Known sibling name code was lost.");
                }
                if (key == 0x4c510186) Need(!actual.kind.HasValue, "Missing name kind became0.");
                if (key >= 0x4c510191 && key <= 0x4c510195)
                    Need(actual.daily == null && actual.partial_daily?.Length == 5 &&
                        !actual.partial_daily[key - 0x4c510191].HasValue, "Missing name timer byte became0.");
                if (key == 0x4c510197) Need(!actual.custom_24.HasValue, "Missing custom24 became0.");
                if (key == 0x4c510198) Need(!actual.custom_28.HasValue, "Missing custom28 became0.");
                if (key == 0x4c510199) Need(!actual.custom_2c.HasValue, "Missing custom2c became0.");
                if (key == 0x4c51019a) Need(!actual.custom_2d.HasValue, "Missing custom2d became0.");
                var capture = LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, partial);
                var copy = LovePlusLoverPlayerNameSession.CopyArchive(actual, null);
                Need(JsonConvert.SerializeObject(capture.calling_names) == JsonConvert.SerializeObject(copy), "Diary capture changed partial name knowledge.");
                var date = new DateTime(2012, 8, 15);
                var diary = LovePlusLoverDiaryDay.Create(date);
                diary.RecordEvent(date.AddHours(12), 10, 0x10005b000a000000, capture,
                    LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot());
                var document = LovePlusSaveCodec.Capture(progression, partial, 0, DateTimeOffset.UnixEpoch);
                document.story_mode.lover_diary = new[] { diary.CaptureSnapshot() };
                var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(document)));
                var savedNames = loaded.StoryMode.LoverDiary.FindArchivedDay(date).events[0].context.calling_names;
                Need(JsonConvert.SerializeObject(copy) == JsonConvert.SerializeObject(savedNames), "Formal Diary save lost partial name siblings.");
                entry.context.calling_names = copy;
                using (var applied = LovePlusLoverDiaryReplayContext.Apply(entry, full, progression, profile))
                    Need(!applied.State.TryReadNativeValue(key, out _), "Replay filled an unknown name field from the current owner.");
                Need(before == JsonConvert.SerializeObject(partial.CaptureSnapshot()), "Partial name capture changed source data.");
            }
            var zero = new ScenarioGameState();
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(zero);
            var completeZero = LovePlusLoverPlayerNameSession.CaptureArchive(zero);
            Need(completeZero.codes.All(value => value == 0) && completeZero.kind == 0 &&
                completeZero.custom_24 == 0 && completeZero.custom_28 == uint.MaxValue && completeZero.daily[0] == 0,
                "Actual constructed zero records became unknown.");
            var markers = new ScenarioGameState();
            foreach (var marker in new uint[] { 0x4c510180, 0x4c510190, 0x4c510196 }) markers.WriteNativeValue(marker, 1);
            var unknown = LovePlusLoverPlayerNameSession.CaptureArchive(markers);
            Need(unknown.codes == null && unknown.kind == null && unknown.daily == null &&
                unknown.custom_24 == null && unknown.custom_28 == null && unknown.custom_2c == null && unknown.custom_2d == null,
                "Known markers fabricated missing name fields.");
            return keys.Length;
        }

        private static int MissingChecks(JToken row)
        {
            var count = 0;
            foreach (var kind in new[] { "room", "flags", "names", "name_daily", "name_custom", "feeling", "record50", "record40" })
            {
                Create(row, out var entry, out var state, out var progression, out var profile);
                switch (kind)
                {
                    case "room": entry.record_30 = null; break;
                    case "flags": entry.context.ability_flags = null; break;
                    case "names": entry.context.calling_names = null; break;
                    case "name_daily": entry.context.calling_names.daily = null; break;
                    case "name_custom": entry.context.calling_names.custom_28 = null; break;
                    case "feeling": entry.context.feeling = null; break;
                    case "record50": entry.context.record_50 = null; break;
                    case "record40": entry.context.shared.byte_40 = null; break;
                }
                var before = Fingerprint(state, progression);
                using (var applied = LovePlusLoverDiaryReplayContext.Apply(entry, state, progression, profile))
                {
                    Need(applied.MissingFields.Count != 0, "Missing historical field was not reported.");
                    if (kind == "room") Need(!applied.RoomStyle.HasValue && applied.Progression.OpeningProfile.RoomStyle == -1 &&
                        !applied.State.TryReadNativeValue(LovePlusNativeStateKeys.NativeCommandValue(103), out _), "Current room filled absent historical room.");
                    if (kind == "flags")
                        for (var axis = 0; axis < 4; axis++) for (var flag = 0; flag < 2; flag++)
                            Need(!applied.State.TryReadNativeValue(LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(axis, flag), out _),
                                "Current growth flag filled an absent historical byte.");
                    if (kind == "names") Need(LovePlusLoverPlayerNameSession.CaptureArchive(applied.State) == null, "Current names filled missing recorded names.");
                    if (kind == "name_daily") Need(!LovePlusLoverPlayerNameSession.TryReadDailyNameOwner(applied.State, out _), "Current name timer filled unknown history.");
                    if (kind == "name_custom") Need(!applied.State.TryReadNativeValue(0x4c510198, out _), "Current custom name filled unknown history.");
                    if (kind == "feeling") Need(!applied.Progression.LoverMode.Feeling.HasValue, "Current feeling filled unknown history.");
                    if (kind == "record50") Need(!applied.Progression.LoverMode.RecordByte50.HasValue, "Current calling name filled unknown history.");
                    if (kind == "record40") Need(!applied.Progression.LoverMode.SharedByte40.HasValue, "Current relationship flag filled unknown history.");
                }
                Need(before == Fingerprint(state, progression), "Missing-record apply changed original state."); count++;
            }
            foreach (var kind in new[] { "abilities", "type", "shared", "native_shared", "clock", "context" })
            {
                Create(row, out var entry, out var state, out var progression, out var profile);
                switch (kind)
                {
                    case "abilities": entry.context.abilities = null; break;
                    case "type": entry.context.player_type = null; break;
                    case "shared": entry.context.shared = null; break;
                    case "native_shared": entry.context.shared.native_personality = null; break;
                    case "clock": entry.clock = null; break;
                    case "context": entry.context = null; break;
                }
                var rejected = false; var before = Fingerprint(state, progression);
                try { LovePlusLoverDiaryReplayContext.Apply(entry, state, progression, profile); }
                catch (NotSupportedException) { rejected = true; }
                Need(rejected && before == Fingerprint(state, progression), "Missing core copy used current data or changed source roots."); count++;
            }
            return count;
        }

        private static void Create(JToken row, out LovePlusLoverArchiveSummaryState.Entry entry,
            out ScenarioGameState state, out LovePlusProgressionState progression, out LovePlusPlayerProfile profile)
        {
            state = new ScenarioGameState(); progression = new LovePlusProgressionState();
            var girl = (int)row["target_girl"];
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var document = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch);
            var current = row["current"]; var captured = row["captured"];
            document.progression.opening_profile.room_style = (int)current["room"];
            document.progression.lover_mode.shared = Shared(current["shared"], (byte)current["record50"]);
            document.progression.lover_mode.feeling = (int)current["feeling"][0];
            document.progression.lover_mode.feeling_previous = (int)current["feeling"][1];
            var type = current["player_type"]; var friend = document.progression.friend_mode;
            friend.mail_callback_value_10 = (int)type[0]; friend.mail_callback_previous_10 = (int)type[1];
            friend.mail_callback_value_1c = (int)type[4]; friend.mail_callback_previous_1c = (int)type[5];
            friend.player_personality_kind = (int)type[8]; friend.player_personality_change = (byte)type[9];
            progression = LovePlusSaveCodec.Restore(document).Progression;
            for (var axis = 0; axis < 4; axis++)
            {
                new LovePlusPlayerAbilityState(state).Set(axis, (int)current["abilities"][axis][0]);
                for (var flag = 0; flag < 2; flag++)
                    state.WriteNativeValue(LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(axis, flag), (uint)current["abilities"][axis][4 + flag]);
            }
            var names = Names(current["names"]);
            state.WriteNativeValue(0x4c510180, 1);
            for (var i = 0; i < 5; i++) state.WriteNativeValue(0x4c510181 + (uint)i, names.codes[i]);
            state.WriteNativeValue(0x4c510186, names.kind.Value);
            state.WriteNativeValue(0x4c510190, 1);
            for (var i = 0; i < 5; i++) state.WriteNativeValue(0x4c510191 + (uint)i, names.daily[i]);
            state.WriteNativeValue(0x4c510196, 1); state.WriteNativeValue(0x4c510197, names.custom_24.Value);
            state.WriteNativeValue(0x4c510198, names.custom_28.Value); state.WriteNativeValue(0x4c510199, names.custom_2c.Value);
            state.WriteNativeValue(0x4c51019a, names.custom_2d.Value);
            state.WriteNativeValue(0xdeadbeef, 0x12345678); state.WriteBitFlag(0x04000022, 1); state.ReseedRandom(12345);
            profile = new LovePlusPlayerProfile("今姓", "今名", "いま", "なまえ", 2, 2);
            var sourceType = captured["player_type"];
            entry = new LovePlusLoverArchiveSummaryState.Entry
            {
                clock = (ulong)captured["clock"], record_30 = (uint)captured["room"],
                context = new LovePlusLoverDiaryContextSnapshot
                {
                    girl = (int)row["source_girl"], abilities = captured["abilities"].Select(value => (int)value).ToArray(),
                    ability_flags = captured["ability_flags"].SelectMany(value => value.Select(item => (byte)item)).ToArray(),
                    profile = new LovePlusPlayerProfileSnapshot { given_name = "旧名" },
                    calling_names = Names(captured["names"]),
                    player_type = new LovePlusLoverDiaryPlayerType { first = (int)sourceType[0], second = (int)sourceType[4],
                        previous_first = (int)sourceType[1], previous_second = (int)sourceType[5], kind = (int)sourceType[8], change = (byte)sourceType[9] },
                    shared = Shared(captured["shared"], (byte)captured["record50"]), feeling = (int)captured["feeling"], record_50 = (byte)captured["record50"]
                }
            };
        }

        private static LovePlusPlayerCallingNameArchive Names(JToken values) => new LovePlusPlayerCallingNameArchive
        { codes = values.Take(5).Select(value => (uint)value).ToArray(), kind = (uint)values[5], custom_24 = (byte)values[6],
            custom_28 = (uint)values[7], custom_2c = (byte)values[8], custom_2d = (byte)values[9], daily = values.Skip(10).Take(5).Select(value => (byte)value).ToArray() };
        private static LovePlusLoverTransitionSource Shared(JToken values, byte name)
        {
            var native = new LovePlusNativePersonalityState { first = (short)values[0], previous_first = (short)values[1],
                first_lower = (short)values[2], first_upper = (short)values[3], second = (short)values[4], previous_second = (short)values[5],
                second_lower = (short)values[6], second_upper = (short)values[7], kind = (int)values[8], change = (byte)values[9],
                girl = (int)values[10], pending = (int)values[11] };
            return new LovePlusLoverTransitionSource { native_personality = native, character_type = native.kind,
                axis_1c = native.first, axis_28 = native.second, change_byte = native.change, pending_type = native.pending,
                byte_40 = (byte)values[12], byte_50 = name };
        }
        private static string Fingerprint(ScenarioGameState state, LovePlusProgressionState progression) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch));
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
