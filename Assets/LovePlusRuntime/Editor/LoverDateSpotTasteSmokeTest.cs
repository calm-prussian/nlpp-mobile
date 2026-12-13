using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateSpotTasteSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_date_spot_taste_native.json")));
            Require((string)doc["schema"] == "loveplus-lover-date-spot-taste-native-v1", "Wrong native149 fixture.");
            var count = 0;
            foreach (var row in doc["preferences"])
            {
                Verify(row);
                Require(LovePlusLoverActivityStatistics.SpotPreference((int)row["spot"], (int)row["girl"], (int)row["character"]) ==
                    (int)row["result"], "Existing activity preference disagrees with shared MapParam bytes.");
                count++;
            }
            foreach (var row in doc["boundaries"]) { Verify(row); count++; }
            var dispatchCount = 0;
            foreach (var row in doc["dispatch"])
            {
                // These are actual ARM-resolved character inputs. The parent
                // stage integration verifies the runtime's relationship binding.
                var calls = row["preference_calls"];
                if (calls.HasValues)
                {
                    var call = calls[0];
                    Require(LovePlusLoverDateDestinationRules.NextSpotTaste((uint)call[0], (uint)call[1], (uint)call[2]) ==
                        (uint)row["result"], "Native149 resolved-owner preference differs: " + row);
                    dispatchCount++;
                }
                else Require((uint)row["result"] == 1, "Native149 guard result differs.");
            }
            var dining = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_dining_taste_native.json")));
            foreach (var row in dining["rows"])
            {
                var resolvedCharacter = (uint)row["girl"] == (uint)row["active"] ? (uint)row["character"] : (uint)row["girl"] + 1;
                Require(LovePlusLoverDateDestinationRules.DiningTaste(unchecked((uint)(int)row["spot"]),
                    (uint)row["girl"], resolvedCharacter) == (uint)row["result"], "Original869 guard/preference differs: " + row);
                //Malformed native characters are covered above; saved C# records reject them on load.
                if ((uint)row["character"] > 3) continue;
                var progression = new LovePlusProgressionState();
                var active = (int)row["active"];
                for (uint girl = 0; girl < 3; girl++) progression.Relationship(girl).SetCharacterType((int)girl + 1);
                progression.LoverMode.CompleteConfession(active, progression.Relationship((uint)active),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = progression.LoverMode.CaptureSnapshot();
                snapshot.shared.character_type = (int)row["character"];
                var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
                var date = new LovePlusLoverDateScriptState().CaptureSnapshot();
                date.dining_map = (short)row["spot"]; date.main_map = 201;
                date.extra_map = 10704; date.remembered_map = 501; date.stage = 14;
                var context = new LovePlusLoverDateRelationshipContext(lover, LovePlusLoverDateScriptState.Restore(date), 3,
                    progression.Relationship);
                var commands = new NativeCommandRegistry(); context.Configure(commands);
                Require(Execute(new ScenarioRuntime(new ScenarioGameState(), commands), Call(869, (uint)row["girl"])) == (uint)row["result"],
                    "869 confused the original dining map, girl or personality: " + row);
            }
            var bindingCount = 0;
            foreach (var row in doc["dispatch"])
            {
                if (!(bool)row["script_present"] || !(bool)row["player_present"] || (int)row["mode"] != 2 ||
                    (int)row["active_girl"] < 0 || (int)row["active_girl"] >= 3) continue;
                var progression = new LovePlusProgressionState();
                var active = (int)row["active_girl"];
                for (uint girl = 0; girl < 3; girl++) progression.Relationship(girl).SetCharacterType((int)girl + 1);
                progression.LoverMode.CompleteConfession(active, progression.Relationship((uint)active),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = progression.LoverMode.CaptureSnapshot();
                snapshot.shared.character_type = (int)row["lover_character"];
                snapshot.feeling = 128;
                var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
                var context = new LovePlusLoverDateRelationshipContext(lover, new LovePlusLoverDateScriptState(), 0,
                    progression.Relationship);
                var registry = new NativeCommandRegistry();
                context.Configure(registry, (int)row["replay"] != 0);
                var vm = new ScenarioRuntime(new ScenarioGameState(), registry);
                LovePlusRelationshipParameterCommands.Bind(vm, new LovePlusRelationshipParameterCommands.Inputs
                {
                    Lover = lover, Friends = progression.Relationship, Replay = (byte)row["replay"]
                });
                Require(Execute(vm, Call(149, row["vm_push_arguments"].ToObject<uint[]>())) == (uint)row["result"],
                    "Date149 real registry owner/ABI differs: " + row);
                bindingCount++;
            }
            VerifySeparateOwners();
            Require(LovePlusLoverDateDestinationRules.NextSpotTaste(65536 + 10704, 0, 3) ==
                LovePlusLoverDateDestinationRules.NextSpotTaste(10704, 0, 3), "Native149 failed signed-short narrowing.");
            Require(LovePlusLoverDateDestinationRules.NextSpotTaste(uint.MaxValue, uint.MaxValue, uint.MaxValue) == 1,
                "Missing spot must return neutral before accessing the girl buffer.");
            var rejected = false;
            try { LovePlusLoverDateDestinationRules.NextSpotTaste(10704, 4, 0); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Require(rejected, "Native out-of-buffer selector was silently treated as a supported girl.");
            Debug.Log("LOVEPLUS_LOVER_DATE_SPOT_TASTE_OK preferences=" + count + " resolved_dispatch=" + dispatchCount +
                " registry=" + bindingCount +
                "; original MapParam shared with activity rules; ARM shifts; no guessed missing owner.");
        }

        private static void VerifySeparateOwners()
        {
            var progression = new LovePlusProgressionState();
            var friend = progression.Relationship(0);
            friend.SetCharacterType(3);
            progression.LoverMode.CompleteConfession(0, friend,
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            friend.SetCharacterType(2);
            var retained = LovePlusLoverModeState.FromSnapshot(progression.LoverMode.CaptureSnapshot());
            retained.SuspendForFriendReplay();
            var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
            snapshot.dining_map = 10704;
            var date = new LovePlusLoverDateRelationshipContext(progression.LoverMode,
                LovePlusLoverDateScriptState.Restore(snapshot), 0, progression.Relationship);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            date.Configure(commands);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
            var inputs = new LovePlusRelationshipParameterCommands.Inputs
            {
                Lover = retained, Friends = progression.Relationship, Replay = 1
            };
            LovePlusRelationshipParameterCommands.Bind(vm, inputs);
            Require(Execute(vm, Call(149, 10704, 0)) == 2 && Execute(vm, Call(869, 0)) == 0,
                "149 must take the Process mode3 Friend personality while 869 takes the Date mode2 Lover personality.");
            date.BindSpotRelationship(new LovePlusLoverDateRelationshipContext.SpotRelationshipInputs
            {
                ContextPresent = true, Relationship = () => retained, Friends = progression.Relationship
            });
            Require(Execute(vm, Call(869, 0)) == 2, "869 did not use the Date Context's mode3 Friend personality.");
            date.BindSpotRelationship(new LovePlusLoverDateRelationshipContext.SpotRelationshipInputs
            {
                ContextPresent = true, Relationship = () => null
            });
            inputs.RelationshipPresent = false;
            Require(Execute(vm, Call(149, 10704, 0)) == 0 && Execute(vm, Call(869, 0)) == 0,
                "Observed NULL relationship pointers must use native personality zero.");
            inputs.ProcessPresent = false;
            Require(Execute(vm, Call(149, 10704, 0)) == 1 && Execute(vm, Call(869, 0)) == 0,
                "149 ignored an absent Process or 869 borrowed its absence.");
        }

        private static void Verify(JToken row)
        {
            Require(LovePlusLoverDateDestinationRules.NextSpotTaste(unchecked((uint)(int)row["spot"]),
                (uint)row["girl"], (uint)row["character"]) == (uint)row["result"], "Original spot taste differs: " + row);
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
