using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    // Portable component comparison: caller supplies its actual FashionDocument.
    // No Lover appearance/relationship is passed to PrepareFriend.
    public static class AbsentLoverVisibleComparison
    {
        public static int Verify(string root, string proofPath, LovePlusFashionDocument database)
        {
            if (database == null) throw new ArgumentNullException(nameof(database));
            LovePlusVisibleFashion.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeVisibleFashion.json")));
            LovePlusCoordinateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var proof=JObject.Parse(File.ReadAllText(proofPath));
            Need((string)proof["code_sha256"]=="6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c","Unexpected original code identity");
            var count=0;
            foreach(var row in proof["cases"])
            {
                var label="girl="+row["girl"]+" variant="+row["variant"]+" bg="+row["background"]+" filter="+row["filtering"]+" mode="+row["mode"];
                Need((int)row["absence"]["actual_421f7c_result"]==0 && (int)row["absence"]["actual_mode"]==1,label+" lacks actual absent-Lover evidence");
                Need((int)row["rng"]["delta_draws"]==0 && row["rng"]["calls"].HasValues==false,label+" native projection consumed RNG");
                var owner=row["before"].ToObject<LovePlusCoordinateAppearance>();
                var baseline=JObject.FromObject(owner);
                var actual=LovePlusVisibleFashion.PrepareFriend((uint)row["girl"],owner,(int)row["background"],(int)row["mode"],
                    (uint)row["coat"],(uint)row["outer"],database,(byte)row["special_item_mask"],filterBackground:(bool)row["filtering"]);
                var expected=row["expected"].ToObject<LovePlusCoordinateAppearance>();
                Need(JToken.DeepEquals(JObject.FromObject(actual),JObject.FromObject(expected)),label+" complete descriptor differs actual="+JObject.FromObject(actual)+" expected="+JObject.FromObject(expected));
                Need(JToken.DeepEquals(JObject.FromObject(owner),baseline),label+" mutated its input descriptor");
                count++;
            }
            Need(count==45,"Incomplete absent-Lover projection matrix: "+count);
            return count;
        }
        private static void Need(bool passed,string message) { if(!passed)throw new InvalidOperationException(message); }
    }
}
