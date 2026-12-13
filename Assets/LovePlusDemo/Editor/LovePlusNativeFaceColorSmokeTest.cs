using System;
using System.IO;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeFaceColorSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var count = 0;
            foreach (var sequence in JArray.Parse(File.ReadAllText("build/native-motion/face-color-fixtures.json")))
            {
                var state = new LovePlusNativeFaceColorState();
                foreach (var step in sequence)
                {
                    if (step["face"].Type != JTokenType.Null)
                        state.SetFace((uint)step["face"], (float)step["strength"], (float)step["blend"]);
                    state.Tick((float)step["milliseconds"]);
                    var native = step["expected"];
                    var values = new[] { state.Elapsed, state.Duration, state.Target, state.Start, state.Current };
                    var offsets = new[] { 0, 1, 2, 3, 5 };
                    for (var i = 0; i < values.Length; i++)
                        if (Math.Abs(values[i] - (float)native["state"][offsets[i]]) > .00001f)
                            throw new InvalidOperationException($"Native cheek state mismatch: sample={count}, field={offsets[i]}, actual={values[i]}, expected={native}");
                    for (var channel = 0; channel < 4; channel++)
                        if (Math.Abs(state.Constant[channel] * 255 - (int)native["rgba"][channel]) > .0001f)
                            throw new InvalidOperationException($"Native cheek RGBA8 mismatch: sample={count}, actual={state.Constant}, expected={native}");
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_FACE_COLOR_OK: samples=" + count);
            VerifyLockAndPalette();
        }

        private static void VerifyLockAndPalette()
        {
            var state = new LovePlusNativeFaceColorState();
            var lockMethod = typeof(LovePlusNativeFaceColorState).GetMethod("LockStrength");
            var unlockMethod = typeof(LovePlusNativeFaceColorState).GetMethod("UnlockStrength");
            if (lockMethod == null || unlockMethod == null)
                throw new InvalidOperationException("Native explicit cheek lock/unlock is not implemented");
            lockMethod.Invoke(state, new object[] { .75f, 100f });
            state.Tick(50);
            if (!state.Locked || Math.Abs(state.Current - .425f) > .000001f)
                throw new InvalidOperationException("Native explicit cheek lock midpoint mismatch");
            state.SetFace(1);
            if (state.Elapsed != 50 || state.Target != .75f)
                throw new InvalidOperationException("Regular face request changed a locked cheek owner");
            unlockMethod.Invoke(state, null);
            if (state.Locked || state.Elapsed != 50 || state.Target != .75f)
                throw new InvalidOperationException("Unlock reset the native cheek transition");
            state.ColorMode = 6;
            state.ColorMode = 7;
            if (state.ColorMode != 6)
                throw new InvalidOperationException("Invalid native palette request discarded the previous weekday");
            state.SetFace(1, .5f, 100);
            if (Math.Abs(state.Start - .425f) > .000001f)
                throw new InvalidOperationException("Unlocked face did not start from the current strength");
            Debug.Log("LOVEPLUS_NATIVE_FACE_LOCK_PALETTE_OK");
        }
    }
}
