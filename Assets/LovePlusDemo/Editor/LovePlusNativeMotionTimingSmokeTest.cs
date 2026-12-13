using System;
using System.IO;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeMotionTimingSmokeTest
    {
        public static void RunFromCommandLine()
        {
            CheckRuntimeClock();
            var normal = new LovePlusMotionPlaybackRequest(45, new uint[] { 250, 120, 45 });
            Require(normal.StartDelayMilliseconds == 250 && normal.BlendMilliseconds == 120, "motion ABI");
            var next = new LovePlusMotionPlaybackRequest(45, new uint[] { 120, 250, 45 }, true);
            Require(next.StartDelayMilliseconds == 0 && next.BlendMilliseconds == 120 &&
                next.PostTransitionWaitMilliseconds == 250, "nextMotion ABI");
            var defaults = new LovePlusMotionPlaybackRequest(45, new uint[] { uint.MaxValue, uint.MaxValue, 45 }, true);
            Require(defaults.BlendMilliseconds == 1000 && defaults.PostTransitionWaitMilliseconds == 500, "next defaults");
            var queue = new LovePlusMotionPlaybackQueue();
            queue.Request(1, null, false);
            queue.Request(2, null, true);
            queue.Request(3, null, true);
            Require(queue.CurrentSelector == 1 && queue.CompleteCurrent().Selector == 3 &&
                queue.CompleteCurrent() == null, "next must replace, not append");
            var fixtures = JArray.Parse(File.ReadAllText("build/native-motion/rotation-fixtures.json"));
            foreach (var fixture in fixtures)
            {
                Quaternion Read(string key)
                {
                    var value = fixture[key].ToObject<float[]>();
                    return new Quaternion(value[0], value[1], value[2], value[3]);
                }
                var actual = LovePlusNativePoseBlend.Rotation(Read("first"), Read("second"), (float)fixture["weight"]);
                var expected = Read("expected");
                for (var c = 0; c < 4; c++) Require(Mathf.Abs(actual[c] - expected[c]) < .00001f, "ARM quaternion blend");
            }
            Debug.Log("LOVEPLUS_NATIVE_MOTION_TIMING_OK: ABI, replacement, " + fixtures.Count + " ARM rotations");
            var clocks = JArray.Parse(File.ReadAllText("build/native-motion/clock-fixtures.json"));
            foreach (var fixture in clocks)
            {
                var frame = (float)fixture["frame"];
                var flags = (uint)fixture["flags"];
                var ended = LovePlusNativeMotionTiming.StepClock(ref frame, (int)fixture["duration"],
                    (float)fixture["speed"], (float)fixture["delta_frames"], ref flags, (int)fixture["mode"]);
                var expected = fixture["expected"];
                Require(Mathf.Abs(frame - (float)expected["frame"]) < .00001f &&
                    flags == (uint)expected["flags"] && ended == (bool)expected["ended"],
                    "ARM clock: " + fixture.ToString(Newtonsoft.Json.Formatting.None));
            }
            Debug.Log("LOVEPLUS_NATIVE_MOTION_CLOCK_OK: " + clocks.Count);
        }

        private static void CheckRuntimeClock()
        {
            byte[] EmptyMot(int duration)
            {
                using (var stream = new MemoryStream())
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(new byte[] { 77, 79, 84, 32 });
                    writer.Write(0);
                    writer.Write(0);
                    writer.Write(28);
                    writer.Write(duration);
                    writer.Write(0);
                    writer.Write(0);
                    return stream.ToArray();
                }
            }
            var entry = new LovePlusAnimationPackEntry { format = "MOT" };
            using (var player = LovePlusAnimationRuntimePlayer.Create(entry, EmptyMot(10)))
            {
                player.Loop = false;
                player.Tick(10f / 30f);
                Require(!player.IsPlaying && Mathf.Abs(player.CurrentFrame - 10f) < .00001f,
                    "ARM clock must finish at equality, not one frame later");
            }
            using (var player = LovePlusAnimationRuntimePlayer.Create(entry, EmptyMot(10)))
            {
                player.Tick(12.25f / 30f);
                Require(player.IsPlaying && player.CurrentFrame == 0f,
                    "ARM looping clock resets to zero instead of carrying modulo remainder");
            }
        }

        private static void Require(bool value, string reason)
        {
            if (!value) throw new InvalidOperationException(reason);
        }
    }
}
