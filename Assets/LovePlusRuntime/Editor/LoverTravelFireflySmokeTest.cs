#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelFireflySmokeTest
    {
        public static int Verify(string root)
        {
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_firefly_native.json")));var checks=0;
            foreach(var row in doc["rows"])
            {
                var word=(uint)row["word"];var position=(int)row["position"];var draws=new List<uint>();
                var owner=new LovePlusTravelFireflyState(bound=>{draws.Add(bound);return word%bound;},()=>{draws.Add(0);return (word&0x7fffff)*(1f/8388608f);});
                owner.Spawn(position);
                foreach(var step in row["steps"])
                {
                    var delta=(float)step["delta"];
                    if(delta!=0){draws.Clear();owner.Advance(delta,position);}
                    var particle=owner.Particles[0];var expected=step["state"];
                    var values=new[]{particle.Elapsed,particle.Duration,particle.X,particle.Y,particle.Z,particle.Scale,1f,1f,1f,particle.Alpha};
                    var motion=new[]{particle.Angle,particle.Speed,particle.AngularSpeed};
                    if(owner.Cursor!=(int)expected["cursor"] || particle.Active!=((int)expected["active"]!=0) ||
                        !draws.SequenceEqual(step["draws"].ToObject<uint[]>()))throw new InvalidOperationException("Firefly state/RNG differs "+row);
                    Compare(values,expected["values"].ToObject<float[]>());Compare(motion,expected["motion"].ToObject<float[]>());
                    if(Math.Abs(owner.Timer-(float)expected["timer"])>1e-6)throw new InvalidOperationException("Firefly timer differs.");
                    checks++;
                }
            }
            return checks;
        }
        private static void Compare(float[] actual,float[] expected)
        { for(var i=0;i<actual.Length;i++)if(Math.Abs(actual[i]-expected[i])>1e-4f)throw new InvalidOperationException("Firefly float"+i+" "+actual[i]+" != "+expected[i]); }
        public static void RunFromCommandLine()=>UnityEngine.Debug.Log("TRAVEL_FIREFLY_PASS checks="+Verify(Directory.GetCurrentDirectory()));
    }
}
#endif
