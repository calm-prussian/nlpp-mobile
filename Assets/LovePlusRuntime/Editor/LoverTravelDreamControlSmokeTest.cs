using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelDreamControlSmokeTest
    {
        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_travel_dream_control_native.json")));
            var checks = 0;
            foreach (var row in document["rows"])
            {
                var variant = (int)row["variant"];
                var frame = new LovePlusLoverTravelDreamControl.Frame
                {
                    Scene = (byte)row["scene"], State = (byte)(variant == 3 ? 1 : 2),
                    GameRequested = variant == 3, Sliding = variant == 2, Warmed = variant != 0, Shifted = variant == 1,
                    Position = 37, BaseOffset = -120, BackgroundCount = 3, CheekCount = 10, MouthCount = 10,
                    EyebrowCount = 20, EyeCount = 30, GroupedEyes = (variant & 1) != 0
                };
                var calls = new List<(uint, int, int)>();
                var actual = LovePlusLoverTravelDreamControl.Apply(frame, (uint)row["native"], (uint)row["value"], 1,
                    0xdeadbeef, (native, value, slot) => calls.Add((native, value, slot)), () => calls.Add((0x5a273c, 0, 0)));
                var flags = new[] { frame.Ending, frame.GameRequested, frame.Sliding, frame.Warmed, frame.Shifted, frame.Flag6, frame.Flag7 };
                if (!flags.SequenceEqual(row["flags"].Select(value => (int)value != 0)) ||
                    frame.Background != (int)row["background"] || frame.GroupedEyes != (bool)row["grouped"] || actual != (uint)row["result"] ||
                    !new[] { frame.Position, frame.SlideFrom, frame.SlideTarget }.SequenceEqual(row["slide"].Select(value => (int)value)) ||
                    BitConverter.ToUInt32(BitConverter.GetBytes(frame.SlideDuration), 0) != (uint)row["duration_bits"])
                    throw new InvalidOperationException("TripDream control differs from original5a1a8c: " + row);
                var originalCalls = row["calls"].ToArray();
                if (calls.Count != originalCalls.Length) throw new InvalidOperationException("TripDream lost a real renderer/effect update.");
                for (var i = 0; i < calls.Count; i++)
                {
                    var native = Convert.ToUInt32((string)originalCalls[i][0], 16);
                    if (calls[i].Item1 != native) throw new InvalidOperationException("TripDream changed original renderer order.");
                    if (native == 0x5c6ba8 || native == 0x5c70a8 || native == 0x5c71f8 || native == 0x5c7370 || native == 0x5c74a4)
                        if (calls[i].Item2 != unchecked((int)(uint)originalCalls[i][1]) || calls[i].Item3 != unchecked((int)(uint)originalCalls[i][2]))
                            throw new InvalidOperationException("TripDream changed original expression/slot/lipsync.");
                }
                checks++;
            }
            return checks;
        }
        public static void RunFromCommandLine() => Debug.Log("TRAVEL_DREAM_CONTROL_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
    }
}
