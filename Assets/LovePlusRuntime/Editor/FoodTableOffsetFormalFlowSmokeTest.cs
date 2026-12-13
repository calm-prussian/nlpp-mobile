using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Unchanged original p970/1 selectors175/185 with real food
    /// handlers and1080. Motion/timer tickets receive explicit external completion;
    /// natural activity qualification and the character's motion timing are not simulated.</summary>
    public static class FoodTableOffsetFormalFlowSmokeTest
    {
        private static int checks, cases;
        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            for (uint girl = 0; girl < 3; girl++)
            foreach (var selector in new[] { 175, 185 })
            {
                using var owner = new LovePlusLoverFoodManagerState(null, girl, m => m.CompleteInitialLoad(m.PendingTicket),
                    m => m.CompleteFoodsetPresentation(m.PendingTicket), () => { });
                owner.BeginInitialize(); owner.BeginFoodset(selector == 175 ? 316u : 405u);
                Verify(owner, girl, selector);
            }
            Debug.Log("LOVEPLUS_FOOD_OFFSET_FORMAL_PASS checks=" + checks + " roots=" + cases +
                " source=p970/1 selectors175/185 full-CFG/real1080/753/742/743/755/756/754/572/real-motion-timer-tickets; timing=controlled-external-completion natural_qualification=0 pixels=separate-food-suite device=0");
        }
        public static void Verify(LovePlusLoverFoodManagerState owner, uint girl, int selector, Action<string> capture = null)
        {
            if (selector != 175 && selector != 185) throw new ArgumentOutOfRangeException(nameof(selector));
            var original = LoadOriginal(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState(); var rng = state.CaptureRandomState();
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            owner.Configure(commands, vm);
            var scene = new LovePlusFoodTableOffsetCommands.Scene(); scene.ObserveFoodDraw(owner);
            LovePlusFoodTableOffsetCommands.Bind(vm, new LovePlusFoodTableOffsetCommands.Inputs
            { FoodDraw = () => scene.FoodDraw, CurrentGirl = () => girl, PublishCurrentGirl = scene.PublishCurrentGirl });
            var expectedOffsets = selector == 175 ? new[] { 0x2292, 0x23a2 } : new[] { 0x2428, 0x25e6 };
            var visited = new List<int>(); var values = new List<uint>(); var motion = 0; var timer = 0;
            var dish = owner.Dishes.First(d => d.IsVisible); var position = dish.Position.ToArray(); var rotation = dish.Rotation.ToArray(); var scale = dish.Scale.ToArray();
            vm.NativeCommandExecuted += (command, result) =>
            {
                if (command.Operation.function_id != 1080) return;
                var offset = command.Operation.source_offsets[0]; visited.Add(offset); values.Add(command.RequireLastArgument());
                var y = command.RequireLastArgument() != 0 ? 0 : LovePlusFoodTableOffsetCommands.OriginalTableOffset(girl);
                Need(owner.FoodsetPosition[1] == y && owner.FoodsetRotation.All(v => v == 0) && result.ReturnValue == 1,
                    "Original p9701080 did not update the real root at " + offset.ToString("x"));
                capture?.Invoke("formal-" + selector + "-" + offset.ToString("x") + (command.RequireLastArgument() != 0 ? "-ignore" : "-restore"));
            };
            vm.Start(original, selector);
            for (var step = 0; vm.Status == ScenarioRuntimeStatus.Suspended && step < 16; step++)
            {
                var ticket = vm.PendingTicket;
                Need(ticket != null && (ticket.Kind == ScenarioTicketKind.Motion || ticket.Kind == ScenarioTicketKind.Timer),
                    "Formal p970 unexpectedly requested another UI/terminal: " + ticket);
                if (ticket.Kind == ScenarioTicketKind.Motion) motion++; else timer++;
                //The actual default handler/registration/ticket remains real.
                //This is the declared external animation/clock completion seam.
                vm.Resume(ticket);
            }
            Need(vm.Status == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0 && visited.SequenceEqual(expectedOffsets) &&
                values.SequenceEqual(new uint[] { 1, 0 }) && motion == 3 && timer == (selector == 185 ? 1 : 0),
                "Original p970 route/order/waits differ: girl=" + girl + " selector=" + selector + " status=" + vm.Status +
                " offsets=" + string.Join(",", visited.Select(v => v.ToString("x"))) + " motion=" + motion + " timer=" + timer + " error=" + vm.Error);
            Need(dish.ParentBone == -1 && dish.Position.SequenceEqual(position) && dish.Rotation.SequenceEqual(rotation) && dish.Scale.SequenceEqual(scale) &&
                owner.TableOffsetY == LovePlusFoodTableOffsetCommands.OriginalTableOffset(girl) && rng.SequenceEqual(state.CaptureRandomState()),
                "p970 did not restore its actual dish parent/TRS/table cache or consumed RNG.");
            cases++;
        }
        private static ScenarioObjectIr LoadOriginal()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            if (string.IsNullOrWhiteSpace(content)) content = Path.Combine(root, "build/LovePlusContentFull/v1");
            var proofBytes = File.ReadAllBytes(Path.Combine(root, "tools/data/presentation_command_formal_flow.json"));
            Need(Digest(proofBytes) == "a946161c7d921ef02caa19aa263a2276b216e10fd25e3d2818fb4570d5735f9e", "Presentation formal proof changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(proofBytes));
            Need(Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) == (string)proof["code_sha256"], "Formal original code changed.");
            var source = proof["sources"].Single(v => (string)v["script"] == "p970");
            Need((string)source["sbin"] == "94580ab943e9af80ade01be3c8bcac4fea9d960e0a3beeefb40a0dfe671210d0" &&
                (string)source["dbin"] == "d333cb3f3786b118e49b6b8f29e72f814d3bccbf39e5df33ece18c5e4388ed82" &&
                (string)source["ir"] == "d90905b60879139640a7f2681eb71e732890556e8ecd6ee0af3c3f86bbcf31aa" && (bool)source["original_ir_equal"], "p970 formal metadata differs.");
            var path = Path.Combine(root, "extracted/partition0/romfs/script/bin/script/p970");
            Need(Digest(File.ReadAllBytes(path + ".sbin2")) == (string)source["sbin"] && Digest(File.ReadAllBytes(path + ".dbin2")) == (string)source["dbin"], "Retail p970 SBN/DBN changed.");
            var relative = "scenarios/script/p970.scenario.json.gz"; var bytes = File.ReadAllBytes(Path.Combine(content, relative));
            var catalogBytes = File.ReadAllBytes(Path.Combine(content, "catalog.json"));
            Need(Digest(catalogBytes) == (string)proof["catalog_sha256"], "Formal content catalog changed.");
            var item = JObject.Parse(System.Text.Encoding.UTF8.GetString(catalogBytes))["packages"].SelectMany(p => p["files"]).Single(v => (string)v["path"] == relative);
            Need(Digest(bytes) == (string)source["ir"] && (string)item["sha256"] == (string)source["ir"] && bytes.Length == (int)item["size"], "Formal p970 IR payload/catalog mismatch.");
            using var memory = new MemoryStream(bytes); using var gzip = new GZipStream(memory, CompressionMode.Decompress); using var reader = new StreamReader(gzip);
            var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
            Need(document.source.Replace('\\', '/').EndsWith("/script/p970.sbin2", StringComparison.Ordinal), "Non-retail p970 export.");
            return document.objects.Single(v => v.index == 1);
        }
        private static string Digest(byte[] bytes)
        { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(v => v.ToString("x2"))); }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
