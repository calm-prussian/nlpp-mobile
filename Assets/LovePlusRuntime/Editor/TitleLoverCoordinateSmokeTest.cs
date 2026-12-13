using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TitleLoverCoordinateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var count = Verify(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_TITLE_COORDINATE_OK:" + count + " original419320 clothes/hair/accessories, RNG and saved owners.");
        }
        public static int Verify(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusNativeLocationCoordinate.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeFriendLocation.json")));
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/title_coordinate_full_native.json")));
            var count = 0;
            var requests = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/title_coordinate_requests_native.json")));
            foreach (var row in document["rows"].Concat(requests["rows"]))
            {
                var label = "girl="+row["girl"]+" date="+row["date"]+" hour="+row["hour"]+
                    " trip="+row["byte_flags"]+" rare="+row["rare_available"];
                var owner = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                owner.casual_descriptor_0c = Descriptor(row["saved"]);
                var relation = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var inventory = row["inventory"].ToObject<int[]>(); var index = 0; var draws = (JArray)row["draws"];
                Func<uint,uint> random = bound =>
                {
                    Need(index < draws.Count && (uint)draws[index][0] == bound, label+" RNG "+index+" bound="+bound+" expected="+draws.ElementAtOrDefault(index));
                    return (uint)draws[index++][1];
                };
                var state = new ScenarioGameState();
                foreach(var flag in (row["byte_flags"] as JObject ?? new JObject()).Properties()) state.WriteU8Flag(uint.Parse(flag.Name),(byte)flag.Value);
                foreach(var flag in (row["bit_flags"] as JObject ?? new JObject()).Properties()) state.WriteBitFlag(uint.Parse(flag.Name),(byte)flag.Value);
                var prepared = LovePlusTitleLoverCoordinate.Prepare((uint)row["girl"],DateTime.Parse((string)row["date"]).AddHours((int)row["hour"]),
                    null,null,(int)row["personality"],0,owner,relation,inventory.Contains,id=>false,random,state,1,0,(bool?)row["rare_available"] ?? false);
                var actual = prepared.Outfit;
                owner = prepared.Owner;
                Need(index == draws.Count,label+" skipped RNG");
                Check(actual.Visible,row["expected"],label);
                Check(actual.Casual,row["casual_after"],label+" saved casual");
                var after = JObject.FromObject(owner);
                foreach(var field in ((JObject)row["after"]).Properties())
                    Need(JToken.DeepEquals(after[field.Name],field.Value),label+" owner "+field.Name+" actual="+after[field.Name]+" expected="+field.Value);
                count++;
            }
            var nene = document["rows"].First(row => (int)row["girl"] == 2 && (int)row["hour"] == 21);
            var previous = nene["appearance"].ToObject<LovePlusLoverAppearanceState>();
            previous.casual_descriptor_0c = Descriptor(nene["saved"]);
            previous.casual_descriptor_0c.Cloth[1] = 320;
            previous.casual_descriptor_0c.Cloth[3] = 246;
            previous.casual_descriptor_0c.Variants[3] = 1;
            previous.nightwear_body_308 = 247;
            previous.nightwear_body_variant_30a = 0;
            previous.nightwear_leg_30c = 851;
            previous.nightwear_leg_variant_30e = 0;
            var night = LovePlusTitleLoverCoordinate.Prepare(2, new DateTime(2026, 7, 14, 22, 0, 0),
                null, null, 2, 0, previous, nene["relationship"].ToObject<LovePlusLoverFashionRelationship>(),
                _ => false, _ => false, _ => 0, new ScenarioGameState(), 0, 128);
            Need(night.Branch == "nightwear" && night.Outfit.Visible.Cloth.SequenceEqual(new[] {247, -1, 851, -1})
                && night.Outfit.Visible.Variants.All(v => v == 0), "Title retained daytime clothing under Nene's nightwear.");
            Need(night.Owner.casual_descriptor_0c.Cloth[1] == 320 && night.Owner.casual_descriptor_0c.Cloth[3] == 246,
                "Title nightwear overwrote the saved casual outfit.");
            return count + 1;
        }
        private static LovePlusCoordinateAppearance Descriptor(JToken value)
        {
            var d=new LovePlusCoordinateAppearance();
            for(var i=0;i<4;i++){d.Cloth[i]=(int)value["cloth"][i][0];d.Variants[i]=(uint)value["cloth"][i][1];}
            d.Hair=(int)value["hair"];d.Items=value["items"].ToObject<int[]>();d.GeneratedItems=value["generated_items"].ToObject<int[]>();d.Color=value["color"].ToObject<uint[]>();return d;
        }
        private static void Check(LovePlusCoordinateAppearance a,JToken e,string label)
        {
            for(var i=0;i<4;i++)Need(a.Cloth[i]==(int)e["cloth"][i][0]&&a.Variants[i]==(uint)e["cloth"][i][1],label+" cloth"+i+" actual="+a.Cloth[i]+" expected="+e["cloth"][i]);
            Need(a.Hair==(int)e["hair"],label+" hair actual="+a.Hair+" expected="+e["hair"]);
            Need(a.Items.SequenceEqual(e["items"].ToObject<int[]>())&&a.GeneratedItems.SequenceEqual(e["generated_items"].ToObject<int[]>()),label+" items actual="+JObject.FromObject(a)+" expected="+e);
        }
        private static void Need(bool ok,string text){if(!ok)throw new InvalidOperationException(text);}
    }
}
