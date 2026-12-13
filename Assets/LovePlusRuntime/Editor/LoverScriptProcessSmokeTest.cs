using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverScriptProcessSmokeTest
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_script_process_native.json"));
            foreach (var row in document["camera"])
            {
                var callbackCount = 0;
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"],
                    refreshCamera: value => callbackCount++);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                process.Configure(registry);
                var game = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                Execute(new ScenarioRuntime(game, registry), Call(522, row["arguments"].ToObject<uint[]>()));
                Require(process.CameraInterrupt == ((int)row["after"] != 0) &&
                    callbackCount == ((int)row["replay"] == 0 && row["arguments"].Any() ? 1 : 0) &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "Camera interrupt process/gate " + row);
            }
            foreach (var row in document["cases"])
            {
                var owner = (bool)row["owner"] ? new Owner() : null;
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"], owner);
                if ((int)row["interrupt"] != 0) process.InitializeInterrupt(false, 0, false);
                process.SetSituation((uint)row["situation"]);
                owner?.Calls.Clear();
                var registry = LovePlusNativeCommands.CreateDefault(owner);
                process.Configure(registry);
                var game = new ScenarioGameState();
                var runtime = new ScenarioRuntime(game, registry);
                var result = Execute(runtime, Call((int)row["native"], row["arguments"].ToObject<uint[]>()));
                Require(process.Situation == (uint)row["after_situation"] &&
                    process.Interrupt == (int)row["after_interrupt"], "Process mutation " + row);
                var native = (int)row["native"];
                if (native == 215 || native == 523 || native == 524)
                    Require(result == (uint)row["result"], "Process result " + row);
                Require((owner?.Auto ?? 77) == (int)row["after_auto"], "519 TalkWindow ownership " + row);
                Require((owner?.Calls ?? new List<string>()).SequenceEqual(
                    row["calls"].Select(c => (string)c["address"])), "Process owner calls " + row);
            }
            foreach (var row in document["situations"])
            {
                var process = new LovePlusLoverScriptProcessState();
                process.ResolveSituation((int)row["background"], row["model"].Type == JTokenType.Null ? (int?)null : (int)row["model"]);
                Require(process.Situation == (uint)row["result"], "Situation producer " + row);
            }
            foreach (var row in document["initializers"])
            {
                var owner = (bool)row["owner"] ? new Owner() : null;
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"], owner);
                if ((int)row["interrupt"] != 0) process.InitializeInterrupt(false, 0, false);
                owner?.Calls.Clear();
                process.InitializeInterrupt((bool)row["prohibited"], (sbyte)row["limit"], (bool)row["special_exit"]);
                Require(process.Interrupt == (int)row["result"], "Interrupt initializer " + row);
                Require((owner?.Calls ?? new List<string>()).SequenceEqual(
                    row["calls"].Select(c => (string)c["address"])), "Initializer owner calls " + row);
                var disabled = row["calls"].FirstOrDefault(c => (string)c["address"] == "005792cc");
                if (disabled != null) Require(owner.SpecialExit == ((int)disabled["argument"] != 0), "Special exit " + row);
            }
            foreach (var row in document["legacy_situations"])
            {
                var owner = (bool)row["present"] && (bool)row["owner"]
                    ? new Owner { HasSkinshipChild = (bool)row["child"] } : null;
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"], owner);
                process.SetSituation(3);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                process.Configure(registry);
                var result = Execute(new ScenarioRuntime(new ScenarioGameState(), registry), Call(238, row["arguments"].ToObject<uint[]>()));
                Require(result == (uint)row["result"] && process.Situation == (uint)row["process_situation"] &&
                    (owner?.SkinshipSituation ?? 77) == (int)row["skinship_situation"], "Distinct238 owner " + row);
            }
            var boot = JObject.Parse(File.ReadAllText("tools/data/lover_kiss_boot_mode_native.json"));
            foreach (var row in boot["cases"])
            {
                Require(LovePlusLoverKissBootMode.Resolve((bool)row["owner"],
                    row["phase"].Type == JTokenType.Null ? (uint?)null : (uint)row["phase"],
                    row["stage"].Type == JTokenType.Null ? (uint?)null : (uint)row["stage"]) == (uint)row["result"],
                    "Kiss boot-mode phase/date owner " + row);
            }
            foreach (var row in boot["points"])
            {
                var result = (bool)row["owner"] && (bool)row["child"]
                    ? LovePlusLoverSkinshipModePoints.Read((uint)row["selector"], (short)row["first"],
                        (short)row["second"], (sbyte)row["signed"], (bool)row["skill24"]) : 0;
                Require(result == (int)row["result"], "Native796 mode-point width/skill " + row);
            }
            var absentRegistry = LovePlusNativeCommands.CreateDefault(null);
            new LovePlusLoverScriptProcessState().Configure(absentRegistry);
            Require(Execute(new ScenarioRuntime(new ScenarioGameState(), absentRegistry), Call(241)) == 0,
                "Original zero-arity241 accumulator without interaction owner");
            Require(Execute(new ScenarioRuntime(new ScenarioGameState(), absentRegistry), Call(796, 4)) == 0,
                "Native796 fabricated points without an interaction owner");
            VerifyBackgroundFlagQueries();
            // A separate DatePlay gets a new owner; a prior214 does not leak.
            var previous = new LovePlusLoverScriptProcessState(); previous.SetSituation(3);
            Require(new LovePlusLoverScriptProcessState().Situation == 0, "Process state leaked between dates");
            Debug.Log("LOVEPLUS_LOVER_SCRIPT_PROCESS_OK: " + document["cases"].Count() + " native calls," +
                document["situations"].Count() + " situation producers," + document["initializers"].Count() +
                " interrupt initializers," + document["legacy_situations"].Count() + " third-dispatcher238 cases;602 kiss boot modes;" +
                boot["points"].Count() + " mode point reads; " + document["camera"].Count() + " camera request writes");
        }

        private static void VerifyBackgroundFlagQueries()
        {
            const uint period = 0x12345678u, season = 0xfedcba98u;
            var game = new ScenarioGameState();
            foreach (var function in new uint[] { 63, 128, 1087, 1088 })
                game.WriteNativeValue(0xa5000000u + function * 65537u, function);
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(game, registry);
            var snapshot = JsonConvert.SerializeObject(game.CaptureSnapshot());
            Require(Execute(runtime, Call(1087)) == 0 && Execute(runtime, Call(1088, 1)) == 0,
                "Absent background process used stale player values");

            var process = new LovePlusLoverScriptProcessState();
            runtime.LoverScriptProcess = process;
            Execute(runtime, Call(55, season, period, 36));
            Require(Execute(runtime, Call(1087)) == period && Execute(runtime, Call(1088, 4, 6, 8)) == season,
                "Background queries did not read the raw native55 masks from the runtime process");
            process.Configure(registry);
            Require(Execute(runtime, Call(1087, 1)) == period && Execute(runtime, Call(1088)) == season,
                "Configured process returned different background masks");
            Require(JsonConvert.SerializeObject(game.CaptureSnapshot()) == snapshot,
                "Background query or setter wrote player save state");
            Debug.Log("LOVEPLUS_BACKGROUND_FLAG_QUERIES_OK");
        }

        private sealed class Owner : LovePlusLoverScriptProcessState.IInteractionOwner,
            IScenarioPresentationSink, IScenarioMessageAutoSink
        {
            public readonly List<string> Calls = new List<string>();
            public int Auto = 77;
            public bool SpecialExit;
            public bool HasSkinshipChild;
            public sbyte SkinshipSituation = 77;
            public void SetSituation(uint situation) => Calls.Add("0057887c");
            public void InitializeInterrupt()
            {
                Calls.Add("005789dc"); Calls.Add("00578788"); Calls.Add("00579674");
            }
            public void EnableInterrupt(bool? secondArgument)
            {
                Calls.Add("005789dc"); Calls.Add("00579674");
                if (secondArgument.HasValue) Calls.Add("005794a4");
            }
            public void DisableInterrupt(bool specialExit) { SpecialExit = specialExit; Calls.Add("005792cc"); }
            public uint ChangeSkinshipSituation(sbyte situation)
            {
                if (!HasSkinshipChild) return 0;
                SkinshipSituation = situation;
                return 1;
            }
            public uint ReadKissBootMode() => throw new NotSupportedException("No kiss phase owner in this fixture.");
            public int ReadModePoint(byte mode) => throw new NotSupportedException("No mode point owner in this fixture.");
            public void SetForceAutoMessage(bool enabled) { Auto = enabled ? 1 : 0; Calls.Add("0023c7e4"); }
            public void PlayVoice(uint voiceId) { }
            public void PlayMotion(uint selector, bool queued) { }
            public void SetFace(uint selector, bool queued) { }
            public void SetBackground(uint selector) { }
            public void ShowDialogue(SceneDialogueLine line) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
