using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SubMenuNormalizeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var checks = 0;
            foreach (var replay in new byte[] { 0, 1, 2, 3, 255 })
            foreach (var present in new[] { false, true })
            foreach (var arguments in new[] { new uint[0], new uint[] { 19 }, new uint[] { 17, 19, 23 } })
            {
                var screen = new Screen();
                var commands = LovePlusNativeCommands.CreateDefault(null, screen: screen);
                var state = new ScenarioGameState(); var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = present ? new LovePlusLoverScriptProcessState(replay) : null };
                var result = LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1061, arguments));
                Need(result == arguments.Length && screen.Modes.Count == (present ? 1 : 0) &&
                    (!present || screen.Modes[0] == (replay == 0 ? 1u : 4u)) &&
                    before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "1061 mode/arity/presence or save boundary differs.");
                checks++;
            }
            var root = new GameObject("Submenu normalization QA");
            try
            {
                var canvas = root.AddComponent<Canvas>();
                var sink = root.AddComponent<UnityScenarioScreenSink>(); sink.Initialize(canvas);
                sink.PushSubMenu(9);
                var vm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, screen: sink))
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState(0), RejectGenericPortableCommands = true };
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1061));
                Need(sink.SubMenuDepth == 2 && sink.CurrentSubMenu == 1 && sink.PopSubMenu() == 1 && sink.CurrentSubMenu == 9,
                    "Normalization erased the prior submenu or failed to publish the original mode.");
                uint Run(int id, params uint[] args) =>
                    LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(id, args));
                Need(Run(1015) == 0 && sink.SubMenuDepth == 1, "Empty push changed the layer.");
                Need(Run(1015, 12, 0x108) == 2 && sink.CurrentSubMenu == 8 && !sink.AllowsStoryCamera,
                    "Push lost the last low byte, argc, or camera mask.");
                Need(Run(390, 1) == 1 && sink.ShowsCostumeSkip, "390 failed to select the costume arrow layer.");
                Need(Run(1015, 1) == 1 && sink.AllowsStoryCamera && !sink.ShowsCostumeSkip,
                    "A covering layer retained the underlying skip arrow.");
                Need(Run(1016, 7, 11) == 2 && sink.ShowsCostumeSkip, "Pop returned a mode or lost the prior mask.");
                Need(Run(390, 0) == 1 && sink.CurrentSubMenu == 8 && !sink.ShowsCostumeSkip,
                    "Closing the costume arrow did not restore the original layer.");
                Need(Run(1016) == 0 && sink.CurrentSubMenu == 9, "Zero-argument pop returned a mode.");
                sink.ResetAtPortableBoundary(); Need(sink.SubMenuDepth == 0, "Portable exit retained a submenu.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("LOVEPLUS_SUBMENU_NORMALIZE_OK cases=" + checks + " actual-registry/mode/arity/presence/no-save/Unity-stack/exit");
        }
        private static void Need(bool value, string message) { if (!value) throw new Exception(message); }
        private sealed class Screen : IScenarioScreenSink, IScenarioNormalizedSubMenuSink
        {
            public readonly List<uint> Modes = new List<uint>();
            public void NormalizeSubMenu(uint mode) => Modes.Add(mode);
            public void Fade(bool fadeOut, uint mode, uint duration) => throw new Exception("Unexpected fade.");
            public void PushSubMenu(uint mode) => throw new Exception("Unexpected generic push.");
            public uint? PopSubMenu() => throw new Exception("Unexpected pop.");
        }
    }
}
