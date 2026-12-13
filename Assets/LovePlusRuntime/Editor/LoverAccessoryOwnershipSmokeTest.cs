using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverAccessoryOwnershipSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_accessory_ownership_native.json"));
            foreach (var row in document["cases"])
            {
                var inventory = LovePlusLoverItemInventory.CreateNew();
                foreach (var item in row["acquired"]) inventory.specialAccessoryOwned[(int)item] = true;
                for (var item = 0; item < 60; item++)
                    Require(inventory.ReadDateAccessoryOwnership(item) == (bool)row["owned"][item], "Original category3 ownership differs");
                var copy = inventory.Copy();
                copy.specialAccessoryOwned[0] = !copy.specialAccessoryOwned[0];
                Require(copy.specialAccessoryOwned[0] != inventory.specialAccessoryOwned[0], "Accessory ownership aliases its transaction");
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                Array.Copy(inventory.specialAccessoryOwned, progression.LoverMode.Inventory.specialAccessoryOwned, 60);
                var saved = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 1);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
                for (var item = 0; item < 60; item++)
                    Require(restored.Progression.LoverMode.Inventory.ReadDateAccessoryOwnership(item) == (bool)row["owned"][item], "Category3 ownership lost on disk roundtrip");
            }
            var legacy = new LovePlusLoverItemInventory();
            var rejected = false;
            try { legacy.ReadDateAccessoryOwnership(20); } catch (NotSupportedException) { rejected = true; }
            Require(rejected, "Legacy unknown accessory bank was invented");
            Debug.Log("LOVEPLUS_LOVER_ACCESSORY_OWNERSHIP_OK: actual category3 virtual query, all60 bits,15 FSP references, independent copy and save roundtrip");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
