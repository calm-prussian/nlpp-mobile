using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateCoordinateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            CheckRelationship();
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var count = LoverDateCoordinateComparison.Verify(root);
            var reuse = LoverDateCoordinateComparison.VerifyReuse(root);
            Debug.Log("LOVEPLUS_LOVER_DATE_COORDINATE_OK cases=" + count + " reuse=" + reuse + " clothing+common-tail/RNG/owners/temporary; DatePlay host remains separate");
        }

        private static void CheckRelationship()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_fashion_relationship_native.json")));
            Require(JToken.DeepEquals(JObject.FromObject(LovePlusLoverFashionRelationship.CreateNew()), doc["initial"]),
                "Fashion relationship constructor differs from original confession.");
            foreach (var row in doc["cases"])
            {
                var value = row["before"].ToObject<LovePlusLoverFashionRelationship>();
                value.ResetHairValue();
                Require(JToken.DeepEquals(JObject.FromObject(value), row["after"]), "Original signed reset differs: " + row);
            }
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            var mode = progression.LoverMode;
            mode.CompleteConfession(0, progression.Relationship(0), date);
            mode.FashionRelationship.value_70 = -250;
            mode.FashionRelationship.flags_84[5] = -1;
            var snapshot = mode.CaptureSnapshot();
            var encoded = Newtonsoft.Json.JsonConvert.SerializeObject(snapshot);
            var restored = LovePlusLoverModeState.FromSnapshot(
                Newtonsoft.Json.JsonConvert.DeserializeObject<LovePlusLoverModeSnapshot>(encoded));
            Require(restored.FashionRelationship.value_70 == -250 && restored.FashionRelationship.flags_84[5] == -1,
                "Fashion relationship signed fields failed save roundtrip.");
            snapshot.fashion_relationship.flags_84[5] = 7;
            Require(mode.FashionRelationship.flags_84[5] == -1 && restored.FashionRelationship.flags_84[5] == -1,
                "Fashion relationship snapshot aliases live state.");
            snapshot.fashion_relationship = null;
            Require(LovePlusLoverModeState.FromSnapshot(snapshot).FashionRelationship == null,
                "Legacy missing fashion relationship must remain unknown.");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
