#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelOvernightScriptSmokeTest
    {
        internal static int Verify(string content, string presentation = null)
        {
            var scan = LovePlusExternalContentScanner.Scan(content);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var count = 0;
            var ids = new HashSet<long>();
            var voiceTables = presentation == null ? null : JObject.Parse(File.ReadAllText(presentation))["voices"];
            for (var girl = 0; girl < 3; girl++)
            {
                for (uint distance = 0; distance < 3; distance++)
                {
                    Run(LovePlusLoverTravelOvernight.OpeningToken(girl, 1, distance), 6, distance);
                    count++;
                }
                for (var kind = 2; kind <= 3; kind++)
                {
                    Run(LovePlusLoverTravelOvernight.OpeningToken(girl, kind, 1), 6, 1);
                    count++;
                }
                for (var reaction = 0; reaction < 6; reaction++)
                {
                    Run(LovePlusLoverTravelOvernight.ReactionToken(girl, reaction), 2, 1);
                    count++;
                }
                for (uint input = 0; input < 3; input++)
                {
                    var state = new LovePlusLoverTravelOvernight(new ScenarioGameState(), girl, 1);
                    state.Begin(new DateTime(2026, 11, 19, 22, 0, 0));
                    var token = state.ApplyTouch(0, (LovePlusLoverTravelOvernight.TouchGesture)input).Token;
                    Run(token, input == 0 ? 1u : input == 1 ? 8u : 3u, input == 1 ? 0u : 1u,
                        requireDialogue: input == 0);
                    count++;
                }
                if (voiceTables == null) continue;
                var voiceSet = voiceTables.Single(entry => (int)entry["girl"] == girl);
                var talkRoute = LovePlusLoverTravelOvernight.TalkScriptToken(girl);
                var routes = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, talkRoute);
                foreach (var voice in voiceSet["rows"].Select(row => (uint)row["id"]).Distinct())
                {
                    Run(talkRoute, 1, voice, requireDialogue: false, preparedRoute: routes);
                    count++;
                }
            }
            Need(new long[] { 431, 432, 438, 442, 444, 445, 446, 459, 460, 461 }.All(ids.Contains),
                "Formal overnight VM cases missed a target opcode: " + string.Join(",", ids.OrderBy(value => value)));
            return count;

            void Run(ulong token, uint result, uint voice, bool requireDialogue = true, LovePlusLoadedScenario preparedRoute = null)
            {
                var loaded = preparedRoute ?? LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                loaded.Presentations.ResetPresentationCursors();
                var sink = new LoverDateMeetingSmokeTest.Presentation();
                var binding = new Binding(result, voice);
                using var commands = new LovePlusTravelOvernightCommands(binding);
                var registry = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: loaded.Presentations);
                commands.Configure(registry);
                registry.CompatibilityFallbackApplied += (_, op) =>
                    throw new InvalidOperationException("Unexpected overnight fallback " + op.FunctionId);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), registry,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts);
                runtime.RejectGenericPortableCommands = true;
                runtime.NativeCommandStarted += ctx => ids.Add(ctx.Operation.function_id);
                var status = runtime.Start(loaded.ScenarioObject, (int)(token & 0xffff));
                for (var frame = 0; frame < 2048 && status == ScenarioRuntimeStatus.Suspended; frame++)
                {
                    var ticket = runtime.PendingTicket;
                    if (ticket.Kind == ScenarioTicketKind.AllPresentation)
                    {
                        // The authored fades are advanced at this rendering boundary.
                        binding.Fading = false;
                        Need(commands.IsComplete(ticket), "Overnight presentation ticket was never ready: " + ticket);
                    }
                    else Need(ticket.Kind is ScenarioTicketKind.Timer or ScenarioTicketKind.Dialogue,
                        "Unexpected player selection in overnight script: " + ticket);
                    status = runtime.Resume(ticket, 0);
                }
                Need(status == ScenarioRuntimeStatus.Completed, $"{token:x16} failed: {runtime.Error}");
                Need(!requireDialogue || sink.DialogueCount > 0, $"{token:x16} skipped its dialogue.");
                if (preparedRoute == null)
                    Console.WriteLine($"TRAVEL_OVERNIGHT_SCRIPT {loaded.Entry.script}/{loaded.ScenarioObject.index}/{token & 0xffff} dialogue={sink.DialogueCount}");
            }
        }

        public static void RunFromCommandLine()
        {
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ??
                Path.Combine(Directory.GetCurrentDirectory(), "resource/runtime-content/v1");
            var art = Path.Combine(Directory.GetCurrentDirectory(), "unity-assets/content/LovePlusDemo/UI/Overnight/presentation.json");
            var document = JObject.Parse(File.ReadAllText(art));
            var textures = document["parts"].SelectMany(part => part["textures"])
                .Concat(document["menu"]).Select(texture => (string)texture["resource"]).Distinct().ToArray();
            foreach (var texture in textures)
                Need(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/LovePlusContent/" + texture + ".png") != null,
                    "Original overnight texture did not import: " + texture);
            LoverTravelOvernightSmokeTest.Verify();
            Debug.Log($"TRAVEL_OVERNIGHT_SCRIPT_PASS cases={Verify(content, art)} importedTextures={textures.Length}");
        }

        private static void Need(bool condition, string detail)
        { if (!condition) throw new InvalidOperationException(detail); }

        private sealed class Binding : ILovePlusTravelOvernightPresentation
        {
            private uint status;
            private readonly uint voice;
            public bool Fading;
            public Binding(uint status, uint voice) { this.status = status; this.voice = voice; }
            public void SetEyes(uint selector) { }
            public void SetMouth(uint selector) { }
            public void SetEyebrow(uint selector) { }
            public void SetCheek(bool enabled) { }
            public void SetFaceType(uint selector) { }
            public void ChangeScene(uint selector) => Need(selector <= 6, "Invalid original room phase.");
            public void SetFade(bool brighten) => Fading = true;
            public void StartMouth() { }
            public void StopMouth() { }
            public uint ReadAndResetScenarioStatus() { var result = status; status = 3; return result; }
            public uint ReadVoiceId() => voice;
            public bool IsCommandBusy(uint id) => Fading;
        }
    }
}
#endif
