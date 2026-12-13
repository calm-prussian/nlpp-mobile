using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateOutfitCompletionComparison
    {
        public static int Verify(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "tools/data/lover_date_outfit_completion_native.json")));
            foreach (var property in ((JObject)doc["exposure_types"]).Properties())
                foreach (var selector in property.Value)
                    Require(LovePlusLoverDateOutfitCompletion.ExposureKind((short)selector) == uint.Parse(property.Name),
                        "Original exposure classifier differs.");
            for (var selector = short.MinValue; ; selector++)
            {
                var expected = doc["exposure_types"]["1"].Any(v => (int)v == selector) ? 1u :
                    doc["exposure_types"]["2"].Any(v => (int)v == selector) ? 2u : 0u;
                Require(LovePlusLoverDateOutfitCompletion.ExposureKind(selector) == expected,
                    "Exposure classifier signed16 boundary differs.");
                if (selector == short.MaxValue) break;
            }
            foreach (var row in doc["cases"])
            {
                var owner = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                var relation = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var temporary = row["temporary"].ToObject<LovePlusCoordinateAppearance>();
                var before = JObject.FromObject(owner);
                var beforeRelation = JObject.FromObject(relation);
                var result = LovePlusLoverDateOutfitCompletion.Complete(owner, relation, temporary,
                    (byte)row["gates"][0], (byte)row["gates"][1], (short)row["selector"], (bool)row["lover_mode"]);
                var actual = JObject.FromObject(result.Owner);
                ((JObject)actual["casual_descriptor_0c"]).Remove("IsValid");
                ((JObject)actual["date_descriptor_48"]).Remove("IsValid");
                foreach (var field in ((JObject)row["after"]).Properties())
                    Require(JToken.DeepEquals(actual[field.Name], field.Value),
                        "Original ending differs: girl=" + row["girl"] + " variant=" + row["variant"] +
                        " field=" + field.Name + " actual=" + actual[field.Name] + " expected=" + field.Value);
                Require(JToken.DeepEquals(JObject.FromObject(result.Relationship), JObject.FromObject(row["relationship_after"].ToObject<LovePlusLoverFashionRelationship>())),
                    "Original ending relationship flags differ.");
                Require(JToken.DeepEquals(before, JObject.FromObject(owner)) &&
                    JToken.DeepEquals(beforeRelation, JObject.FromObject(relation)), "Completion changed its source owners.");
                Require(!result.VisibleAppearanceRebuilt, "Unimplemented display rebuilding was reported complete.");
                Require(result.ExposureCommitted == ((int)row["gates"][0] != 0 && (int)row["gates"][1] != 0),
                    "Exposure short-circuit differs.");
                if (temporary != null)
                {
                    var saved = result.Owner.date_descriptor_48.Cloth[0];
                    temporary.Cloth[0]++;
                    Require(result.Owner.date_descriptor_48.Cloth[0] == saved, "Saved date outfit aliases released temporary.");
                }
                Reject(() => LovePlusLoverDateOutfitCompletion.Complete(owner, relation, null, null, 0, null, true));
                Reject(() => LovePlusLoverDateOutfitCompletion.Complete(owner, relation, null, 1, null, null, true));
                Reject(() => LovePlusLoverDateOutfitCompletion.Complete(owner, relation, null, 1, 1, null, true));
                //6d==0 skips unknown6e and50; 6e==0 skips unknown50.
                LovePlusLoverDateOutfitCompletion.Complete(owner, relation, null, 0, null, null, true);
                LovePlusLoverDateOutfitCompletion.Complete(owner, relation, null, 1, 0, null, true);
            }
            return doc["cases"].Count();
        }

        public static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Unknown exposure or ended lifecycle was accepted.");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
