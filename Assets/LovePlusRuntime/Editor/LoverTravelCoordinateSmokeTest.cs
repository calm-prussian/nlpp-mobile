using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelCoordinateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var count = Verify(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_TRAVEL_COORDINATE_OK:" + count + " original419320 clothes/hair/accessories, RNG and saved owners.");
        }
        public static int Verify(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusNativeLocationCoordinate.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeFriendLocation.json")));
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_coordinate_native.json")));
            var count = 0;
            foreach (var row in document["rows"])
            {
                var label = "girl="+row["girl"]+" date="+row["date"]+" context="+row["context"];
                var owner = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                owner.casual_descriptor_0c = Descriptor(row["saved"]);
                var relation = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var inventory = new int[0]; var index = 0; var draws = (JArray)row["draws"];
                Func<uint,uint> random = bound =>
                {
                    Need(index < draws.Count && (uint)draws[index][0] == bound, label+" RNG "+index+" bound="+bound+" expected="+draws.ElementAtOrDefault(index));
                    return (uint)draws[index++][1];
                };
                var actual = LovePlusLoverTravelCoordinate.Prepare((uint)row["girl"],(int)row["kind"],(int)row["day"],
                    DateTime.Parse((string)row["date"]),(int)row["trips"],(int)row["personality"],0,owner,relation,
                    inventory.Contains,id=>false,random,1,0,false,
                    row["previous_casual"]?.Type == JTokenType.Null ? null : Descriptor(row["previous_casual"]));
                Need(index == draws.Count,label+" skipped RNG");
                Check(actual.Visible,row["expected"],label);
                Check(actual.Casual,row["casual_after"],label+" saved casual");
                var after = JObject.FromObject(owner);
                foreach(var field in ((JObject)row["after"]).Properties())
                    Need(JToken.DeepEquals(after[field.Name],field.Value),label+" owner "+field.Name+" actual="+after[field.Name]+" expected="+field.Value);
                count++;
            }
            return count;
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
