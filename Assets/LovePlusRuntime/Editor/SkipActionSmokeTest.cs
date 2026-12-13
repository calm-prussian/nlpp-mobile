#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SkipActionSmokeTest
    {
        [MenuItem("LovePlus/Tests/Skip original action virtuals")]
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_SKIP_ACTION_SMOKE_PASS sources32 grades1408 settlement1120 telephone420 growth320");
        }
        public static void RunAll(string root)
        {
            VerifyTelephone(root);
            VerifyGrowth(root);
            VerifyDailyFeeling(root);
            VerifyNameDaily(root);
            VerifyNameRequests(root);
            VerifyPersonality(root);
            VerifyPersonalityMail(root);
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skip_action_native.json")));
            foreach (var row in proof["sources"])
                Need(LovePlusSkipActionResolver.SourceEffects(new LovePlusScheduleAction((byte)row["category"]))
                    .SequenceEqual(row["expected"].Values<int>()), "Skip ability source differs.");
            foreach (var row in proof["grades"])
            {
                var raw = (uint)row["raw"];
                var snapshot = new ScenarioGameState().CaptureSnapshot();
                snapshot.random_state_words = new[] { 0u, 1u, 0u, raw ^ (raw >> 19) };
                var state = ScenarioGameState.FromSnapshot(snapshot);
                var before = state.CaptureRandomState();
                var actual = LovePlusSkipActionResolver.ResolveGrade(state, (byte)row["category"], (int)row["existing"]);
                Need(actual == (int)row["expected"][0], "Skip grade virtual differs: " + row);
                Need(state.CaptureRandomState().SequenceEqual((int)row["expected"][1] == 1
                    ? new[] { 1u, 0u, before[3], raw } : before), "Skip RNG draw count differs.");
            }
            foreach (var row in proof["actions"])
            {
                var state = new ScenarioGameState(); var abilities = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, (int)row["current"]);
                var result = LovePlusSkipActionResolver.ApplyAbilities(new LovePlusScheduleAction((byte)row["category"]),
                    (int)row["grade"], state);
                Need(result.ResultingAbilities.SequenceEqual(row["expected"].Values<int>()), "Skip settlement differs: " + row);
            }
        }
        private static void VerifyPersonalityMail(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_personality_mail_native.json")));
            var catalog = LovePlusFriendMailNativeCatalog.Parse(
                File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes")),
                File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes")));
            foreach (var row in proof["rows"])
            {
                var progression = new LovePlusProgressionState(); var girl = (uint)row["girl"];
                progression.Relationship(girl).SetCharacterType((int)row["new"]);
                progression.FriendMode.Complete((int)girl);
                progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
                var snapshot = new ScenarioGameState().CaptureSnapshot();
                snapshot.random_state_words = new[] { 123456789u, 362436069u, 521288629u, (uint)row["seed"] };
                var state = ScenarioGameState.FromSnapshot(snapshot);
                LovePlusLoverDateMailRequests.InitializeNewSave(state);
                LovePlusLoverResultMailDelivery.InitializeNewSave(state);
                var result = new LovePlusLoverResultMailDelivery(state, progression, catalog).DeliverPersonalityChange(
                    (int)row["old"], (int)row["new"], new DateTime(2012, 4, 9, 18, 0, 0), false, false);
                Need(result.SelectedId == (int)row["selected"] && (result.Received != null) == ((int)row["received"] != 0) &&
                    progression.LoverMode.Feeling == (int)row["after_feeling"] && state.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()),
                    "Original personality mail differs: " + row);
            }
        }
        private static void VerifyPersonality(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_personality_daily_native.json")));
            foreach (var row in proof["player_rows"])
            {
                var document = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), new ScenarioGameState(), 1);
                var snapshot = document.progression;
                snapshot.friend_mode.mail_callback_value_10 = (int)row["first"];
                snapshot.friend_mode.mail_callback_value_1c = (int)row["second"];
                snapshot.friend_mode.player_personality_kind = (int)row["kind"];
                snapshot.friend_mode.player_personality_change = 7;
                //The original byte may carry a prior nonzero value. It is
                //overwritten only when an actual quadrant change occurs.
                var state = LovePlusSaveCodec.Restore(document).Progression.FriendMode.MailCallbacks;
                Need(state.TryAdvancePersonality() && state.PersonalityKind == (int)row["after"] &&
                    state.PersonalityChange == (byte)row["change"], "Original player personality daily differs: " + row);
            }
            foreach (var row in proof["rows"])
            {
                var owner = LovePlusNativePersonalityState.CreateFriend((uint)row["girl"]);
                owner.kind = owner.pending = 3; owner.first = (short)row["axis"]; owner.second = (short)(255 - (int)row["axis"]);
                owner.AdvanceAxes((int)row["days"], (int)row["mode"] != 0, LovePlusGirlFeelingRules.Level(3, (int)row["feeling"]),
                    (int)row["grade"], (int)row["player_axis"], (int)row["player_axis"]);
                if ((int)row["confirm"] != 0) owner.ConfirmPending();
                var changed = owner.UpdatePending(); var after = row["after"];
                Need(new[] { owner.first, owner.previous_first, owner.first_lower, owner.first_upper }.SequenceEqual(after["first"].Values<short>()) &&
                    new[] { owner.second, owner.previous_second, owner.second_lower, owner.second_upper }.SequenceEqual(after["second"].Values<short>()) &&
                    owner.kind == (int)after["kind"] && owner.pending == (int)after["pending"] && owner.change == (byte)after["change"] &&
                    changed == ((int)row["fashion_flag"] != 0), "Daily native personality differs: " + row);
            }
        }
        private static void VerifyNameRequests(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_player_name_requests_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
                state.WriteNativeValue(0x4c510186u, (uint)row["kind"]);
                var before = new uint[] { 5, 3, 0, 20, (uint)row["active"] };
                for (var i = 0; i < 5; i++) state.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + (uint)i, before[i]);
                for (var i = 0; i < 2; i++) state.WriteBitFlag(0x04000003u + (uint)i, ((uint)row["flags"] >> i) & 1u);
                var draws = new System.Collections.Generic.List<uint>();
                Need(LovePlusLoverPlayerNameSession.TryUpdateDailyNameRequests(state, (int)row["level"], (uint)row["friendship"],
                    (short)row["steady"], (short)row["high"], bound => { draws.Add(bound); return (uint)row["raw"]; }), "Known daily name requests rejected.");
                Need(LovePlusLoverPlayerNameSession.TryReadDailyNameOwner(state, out var after) && after.SequenceEqual(row["after"].Values<byte>()) &&
                    draws.SequenceEqual(row["draws"].Values<uint>()) && Enumerable.Range(0, 2).All(i =>
                        state.ReadBitFlag(0x04000003u + (uint)i) == (uint)row["result_flags"][i]), "Daily name request differs: " + row);
            }
        }
        private static void VerifyNameDaily(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_player_name_daily_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
                state.WriteNativeValue(0x4c510186u, 3);
                for (var i = 0; i < 5; i++) state.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + (uint)i, (uint)row["before"][i]);
                Need(LovePlusLoverPlayerNameSession.TryAdvanceNameDays(state, (int)row["level"], (int)row["days"]), "Known name owner rejected.");
                Need(LovePlusLoverPlayerNameSession.TryReadDailyNameOwner(state, out var values) &&
                    values.SequenceEqual(row["after"].Values<byte>()) && state.ReadNativeValue(0x4c510186u) == (uint)row["kind"],
                    "Daily name cooldown differs: " + row);
            }
        }
        private static void VerifyDailyFeeling(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_relationship_daily_native.json")));
            foreach (var row in proof["rows"])
            {
                var owner = LovePlusLoverRelationshipDaily.CreateNew();
                owner.steady_42c = 13; owner.steady_previous_42e = 11;
                owner.high_438 = 7; owner.high_previous_43a = 5; owner.last_level_440 = (int)row["last"];
                var value = owner.AdvanceDays((int)row["days"], (int)row["feeling"], (uint)row["friendship"],
                    (int)row["personality"], (uint)row["clock_a4"]);
                Need(value == (int)row["result_feeling"][0], "Daily feeling differs: " + row);
                Need(new[] { owner.steady_42c, owner.steady_previous_42e, owner.steady_lower_430, owner.steady_upper_432 }
                    .SequenceEqual(row["steady"].Values<short>()), "Daily steady level counter differs: " + row);
                Need(new[] { owner.high_438, owner.high_previous_43a, owner.high_lower_43c, owner.high_upper_43e }
                    .SequenceEqual(row["high"].Values<short>()), "Daily high level counter differs: " + row);
                Need(owner.last_level_440 == (int)row["result_last"], "Daily remembered level differs: " + row);
            }
        }
        private static void VerifyGrowth(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_relationship_growth_native.json")));
            foreach (var row in proof["rows"])
            {
                var values = row["values"].Values<short>().ToArray();
                var owner = new LovePlusLoverFashionRelationship
                {
                    value_70 = values[0], previous_72 = -7, lower_74 = values[1], upper_76 = values[2],
                    growth_value_7c = values[3], growth_previous_7e = -9,
                    growth_lower_80 = values[4], growth_upper_82 = values[5],
                    flags_84 = row["flags"].Values<sbyte>().ToArray()
                };
                owner.AdvanceDays((int)row["days"], (int)row["mode"] != 0);
                Need(new[] { owner.value_70, owner.previous_72, owner.lower_74, owner.upper_76 }
                    .SequenceEqual(row["value"].Values<short>()), "Hair request daily scalar differs: " + row);
                Need(new[] { owner.growth_value_7c.Value, owner.growth_previous_7e.Value,
                    owner.growth_lower_80.Value, owner.growth_upper_82.Value }
                    .SequenceEqual(row["growth"].Values<short>()), "Hair growth daily scalar differs: " + row);
                Need(owner.flags_84.SequenceEqual(row["result_flags"].Values<sbyte>()), "Hair daily flags differ: " + row);
            }
        }
        private static void VerifyTelephone(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skip_telephone_daily_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                var record = new LovePlusLoverDateParentReturn(state);
                record.InitializeNewSave(); record.ObserveFlags(uint.MaxValue, uint.MaxValue);
                var incoming = new LovePlusLoverIncomingTelephoneState(state);
                incoming.ObserveDailyCounters((byte)row["count"], (byte)(255 - (int)row["count"]),
                    new byte[] { (byte)row["count"], 0, 1, 7, 255 });
                var next79 = incoming.AdvanceSkipDay((uint)row["days"], (byte)row["weekday"], (byte)row["byte79"]);
                Need(next79 == (byte)row["after79"] && record.TryReadTimeBand(out var band) && band == (uint)row["band"],
                    "Skip telephone manager reset differs.");
                Need(incoming.TryReadDailyCounters(out var first, out var second, out var counts) &&
                    first == (byte)row["counters"][0] && second == (byte)row["counters"][1] && counts.SequenceEqual(row["counts"].Values<byte>()),
                    "Skip telephone counters differ.");
                var bits = (ulong)row["flags"];
                for (var bit = 0; bit < 64; bit++)
                    Need(record.TryReadFlag(bit, out var set) && set == ((bits & (1ul << bit)) != 0),
                        "Skip telephone flags differ at " + bit);
            }
        }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
