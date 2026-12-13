using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class DreamInteractionSmokeTest
    {
        [MenuItem("LovePlus/Verify Dream P2 Interactions")]
        public static void RunFromCommandLine()
        {
            RunAtRoot(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_DREAM_INTERACTION_OK");
        }

        public static void RunAtRoot(string root)
        {
            RunContracts();
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "script content available");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var gallery = JsonConvert.DeserializeObject<LovePlusDreamGalleryCatalogDocument>(File.ReadAllText(
                Path.Combine(root, "Assets/LovePlusContent/LovePlusDemo/Runtime/DreamGallery/catalog.json")));
            var observations = new List<object>();
            foreach (var id in new[] { "dream:0:0", "dream:0:1", "dream:1:18", "dream:2:5", "dream:2:11" })
            foreach (var policy in new[] { "success", "outside-then-success", "timeout" })
                observations.Add(RunScript(scan, catalog, gallery.entries.Single(e => e.Id == id), policy));
            var folder = Path.Combine(root, "build/dream-p2-runtime");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "report.json"), JsonConvert.SerializeObject(new
            {
                schema = "loveplus-dream-p2-runtime-v1",
                scope = "Original scripts/VM, deterministic input and presentation clocks; not device/GPU parity.",
                negativePolicy = "Wedding exercises wrong-word and timeout endings; bath exercises below-threshold timeout. Oil has no script timeout, so no-input is observed for 180 queries then a legal stroke is supplied. Cat observes low-acceleration junction 2; no-acceleration junction 3 retries and then receives legal acceleration. Taisho opens/closes shake capture but has no shake-result query in this script.",
                cases = observations
            }, Formatting.Indented));
        }

        public static void RunContracts()
        {
            var visual = new DreamWeddingPlaybackSmokeTest.ControlledPresentation();
            using (var oil = new LovePlusDreamSession(LovePlusDreamSession.ManakaOilToken, visual))
            {
                oil.Execute(462, Array.Empty<uint>());
                var region = new uint[] { 10, 40, 40, 0, 0 };
                oil.SubmitPointerBegin(100, 100); oil.SubmitPointerMove(110, 100);
                Require(oil.Execute(464, region).ReturnValue == 0, "outside stroke rejected");
                oil.SubmitPointerBegin(0, 0);
                Require(oil.Execute(464, region).ReturnValue == 0, "single press is not a wipe");
                oil.SubmitPointerMove(10, 0);
                Require(oil.Execute(464, region).ReturnValue == 0, "squared distance equality is not enough");
                Require(oil.Execute(464, region).ReturnValue == 0, "same sampled segment cannot accumulate twice");
                oil.SubmitPointerMove(11, 0);
                Require(oil.Execute(464, region).ReturnValue == 1, "strict threshold reached by a real second segment");
                oil.Execute(463, Array.Empty<uint>());
                oil.SubmitPointerMove(0, 0);
                Require(oil.Execute(464, region).ReturnValue == 0, "ended wipe rejects movement");
                oil.Execute(449, new uint[] { 0, 50, 1 });
                oil.Execute(461, Array.Empty<uint>());
                var wait = oil.CreateAllWaitTicket();
                Require(!oil.IsComplete(wait), "dispatch no-op must not bypass movement barrier");
                visual.Advance(1);
                Require(oil.IsComplete(wait), "movement completes barrier");
            }
            using (var wedding = new LovePlusDreamSession(LovePlusDreamSession.ManakaWeddingToken, visual))
            {
                wedding.Execute(456, Array.Empty<uint>());
                wedding.SubmitPointerBegin(149, 17); wedding.SubmitPointerEnd(149, 17);
                var timer = wedding.Execute(447, new uint[] { 17 }).Ticket;
                wedding.Advance(.02);
                Require(wedding.IsComplete(timer) && wedding.Execute(448, new uint[] { 1, 24, 24, 17, 149 }).ReturnValue == 1,
                    "short tap survives drWait until touch query");
                wedding.Execute(452, Array.Empty<uint>()); wedding.Execute(453, Array.Empty<uint>());
                Require(!wedding.SpeechResultRequested, "initialization does not ask prematurely");
                wedding.Execute(454, Array.Empty<uint>());
                Require(wedding.SpeechResultRequested && wedding.TextInputAttempt == 1, "query requests explicit text");
                wedding.SubmitSpeechResult(0);
                Require(wedding.Execute(454, Array.Empty<uint>()).ReturnValue == 1 && !wedding.SpeechResultRequested,
                    "wrong answer stays wrong without reopening prompt");
                wedding.ResetTransientInput();
                Require(!wedding.HasTouch, "pause drops stale touch");
            }
            using (var bath = new LovePlusDreamSession(LovePlusDreamSession.NeneBathToken, visual))
            {
                bath.Execute(452, Array.Empty<uint>()); bath.Execute(453, Array.Empty<uint>());
                Require(bath.Execute(451, Array.Empty<uint>()).ReturnValue == 0 && bath.MicrophoneInputRequested,
                    "no blow defaults to zero and explicitly requests input");
                bath.SubmitMicrophoneLevel(20);
                Require(bath.Execute(451, Array.Empty<uint>()).ReturnValue == 20 && !bath.MicrophoneInputRequested,
                    "explicit blow reaches the script threshold");
                bath.Execute(453, Array.Empty<uint>());
                Require(bath.Execute(451, Array.Empty<uint>()).ReturnValue == 0, "new attempt clears old blow");
            }
            foreach (var branch in new uint[] { 0, 1, 2, 3, 4 }) VerifyCatBranch(branch, visual);
            using (var shake = new LovePlusDreamSession(LovePlusDreamSession.NeneTaishoToken, visual))
            {
                shake.Execute(465, Array.Empty<uint>());
                shake.SubmitOrientation(359f / 360, 0);
                shake.SubmitOrientation(1f / 360, 0);
                Require(shake.Execute(468, new uint[] { 10, 1000 }).ReturnValue == 0, "angle wrap is not a large shake");
                for (var i = 0; i < 5; i++)
                {
                    shake.SubmitOrientation((i % 2 == 0 ? 20f : -20f) / 360, 0);
                    shake.Advance(1.0 / 60);
                    var result = shake.Execute(468, new uint[] { 10, 1000 });
                    Require(result.ReturnValue == (i == 4 ? 1u : 0u), "four alternating direction changes required");
                }
                shake.ResetTransientInput();
                Require(shake.Execute(468, new uint[] { 10, 1000 }).ReturnValue == 0, "pause resets shake progress");
            }
            Require(!LovePlusDreamSession.SupportsToken(0x14002a00ffff0000UL), "unsupported dream stays rejected");
        }

        private static void VerifyCatBranch(uint expected, DreamWeddingPlaybackSmokeTest.ControlledPresentation visual)
        {
            using var cat = new LovePlusDreamSession(LovePlusDreamSession.RinkoCatToken, visual);
            cat.Execute(470, new uint[] { 1, 3, 2000, 10 });
            cat.SubmitAcceleration(0, 0, 0);
            var hits = expected == 1 ? 3 : expected == 2 ? 1 : 0;
            for (var i = 0; i < hits; i++)
            {
                cat.SubmitAcceleration(i % 2 == 0 ? 1 : 0, 0, 0);
                cat.Advance(1.0 / 60);
            }
            if (expected >= 2) cat.Advance(2.1);
            if (expected == 4) cat.SubmitPointerBegin(212, 76);
            Require(cat.Execute(443, Array.Empty<uint>()).ReturnValue == expected, "cat original junction " + expected);
            cat.Execute(471, Array.Empty<uint>());
            Require(!cat.AccelerationEnabled, "acceleration stops");
        }

        private static object RunScript(LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog,
            LovePlusDreamGalleryEntry entry, string policy)
        {
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, entry.Token);
            var visual = new DreamWeddingPlaybackSmokeTest.ControlledPresentation();
            using var dream = new LovePlusDreamSession(entry.Token, visual);
            var state = LovePlusDreamGalleryReplayContext.CreateState(entry);
            var commands = LovePlusNativeCommands.CreateDefault(visual, audio: visual, screen: visual,
                sceneDataCatalog: loaded.Presentations, createAllWaitTicket: dream.CreateAllWaitTicket);
            LovePlusDreamGalleryReplayContext.ConfigureCommands(commands, dream);
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Unexpected fallback " + fallback.FunctionId);
            loaded.Presentations.ResetPresentationCursors();
            var runtime = new ScenarioRuntime(state, commands,
                new SceneDataPresentationDispatchHandler(loaded.Presentations, visual), loaded.Scripts);
            var frames = 0; var touchPolls = 0; var wipePolls = 0; var wipeMoves = 0; var hits = 0;
            var pointerStarted = false; var catFailures = 0;
            var seen = new HashSet<uint>(); var junctions = new HashSet<uint>();
            var speechResults = new List<uint>(); var microphoneResults = new List<uint>();
            var rejectedTouches = 0; var rejectedWipes = 0;
            runtime.NativeCommandStarted += context =>
            {
                var id = (uint)context.Operation.function_id;
                var a = context.Arguments;
                if (id == 448)
                {
                    touchPolls++;
                    if (entry.Token == LovePlusDreamSession.ManakaOilToken && policy == "timeout" && touchPolls < 180) return;
                    var outside = policy == "outside-then-success" && touchPolls < 180;
                    if (entry.Token == LovePlusDreamSession.ManakaWeddingToken)
                        dream.SubmitTouch(outside ? 10000 : hits == 0 ? 149 : 70, outside ? 10000 : hits == 0 ? 17 : -12);
                    else dream.SubmitTouch(outside ? 10000 : unchecked((int)a[4]), outside ? 10000 : unchecked((int)a[3]));
                }
                if (id == 464)
                {
                    wipePolls++;
                    if (policy == "timeout" && wipePolls < 180) return;
                    var x = unchecked((int)a[4]); var y = unchecked((int)a[3]);
                    if (x != 88 || y != 18) return;
                    wipeMoves++;
                    var offset = unchecked((int)a[2]) * .4f;
                    var outside = policy == "outside-then-success" && wipePolls < 180;
                    if (!pointerStarted) { dream.SubmitPointerBegin(outside ? 10000 : x - offset, outside ? 10000 : y); pointerStarted = true; }
                    dream.SubmitPointerMove(outside ? 10000 : x + (wipeMoves % 2 == 0 ? -offset : offset), outside ? 10000 : y);
                }
            };
            runtime.NativeCommandExecuted += (context, result) =>
            {
                var id = (uint)context.Operation.function_id; seen.Add(id);
                if ((id == 448 || id == 464) && result.ReturnValue == 1) hits++;
                if (id == 448 && result.ReturnValue == 0) rejectedTouches++;
                if (id == 464 && result.ReturnValue == 0) rejectedWipes++;
                if (id == 454) speechResults.Add(result.ReturnValue);
                if (id == 451) microphoneResults.Add(result.ReturnValue);
                if (id == 443) { junctions.Add(result.ReturnValue); if (result.ReturnValue >= 2) catFailures++; }
                if (id == 462 || id == 463) pointerStarted = false;
            };
            var status = runtime.Start(loaded.ScenarioObject, entry.EntrySelector);
            long timerId = -1; double deadline = 0;
            while (status == ScenarioRuntimeStatus.Suspended && frames++ < 100000)
            {
                visual.Advance(1.0 / 60); dream.Advance(1.0 / 60);
                if (dream.SpeechResultRequested && policy != "timeout") dream.SubmitSpeechResult(policy == "success" ? 2 : 0);
                if (dream.MicrophoneInputRequested) dream.SubmitMicrophoneLevel(policy == "success" ? 20u : 0u);
                if (dream.AccelerationEnabled)
                {
                    if (policy == "success" || catFailures > 0) dream.SubmitAcceleration(frames % 2, 0, 0);
                    else if (policy == "outside-then-success") dream.SubmitAcceleration(dream.AccelerationFrames > 1 ? 1 : 0, 0, 0);
                }
                var ticket = runtime.PendingTicket;
                if (ticket.Kind == ScenarioTicketKind.Dialogue) status = runtime.Resume(ticket);
                else if (ticket.Kind == ScenarioTicketKind.Choice) status = runtime.Resume(ticket, ticket.EncodeChoiceIndex(0));
                else if (ticket.Kind == ScenarioTicketKind.Timer)
                {
                    if (timerId != ticket.Id) { timerId = ticket.Id; deadline = visual.Elapsed + ticket.Payload / 1000.0; }
                    if (visual.Elapsed >= deadline) status = runtime.Resume(ticket);
                }
                else if (dream.IsComplete(ticket) || visual.IsComplete(ticket)) status = runtime.Resume(ticket);
            }
            Require(status == ScenarioRuntimeStatus.Completed, entry.Id + " " + policy + " failed at frame " + frames + ": " + runtime.Error + " pending=" + runtime.PendingTicket?.Kind + " label=" + runtime.PendingTicket?.Label + " touch=" + touchPolls + " wipe=" + wipePolls + " commands=" + string.Join(",", seen));
            Require(dream.EndCommandObserved && seen.Contains(1), entry.Id + " end/allwait reached");
            if (entry.Token == LovePlusDreamSession.ManakaWeddingToken)
            {
                if (policy == "success") Require(speechResults.Contains(3) && !speechResults.Contains(1), "original vow success branch");
                else if (policy == "outside-then-success") Require(speechResults.Count(x => x == 1) == 3 && !speechResults.Contains(3), "three original wrong-word branches");
                else Require(speechResults.Count(x => x == 99) == 3 && !speechResults.Contains(3), "three original recognition timeouts");
                Require(hits == 2, "both wedding touch branches");
            }
            if (entry.Token == LovePlusDreamSession.ManakaOilToken)
            {
                Require(wipePolls > 0 && hits > 5 && seen.Contains(463), "original multi-stage wipe progression");
                if (policy != "success") Require(rejectedWipes > 100 && rejectedTouches > 100, "negative oil input does not produce progress");
            }
            if (entry.Token == LovePlusDreamSession.RinkoCatToken)
            {
                if (policy != "outside-then-success") Require(junctions.Contains(1), "cat success/retry receives real acceleration");
                if (policy == "outside-then-success") Require(junctions.Contains(2), "cat insufficient acceleration branch");
                if (policy == "timeout") Require(junctions.Contains(3), "cat no-acceleration timeout branch");
            }
            if (entry.Token == LovePlusDreamSession.NeneBathToken)
                Require(policy == "success" ? microphoneResults.Any(x => x >= 20) :
                    microphoneResults.Count > 100 && microphoneResults.All(x => x == 0), "bath blow/timeout follows raw level branch");
            if (entry.Token == LovePlusDreamSession.NeneTaishoToken)
                Require(seen.Contains(465) && seen.Contains(466) && !seen.Contains(467) && !seen.Contains(468), "Taisho capture lifecycle without invented query");
            Console.WriteLine("Dream P2 " + entry.Id + " " + policy + " frames=" + frames);
            return new { id = entry.Id, policy, frames, touchPolls, wipePolls, hits, commands = seen.OrderBy(x => x).ToArray(), junctions = junctions.ToArray(), speechResults, microphoneResults, rejectedTouches, rejectedWipes };
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("Dream P2 smoke: " + message); }
    }
}
