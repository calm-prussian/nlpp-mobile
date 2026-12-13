using System;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoadingLifecycleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var host = new GameObject("Loading lifecycle smoke");
            var canvas = new GameObject("Canvas", typeof(Canvas));
            try
            {
                var loading = host.AddComponent<LovePlusStartupSequenceController>();
                loading.Initialize(canvas.transform);
                var hold = loading.GetType().GetMethod("HoldLoading", BindingFlags.Public | BindingFlags.Instance);
                Require(hold != null, "Overlapping loading operations have no independent ownership.");
                var first = (IDisposable)hold.Invoke(loading, null);
                Require(loading.Phase == LovePlusStartupPhase.Hidden,
                    "A short operation immediately flashes the white loading page.");
                var second = (IDisposable)hold.Invoke(loading, null);
                loading.ShowLoading();
                loading.HideLoading();
                Require(loading.Phase == LovePlusStartupPhase.Loading,
                    "Scenario completion hides an unfinished model/result load.");
                first.Dispose();
                first.Dispose();
                Require(loading.Phase == LovePlusStartupPhase.Loading, "Double release consumes another owner's hold.");
                second.Dispose();
                Require(loading.Phase == LovePlusStartupPhase.Hidden, "Completed loads retain the white page.");
                loading.ShowLoading();
                using ((IDisposable)hold.Invoke(loading, null)) { }
                Require(loading.Phase == LovePlusStartupPhase.Loading, "Model completion hides startup loading.");
                loading.HideLoading();
                Require(loading.Phase == LovePlusStartupPhase.Hidden, "Startup loading never closes.");
                var tick = loading.GetType().GetMethod("UpdateLoadingPresentation",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                var requestedAt = loading.GetType().GetField("loadingRequestedAt",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                for (var index = 0; index < 4; index++)
                {
                    using (loading.HoldLoading())
                    {
                        Require(loading.IsLoading, "Pending loading does not block gameplay.");
                        var requested = (float)requestedAt.GetValue(loading);
                        tick.Invoke(loading, new object[] { requested + 0.1f });
                        Require(loading.Phase == LovePlusStartupPhase.Hidden,
                            "Cached schedule/script/result transitions flash white.");
                        var blocker = canvas.GetComponentInChildren<Image>();
                        Require(blocker != null && blocker.raycastTarget && blocker.color.a == 0f,
                            "Pending load must block taps without hiding the current scene.");
                    }
                    Require(!loading.IsLoading && canvas.GetComponentInChildren<Image>() == null,
                        "Cancelled short loading leaves an invisible input blocker.");
                }
                using (loading.HoldLoading())
                {
                    // Keep the boundary exact: a large live Editor uptime can
                    // round (requested + delay) - requested below the delay.
                    requestedAt.SetValue(loading, 0f);
                    tick.Invoke(loading, new object[] { LovePlusStartupSequenceController.TransitionLoadingDelay });
                    Require(loading.Phase == LovePlusStartupPhase.Loading,
                        "Slow resource preparation never shows the loading page.");
                    var started = (float)loading.GetType().GetField("loadingStartedAt",
                        BindingFlags.NonPublic | BindingFlags.Instance).GetValue(loading);
                    tick.Invoke(loading, new object[] { started + 0.3f });
                    Require(loading.LoadingFrameIndex == 1, "Slow loading heart does not animate.");
                }
                Require(loading.Phase == LovePlusStartupPhase.Hidden, "Slow loading never closes.");
                var immediate=loading.HoldVisibleLoading();
                Require(loading.Phase==LovePlusStartupPhase.Loading && canvas.GetComponentInChildren<Image>().color==Color.white,
                    "Explicit save loading is not immediately white.");
                var pendingModel=loading.HoldLoading();
                immediate.Dispose();
                Require(loading.Phase==LovePlusStartupPhase.Loading,"Save completion hid the remaining model load.");
                pendingModel.Dispose();
                Require(loading.Phase==LovePlusStartupPhase.Hidden,"Immediate loading retained an unowned request.");
                VerifyScenarioFadeLoads(host, canvas, loading, tick, requestedAt);
                Debug.Log("LOVEPLUS_LOADING_LIFECYCLE_OK: short transitions, slow heart, overlapping ownership, input blocking");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        private static void VerifyScenarioFadeLoads(GameObject host, GameObject canvas,
            LovePlusStartupSequenceController loading, MethodInfo tick, FieldInfo requestedAt)
        {
            var screen = host.AddComponent<UnityScenarioScreenSink>();
            screen.Initialize(canvas.GetComponent<Canvas>());
            loading.BindScenarioFade(() => screen.IsFading || screen.OverlayAlpha > 0f);
            var loadingRoot = canvas.transform.Find("Startup Sequence").gameObject;
            var blocker = loadingRoot.GetComponent<Image>();
            void TickSlowLoad()
            {
                requestedAt.SetValue(loading, 0f);
                tick.Invoke(loading, new object[] { 1f });
            }

            screen.Fade(true, 0, 1);
            var shown = loading.LoadingPresentationCount;
            // A background wait ends before the script starts its actor wait.
            for (var stage = 0; stage < 2; stage++)
            {
                using (loading.HoldLoading())
                {
                    TickSlowLoad();
                    Require(screen.OverlayAlpha == 1f && screen.FadeColor == Color.black &&
                        loading.IsLoading && loading.Phase == LovePlusStartupPhase.Hidden &&
                        loadingRoot.activeSelf && blocker.raycastTarget && blocker.color.a == 0f &&
                        loading.LoadingPresentationCount == shown,
                        "Sequential slow loads must preserve the script's black cover while blocking input.");
                }
                Require(!loading.IsLoading && !loadingRoot.activeSelf && screen.OverlayAlpha == 1f,
                    "Resource completion must release only its input blocker.");
            }
            screen.Fade(false, 12, 1);
            using (loading.HoldLoading())
            {
                TickSlowLoad();
                Require(loading.Phase == LovePlusStartupPhase.Loading && blocker.color == Color.white,
                    "Uncovered slow loading must still have white feedback.");
                screen.Fade(true, 0, 1);
                TickSlowLoad();
                Require(loading.Phase == LovePlusStartupPhase.Hidden && blocker.color.a == 0f,
                    "A fade that starts during delayed loading must reveal its own cover.");
                using (loading.HoldVisibleLoading())
                {
                    TickSlowLoad();
                    Require(loading.Phase == LovePlusStartupPhase.Loading && blocker.color == Color.white,
                        "An explicit loading page must remain visible.");
                }
            }
            screen.ResetAtPortableBoundary();
            Require(!loading.IsLoading && !loadingRoot.activeSelf && screen.OverlayAlpha == 0f,
                "Returning to the title must clear both presentations.");
            Debug.Log("LOVEPLUS_LP04_LOADING_OK: two sequential delays, overlapping fades, explicit loading, reset");
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
