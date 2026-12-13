using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateOutfitSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var fresh = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(root,
                "build/lover-implementation-20261024/fashion-new-save")), localNowProvider: () => new DateTime(2012, 4, 9));
            Require(new LovePlusLoverFashionHistory(fresh.ScenarioState).IsFullyKnown,
                "A genuinely new player did not construct the original fashion history queue.");
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_outfit_native.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            foreach (var row in doc["cases"])
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession((int)row["girl"], progression.Relationship((uint)row["girl"]),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = progression.LoverMode.CaptureSnapshot();
                snapshot.shared.character_type = (int)row["personality"];
                snapshot.feeling = (int)row["feeling"];
                snapshot.appearance = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                snapshot.fashion_relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                foreach (var id in row["inventory"].ToObject<int[]>()) snapshot.inventory.secondaryOwned[id] = true;
                //Primary purchases deliberately differ:72e4f0 reads bank2.
                for (var id = 0; id < 513; id++) snapshot.inventory.owned[id] = !snapshot.inventory.secondaryOwned[id];
                var before = JsonConvert.SerializeObject(snapshot);
                var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
                var game = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(game);
                abilities.Set(3, (int)row["charm"]);
                var appointments = new LovePlusLoverAppointmentState();
                appointments.BeginDraft(0);
                appointments.SelectDate(new DateTime(2012, 4, 15, 12, 0, 0));
                appointments.SelectSpot(201); appointments.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments,
                    new DateTime(2026, (int)row["month"], 15, 12, 0, 0));
                var draws = (JArray)row["draws"];
                var index = 0;
                var outfit = LovePlusLoverDateOutfit.PrepareOrdinary(game, lover, entry, _ => false, bound =>
                {
                    Require(index < draws.Count && bound == (uint)draws[index][0], "Date outfit RNG order differs.");
                    return (uint)draws[index++][1];
                });
                Require(index == draws.Count && outfit.CapturedCharm == (int)row["captured_charm"],
                    "DatePlay raw charm capture or RNG draws differ.");
                var coordinate = outfit.Prepared.Coordinate;
                LoverDateCoordinateComparison.Check(coordinate.Appearance, row["expected"], "DatePlay output");
                LoverDateCoordinateComparison.Check(coordinate.Temporary, row["expected"]["temporary"], "DatePlay temporary");
                Require(coordinate.ChangeFlags == (uint)row["change_flags"] &&
                    coordinate.AccessoryToCheck == (int)row["accessory_to_check"], "FashionCheck source fields differ.");
                foreach (var field in ((JObject)row["after"]).Properties())
                    Require(JToken.DeepEquals(JObject.FromObject(lover.Appearance)[field.Name], field.Value),
                        "DatePlay appearance write differs: " + field.Name);
                Require(JToken.DeepEquals(JObject.FromObject(lover.FashionRelationship), JObject.FromObject(row["relationship_after"].ToObject<LovePlusLoverFashionRelationship>())),
                    "DatePlay relationship write differs.");
                Require(JsonConvert.SerializeObject(snapshot) == before, "Outfit mutated the source save.");
                abilities.Set(3, 0);
                Require(outfit.CapturedCharm == (int)row["charm"], "Temporary abilities rewrote the outfit's captured charm.");
                var restored = LovePlusLoverModeState.FromSnapshot(JsonConvert.DeserializeObject<LovePlusLoverModeSnapshot>(
                    JsonConvert.SerializeObject(lover.CaptureSnapshot())));
                Require(JToken.DeepEquals(JObject.FromObject(restored.Appearance), JObject.FromObject(lover.Appearance)),
                    "Prepared date appearance failed save roundtrip.");
                outfit.Prepared.Owner.hair_210 = -1;
                Require(lover.Appearance.hair_210 != -1, "Outfit owner aliases the transaction's saved appearance.");
                var legacy = LovePlusLoverModeState.FromSnapshot(snapshot);
                legacy.Inventory.secondaryOwned = null;
                var rejected = false;
                try { LovePlusLoverDateOutfit.PrepareOrdinary(game, legacy, entry, _ => false); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "Missing secondary ownership was guessed empty.");
            }
            var reuse = LoverDateCoordinateComparison.VerifyReuse(root);
            Debug.Log("LOVEPLUS_LOVER_DATE_OUTFIT_REUSE_OK nativeSteps=" + reuse);
            Debug.Log("LOVEPLUS_LOVER_DATE_OUTFIT_OK nativeCases=" + doc["cases"].Count() +
                "; raw charm before135, secondary ownership, full coordinate and saved owners.");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
