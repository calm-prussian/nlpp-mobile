using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverClothingOwnerSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_clothing_native.json")));
            var fresh = LovePlusLoverAppearanceState.CreateNew();
            AssertFields(fresh, proof["initial"]);
            AssertFields(fresh, proof["constructor_fields"]);
            foreach (var property in ((JObject)proof["constructor_arrays"]).Properties())
                Require(((Array)typeof(LovePlusLoverAppearanceState).GetField(property.Name).GetValue(fresh))
                    .Cast<object>().Select(Convert.ToInt64).SequenceEqual(property.Value.ToObject<long[]>()), "Original clothing constructor array differs: " + property.Name);
            foreach (var property in ((JObject)proof["descriptors"]).Properties())
            {
                var descriptor = (LovePlusCoordinateAppearance)typeof(LovePlusLoverAppearanceState).GetField(property.Name).GetValue(fresh);
                foreach (var field in ((JObject)property.Value).Properties())
                    Require(JToken.DeepEquals(JToken.FromObject(typeof(LovePlusCoordinateAppearance).GetField(field.Name).GetValue(descriptor)), field.Value),
                        "Native initial descriptor differs: " + property.Name + "." + field.Name);
            }
            foreach (var row in proof["lazy"])
            {
                var value = row["before"].ToObject<LovePlusLoverAppearanceState>();
                var shouldInitialize = value.hair_210 == -1;
                Require(value.EnsureInitializedForFashion((uint)row["girl"], (uint)row["personality"]) == shouldInitialize,
                    "Wrong lazy initialization gate.");
                AssertFields(value, row["expected"]);
                Require(!value.EnsureInitializedForFashion((uint)row["girl"], (uint)row["personality"]),
                    "Initialized appearance reset on second lookup.");
                AssertFields(value, row["expected"]);
            }
            foreach (var row in proof["rows"])
            {
                var value = row["before"].ToObject<LovePlusLoverAppearanceState>();
                value.elapsed_31c = -1;
                value.SetClothingSelection((uint)row["kind"], (uint)row["girl"], (bool)row["comparison"]);
                AssertFields(value, row["expected"]);
                Require(value.elapsed_31c == (int)row["elapsed"], "Wrong clothing elapsed marker.");
                var restored = JsonConvert.DeserializeObject<LovePlusLoverAppearanceState>(JsonConvert.SerializeObject(value.Copy()));
                AssertFields(restored, row["expected"]);
            }
            foreach (var row in proof["copies"])
            {
                var value = row["before"].ToObject<LovePlusLoverAppearanceState>();
                value.elapsed_31c = -1;
                if ((int)row["flag"] == 0) Require(value.TryCopyClothingToComparison(), "Known comparison copy refused.");
                else value.AcceptProposedClothing((byte)row["colors"][0], (byte)row["colors"][1], (byte)row["colors"][2]);
                AssertFields(value, row["expected"]);
                Require(value.elapsed_31c == (int)row["elapsed"], "Wrong proposed-clothing elapsed marker.");
            }
            foreach (var row in proof["histories"])
            {
                var value = LovePlusLoverAppearanceState.CreateNew();
                var date = (bool)row["date"];
                if (date) value.clothing_history_124 = row["before"].ToObject<uint[]>();
                else value.clothing_history_84 = row["before"].ToObject<uint[]>();
                value.RecordClothingHistory(date, (int)row["component"], (short)row["selector"], (byte)row["variant"]);
                Require((date ? value.clothing_history_124 : value.clothing_history_84).SequenceEqual(row["expected"].ToObject<uint[]>()),
                    "Original clothing history shift differs: " + row);
                var cloned = value.Copy();
                cloned.clothing_history_84[0] ^= 1;
                cloned.clothing_history_124[0] ^= 1;
                cloned.casual_descriptor_0c.Cloth[0] = 123;
                cloned.date_descriptor_48.Hair = 456;
                cloned.accessory_requested_26e[0] = 5;
                cloned.accessory_banned_282[0] = 4;
                cloned.accessory_special_2c4[0] = 64;
                cloned.clothing_seen_298[0] = 32;
                cloned.clothing_owned_1f4[0] = 8;
                cloned.clothing_unlock_2bc[0] = 16;
                Require(cloned.clothing_history_84[0] != value.clothing_history_84[0] &&
                    cloned.clothing_history_124[0] != value.clothing_history_124[0] &&
                    value.casual_descriptor_0c.Cloth[0] == -1 && value.date_descriptor_48.Hair == -1 && value.accessory_requested_26e[0] == -1 && value.accessory_banned_282[0] == -1 && value.accessory_special_2c4[0] == 0 && value.clothing_seen_298[0] == 0 && value.clothing_owned_1f4[0] == 0 && value.clothing_unlock_2bc[0] == 0, "Copied clothing arrays share state.");
                var restored = JsonConvert.DeserializeObject<LovePlusLoverAppearanceState>(JsonConvert.SerializeObject(value));
                Require(restored.clothing_history_84.SequenceEqual(value.clothing_history_84) &&
                    restored.clothing_history_124.SequenceEqual(value.clothing_history_124), "Clothing history failed JSON roundtrip.");
            }
            var legacy = JsonConvert.DeserializeObject<LovePlusLoverAppearanceState>("{\"flags_20c\":3}");
            Require(!legacy.clothing_25d.HasValue && !legacy.clothing_kind_2b7.HasValue &&
                legacy.casual_descriptor_0c == null && legacy.date_descriptor_48 == null && !legacy.hair_213.HasValue && !legacy.hair_214.HasValue && !legacy.hair_request_31e.HasValue &&
                legacy.accessory_requested_26e == null && legacy.accessory_banned_282 == null && legacy.accessory_special_2c4 == null && !legacy.hair_211.HasValue && legacy.clothing_seen_298 == null && !legacy.style_263.HasValue && !legacy.type_request_320.HasValue &&
                legacy.clothing_history_84 == null && legacy.clothing_history_124 == null &&
                legacy.clothing_owned_1f4 == null && legacy.clothing_unlock_2bc == null &&
                !legacy.TryCopyClothingToComparison(), "Legacy clothing owner was silently initialized.");
            legacy.AcceptProposedClothing(1, 2, 3);
            Require(!legacy.TryCopyClothingToComparison() && !legacy.clothing_kind_2b6.HasValue,
                "Proposed RGB write invented the independent kind byte.");
            var copy = legacy.Copy();
            copy.clothing_25d = 77;
            Require(legacy.clothing_25d == 1, "Clothing copy mutated the source owner.");
            // Exercise actual419320 resolver access ordering: configuration,
            // locks and other girls cannot initialize the selected Lover.
            var lazyOwner = LovePlusLoverAppearanceState.CreateNew();
            var game = new ScenarioGameState();
            var calls = 0;
            var environment = new LovePlusFashionCoordinateEnvironment
            {
                CurrentLoverGirl = () => 0,
                AcquireLoverAppearance = girl =>
                {
                    calls++;
                    if (girl != 0) return;
                    lazyOwner.EnsureInitializedForFashion(girl, 3);
                    game.WriteSavedAppearance(girl, lazyOwner.ToSavedAppearance());
                }
            };
            var resolver = new LovePlusFashionCoordinateResolver(LovePlusFashionDocument.FromJson(File.ReadAllText(
                Path.Combine(Application.dataPath, "../resource/models/runtime/unity_fashion_v1.json"))));
            Require(calls == 0 && lazyOwner.hair_210 == -1, "Binding initialized Fashion too early.");
            resolver.Resolve(0, 3, 1, environment);
            Require(calls == 0 && lazyOwner.hair_210 == -1, "Locked coordinate accessed the saved owner.");
            resolver.Resolve(1, 3, 0, environment);
            Require(lazyOwner.hair_210 == -1, "Other girl's Fashion initialized the selected Lover.");
            resolver.Resolve(0, 3, 0, environment);
            Require(lazyOwner.hair_210 == 2 && game.ReadSavedAppearance(0).hair_field04 == 2,
                "Unlocked coordinate did not initialize and publish saved appearance.");
            lazyOwner.hair_210 = 1;
            resolver.Resolve(0, 3, 0, environment);
            Require(lazyOwner.hair_210 == 1 && game.ReadSavedAppearance(0).hair_field04 == 1,
                "Repeated Fashion access reset or failed to project the existing owner.");
            var inventory = LovePlusLoverItemInventory.CreateNew();
            inventory.RecordPurchase(12, 2026, 10, 25);
            Require(inventory.owned[12] && inventory.TryReadSecondaryOwned(12, out var second) && !second,
                "Purchase incorrectly sets the independent clothing ownership flag.");
            inventory.secondaryOwned[12] = true;
            var inventoryCopy = inventory.Copy();
            inventoryCopy.secondaryOwned[12] = false;
            Require(inventory.secondaryOwned[12], "Secondary inventory copy shares state.");
            var restoredInventory = JsonConvert.DeserializeObject<LovePlusLoverItemInventory>(JsonConvert.SerializeObject(inventory));
            Require(restoredInventory.TryReadSecondaryOwned(12, out second) && second, "Secondary inventory lost on save.");
            var oldInventory = JsonConvert.DeserializeObject<LovePlusLoverItemInventory>("{}");
            Require(!oldInventory.TryReadSecondaryOwned(12, out _) &&
                oldInventory.TryReadSecondaryOwned(513, out var invalid) && !invalid,
                "Missing inventory flags became known or bounds differ.");
            Debug.Log("LOVEPLUS_LOVER_CLOTHING_OWNER_OK native=250 lazy=45 copies=15 histories=64 migration=unknown");
        }

        private static void AssertFields(LovePlusLoverAppearanceState value, JToken expected)
        {
            foreach (var property in ((JObject)expected).Properties())
                Require(Convert.ToInt64(typeof(LovePlusLoverAppearanceState).GetField(property.Name).GetValue(value)) == (long)property.Value,
                    "Original clothing byte differs: " + property.Name + "=" + property.Value);
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
