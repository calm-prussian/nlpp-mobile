#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelDreamFaceSmokeTest
    {
        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_travel_dream_face_native.json")));
            var count = 0;
            foreach (JObject row in document["rows"])
            {
                var bounds = new List<uint>();
                var random = (uint?)row["random"] ?? 0;
                var face = new LovePlusTravelDreamFaceState(limit => { bounds.Add(limit); return random % limit; });
                var kind = (string)row["kind"];
                var calls = new JArray();
                if (kind == "constructor")
                {
                    Require(JToken.DeepEquals(new JArray(face.Eyes.Select(eye => eye.Countdown)), row["counters"]) &&
                        JToken.DeepEquals(new JArray(bounds), row["bounds"]) && face.UsePhonemes == (bool)row["phoneme"], "constructor");
                }
                else if (kind == "eye")
                {
                    bounds.Clear(); var eye = face.Eyes[0];
                    eye.Countdown = (int)row["blink"]; eye.DoubleBlink = (bool)row["doubled"];
                    eye.PendingFirst = (int)row["pending"]; eye.PendingSecond = 8; eye.PendingLast = 6;
                    var frame = 17;
                    face.TickEye(0, (bool)row["finished"], act => calls.Add(new JArray("0x378094",act)),
                        act => calls.Add(new JArray("0x3783b8",act)), () => frame = 0);
                    Require(eye.Countdown == (int)row["next_blink"] && eye.DoubleBlink == (bool)row["next_doubled"] &&
                        frame == (int)row["frame"] && JToken.DeepEquals(new JArray(eye.PendingFirst,eye.PendingSecond,eye.PendingLast),row["next_pending"]) &&
                        JToken.DeepEquals(new JArray(bounds),row["bounds"]) && JToken.DeepEquals(calls,row["calls"]), "eye " + row);
                }
                else if (kind == "mouth")
                {
                    var flags = (int)row["flags"]; var act = (int)row["act"]; var frozen = false;
                    var mouth = new LovePlusTravelDreamFaceState.Mouth { Enabled = (flags & 4) != 0, MissingPhonemeTicks = (int)row["ticks"] };
                    face.TickMouth(mouth, act, true, (flags & 1) != 0, (flags & 2) != 0 ? 4 : 0, 1,
                        (int)row["phoneme"], next => { act=next;calls.Add(new JArray("0x378094",next)); },
                        frame => { frozen=true;calls.Add(new JArray("0x37811c",(double)frame)); });
                    Require(act == (int)row["next_act"] && frozen == (bool)row["frozen"] &&
                        mouth.MissingPhonemeTicks == (int)row["next_ticks"] && mouth.FallbackCursor == (int)row["fallback"] &&
                        JToken.DeepEquals(calls,row["calls"]), "mouth " + row);
                }
                else throw new InvalidDataException(kind);
                count++;
            }
            return count;
        }
        public static void RunFromCommandLine() => UnityEngine.Debug.Log("TripDream face native cases=" + Verify(Directory.GetCurrentDirectory()));
        private static void Require(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
    }
}
#endif
