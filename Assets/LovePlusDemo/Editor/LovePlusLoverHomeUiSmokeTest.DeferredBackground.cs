using System;
using System.Collections.Generic;
using LovePlus.Scenario;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static uint? deferredBackgroundSelector;
        private static bool deferredBackgroundLive, deferredBackgroundReplay;
        private static string deferredBackgroundAsset;
        private static uint? deferredSeasideSelector;
        private static readonly Dictionary<int, string> deferredSeasideAssets = new Dictionary<int, string>();
        private static object DeferredSeasideReport => new { selector = deferredSeasideSelector,
            assets = deferredSeasideAssets };
        private static object DeferredBackgroundReport => new { selector = deferredBackgroundSelector,
            asset = deferredBackgroundAsset, liveCaptured = deferredBackgroundLive, replayCaptured = deferredBackgroundReplay };

        private static void ResetDeferredBackground()
        {
            var value = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_EVENT_BACKGROUND");
            deferredBackgroundSelector = string.IsNullOrEmpty(value) ? (uint?)null : uint.Parse(value);
            deferredBackgroundLive = deferredBackgroundReplay = false; deferredBackgroundAsset = null;
        }

        private static void ResetDeferredSeaside(int? spot, int? slot)
        {
            deferredSeasideSelector = spot == 303 ? (slot == 3 ? 105u : 107u) : (uint?)null;
            deferredSeasideAssets.Clear();
        }

        private static void ObserveDeferredSeaside()
        {
            if (!deferredSeasideSelector.HasValue || deferredPhase != 6 && deferredPhase != 8 && deferredPhase != 13 ||
                deferredSeasideAssets.ContainsKey(deferredPhase)) return;
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (vm?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
            var renderer = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            // This original root runs 383/55 synchronously during scene
            // startup. Observe the result at its first visible dialogue.
            Require(renderer?.Current?.RequestedSelector == deferredSeasideSelector &&
                !renderer.IsBackgroundFading && !string.IsNullOrEmpty(renderer.Current.Resource.asset),
                "Seaside presentation did not use the historical script clock.");
            Capture("deferred-seaside-phase-" + deferredPhase);
            deferredSeasideAssets.Add(deferredPhase, renderer.Current.Resource.asset);
        }

        private static void RequireDeferredSeasidePresentation(int phase) =>
            Require(deferredSeasideAssets.ContainsKey(phase), "The seaside outing did not show its historical background.");

        private static void VerifyDeferredSeaside()
        {
            if (!deferredSeasideSelector.HasValue) return;
            RequireDeferredSeasidePresentation(6);
            RequireDeferredSeasidePresentation(8);
            RequireDeferredSeasidePresentation(13);
        }

        //Observe the actual renderer after its own Update. Do not advance its
        //clock, send a command, hold a ticket or force a phase for a screenshot.
        private static void ObserveDeferredBackground()
        {
            if (!deferredBackgroundSelector.HasValue) return;
            var renderer = Get<LovePlusEventBackgroundSpritePresentationController>("eventBackgroundSpritePresentation");
            if (deferredPhase == 12)
            {
                Require(deferredBackgroundLive && deferredBackgroundReplay && renderer.CurrentSelector == null &&
                    renderer.CurrentResourceId == null && !renderer.IsVisible && renderer.Opacity == 0,
                    "Seasonal background was not rendered in both runs or survived the return to Home.");
                return;
            }
            if (deferredPhase != 8 && deferredPhase != 13 || renderer.CurrentSelector != deferredBackgroundSelector ||
                !renderer.IsVisible || renderer.Opacity < .99f) return;
            if (deferredPhase == 8 ? deferredBackgroundLive : deferredBackgroundReplay) return;
            Require(LovePlusEventBackgroundSpriteData.TryResolve(deferredBackgroundSelector.Value, out var original) &&
                renderer.CurrentAsset == original.Asset && renderer.CurrentResourceId == original.ResourceId,
                "Seasonal renderer differs from the actual selector resource.");
            deferredBackgroundAsset = renderer.CurrentAsset;
            Capture(deferredPhase == 8 ? "deferred-background-live" : "deferred-background-replay");
            if (deferredPhase == 8) deferredBackgroundLive = true; else deferredBackgroundReplay = true;
        }
    }
}
