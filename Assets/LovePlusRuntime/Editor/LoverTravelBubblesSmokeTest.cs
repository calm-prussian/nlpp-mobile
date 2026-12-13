#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelBubblesSmokeTest
    {
        public static int Verify(string root)
        {
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_bubbles_native.json")));var checks=0;
            foreach(var row in doc["rows"])
            {
                var word=(uint)row["word"];var girl=(int)row["girl"];var draws=new List<uint>();
                var owner=new LovePlusTravelBubbleState(girl,()=>{draws.Add(0);return (word&0x7fffff)*(1f/8388608f);}, false);
                owner.Spawn((int)row["centered"]!=0);
                foreach(var step in row["steps"])
                {
                    var delta=(float)step["delta"];
                    if(delta!=0){draws.Clear();owner.Advance(delta,true,(int)row["dispersing"]!=0);}
                    var particle=owner.Particles[0];var expected=step["state"];
                    var values=new[]{particle.Elapsed,particle.Duration,particle.X,particle.Y,particle.Z,particle.Scale,1f,1f,1f,particle.Alpha};
                    var motion=new[]{particle.DirectionX,particle.DirectionY,particle.Speed};
                    if(particle.Dispersed!=((int)expected["dispersed"]!=0) || owner.Cursor!=(int)expected["cursor"] || particle.Active!=((int)expected["active"]!=0) ||
                        !draws.SequenceEqual(step["draws"].ToObject<uint[]>()))throw new InvalidOperationException("Bubble state/RNG differs "+row);
                    Compare(values,expected["values"].ToObject<float[]>());Compare(motion,expected["motion"].ToObject<float[]>());
                    Compare(new[]{owner.Timer,owner.Opacity,owner.Delay},expected["clocks"].ToObject<float[]>());
                    checks++;
                }
            }
            return checks;
        }
        private static void Compare(float[] actual,float[] expected)
        { for(var i=0;i<actual.Length;i++)if(Math.Abs(actual[i]-expected[i])>1e-4f)throw new InvalidOperationException("Bubble float"+i+" "+actual[i]+" != "+expected[i]); }
        public static void RunFromCommandLine()=>UnityEngine.Debug.Log("TRAVEL_BUBBLES_PASS checks="+Verify(Directory.GetCurrentDirectory()));
    }
}
#endif
