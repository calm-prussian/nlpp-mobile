using System;
using System.Collections;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusMyroomAudioSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            foreach (var check in new[]
            {
                typeof(LovePlus.Scenario.Editor.FriendModeHomeBgmResolverSmokeTest),
                typeof(LovePlus.Scenario.Editor.FriendModeHomeRoomResolverSmokeTest),
                typeof(LovePlusMyroomUiSmokeTest)
            })
                check.GetMethod("RunAll", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            var host = new GameObject("Myroom audio caller fixture");
            host.SetActive(false);
            var audioHost = new GameObject("Myroom audio sink fixture");
            try
            {
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                var audio = audioHost.AddComponent<UnityScenarioAudioSink>();
                audio.Initialize(LovePlusAudioDocument.FromJson(LovePlus.Content.LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_audio_v1").text), null);
                // No load/save: reproduce the device save's date in an isolated session.
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(
                    Path.Combine(Path.GetTempPath(), "myroom-audio-" + Guid.NewGuid())),
                    localNowProvider: () => new DateTime(2026, 10, 12, 8, 0, 0));
                typeof(LovePlusDemoBootstrap).GetField("persistentSession", Private).SetValue(bootstrap, session);
                typeof(LovePlusDemoBootstrap).GetField("audioPresentation", Private).SetValue(bootstrap, audio);
                var refresh = typeof(LovePlusDemoBootstrap).GetMethod("RefreshHomeBgm", Private);
                var groups = (IDictionary)typeof(UnityScenarioAudioSink).GetField("groups", Private).GetValue(audio);
                var bgm = (IList)groups[ScenarioAudioBus.BackgroundMusic];
                var groupType = typeof(UnityScenarioAudioSink).GetNestedType("PlaybackGroup", BindingFlags.NonPublic);
                var current = Activator.CreateInstance(groupType, true);
                groupType.GetField("Selector").SetValue(current, 0x0100020eu);
                groupType.GetField("PendingLoads").SetValue(current, 2);
                bgm.Add(current);
                refresh.Invoke(bootstrap, null);
                Require(bgm.Count == 1 && !(bool)groupType.GetField("Stopped").GetValue(current),
                    "Returning to Myroom must preserve the pending BGM handle for Day 1 October daytime selector");
                groupType.GetField("PendingLoads").SetValue(current, 0);
                groupType.GetField("HasLoop").SetValue(current, true);
                refresh.Invoke(bootstrap, null);
                Require(bgm.Count == 1 && !(bool)groupType.GetField("Stopped").GetValue(current),
                    "Returning to Myroom must preserve the playing BGM handle");
                // A different song must still replace the previous selection.
                groupType.GetField("Selector").SetValue(current, 0x01000217u);
                refresh.Invoke(bootstrap, null);
                Require((bool)groupType.GetField("Stopped").GetValue(current) && bgm.Count == 2 &&
                    (uint)groupType.GetField("Selector").GetValue(bgm[1]) == 0x0100020eu,
                    "Changing from night to daytime must start the new selection");
                Debug.Log("LOVEPLUS_MYROOM_AUDIO_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(audioHost);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
