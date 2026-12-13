using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDeferredStateSmokeTest
    {
        //These are the explicit raw-owner component inputs from the ARM
        //oracle, not natural script writers or a UI qualification fixture.
        private static void CheckMergeVariant(JToken row)
        {
            var homeClock = new DateTime(2026, 11, 1, 21, 0, 0);
            Create(homeClock.AddDays(-1), out var state, out var progression, out var profile, out var selected);
            var baseline = row["baseline"]; var start = row["history_start"];
            var document = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch);
            var saved = document.progression;
            saved.opening_profile.room_style = (int)baseline["room"];
            var relationship = baseline["relationship"];
            saved.lover_mode.girl_id = (int)relationship["identity"];
            saved.lover_mode.feeling = (int)relationship["feeling"];
            saved.lover_mode.shared = SharedFields(relationship);
            var type = baseline["player_type"];
            saved.friend_mode.mail_callback_value_10 = (int)type["first"];
            saved.friend_mode.mail_callback_value_1c = (int)type["second"];
            saved.friend_mode.player_personality_kind = (int)type["kind"];
            saved.friend_mode.player_personality_change = (byte)type["change"];
            progression = LovePlusSaveCodec.Restore(document).Progression;
            WriteNames(state, baseline["names"]); WriteAbilities(state, baseline);
            selected.context = new LovePlusLoverDiaryContextSnapshot {
                girl = (int)start["relationship"]["identity"], abilities = start["abilities"].Select(v => (int)v).ToArray(),
                ability_flags = start["growth_flags"].SelectMany(v => v.Select(b => (byte)b)).ToArray(),
                calling_names = NameFields(start["names"]), shared = SharedFields(start["relationship"]),
                feeling = (int)start["relationship"]["feeling"], record_50 = (byte)start["relationship"]["record50"],
                summary_record_30 = (uint)start["room"],
                player_type = new LovePlusLoverDiaryPlayerType { first = (int)start["player_type"]["first"],
                    second = (int)start["player_type"]["second"], kind = (int)start["player_type"]["kind"],
                    change = (byte)start["player_type"]["change"] } };
            selected.record_30 = (uint)start["room"];
            var before = Fingerprint(state, progression);
            using (var activity = new LovePlusLoverDeferredEventState(selected, state, progression, profile, homeClock))
            {
                var during = row["during"]; WriteNames(activity.State, during["names"]); WriteAbilities(activity.State, during);
                var player = activity.Progression.FriendMode.MailCallbacks;
                player.Add10((int)during["player_type"]["first"] - player.Value10);
                player.Add1C((int)during["player_type"]["second"] - player.Value1C);
                typeof(LovePlusFriendMailCallbackState).GetMethod("RestorePersonality", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(player, new object[] { (int)during["player_type"]["kind"], (byte)during["player_type"]["change"] });
                var lover = activity.Progression.LoverMode;
                var shared = (LovePlusLoverTransitionSource)typeof(LovePlusLoverModeState)
                    .GetField("shared", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(lover);
                var current = SharedFields(during["relationship"]);
                shared.native_personality = current.native_personality;
                shared.character_type = current.character_type; shared.axis_1c = current.axis_1c; shared.axis_28 = current.axis_28;
                shared.change_byte = current.change_byte; shared.pending_type = current.pending_type;
                shared.byte_40 = current.byte_40; shared.byte_50 = current.byte_50;
                lover.ApplyDateFeelingDelta((int)during["relationship"]["feeling"] - lover.Feeling.Value);
                using (var result = activity.Complete()) CompareFields(result, row["restored"], (string)row["case"]);
            }
            Need(Fingerprint(state, progression) == before, "Multi-field merge mutated original roots.");
        }
        private static void CompareFields(LovePlusLoverDiaryReplayContext result, JToken expected, string label)
        {
            var names = LovePlusLoverPlayerNameSession.CaptureArchive(result.State); var en = expected["names"];
            Need(names.codes.SequenceEqual(en["codes"].Select(v => (uint)v)) && names.kind == (uint)en["kind"] &&
                names.daily.SequenceEqual(en["daily"].Select(v => (byte)v)), "Native name merge/restore differs: " + label);
            Need(names.custom_24 == (byte)en["custom"]["byte24"] && names.custom_28 == (uint)en["custom"]["word28"] &&
                names.custom_2c == (byte)en["custom"]["byte2c"] && names.custom_2d == (byte)en["custom"]["byte2d"],
                "Deferred merge retained historical custom name fields: " + label);
            Need(LovePlusLoverPlayerNameSession.TryReadEffectiveKind(result.State, out var kind) && kind == (uint)en["effective_kind"],
                "Effective name kind lost byte38 priority: " + label);
            for (var i = 0; i < 4; i++)
            {
                Need(new LovePlusPlayerAbilityState(result.State).Get(i) == (int)expected["abilities"][i], "Ability merge differs: " + label);
                for (var f = 0; f < 2; f++) Need(result.State.TryReadNativeValue(
                    LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(i, f), out var value) &&
                    value == (uint)expected["growth_flags"][i][f], "Baseline growth byte did not restore: " + label);
            }
            var player = result.Progression.FriendMode.MailCallbacks; var et = expected["player_type"];
            Need(player.Value10 == (int)et["first"] && player.Value1C == (int)et["second"] &&
                player.PersonalityKind == (int)et["kind"] && player.PersonalityChange == (byte)et["change"], "PlayerType merge differs: " + label);
            var lover = result.Progression.LoverMode; var actual = lover.CaptureSnapshot(); var er = expected["relationship"];
            var personality = actual.shared.native_personality;
            Need(personality.first == (short)er["first"] && personality.second == (short)er["second"] &&
                personality.kind == (int)er["kind"] && personality.change == (byte)er["change"] &&
                personality.girl == (int)er["identity"] && personality.pending == (int)er["pending"] &&
                actual.shared.byte_40 == (byte)er["byte40"] && actual.shared.byte_50 == (byte)er["record50"] &&
                lover.Feeling == (int)er["feeling"], "Relationship delta or nonmerged metadata differs: " + label);
            Need(result.RoomStyle == (int)expected["room"], "Room restoration differs: " + label);
        }
        private static LovePlusLoverTransitionSource SharedFields(JToken r) => new LovePlusLoverTransitionSource {
            native_personality = new LovePlusNativePersonalityState { first = (short)r["first"], second = (short)r["second"],
                first_upper = 255, second_upper = 255, kind = (int)r["kind"], pending = (int)r["pending"],
                change = (byte)r["change"], girl = (int)r["identity"] }, character_type = (int)r["kind"],
            axis_1c = (int)r["first"], axis_28 = (int)r["second"], change_byte = (byte)r["change"],
            pending_type = (int)r["pending"], byte_40 = (byte)r["byte40"], byte_50 = (byte)r["record50"] };
        private static LovePlusPlayerCallingNameArchive NameFields(JToken n) => new LovePlusPlayerCallingNameArchive {
            codes = n["codes"].Select(v => (uint)v).ToArray(), kind = (uint)n["kind"], daily = n["daily"].Select(v => (byte)v).ToArray(),
            custom_24 = (byte)n["custom"]["byte24"], custom_28 = (uint)n["custom"]["word28"],
            custom_2c = (byte)n["custom"]["byte2c"], custom_2d = (byte)n["custom"]["byte2d"] };
        private static void WriteNames(ScenarioGameState state, JToken n)
        {
            var names = NameFields(n); state.WriteNativeValue(0x4c510180, 1); state.WriteNativeValue(0x4c510186, names.kind.Value);
            for (uint i = 0; i < 5; i++) state.WriteNativeValue(0x4c510181 + i, names.codes[i]);
            state.WriteNativeValue(0x4c510190, 1); for (uint i = 0; i < 5; i++) state.WriteNativeValue(0x4c510191 + i, names.daily[i]);
            state.WriteNativeValue(0x4c510196, 1); state.WriteNativeValue(0x4c510197, names.custom_24.Value);
            state.WriteNativeValue(0x4c510198, names.custom_28.Value); state.WriteNativeValue(0x4c510199, names.custom_2c.Value);
            state.WriteNativeValue(0x4c51019a, names.custom_2d.Value);
        }
        private static void WriteAbilities(ScenarioGameState state, JToken observation)
        {
            for (var i = 0; i < 4; i++)
            {
                new LovePlusPlayerAbilityState(state).Set(i, (int)observation["abilities"][i]);
                for (var f = 0; f < 2; f++) state.WriteNativeValue(LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(i, f),
                    (uint)observation["growth_flags"][i][f]);
            }
        }
    }
}
