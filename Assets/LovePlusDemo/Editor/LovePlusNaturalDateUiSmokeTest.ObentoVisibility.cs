using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static bool requireObentoVisibility, obentoVisibilityVerified;
        private static int obentoVisibilityAttempt;
        private static readonly HashSet<ScenarioRuntime> obentoVisibilityObserved = new HashSet<ScenarioRuntime>();
        private static readonly HashSet<ScenarioRuntime> obentoVisibilityPlaced = new HashSet<ScenarioRuntime>();
        private static readonly HashSet<ScenarioAsyncTicket> obentoVisibilitySampled = new HashSet<ScenarioAsyncTicket>();
        private static readonly List<JObject> obentoVisibilityProofs = new List<JObject>();
        private static object ObentoVisibilityReport => new { required = requireObentoVisibility,
            verified = obentoVisibilityVerified, attempts = obentoVisibilityAttempt, frames = obentoVisibilityProofs };

        private static void ResetObentoVisibility()
        {
            requireObentoVisibility = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_OBENTO_VISIBILITY") == "1";
            obentoVisibilityVerified = false; obentoVisibilityAttempt = 0;
            obentoVisibilityObserved.Clear(); obentoVisibilityPlaced.Clear(); obentoVisibilitySampled.Clear(); obentoVisibilityProofs.Clear();
        }

        //Only pace QA dialogue clicks while the original box-lifting animation
        //reaches its sustained phase. Never install a VM handler or alter a
        //camera, bone, pose, render material, eligibility, RNG or native result.
        private static bool ObserveObentoVisibility(ScenarioRuntime runtime, LovePlusLoverDateSession session)
        {
            if (!requireObentoVisibility || phase != 4 || runtime == null) return false;
            if (obentoVisibilityObserved.Add(runtime))
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 700 && context.Arguments.Count == 6)
                        obentoVisibilityPlaced.Add(runtime);
                };
            if (obentoVisibilityVerified) return false;
            var manager = session.FoodManager;
            var presenter = Get<LovePlusLoverFoodPresenter>("loverDateFoodPresenter");
            if (!obentoVisibilityPlaced.Contains(runtime) || manager == null || !manager.IsLunchBox ||
                !manager.FoodsetPresentationReady || !manager.FoodsetVisible || presenter == null || presenter.PresentedPartCount <= 0 ||
                runtime.PendingTicket?.Kind != ScenarioTicketKind.Dialogue ||
                Get<UnityScenarioScreenSink>("screenPresentation").OverlayAlpha > .01f ||
                obentoVisibilitySampled.Contains(runtime.PendingTicket)) return false;
            var motion = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").MotionOwner;
            if (motion == null || motion.Blending || motion.Kind != 2)
            {
                lastProgress = EditorApplication.timeSinceStartup;
                return true;
            }
            obentoVisibilitySampled.Add(runtime.PendingTicket);
            Require((manager.Foodset >> 14 & 63) == advancedObentoExpectedMain,
                "Visible Date lunchbox differs from the requested original main.");
            var root = (Transform)typeof(LovePlusLoverFoodPresenter).GetField("foodsetRoot", Private).GetValue(presenter);
            Require(root != null && manager.FoodsetLinked, "Visible Date lunchbox lost its original bone link.");
            var matrix = root.localToWorldMatrix;
            var frame = motion.Frame; var motionPhase = motion.Phase;
            var success = true;
            obentoVisibilityAttempt++;
            foreach (var height in new[] { 1280, 1592 })
            {
                var name = "advanced-obento-visible-" + obentoVisibilityAttempt + "-" + height;
                LovePlusScenarioCapture.Capture(demo, output, name, 720, height, camera =>
                    LovePlusObentoCompositionProof.Inspect(demo, presenter, camera, output, name, 720, height));
                LovePlusObentoCompositionProof.RequirePassed(output, name);
                var proof = LovePlusLoverHomeUiSmokeTest.VerifyObentoPixelPair(demo, output, runtime,
                    root, manager, name, false, 720, height, requireVisible: false, verifyRestored: true);
                proof["packed"] = manager.Foodset; proof["stage"] = session.Date.Stage;
                proof["motionKind"] = motion.Kind; proof["motionPhase"] = motionPhase; proof["motionFrame"] = frame;
                proof["bone"] = manager.FoodsetBone;
                obentoVisibilityProofs.Add(proof);
                success &= (int)proof["changedPixels"] >= 64;
            }
            Require(root.localToWorldMatrix == matrix && motion.Frame == frame && motion.Phase == motionPhase,
                "Pixel captures changed the real bone transform or animation frame.");
            obentoVisibilityVerified = success;
            File.WriteAllText(Path.Combine(output, "advanced-obento-visibility.json"),
                JsonConvert.SerializeObject(ObentoVisibilityReport, Formatting.Indented));
            return false;
        }

        private static void VerifyObentoVisibilityReturn()
        {
            if (!requireObentoVisibility) return;
            Require(obentoVisibilityVerified, "Advanced Date lunchbox never produced visible edible pixels at both portrait heights.");
            Require(Get<LovePlusLoverFoodPresenter>("loverDateFoodPresenter") == null,
                "Returned Date retained its food presenter.");
            LovePlusObentoCompositionProof.RequireReleased(demo);
        }
    }
}
