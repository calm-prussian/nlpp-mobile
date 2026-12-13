using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateStartComparison
    {
        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_start_native.json")));
            var count = 0;
            foreach (var row in document["cases"])
            {
                var input = row["input"]; var before = row["before"]; var after = row["after"];
                if (!(bool)input["date_present"]) continue; //No C# instance exists on the native null-owner path.
                var saved = new LovePlusLoverDateScriptState().CaptureSnapshot();
                saved.hunger = (short)before["hunger_value"]; saved.hunger_previous = (short)before["hunger_previous"];
                saved.hunger_lower = (short)before["hunger_lower"]; saved.hunger_upper = (short)before["hunger_upper"];
                saved.waypoint = (short)before["waypoint_44c"]; saved.extra_spots_remaining = (short)before["extra_rest_44e"];
                saved.invite_to_eat_rest = (short)before["invite_rest_450"]; saved.flags[22] = unchecked((byte)(int)before["flag_435"]);
                saved.selected_skills = input["skills"].ToObject<int[]>();
                var owner = LovePlusLoverDateScriptState.Restore(saved);
                var feeling = (int)before["feeling_value"]; var previous = (int)before["feeling_previous"];
                var girlPresent = (bool)input["context_present"] && (bool)input["player_present"] && (uint)input["girl"] < 3;
                var level = girlPresent ? (int?)LovePlusGirlFeelingRules.Level((int)input["character"], feeling) : null;
                var requested = owner.ApplyStartEffects((uint)input["effects"], level);
                if (requested.HasValue)
                {
                    previous = feeling;
                    feeling = LovePlusGirlFeelingRules.ValueForLevel((int)input["character"], (uint)requested.Value,
                        (short)before["feeling_lower"], (short)before["feeling_upper"]);
                }
                var actual = owner.CaptureSnapshot();
                Require(actual.hunger == (short)after["hunger_value"] && actual.hunger_previous == (short)after["hunger_previous"] &&
                    actual.hunger_lower == (short)after["hunger_lower"] && actual.hunger_upper == (short)after["hunger_upper"], "Native hunger differs.", row);
                Require(actual.waypoint == (short)after["waypoint_44c"] && actual.extra_spots_remaining == (short)after["extra_rest_44e"] &&
                    actual.invite_to_eat_rest == (short)after["invite_rest_450"], "Native date counters differ.", row);
                Require(unchecked((sbyte)actual.flags[22]) == (int)after["flag_435"] &&
                    feeling == (int)after["feeling_value"] && previous == (int)after["feeling_previous"], "Native girl feeling or skill flag differs.", row);
                count++;
            }
            return count;
        }
        private static void Require(bool condition, string message, JToken row)
        { if (!condition) throw new InvalidOperationException(message + " " + row); }
    }
}
