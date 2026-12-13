using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverAppearanceRequestsSmokeTest
    {
        public static void RunFromCommandLine()
            => Debug.Log("LOVEPLUS_APPEARANCE_REQUESTS_OK: " + Verify(Directory.GetCurrentDirectory()));

        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_appearance_requests_native.json")));
            var count = 0;
            foreach (var row in document["hats"])
            {
                var visible = (bool)row[1] ? new LovePlusCoordinateAppearance { Hair = (int)row[0] } : null;
                var result = (bool)row[2] && LovePlusLoverDatePreferences.IsWearingHat(visible);
                if (result != ((int)row[3] != 0)) throw new InvalidOperationException("Original1091 visible hat predicate differs: " + row);
            }
            foreach (var initial in document["initial_growth"])
            {
                var fresh = LovePlusLoverFashionRelationship.CreateNew();
                if (!JToken.DeepEquals(JArray.FromObject(new[] { fresh.growth_value_7c, fresh.growth_previous_7e,
                    fresh.growth_lower_80, fresh.growth_upper_82 }), initial))
                    throw new InvalidOperationException("Original new relationship length scalar differs");
            }
            foreach (var row in document["rows"])
            {
                var before = row["before"];
                var owner = LovePlusLoverAppearanceState.CreateNew();
                owner.hair_210 = (sbyte)before["family"]; owner.hair_211 = (sbyte)before["requested_family"];
                owner.cooldown_31a = (byte)before["cooldown"]; owner.hair_request_31e = (byte)before["hair_request"];
                owner.color_request_31f = (byte)before["color"]; owner.type_request_320 = (byte)before["clothing"];
                owner.preference_264 = (sbyte)before["style"]; owner.hair_preferences_215 = before["preferences"].ToObject<sbyte[]>();
                var relation = LovePlusLoverFashionRelationship.CreateNew();
                relation.growth_value_7c = (short)before["growth"][0]; relation.growth_previous_7e = (short)before["growth"][1];
                relation.growth_lower_80 = (short)before["growth"][2]; relation.growth_upper_82 = (short)before["growth"][3];
                relation.flags_84 = before["flags"].ToObject<sbyte[]>();
                var arguments = row["arguments"].ToObject<int[]>();
                if ((bool)row["present"] && (int)row["replay"] == 0 && arguments[arguments.Length - 1] < 3)
                    LovePlusLoverAppearanceRequests.Apply((uint)row["native"], arguments.Length < 2 ? 0u : unchecked((uint)arguments[0]), owner, relation);
                //Persistence must retain the separate length scalar and its bounds.
                relation = JsonConvert.DeserializeObject<LovePlusLoverFashionRelationship>(JsonConvert.SerializeObject(relation.Copy()));
                var actual = JObject.FromObject(new
                {
                    family = owner.hair_210, requested_family = owner.hair_211, cooldown = owner.cooldown_31a,
                    hair_request = owner.hair_request_31e, color = owner.color_request_31f, clothing = owner.type_request_320,
                    style = owner.preference_264, preferences = owner.hair_preferences_215,
                    growth = new[] { relation.growth_value_7c, relation.growth_previous_7e, relation.growth_lower_80, relation.growth_upper_82 },
                    flags = relation.flags_84
                });
                if (!JToken.DeepEquals(actual, row["after"]))
                    throw new InvalidOperationException("Original appearance request differs: native=" + row["native"] + " arguments=" + row["arguments"] + " actual=" + actual + " expected=" + row["after"]);
                count++;
            }
            return count + VerifyRouting();
        }

        private static int VerifyRouting()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var snapshot = progression.LoverMode.CaptureSnapshot();
            snapshot.native_mode = 3;
            var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
            lover.Appearance.style_263 = -1;
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var inputs = new LovePlusRelationshipParameterCommands.Inputs { Lover = lover };
            LovePlusRelationshipParameterCommands.Bind(vm, inputs);
            uint Run(int id, params uint[] args) =>
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(id, args));
            void Need(bool condition)
            {
                if (!condition) throw new InvalidOperationException("Actual appearance command owner/arity differs.");
            }
            Need(Run(493) == uint.MaxValue && Run(493, 65536) == 1);
            Need(Run(943, 258, 0) == 2 && lover.Appearance.hair_request_31e == 2);
            Need(Run(944, 9, 257, 0) == 3 && lover.Appearance.type_request_320 == 1);
            Need(Run(945, 257, 65536) == 2 && lover.Appearance.color_request_31f == 0);
            Need(Run(946, 255, 0) == 2 && lover.Appearance.preference_264 == -1);
            Need(Run(944) == 0 && lover.Appearance.type_request_320 == 0);
            inputs.Replay = 2;
            Need(Run(944, 7, 0) == 2 && lover.Appearance.type_request_320 == 0 && Run(493, 0) == uint.MaxValue);
            inputs.ProcessPresent = false;
            Need(Run(493, 0) == 1 && Run(945, 3, 0) == 2 && lover.Appearance.color_request_31f == 0);
            return 8;
        }
    }
}
