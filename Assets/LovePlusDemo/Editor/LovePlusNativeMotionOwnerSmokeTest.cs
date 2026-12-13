using System;
using System.IO;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeMotionOwnerSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var count = 0;
            foreach (var sequence in JArray.Parse(File.ReadAllText("build/native-motion/owner-fixtures.json")))
            {
                var state = new LovePlusNativeMotionOwnerState((int)sequence["mode"], phase => 10,
                    (int)sequence["phase"], (float)sequence["frame"]);
                state.BeginBlend((float)sequence["blend"], 7, 3.75f);
                foreach (var step in sequence["steps"])
                {
                    if ((bool)step["release"]) state.ReleasePhase();
                    state.Tick((float)step["milliseconds"]);
                    var expected = step["expected"];
                    void Check(bool valid, string field)
                    {
                        if (!valid) throw new InvalidOperationException($"Native owner {count} {field}: " + expected);
                    }
                    Check(state.Phase == ((int)expected["resource"] & 0xffff), "phase");
                    Check(state.Kind == (int)expected["kind"], "kind");
                    Check(state.Release == (bool)expected["release"], "release");
                    Check(state.Ended == (bool)expected["ended"], "ended");
                    Check(state.Blending == (bool)expected["blending"], "blend");
                    Check(state.Complete == (bool)expected["complete"], "complete");
                    var descriptor = expected["descriptor"];
                    Check(Math.Abs(state.Frame - (float)descriptor["first"]["frame"]) < .00001f, "frame " + state.Frame);
                    Check(state.Flags == (uint)descriptor["first"]["flags"], $"flags actual={state.Flags} frame={state.Frame:R}");
                    Check(Math.Abs(state.PreviousFrame - (float)descriptor["second"]["frame"]) < .00001f, "previous frame");
                    Check(state.PreviousFlags == (uint)descriptor["second"]["flags"], "previous flags");
                    Check(Math.Abs(state.PreviousWeight - (float)descriptor["weight"]) < .00001f, "weight");
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_MOTION_OWNER_OK: " + count);
            CheckManager();
            var faces = JArray.Parse(File.ReadAllText("build/native-motion/face-start-fixtures.json"));
            foreach (var row in faces)
            {
                var actual = LovePlusNativeMotionCatalog.StartFace(new LovePlusMotionTargetData
                    { option_raw_u16 = (int)row["option"] }, (uint?)row["explicit"]);
                var expected = row["expected"].Type == JTokenType.Null ? (uint?)null : (uint)row["expected"][0];
                if (actual != expected) throw new InvalidOperationException("Original motion-start face priority: " + row);
            }
            Debug.Log("LOVEPLUS_NATIVE_MOTION_FACE_OK: " + faces.Count);
        }

        private static void CheckManager()
        {
            var count = 0;
            foreach (var sequence in JArray.Parse(File.ReadAllText("build/native-motion/manager-fixtures.json")))
            {
                var mode = (int)sequence["mode"];
                var owner = new LovePlusNativeMotionOwnerState(mode, phase => 10,
                    mode == 3 || mode == 4 ? 2 : 1, 9.75f);
                var manager = new LovePlusNativeMotionManagerState(maximum => 123)
                {
                    WaitLocked = (bool)sequence["locked"], AutoReturn = (bool)sequence["auto_return"]
                };
                manager.Select(1, (bool)sequence["auto_idle"]);
                var queued = false;
                var slotWait = 0;
                foreach (var step in sequence["steps"])
                {
                    if ((bool)step["queued"])
                    {
                        queued = true;
                        slotWait = (int)sequence["wait"];
                        manager.Queue(slotWait);
                    }
                    var expected = step["expected"];
                    var dispatch = manager.Tick((int)step["milliseconds"], owner, (bool)step["pending"]);
                    uint? requested = null;
                    if (dispatch)
                    {
                        requested = queued ? 77u : manager.AutoReturn ? manager.StandbySelector : (uint?)null;
                        if (!queued && manager.AutoReturn) manager.ReturnToStandby();
                        queued = false;
                        // The consumed slot retains its wait field. This seam
                        // stops before the asynchronous new-resource start.
                        manager.StartedQueued(slotWait);
                    }
                    if (requested != (uint?)expected["requested"] || manager.WaitMilliseconds != (int)expected["wait"] ||
                        manager.WaitElapsed != (int)expected["elapsed"] || manager.IdleElapsed != (int)expected["idle_elapsed"] ||
                        owner.Release != (bool)expected["release"])
                        throw new InvalidOperationException($"Native manager {count}: " + expected);
                    owner.Tick(Math.Min((float)step["milliseconds"], 66.66667f));
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_MOTION_MANAGER_OK: " + count);
        }
    }
}
