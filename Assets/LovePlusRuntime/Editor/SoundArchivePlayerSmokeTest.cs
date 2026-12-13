using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SoundArchivePlayerSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/sound_archive_player_native.json"));
            var checks = 0;
            foreach (var archive in doc["archives"])
            foreach (var row in archive["rows"])
            {
                Require(LovePlusSoundArchivePlayerRules.TryGet((uint)row["selector"], out var binding), "Archive binding missing.");
                Require(binding.Player == ((int)archive["archive"] << 24 | (int)row["player"]) &&
                    binding.Capacity == (int)row["capacity"] && binding.Priority == Math.Min(127, (int)row["priority"]),
                    "Archive player/priority changed.");
                checks++;
            }
            foreach (var row in doc["cases"])
            {
                var live = new List<(int id, int priority)>();
                var index = 0;
                foreach (var step in row["steps"])
                {
                    var priority = Math.Min(127, (int)step["priority"]);
                    var capacity = (int)row["capacity"];
                    var admitted = LovePlusSoundArchivePlayerRules.CanAdmit(capacity, live.Count,
                        live.Count == 0 ? 0 : live[0].priority, priority);
                    Require(admitted == ((int)step["can_admit"] != 0) && admitted == ((int)step["result"] != 0), "Original admission differs.");
                    var stopped = new List<int>();
                    if (admitted)
                    {
                        while (live.Count >= capacity) { stopped.Add(live[0].id); live.RemoveAt(0); }
                        live.Add((index, priority));
                        live = live.OrderBy(x => x.priority).ThenBy(x => x.id).ToList();
                    }
                    Require(stopped.SequenceEqual(step["stopped"].Values<int>()) && live.Select(x => x.id).SequenceEqual(step["order"].Values<int>()),
                        "Original replacement order differs.");
                    index++; checks++;
                }
            }
            Require(!LovePlusSoundArchivePlayerRules.TryGet(0xffffffff, out _), "Unknown selector gained a player.");
            RunSink();
            Debug.Log($"LOVEPLUS_ARCHIVE_PLAYER_OK: {checks} archive/native comparisons and actual native10->21 replacement");
        }

        public static void RunSink()
        {
            var root = new GameObject("Archive sound player isolated QA");
            try
            {
                var sink = root.AddComponent<UnityScenarioAudioSink>();
                var document = LovePlusAudioDocument.FromJson(LovePlus.Content.LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_audio_v1").text);
                sink.Initialize(document, null);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, audio: sink));
                void Call(uint selector) => Require(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(10, selector))) ==
                    ScenarioRuntimeStatus.Completed, "Actual sound producer failed.");
                Call(0x010005b9);
                var groups = (IDictionary)typeof(UnityScenarioAudioSink).GetField("groups", Private).GetValue(sink);
                var old = ((IList)groups[ScenarioAudioBus.SoundEffect])[0];
                Call(0x010005ba);
                Require((bool)old.GetType().GetField("Stopped").GetValue(old), "Original capacity-one player did not replace the looping B9 sound.");
                Require(sink.SoundEffectPool.Slots.Take(2).All(s => s.State == 1), "Driver replacement prematurely cleared the game's SE record.");
                typeof(UnityScenarioAudioSink).GetMethod("Update", Private).Invoke(sink, null);
                Require(sink.SoundEffectPool.Slots[0].State == 0 && sink.SoundEffectPool.Slots[1].State == 1,
                    "Actual manager failed to release only the replaced handle.");
                var ticket = sink.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect);
                Require(!sink.IsComplete(ticket), "Replacing the loop completed the new one-shot wait early.");
                sink.ResetAtPortableBoundary();
                Require(!sink.IsComplete(ticket), "Retirement retained an old wait.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
