using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateRelationshipSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_date_feeling_native.json")));
            var count = 0;
            foreach (var row in doc["cases"])
            {
                var input = row["input"];
                // This host explicitly owns an ordinary mode2 live Lover. Raw
                // scalar bounds, absent native objects and mode3 are oracle-only.
                if (!(bool)input["date_present"] || !(bool)input["context_present"] ||
                    !(bool)input["player_present"] || !(bool)input["script_present"] ||
                    (int)input["mode"] != 2 || (int)input["active_girl"] < 0 || (int)input["active_girl"] >= 3 ||
                    (int)input["lower"] != 0 || (int)input["upper"] != 255) continue;
                var progression = new LovePlusProgressionState();
                var girl = (int)input["active_girl"];
                var lover = Lover(progression, girl, (int)input["character"], (int)input["feeling"], (int)input["previous"]);
                var original = JsonConvert.SerializeObject(progression.LoverMode.CaptureSnapshot());
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.flags[22] = (byte)input["flag_435"];
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                date.SetSelectedSkills(input["skills"].ToObject<int[]>());
                var relationship = new LovePlusLoverDateRelationshipContext(lover, date, (int)input["date_type"], progression.Relationship);
                var commands = new NativeCommandRegistry();
                date.Configure(commands, (int)input["replay"] != 0, relationship.FeelingLevel);
                relationship.Configure(commands, (int)input["replay"] != 0);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
                foreach (var step in row["steps"])
                {
                    if ((string)input["entrypoint"] == "410254")
                        relationship.AddFeeling(unchecked((uint)(int)input["selector"]), unchecked((uint)(int)input["delta"]));
                    else Execute(vm, Call(89, row["vm_push_arguments"].ToObject<uint[]>()));
                    var expected = step["after"]["records"]["lover"];
                    Require(lover.Feeling == (int)expected["current"] && lover.PreviousFeeling == (int)expected["previous"] &&
                        date.CaptureSnapshot().flags[22] == (byte)step["after"]["flag_435"], "Date-aware feeling mutation differs: " + input);
                    Require(Execute(vm, Call(85, (uint)girl)) == relationship.FeelingLevel((uint)girl), "Date85 did not read current Lover scalar.");
                }
                var restored = LovePlusLoverModeState.FromSnapshot(JsonConvert.DeserializeObject<LovePlusLoverModeSnapshot>(JsonConvert.SerializeObject(lover.CaptureSnapshot())));
                Require(restored.Feeling == lover.Feeling && restored.PreviousFeeling == lover.PreviousFeeling &&
                    original == JsonConvert.SerializeObject(progression.LoverMode.CaptureSnapshot()), "Date feeling state leaked or did not persist.");
                count++;
            }
            var callbackCount = 0;
            foreach (var row in doc["callback_cases"])
            {
                var input = row["input"];
                if (!(bool)input["script_present"] || !(bool)input["scene_present"]) continue;
                var save = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), new ScenarioGameState(), 1, DateTimeOffset.UnixEpoch);
                save.progression.friend_mode.mail_callback_value_10 = (int)row["before"]["active"]["current"];
                save.progression.friend_mode.mail_callback_previous_10 = (int)row["before"]["active"]["previous"];
                save.progression.friend_mode.mail_callback_value_1c = (int)row["before"]["temper"]["current"];
                save.progression.friend_mode.mail_callback_previous_1c = (int)row["before"]["temper"]["previous"];
                var loaded = LovePlusSaveCodec.Restore(save);
                var callback = loaded.Progression.FriendMode.MailCallbacks;
                var lover = Lover(loaded.Progression, 0, 0, 128, 77);
                var context = new LovePlusLoverDateRelationshipContext(lover, new LovePlusLoverDateScriptState(), 0,
                    playerCallbacks: callback);
                var registry = new NativeCommandRegistry(); context.Configure(registry, (int)input["replay"] != 0);
                Execute(new ScenarioRuntime(loaded.ScenarioState, registry), Call(101, row["vm_push_arguments"].ToObject<uint[]>()));
                var expected = row["after"];
                Require(callback.Value10 == (int)expected["active"]["current"] && callback.Previous10 == (int)expected["active"]["previous"] &&
                    callback.Value1C == (int)expected["temper"]["current"] && callback.Previous1C == (int)expected["temper"]["previous"],
                    "Date player Temper changed wrong owner/value/previous: " + input);
                var saved = LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, 1, DateTimeOffset.UnixEpoch);
                var roundtrip = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
                Require(roundtrip.Progression.FriendMode.MailCallbacks.Value1C == callback.Value1C &&
                    roundtrip.Progression.FriendMode.MailCallbacks.Previous1C == callback.Previous1C &&
                    roundtrip.Progression.FriendMode.MailCallbacks.Previous10 == callback.Previous10,
                    "Player callback previous fields were not restored from disk JSON.");
                callbackCount++;
            }
            VerifyRoutingAndLegacy();
            VerifyPersonalityCommands();
            Debug.Log("LOVEPLUS_LOVER_DATE_RELATIONSHIP_OK feelingCases=" + count + " temperCases=" + callbackCount +
                "; ordinary mode2 host, signed16/skill/protection/floor/VM/replay and JSON; other native owners remain oracle-only.");
        }

        public static void VerifyPersonalityCommands()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_personality_command_native.json"));
            foreach (var row in doc["rows"])
            {
                var progression = new LovePlusProgressionState();
                for (uint girl = 0; girl < 3; girl++) ResetAxes(progression.Relationship(girl).NativePersonality);
                var lover = Lover(progression, (int)row["girl"], 3, 128, 77);
                var untouched = JsonConvert.SerializeObject(progression.LoverMode.CaptureSnapshot());
                var commands = LovePlusNativeCommands.CreateDefault(null);
                new LovePlusLoverDateRelationshipContext(lover, new LovePlusLoverDateScriptState(), 0,
                    progression.Relationship).Configure(commands, (int)row["replay"] != 0);
                var args = new uint[(int)row["arity"]];
                var popped = new[] { (uint)row["requested"], (uint)row["delta"], 77u };
                for (var index = 0; index < args.Length; index++) args[index] = popped[args.Length - 1 - index];
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                Execute(vm, Call((int)row["native"], args));
                for (uint girl = 0; girl < 3; girl++)
                    VerifyAxes(progression.Relationship(girl).NativePersonality, row["after"][(int)girl]);
                var snapshot = lover.CaptureSnapshot();
                VerifyAxes(snapshot.shared.native_personality, row["after"][3]);
                Require(snapshot.shared.axis_1c == snapshot.shared.native_personality.first &&
                    snapshot.shared.axis_28 == snapshot.shared.native_personality.second,
                    "Personality command did not synchronize the shared relationship axes.");
                Require(untouched == JsonConvert.SerializeObject(progression.LoverMode.CaptureSnapshot()),
                    "Date personality command published its transaction before return.");
            }
            Debug.Log("LOVEPLUS_DATE_PERSONALITY_COMMANDS_OK: " + doc["rows"].Count() + " original dispatcher cases.");
        }

        private static void ResetAxes(LovePlusNativePersonalityState owner)
        {
            owner.first = owner.second = 64;
            owner.previous_first = 17; owner.previous_second = 23;
        }

        private static void VerifyAxes(LovePlusNativePersonalityState owner, JToken expected)
        {
            Require(JToken.DeepEquals(JArray.FromObject(new[] {
                new[] { owner.first, owner.previous_first, owner.first_lower, owner.first_upper },
                new[] { owner.second, owner.previous_second, owner.second_lower, owner.second_upper }
            }), expected), "Date personality axes differ from original dispatcher: " + expected);
        }

        private static void VerifyRoutingAndLegacy()
        {
            var progression = new LovePlusProgressionState();
            var lover = Lover(progression, 0, 0, 128, 77);
            progression.Relationship(1).SetCharacterType(2);
            var context = new LovePlusLoverDateRelationshipContext(lover, new LovePlusLoverDateScriptState(), 0, progression.Relationship);
            var registry = new NativeCommandRegistry(); context.Configure(registry);
            var vm = new ScenarioRuntime(new ScenarioGameState(), registry);
            Require(Execute(vm, Call(85, 1)) == (uint)LovePlusGirlFeelingRules.Level(2, progression.Relationship(1).Feeling),
                "Other girl's85 failed to read retained Friend record.");
            Require(Execute(vm, Call(175, 65535, 0)) == 1 && Execute(vm, Call(175, 0, 65535, 0)) == 0 &&
                Execute(vm, Call(175, 203, 0)) == 0 && Execute(vm, Call(175, 9999, 0)) == 1,
                "175 arity, signed map, disliked or unknown neutral differs.");
            var save = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 1, DateTimeOffset.UnixEpoch);
            save.progression.friend_mode.mail_callback_previous_10 = null;
            save.progression.friend_mode.mail_callback_previous_1c = null;
            var old = LovePlusSaveCodec.Restore(save).Progression.FriendMode.MailCallbacks;
            Require(old.Previous10 == null && old.Previous1C == null, "Legacy callback previous was invented.");
            old.ApplyScriptSelector(false, 13);
            Require(old.Previous1C == null, "Invalid selector filled unknown previous.");
            var before = old.Value1C; old.ApplyScriptSelector(false, 0);
            Require(old.Previous1C == before, "Valid zero delta did not record native previous.");
        }

        private static LovePlusLoverModeState Lover(LovePlusProgressionState progression, int girl, int character, int feeling, int previous)
        {
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var snapshot = progression.LoverMode.CaptureSnapshot();
            snapshot.shared.character_type = character; snapshot.feeling = feeling; snapshot.feeling_previous = previous;
            return LovePlusLoverModeState.FromSnapshot(snapshot);
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
