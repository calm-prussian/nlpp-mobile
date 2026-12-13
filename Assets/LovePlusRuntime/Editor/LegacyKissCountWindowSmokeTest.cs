using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class LegacyKissCountWindowSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var count=Verify();
            using(var assets=new LovePlus.Demo.LovePlusRenewalResourceAssets())
                foreach(var group in new[]{6,8,7}){assets.LoadEffectGroup(group);if(!assets.IsEffectGroupLoaded(group))throw new Exception("TaskBB group did not load: "+group);count++;}
            foreach(var name in new[]{"GaugeBaseEmpty","GaugePartsBeginning","GaugePartsEnd","GaugePartsJoint","HeadTxt","HeartOff","HeartOn"})
            {
                var texture=LovePlus.Content.LovePlusResources.Load<UnityEngine.Texture2D>("LovePlusDemo/UI/LegacyKissCount/"+name);
                if(texture==null||texture.width<1||texture.height<1)throw new Exception("TaskBB texture unavailable: "+name);count++;
            }
            UnityEngine.Debug.Log("LegacyKissCountWindowSmokeTest PASS " + count);
        }
        public static int Verify()
        {
            var d = JObject.Parse(File.ReadAllText("tools/data/legacy_kiss_count_window_native.json")); var checks = 0;
            foreach (var r in d["updates"])
            {
                var s = new LovePlusLegacyKissCountWindow((ushort)r["current"], (ushort)r["target"], 2, 1); s.Tick(16); Check(s, r["after"]); checks++;
            }
            foreach (var r in d["fades"])
            {
                var s = new LovePlusLegacyKissCountWindow(0, 0, (byte)r["phase"], (float)r["alpha"]); s.Tick((float)r["age"]); Check(s, r["after"]); checks++;
            }
            foreach (var r in d["targets"])
            {
                var s = new LovePlusLegacyKissCountWindow(0, 0, (byte)r["phase"], (float)r["alpha"]); s.SetTarget((ushort)r["target"]); Check(s, r["after"]); checks++;
            }
            return checks;
        }
        private static void Check(LovePlusLegacyKissCountWindow s, JToken n)
        {
            if(s.Current!=(ushort)n["current"] || s.Target!=(ushort)n["target"] || s.Phase!=(byte)n["phase"] || Math.Abs(s.Alpha-(float)n["alpha"])>1e-6 || s.Flip!=(byte)n["flip"] || s.FlipEnabled!=((int)n["enabled"]!=0) || Math.Abs(s.GaugeWidth-(float)n["width"])>1e-5 || Math.Abs(s.EndX-(float)n["endX"])>1e-5)
                throw new Exception("Original TaskBB differs: " + n + " actual=" + s.Current + "," + s.Target + "," + s.Phase + "," + s.Alpha + "," + s.Flip);
        }
    }
}
