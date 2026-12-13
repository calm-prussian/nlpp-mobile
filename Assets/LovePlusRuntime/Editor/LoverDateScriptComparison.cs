using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateScriptComparison
    {
        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_script_native.json")));
            Match(new LovePlusLoverDateScriptState().CaptureSnapshot(), document["initial"]);
            var count = 0;
            foreach (var row in document["entry"])
            {
                var entrySnapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                entrySnapshot.hunger = (short)row["before"]; entrySnapshot.hunger_previous = -123;
                var owner = LovePlusLoverDateScriptState.Restore(entrySnapshot);
                owner.InitializeEntryLocationAndHunger((int)row["main_map"], new DateTime(2012, 4, 15, (int)row["hour"], (int)row["minute"], 0));
                var actual = owner.CaptureSnapshot();
                Require(actual.hunger == (int)row["hunger"] && actual.hunger_previous == (int)row["previous"] &&
                    actual.main_map == (int)row["destination"] && actual.extra_map == -1 && actual.remembered_map == -1,
                    "Original entry time/map/hunger differs.");
                count++;
            }
            foreach (var row in document["stages"])
            {
                var owner = LovePlusLoverDateScriptState.Restore(row["before"].ToObject<LovePlusLoverDateScriptState.Snapshot>());
                owner.SetPart((uint)row["request"]);
                Match(owner.CaptureSnapshot(), row["after"]);
                Require(owner.Stage == (uint)row["stage"] && unchecked((uint)owner.Destination) == (uint)row["destination"],
                    "Date part/map selection differs: " + row["request"]);
                count++;
            }
            foreach (var row in document["random"])
            {
                var snapshot = new LovePlusLoverDateScriptState((int)row["replay"] != 0).CaptureSnapshot();
                snapshot.random_cache = Enumerable.Range(240, 10).Select(value => (byte)value).ToArray();
                var owner = LovePlusLoverDateScriptState.Restore(snapshot);
                var draws = 0;
                var result = owner.GetRandom((uint)row["index"], (uint)row["bound"], bound =>
                { draws++; return (uint)row["raw"] % bound; });
                Require(result == (uint)row["value"] && draws == (int)row["draws"], "Native bounded date random differs: " + row);
                Require(JToken.DeepEquals(JArray.FromObject(owner.CaptureSnapshot().random_cache.Select(x => (int)x)), row["cache"]),
                    "Original byte cache differs.");
                count++;
            }
            foreach (var row in document["flags"])
            {
                var owner = new LovePlusLoverDateScriptState();
                owner.SetFlag((uint)row["index"], (uint)row["value"] != 0);
                Require(unchecked((uint)owner.GetFlag((uint)row["index"])) == (uint)row["result"], "Date public flag range differs.");
                Match(owner.CaptureSnapshot(), new JObject { ["flags"] = row["flags"].DeepClone() });
                count++;
            }
            foreach (var row in document["rest"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.invite_to_eat_rest = (short)row["value"];
                var owner = LovePlusLoverDateScriptState.Restore(snapshot);
                Require(((int)row["replay"] == 1 ? 0u : owner.InviteToEatRest) == (uint)row["before"], "Invite getter differs.");
                owner.DecrementInviteToEatRest();
                Require(owner.CaptureSnapshot().invite_to_eat_rest == (short)row["after"] &&
                    ((int)row["replay"] == 1 ? 0u : owner.InviteToEatRest) == (uint)row["result"], "Invite decrement differs.");
                count++;
            }
            foreach (var row in document["effects"])
            {
                var owner = new LovePlusLoverDateScriptState();
                owner.SetSelectedSkills(row["skills"].ToObject<int[]>());
                Require(owner.CheckDateEffect((int)row["effect"]) == ((uint)row["result"] != 0), "Ranked skill lookup differs.");
                count++;
            }
            foreach (var row in document["feelings"])
            {
                var owner = new LovePlusLoverDateScriptState();
                owner.StoreFeeling((uint)row["index"], (uint)row["value"]);
                Require(owner.GetCachedFeeling((uint)row["index"]) == (uint)row["result"] &&
                    JToken.DeepEquals(JArray.FromObject(owner.CaptureSnapshot().feeling_cache), row["cache"]), "Feeling cache differs.");
                count++;
            }
            // A pause snapshot must retain byte truncation and all side effects,
            // with no alias back to the transaction or caller's decoded object.
            var original = new LovePlusLoverDateScriptState();
            original.SetPart(20);
            original.SetSelectedSkills(new[] { 28, 4, 5 });
            original.GetRandom(1, 1000, bound => 999);
            original.StoreFeeling(2, 4);
            var saved = JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(JsonConvert.SerializeObject(original.CaptureSnapshot()));
            var restored = LovePlusLoverDateScriptState.Restore(saved);
            saved.flags[15] = 0; saved.random_cache[1] = 0; saved.feeling_cache[2] = 0; saved.selected_skills[0] = 0;
            Require(JsonConvert.SerializeObject(restored.CaptureSnapshot()) == JsonConvert.SerializeObject(original.CaptureSnapshot()),
                "Date snapshot JSON roundtrip or deep copy differs.");
            var second = restored.CaptureSnapshot();
            second.replay = true;
            var replayOwner = LovePlusLoverDateScriptState.Restore(second);
            Require(replayOwner.GetRandom(1, 2, _ => throw new Exception("Replay consumed RNG")) == 231,
                "Replay must return saved byte without reducing it to the new bound.");
            restored.SetPart(26);
            Require(original.Stage == 20 && restored.Stage == 26, "Date snapshot aliases its source.");
            var invalid = restored.CaptureSnapshot(); invalid.random_cache = null;
            var rejected = false;
            try { LovePlusLoverDateScriptState.Restore(invalid); } catch (ArgumentException) { rejected = true; }
            Require(rejected, "Incomplete date snapshot was accepted.");
            return count;
        }
        private static void Match(LovePlusLoverDateScriptState.Snapshot actual, JToken expected)
        {
            // JSON.NET serializes byte[] as base64; normalize to the oracle's byte arrays.
            var value = JObject.FromObject(actual);
            value["flags"] = JArray.FromObject(actual.flags.Select(x => (int)x));
            value["random_cache"] = JArray.FromObject(actual.random_cache.Select(x => (int)x));
            foreach (var property in ((JObject)expected).Properties())
                Require(JToken.DeepEquals(value[property.Name], property.Value), "Original DatePlay field differs: " + property.Name);
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
