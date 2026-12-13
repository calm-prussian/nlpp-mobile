#if UNITY_EDITOR
using System;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusRenewalInputLifecycleSmokeTest
    {
        public static void RunFromCommandLine()
        { Debug.Log("LOVEPLUS_RENEWAL_INPUT_LIFECYCLE_PASS: " + Verify()); }

        public static int Verify()
        {
            var root = new GameObject("Renewal input lifecycle verification");
            var adapter = root.AddComponent<UnityRenewalSkinshipInput>();
            var samples = 0;
            var cancellations = 0;
            try
            {
                adapter.Begin(_ => 3, _ => samples++, () => cancellations++);
                var rejected = false;
                try { adapter.FeedEditorSample(false, false, Vector2.zero); }
                catch (InvalidOperationException error)
                { rejected = error.Message == "Editor input ownership has not been selected."; }
                Require(rejected && samples == 0 && adapter.Active,
                    "Unowned editor samples must fail before touching gameplay.");
                adapter.SetEditorSamples(true);
                adapter.FeedEditorSample(false, false, Vector2.zero);
                // A real held desktop button may require one release sample.
                adapter.FeedEditorSample(false, false, Vector2.zero);
                Require(samples > 0, "Explicit editor ownership did not feed the live adapter.");
                adapter.FeedEditorSample(true, false, Vector2.one);
                var beforeLostContact = samples;
                // Android may omit Ended after a tracked finger disappears.
                // Exercise the production Update branch with no hardware touches.
                typeof(UnityRenewalSkinshipInput).GetField("fingerId", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(adapter, 42);
                adapter.SetEditorSamples(false);
                Invoke(adapter, "Update");
                Require(adapter.Active && cancellations == 0,
                    "A lost Android contact must not cancel the scene's input owner.");
                Require(!adapter.Held && !adapter.Pressed && adapter.Region == 0 && adapter.Delta == Vector2.zero,
                    "A cancelled contact retained gesture state.");
                Require(samples == beforeLostContact, "Lost contact synthesized a gameplay sample or release.");
                adapter.SetEditorSamples(true);
                adapter.FeedEditorSample(true, false, Vector2.one);
                Require(samples == beforeLostContact && !adapter.Pressed,
                    "Contact retry was accepted before a neutral frame.");
                adapter.FeedEditorSample(false, false, Vector2.zero);
                adapter.FeedEditorSample(true, false, Vector2.one);
                Require(adapter.Pressed && adapter.Active, "A fresh contact could not retry after cancellation.");
                Invoke(adapter, "OnDisable");
                Require(cancellations == 1 && !adapter.Active,
                    "Disabling an active gameplay input must cancel exactly once.");
                Invoke(adapter, "OnDisable");
                Require(cancellations == 1, "Repeated disable delivered a stale callback.");
                adapter.Begin(_ => 4, _ => samples++, () => cancellations++);
                Invoke(adapter, "OnApplicationQuit");
                Require(!adapter.Active, "Quit retained an active pointer lease.");
                Invoke(adapter, "OnDisable");
                Require(cancellations == 1, "Scene shutdown invoked a gameplay cancellation callback.");
                adapter.FeedEditorSample(true, false, Vector2.zero);
                Require(!adapter.Active, "A stale editor sample reopened the finished lease.");
                return 12;
            }
            finally { adapter.End(); UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Invoke(UnityRenewalSkinshipInput input, string name) =>
            typeof(UnityRenewalSkinshipInput).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(input, null);
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
