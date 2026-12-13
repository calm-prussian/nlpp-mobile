using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool deferredObentoRequired, deferredObentoLiveImage, deferredObentoReplayImage;
        private static uint? deferredObentoPacked;
        private static uint? deferredObentoExpectedMain;
        private static int deferredObentoGenerated, deferredObentoRecorded, deferredObentoReplayGenerated;
        private static readonly HashSet<ScenarioRuntime> deferredObentoObserved = new HashSet<ScenarioRuntime>();
        private static readonly HashSet<ScenarioRuntime> deferredObentoPlaced = new HashSet<ScenarioRuntime>();
        private static readonly HashSet<string> deferredObentoFrames = new HashSet<string>();
        private static readonly List<object> deferredObentoCommands = new List<object>();
        private static readonly List<object> deferredObentoModels = new List<object>();
        private static ScenarioRuntime deferredObentoPoseWait;
        private static int deferredObentoLivePixels, deferredObentoReplayPixels;
        private static readonly List<object> deferredObentoPixelProofs = new List<object>();
        private static bool deferredObentoFramedCancellation;
        private static object DeferredObentoReport => new { required = deferredObentoRequired, packed = deferredObentoPacked,
            expectedMain = deferredObentoExpectedMain,
            generated = deferredObentoGenerated, recorded = deferredObentoRecorded, replayGenerated = deferredObentoReplayGenerated,
            liveReadyCapture = deferredObentoLiveImage, replayReadyCapture = deferredObentoReplayImage,
            pixelVisibilityVerified = deferredObentoLivePixels == 2 && deferredObentoReplayPixels == 2,
            framedCancellation = deferredObentoFramedCancellation,
            pixels = deferredObentoPixelProofs, commands = deferredObentoCommands,
            models = deferredObentoModels };

        private static void ResetDeferredObento(uint? expectedMain)
        {
            ResetDeferredObentoProbe();
            deferredObentoRequired = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_EXPECT_OBENTO") == "1";
            Require(!expectedMain.HasValue || deferredObentoRequired && expectedMain is >= 6 and <= 18,
                "The advanced lunchbox receipt requires the actual obento test.");
            deferredObentoExpectedMain = expectedMain;
            deferredObentoPacked = null; deferredObentoGenerated = deferredObentoRecorded = deferredObentoReplayGenerated = 0;
            deferredObentoLiveImage = deferredObentoReplayImage = false;
            deferredObentoPoseWait = null; deferredObentoLivePixels = deferredObentoReplayPixels = 0; deferredObentoPixelProofs.Clear();
            deferredObentoFramedCancellation = false;
            deferredObentoObserved.Clear(); deferredObentoPlaced.Clear(); deferredObentoFrames.Clear(); deferredObentoCommands.Clear(); deferredObentoModels.Clear();
        }

        //Only observe the live/replay consumers. No command, RNG, result,
        //presentation clock or recipe/eligibility history is supplied by QA.
        private static void ObserveDeferredObento()
        {
            deferredObentoPoseWait = null;
            if (!deferredObentoRequired) return;
            if (deferredPhase == 12)
            {
                Require(deferredObentoGenerated == 1 && deferredObentoRecorded == 1 && deferredObentoReplayGenerated == 1 &&
                    deferredObentoLiveImage && deferredObentoReplayImage &&
                    deferredObentoLivePixels == 2 && deferredObentoReplayPixels == 2 &&
                    Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction") == null &&
                    Get<LovePlusLoverFoodPresenter>("scheduledFoodPresenter") == null &&
                    Get<LovePlusLoverFoodPresenter>("archiveFoodPresenter") == null,
                    "Completed obento lost a producer/model/history or retained its scene presenters.");
                LovePlusObentoCompositionProof.RequireReleased(host);
                return;
            }
            if (deferredPhase != 8 && deferredPhase != 13) return;
            var replay = deferredPhase == 13;
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            var scene = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
            var archive = Get<LovePlusLoverEventReplaySession>("loverArchiveEvent");
            var manager = replay ? archive?.FoodManager : scene?.FoodManager;
            if (vm == null || manager == null) return;
            if (deferredObentoObserved.Add(vm))
            {
                var count = vm.GameState.ReadU8Flag(0x04000208);
                var advanced = AdvancedObentoCounts(vm.GameState);
                var time = ObentoTimeRecords(vm.GameState);
                var elapsedDay = Get<LovePlusPersistentSession>("persistentSession").StoryMode.LoverCurrentDay.ElapsedDays;
                uint[] drawBefore = null;
                vm.NativeCommandStarted += c =>
                {
                    if (c.Operation.function_id == 660 && c.Arguments.Count == 0)
                        drawBefore = c.GameState.CaptureRandomState();
                };
                vm.NativeCommandExecuted += (c, result) =>
                {
                    if (!ReferenceEquals(vm, Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime)) return;
                    var id = c.Operation.function_id;
                    if (!(id >= 533 && id <= 557 || id >= 562 && id <= 572 || id == 660 || id == 661 || id == 625 ||
                        id == 697 || id == 698 || id == 700 || id == 755 || id == 756 || id == 884)) return;
                    if (id == 700 && c.Arguments.Count == 6) deferredObentoPlaced.Add(vm);
                    if (id == 660 && c.Arguments.Count == 0)
                    {
                        if (replay) deferredObentoReplayGenerated++;
                        else { deferredObentoGenerated++; deferredObentoPacked = result.ReturnValue; }
                        var main = result.ReturnValue >> 14;
                        Require(deferredObentoPacked.HasValue && result.ReturnValue == deferredObentoPacked &&
                            (deferredObentoExpectedMain.HasValue ? main == deferredObentoExpectedMain.Value : main < 6),
                            $"The expected obento was not generated/replayed through660 (main={main}, replay={replay}).");
                    }
                    if (id == 661 && (c.Arguments.Count == 1 || c.Arguments.Count == 2))
                        Require(c.RequireLastArgument() == deferredObentoPacked && manager.IsLunchBox &&
                            manager.Foodset == deferredObentoPacked && manager.Dishes.Count > 0,
                            "Obento display did not consume its actual packed result and manager.");
                    if (id == 884 && c.Arguments.Count == 3)
                    {
                        Require(c.RequireLastArgument() == deferredObentoPacked, "Obento history used a different packed result.");
                        if (replay)
                            Require(c.GameState.ReadU8Flag(0x04000208) == count, "Readonly obento replay rewrote its history.");
                        else
                        {
                            deferredObentoRecorded++;
                            Require(c.GameState.ReadU8Flag(0x04000208) == Math.Min(255u, count + 1), "Actual884 did not increment its history once.");
                            VerifyObentoLast(c.GameState, deferredObentoPacked.Value);
                        }
                        VerifyDeferredObentoRecords(c.GameState, advanced, time, elapsedDay, replay);
                    }
                    var input = replay ? archive.FoodInput : scene.FoodInput;
                    deferredObentoCommands.Add(new { replay, id, args = c.Arguments.ToArray(), result = result.ReturnValue,
                        suspended = result.IsSuspended, foodset = manager.Foodset, ready = manager.FoodsetPresentationReady,
                        randomBefore = id == 660 ? drawBefore : null, randomAfter = id == 660 ? c.GameState.CaptureRandomState() : null,
                        task = input?.HasOwner, her = input?.Input?.FromHer, me = input?.Input?.FromMe, choosing = input?.Input?.Choosing });
                };
            }
            var presenter = replay ? Get<LovePlusLoverFoodPresenter>("archiveFoodPresenter") : Get<LovePlusLoverFoodPresenter>("scheduledFoodPresenter");
            ProbeDeferredObento(vm, manager, presenter, replay);
            var diagnose = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_OBENTO_DIAG") == "1";
            if (!diagnose && (replay ? deferredObentoReplayImage : deferredObentoLiveImage) || !deferredObentoPlaced.Contains(vm) || !manager.IsLunchBox ||
                !manager.FoodsetPresentationReady || !manager.FoodsetVisible || presenter == null || presenter.PresentedPartCount <= 0 ||
                vm.PendingTicket?.Kind != ScenarioTicketKind.Dialogue || Get<UnityScenarioScreenSink>("screenPresentation").OverlayAlpha > .01f) return;
            var motion = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").MotionOwner;
            // A resource-ready model is still in the original box-lifting intro.
            // Observe the actual sustained pose before QA clicks this dialogue.
            // This gate only paces automation; it does not add a VM/native wait.
            if (motion == null || motion.Blending || motion.Kind != 2)
            {
                deferredObentoPoseWait = vm;
                return;
            }
            Require(manager.Foodset == deferredObentoPacked, "Visible obento does not match the actual generated result.");
            if (!deferredObentoFrames.Add((replay ? "replay-" : "live-") + vm.PendingTicket.Id)) return;
            var root = (Transform)typeof(LovePlusLoverFoodPresenter).GetField("foodsetRoot", Private).GetValue(presenter);
            var camera = Get<Camera>("worldCamera");
            var renderers = root.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            Require(renderers.Length > 0 && renderers.SelectMany(r => r.sharedMaterials).All(m =>
                m.GetFloat("_NativeZTest") == 2 && m.GetFloat("_NativeZWrite") == 1),
                "Ordinary lunchbox lost original Less depth testing/writes.");
            var actor = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").ActiveVisual;
            var identity = actor.GetComponent<LovePlus.Models.LovePlusModelIdentity>();
            var bone = identity.BoneTransforms()[(int)manager.FoodsetBone];
            var matrices = LovePlus.Models.LovePlusNativeBoneMatrices.Bind(actor);
            var originalBoneWorld = actor.transform.localToWorldMatrix * LovePlus.Models.LovePlusNativeBoneMatrices.Unity(matrices.World(bone));
            var portrait = new List<object>();
            deferredObentoModels.Add(new { replay, manager.Foodset, parts = presenter.PresentedPartCount, dishes = manager.Dishes,
                motionPhase = motion.Phase, motionCount = motion.Count, motionKind = motion.Kind, motionFrame = motion.Frame,
                manager.FoodsetLinked, manager.FoodsetBone, manager.FoodsetPosition, manager.FoodsetRotation,
                actor = actor.name, actorPosition = ObentoVector(actor.transform.position), actorScale = ObentoVector(actor.transform.lossyScale),
                bone = bone.name, bonePosition = ObentoVector(bone.position), originalBonePosition = ObentoVector(originalBoneWorld.GetColumn(3)),
                foodRoot = ObentoVector(root.position), nativeGlobals108 = vm.GameState.ReadGlobal(108),
                portrait,
                renderers = renderers.Select(r => new { r.name, center = ObentoVector(r.bounds.center), size = ObentoVector(r.bounds.size),
                    viewport = ObentoVector(camera.WorldToViewportPoint(r.bounds.center)),
                    materials = r.sharedMaterials.Select(m => new { m.name, m.renderQueue,
                        depth = m.GetFloat("_NativeZTest"), write = m.GetFloat("_NativeZWrite"),
                        cull = m.GetFloat("_NativeCull"), alpha = m.GetFloat("_NativeAlphaTest"),
                        reference = m.GetFloat("_NativeAlphaReference") }).ToArray() }).ToArray() });
            var name = (replay ? "deferred-obento-replay-models" : "deferred-obento-live-models") + (diagnose ? "-" + vm.PendingTicket.Id : "");
            var modelMatrix = root.localToWorldMatrix;
            var actorMatrix = actor.transform.localToWorldMatrix;
            var motionFrame = motion.Frame; var motionPhase = motion.Phase;
            foreach (var height in new[] { 1280, 1592 })
            {
                LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height, frame =>
                {
                    var points = renderers.Select(r => frame.WorldToViewportPoint(r.bounds.center)).ToArray();
                    portrait.Add(new { width = 720, height, fieldOfView = frame.fieldOfView,
                        inViewport = points.Count(p => p.z > 0 && p.x >= 0 && p.x <= 1 && p.y >= 0 && p.y <= 1),
                        viewports = points.Select(ObentoVector).ToArray() });
                    LovePlusObentoCompositionProof.Inspect(host, presenter, frame, output, name + "-" + height, 720, height);
                });
                LovePlusObentoCompositionProof.RequirePassed(output, name + "-" + height);
                if ((replay ? deferredObentoReplayPixels : deferredObentoLivePixels) < 2)
                    VerifyDeferredObentoPixels(root, manager, name + "-" + height, replay, 720, height);
            }
            Require(root.localToWorldMatrix == modelMatrix && actor.transform.localToWorldMatrix == actorMatrix &&
                motion.Frame == motionFrame && motion.Phase == motionPhase,
                "Capturing the two obento viewports changed its actor, food matrix or actual motion frame.");
            if (!replay && deferredObentoModels.Count == 1 && Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_OBENTO_ISOLATE") == "1")
                IsolateDeferredObento(vm, renderers);
            if (replay) deferredObentoReplayImage = true; else deferredObentoLiveImage = true;
        }

        private static bool WaitForDeferredObentoPresentation(ScenarioRuntime vm) =>
            deferredObentoRequired && vm != null && ReferenceEquals(vm, deferredObentoPoseWait);

        private static bool WaitForDeferredObentoCancellation(ScenarioRuntime vm)
        {
            if (!deferredObentoRequired || !LovePlusObentoCompositionProof.Enabled || deferredObentoFramedCancellation) return false;
            var manager = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction")?.FoodManager;
            var presenter = Get<LovePlusLoverFoodPresenter>("scheduledFoodPresenter");
            if (manager?.IsLunchBox == true && manager.FoodsetPresentationReady && manager.FoodsetVisible &&
                presenter?.PresentedPartCount > 0 && vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
            {
                var motion = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").MotionOwner;
                if (motion == null || motion.Blending || motion.Kind != 2) return true;
                foreach (var height in new[] { 1280, 1592 })
                {
                    var name = "deferred-obento-before-cancel-" + height;
                    LovePlusScenarioCapture.Capture(host, output, name, 720, height, camera =>
                        LovePlusObentoCompositionProof.Inspect(host, presenter, camera, output, name, 720, height));
                    LovePlusObentoCompositionProof.RequirePassed(output, name);
                }
                deferredObentoFramedCancellation = true;
                return false;
            }
            if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
            else if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
            {
                var choice = UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Button>()
                    .FirstOrDefault(b => b.name == "Scenario Choice 1" && b.IsInteractable());
                if (choice != null) TryClick(choice);
            }
            Require(vm?.Status != ScenarioRuntimeStatus.Completed, "Cancellation route ended without its actual visible lunchbox.");
            return true;
        }

        private static void IsolateDeferredObento(ScenarioRuntime vm, Renderer[] food)
        {
            var state = Newtonsoft.Json.JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
            var dialogue = Get<GameObject>("dialogueRoot");
            var group = dialogue.GetComponent<CanvasGroup>(); var added = group == null;
            if (added) group = dialogue.AddComponent<CanvasGroup>();
            var alpha = group.alpha;
            var actor = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").PublishedDrawOwners
                .SelectMany(owner => owner.Renderers).Distinct().ToArray();
            var hidden = actor.Select(r => r.forceRenderingOff).ToArray();
            try
            {
                group.alpha = 0;
                LovePlusScenarioCapture.Capture(host, output, "obento-isolate-no-dialogue", 720, 1592);
                foreach (var renderer in actor) renderer.forceRenderingOff = true;
                LovePlusScenarioCapture.Capture(host, output, "obento-isolate-no-actor-dialogue", 720, 1592);
                System.IO.File.WriteAllText(System.IO.Path.Combine(output, "obento-render-isolation.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(new { actorRenderers = actor.Length,
                        food = food.Select(r => new { r.name, r.gameObject.layer, r.sortingOrder,
                            materials = r.sharedMaterials.Select(m => new { m.name, shader = m.shader.name, m.renderQueue,
                                clipRange = ObentoVector(m.GetVector("_NativeCharacterClipRange")) }).ToArray() }).ToArray() }, Newtonsoft.Json.Formatting.Indented));
            }
            finally
            {
                for (var i = 0; i < actor.Length; i++) actor[i].forceRenderingOff = hidden[i];
                group.alpha = alpha;
                if (added) UnityEngine.Object.DestroyImmediate(group);
            }
            Require(state == Newtonsoft.Json.JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()), "Render isolation changed game/RNG state.");
        }

        private static float[] ObentoVector(Vector3 value) => new[] { value.x, value.y, value.z };

        private static byte?[] AdvancedObentoCounts(ScenarioGameState state) =>
            Enumerable.Range(0, 13).Select(i => state.TryReadU8Flag(0x040001f4u + (uint)i, out var value) ? (byte?)value : null).ToArray();

        private static uint?[] ObentoTimeRecords(ScenarioGameState state) =>
            new uint[] { 0xa5f50007, 0xa5f50008, 0xa5f50107, 0xa5f50108 }.Select(key =>
                state.TryReadNativeValue(key, out var value) ? (uint?)value : null).ToArray();

        private static void VerifyDeferredObentoRecords(ScenarioGameState state, byte?[] counts, uint?[] time,
            uint elapsedDay, bool replay)
        {
            if (!replay && deferredObentoExpectedMain.HasValue)
            {
                counts = (byte?[])counts.Clone();
                var index = deferredObentoExpectedMain.Value - 6;
                Require(counts[index] == 1, "Advanced reuse must start from its actual first acquisition.");
                counts[index] = 2;
                // Original 260e78 sets both mode0 cooldown records at hour 5.
                time = new uint?[] { 0x50001u, 0x50001u, elapsedDay + 10, elapsedDay + 3 };
            }
            Require(AdvancedObentoCounts(state).SequenceEqual(counts) && ObentoTimeRecords(state).SequenceEqual(time),
                "Obento counts or TIME eligibility differed from the original recording boundary.");
        }

        private static void VerifyObentoLast(ScenarioGameState state, uint packed)
        {
            Require(state.ReadU8Flag(0x04000201) == (packed >> 14) &&
                state.ReadU8Flag(0x04000202) == ((packed >> 7) & 127) && state.ReadU8Flag(0x04000203) == (packed & 127),
                "Actual obento history lost its main/side components.");
        }

        private static void VerifyDeferredObento(LovePlusPersistentSession live, LovePlusLoadedSave source)
        {
            if (!deferredObentoRequired) return;
            Require(deferredObentoGenerated == 1 && deferredObentoRecorded == 1 && deferredObentoLiveImage &&
                live.ScenarioState.ReadU8Flag(0x04000208) == Math.Min(255u, source.ScenarioState.ReadU8Flag(0x04000208) + 1),
                "Obento producer/history/model was missing, lost or duplicated by storage retry.");
            VerifyObentoLast(live.ScenarioState, deferredObentoPacked.Value);
            VerifyDeferredObentoRecords(live.ScenarioState, AdvancedObentoCounts(source.ScenarioState),
                ObentoTimeRecords(source.ScenarioState), source.StoryMode.LoverCurrentDay.ElapsedDays, replay: false);
        }
    }
}
