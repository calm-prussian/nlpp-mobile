using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class RelationshipStateWriteCommandSmokeTest
    {
        private static int checks, cases;
        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var originalBytes = File.ReadAllBytes("tools/data/relationship_state_writes_native.json");
            using (var sha = SHA256.Create())
                Need(BitConverter.ToString(sha.ComputeHash(originalBytes)).Replace("-", "").ToLowerInvariant() ==
                    "b05ee31b722175db86be1404dd4ffa5bade381ede14b3855dbd60d4f5d9cbf30", "Original state-writer fixture identity changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(originalBytes));
            Need((string)proof["schema"] == "loveplus-relationship-state-writes-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong original state-writer fixture.");
            foreach (var row in proof["personality93"]) Check93(row);
            foreach (var row in proof["telephone620"]) Check620(row);
            foreach (var row in proof["record_gates620"]) Check620(row);
            foreach (var row in proof["player996"]) Check996(row);
            foreach (var row in proof["history1046"]) Check1046(row);
            CheckLegacyAndLifetime();
            Need(cases == 821, "State-writer original matrix scope changed.");
            Debug.Log("LOVEPLUS_RELATIONSHIP_STATE_WRITES_OK checks=" + checks + " original_cases=" + cases +
                " 93-current-kind/previous/pending/mode3-Friend/620-signed-byte-transaction-flags/996-nullable-clear-save/1046-30rows-first/latest/arity/replay/absence/legacy/source-isolation/foreign-retired; controlled-original-owner-fields=1 UI=0 natural-qualification=0 device=0");
        }
        private static void Check93(JToken row)
        {
            var state = new ScenarioGameState(); var progression = new LovePlusProgressionState();
            for (uint girl = 0; girl < 3; girl++)
            {
                progression.Relationship(girl).SetCharacterType(girl == 2 ? 2 : 3);
                PrepareAxes(progression.Relationship(girl).NativePersonality);
            }
            var current = (int)row["current"]; var mode = (int)row["mode"];
            if (mode != 1)
            {
                progression.LoverMode.CompleteConfession(current, progression.Relationship((uint)current), progression.Calendar.OriginalDate);
                var saved = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch);
                saved.progression.lover_mode.native_mode = mode;
                PrepareAxes(saved.progression.lover_mode.shared.native_personality);
                saved.progression.lover_mode.shared.native_personality.kind = 3;
                saved.progression.lover_mode.shared.character_type = 3;
                saved.progression.lover_mode.shared.axis_1c = 7; saved.progression.lover_mode.shared.axis_28 = 9;
                saved.progression.lover_mode.shared.pending_type = 0; saved.progression.lover_mode.shared.change_byte = 7;
                progression = LovePlusSaveCodec.Restore(saved).Progression;
            }
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var input = LovePlusRelationshipStateWriteCommands.ForProcess(vm, progression, (byte)row["replay"], () => { });
            LovePlusRelationshipStateWriteCommands.Configure(commands, vm, input);
            var count = (int)row["arity"]; var requested = (uint)row["requested"];
            var args = count == 0 ? Array.Empty<uint>() : count == 1 ? new[] { requested } : new[] { 99u, requested };
            var beforeState = Fingerprint(state);
            Need(Execute(vm, Call(93, args)) == (uint)row["result"], "Original93 arity differs.");
            for (uint girl = 0; girl < 3; girl++) CompareAxes(progression.Relationship(girl).NativePersonality, row["after"][(int)girl]);
            if (mode != 1) CompareAxes(LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch).progression.lover_mode.shared.native_personality,
                row["after"][3]);
            else Need(!progression.LoverMode.IsActive, "Mode1 personality reset constructed a Lover.");
            Need(beforeState == Fingerprint(state), "93 wrote Generic keys/RNG rather than actual personality."); cases++;
        }
        private static void PrepareAxes(LovePlusNativePersonalityState owner)
        { owner.first = 7; owner.previous_first = 11; owner.second = 9; owner.previous_second = 13; owner.pending = 0; owner.change = 7; }
        private static void CompareAxes(LovePlusNativePersonalityState owner, JToken row)
        {
            Need(new[] { owner.first, owner.previous_first, owner.second, owner.previous_second }.SequenceEqual(row["axes"].Values<short>()), "Original93 axes/previous differ.");
            Need(owner.kind == (int)row["kind"] && owner.pending == (int)row["pending"] && owner.girl == (int)row["girl"] && owner.change == (byte)row["change"],
                "93 changed kind/pending/girl/change.");
        }
        private static void Check620(JToken row)
        {
            var source = new ScenarioGameState(); var record = new LovePlusLoverDateParentReturn(source);
            record.ObserveFlags((uint)row["before"][0], (uint)row["before"][1]);
            var state = ScenarioGameState.FromSnapshot(source.CaptureSnapshot()); var beforeSource = Fingerprint(source);
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            LovePlusRelationshipStateWriteCommands.Configure(commands, vm, new LovePlusRelationshipStateWriteCommands.Inputs
            {
                ProcessPresent = (bool)row["present"], Replay = (byte)row["replay"], TelephonePresent = (bool)row["telephone_present"],
                TelephoneRecordPresent = row["record_present"] == null || (bool)row["record_present"], TelephoneRecordState = state
            });
            Need(Execute(vm, Call(620, row["args"].Values<uint>().ToArray())) == (uint)row["result"], "Original620 arity differs.");
            var after = new LovePlusLoverDateParentReturn(state);
            for (var bit = 0; bit < 64; bit++)
                Need(after.TryReadFlag(bit, out var set) && set == (((uint)row["after"][bit / 32] & 1u << bit % 32) != 0), "Original620 signed flag/nonzero value differs.");
            Need(Fingerprint(source) == beforeSource, "620 wrote the live source rather than this transaction clone."); cases++;
        }
        private static void Check996(JToken row)
        {
            var state = new ScenarioGameState(); var saved = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 0, DateTimeOffset.UnixEpoch);
            saved.progression.friend_mode.player_personality_change = 7;
            var progression = LovePlusSaveCodec.Restore(saved).Progression;
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            LovePlusRelationshipStateWriteCommands.Configure(commands, vm, new LovePlusRelationshipStateWriteCommands.Inputs
            { ProcessPresent = (bool)row["present"], Replay = (byte)row["replay"], Progression = progression });
            var before = Fingerprint(state);
            Need(Execute(vm, Call(996, row["args"].Values<uint>().ToArray())) == (uint)row["result"] &&
                progression.FriendMode.MailCallbacks.PersonalityChange == (byte)row["after"], "996 did not clear only the actual Player change byte.");
            var roundtrip = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch));
            Need(roundtrip.Progression.FriendMode.MailCallbacks.PersonalityChange == (byte)row["after"] && before == Fingerprint(state), "996 lost its saved field or changed generic state/RNG."); cases++;
        }
        private static void Check1046(JToken row)
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state); stats.InitializeNewSave();
            for (var i = 29; i >= 0; i--)
                stats.RecordDateLocation((short)(100 + i), new LovePlusLoverDateStageRules.Clock
                { year = (uint)(2000 + i), month = 1, day = 1, weekday = 6, hour = 12 });
            state.WriteNativeValue(Key("FirstDateLocationKey"), unchecked((ushort)(short)row["first_before"]));
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateYearKey, 0); state.WriteNativeValue(LovePlusLoverStatisticsState.DateMonthKey, 0);
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateDayKey, 0); state.WriteNativeValue(Key("DateClockWeekdayHourKey"), 0);
            state.WriteNativeValue(Key("DateClockMinuteSecondMillisKey"), 0);
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            LovePlusRelationshipStateWriteCommands.Configure(commands, vm, new LovePlusRelationshipStateWriteCommands.Inputs
            {
                ProcessPresent = (bool)row["present"], Replay = (byte)row["replay"], StatisticsPresent = (bool)row["statistics_present"],
                StatisticsState = state, Clock = () => DecodeClock(row["input_clock"])
            });
            Need(Execute(vm, Call(1046, row["args"].Values<uint>().ToArray())) == (uint)row["result"], "Original1046 zero/last/signed16 arity differs.");
            Need(stats.TryReadFirstDateLocation(out var first) && first == (short)row["first_after"], "1046 changed a non-sentinel first map.");
            for (var i = 0; i < 30; i++)
                Need(stats.TryReadDateLocation(i, out var map, out var clock) && map == (short)row["maps"][i] &&
                    ClockWords(clock).SequenceEqual(row["clocks"][i].Values<uint>()), "1046 shifted the original30 rows in another order.");
            Need(stats.TryReadLatestDateClock(out var latest) && ClockWords(latest).SequenceEqual(row["latest_clock"].Values<uint>()), "1046 did not publish the Process clock."); cases++;
        }
        private static void CheckLegacyAndLifetime()
        {
            foreach (var native in new[] { 93, 620, 996, 1046 })
            {
                var absentCommands = LovePlusNativeCommands.CreateDefault(null);
                var unbound = new ScenarioRuntime(new ScenarioGameState(), absentCommands)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(0), RejectGenericPortableCommands = true };
                var args = native == 93 ? new uint[] { 0 } : native == 620 ? new uint[] { 1, 31 } : Array.Empty<uint>();
                Need(unbound.Start(WriterProgram(Call(native, args))) == ScenarioRuntimeStatus.Faulted && unbound.Error is NotSupportedException,
                    "A typed but unbound ScriptProcess was guessed absent for" + native);
            }
            var state = new ScenarioGameState(); var saved = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 0, DateTimeOffset.UnixEpoch);
            saved.progression.friend_mode.player_personality_change = null;
            var progression = LovePlusSaveCodec.Restore(saved).Progression;
            Need(!progression.FriendMode.MailCallbacks.PersonalityChange.HasValue, "Loading invented an old Player change observation.");
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var current = true;
            LovePlusRelationshipStateWriteCommands.Configure(commands, vm, new LovePlusRelationshipStateWriteCommands.Inputs
            { Progression = progression, StatisticsState = state, Clock = () => new LovePlusLoverDateStageRules.Clock { year = 2026, month = 11, day = 14 },
                TelephonePresent = true, TelephoneRecordPresent = false, Validate = () => { if (!current) throw new InvalidOperationException("Retired fixture owner"); } });
            Need(Execute(vm, Call(996)) == 0 && progression.FriendMode.MailCallbacks.PersonalityChange == 0, "An actual996 failed to establish known zero in an old save.");
            Need(Execute(vm, Call(620, 1, 31)) == 2 && !state.TryReadNativeValue(0x4c500000, out _), "Skip's present C3 but absent record was initialized by620.");
            Need(Execute(vm, Call(1046, 304)) == 1 && !new LovePlusLoverStatisticsState(state).TryReadFirstDateLocation(out _) &&
                new LovePlusLoverStatisticsState(state).TryReadDateLocation(0, out var map, out _) && map == 304,
                "1046 fabricated an old unknown first map instead of writing only its actual new visit.");
            Execute(vm, Call(1046, 304));
            Need(new LovePlusLoverStatisticsState(state).TryReadDateLocation(1, out map, out _) && map == 304,
                "1046 incorrectly deduplicated original equal map/clock insertions.");
            var foreign = new ScenarioRuntime(state, commands);
            Need(foreign.Start(WriterProgram(Call(996))) == ScenarioRuntimeStatus.Faulted && foreign.Error is InvalidOperationException, "A configured state writer borrowed another VM.");
            current = false;
            Need(vm.Start(WriterProgram(Call(996))) == ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException, "A retired state writer remained active.");
        }
        private static ScenarioObjectIr WriterProgram(ScenarioOperation operation) => new ScenarioObjectIr
        {
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { operation },
                state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                    condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } }
        };
        private static uint Key(string name) => (uint)typeof(LovePlusLoverStatisticsState).GetField(name, BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        private static LovePlusLoverDateStageRules.Clock DecodeClock(JToken words)
        {
            var middle = (uint)words[1]; var last = (uint)words[2];
            return new LovePlusLoverDateStageRules.Clock { year = (uint)words[0], month = (byte)middle, day = (byte)(middle >> 8),
                weekday = (byte)(middle >> 16), hour = (byte)(middle >> 24), minute = (byte)last, second = (byte)(last >> 8), millisecond = (ushort)(last >> 16) };
        }
        private static uint[] ClockWords(LovePlusLoverDateStageRules.Clock clock) => new[] { clock.year,
            (uint)clock.month | (uint)clock.day << 8 | (uint)clock.weekday << 16 | (uint)clock.hour << 24,
            (uint)clock.minute | (uint)clock.second << 8 | (uint)clock.millisecond << 16 };
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
