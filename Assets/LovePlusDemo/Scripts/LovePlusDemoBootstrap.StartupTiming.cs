using System;
using System.Globalization;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private Action<string, double> startupTimingListener;

        private void EnableStartupTiming()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Explicit read-only diagnostics are safe in the release profile too.
            if (startupTimingListener != null) return;
            using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
            {
                if (!intent.Call<bool>("getBooleanExtra", "loveplus.startup_timing", false)) return;
                intent.Call("removeExtra", "loveplus.startup_timing");
            }
            startupTimingListener = (phase, milliseconds) =>
            {
                if (phase.StartsWith("startup/", StringComparison.Ordinal))
                    Debug.Log("LOVEPLUS_STARTUP_TIMING: " + phase + " ms=" +
                        milliseconds.ToString("F1", CultureInfo.InvariantCulture));
            };
            LovePlusModelLoadTiming.Sampled += startupTimingListener;
#endif
        }
    }
}
