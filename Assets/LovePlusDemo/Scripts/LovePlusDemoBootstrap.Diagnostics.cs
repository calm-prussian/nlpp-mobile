using System;
using System.Globalization;
using System.Text;
using LovePlus.Content;
using LovePlus.Diagnostics;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.Profiling;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private const float HitchThresholdSeconds = 0.100f;
        private const double PerfHeartbeatIntervalSeconds = 60.0;

        private bool diagnosticsPresentationHooked;
        private bool diagnosticsStartupSummaryLogged;
        private DemoPlayMode diagnosticsLastMode = (DemoPlayMode)(-1);
        private string diagnosticsLastModeString = "Boot";
        private string diagnosticsLastUiContext = "Startup";
        private int diagnosticsSkipHitchFrames = 4;

        private ScenarioObjectIr diagnosticsLastScriptObj;
        private string diagnosticsLastBlockLabel;
        private string diagnosticsCachedScriptLoc = "-";

        private int diagnosticsPrevGc0;
        private int diagnosticsPrevGc1;
        private int diagnosticsPrevGc2;

        private double diagnosticsWindowStartRealtime;
        private double diagnosticsWindowElapsed;
        private int diagnosticsWindowFrames;
        private float diagnosticsWindowMaxDt;
        private int diagnosticsWindowStartGc0;
        private long diagnosticsCachedHeapBytes;
        private double diagnosticsNextHeapSampleRealtime;
        private readonly float[] diagnosticsWorstFrameDts = new float[24];

        private void InitializeRuntimeDiagnosticsOnAwake()
        {
            if (!Application.isPlaying) return;
            LovePlusDiagnosticLogger.EnsureInitialized();
            diagnosticsPrevGc0 = GC.CollectionCount(0);
            diagnosticsPrevGc1 = GC.CollectionCount(1);
            diagnosticsPrevGc2 = GC.CollectionCount(2);
            diagnosticsWindowStartGc0 = diagnosticsPrevGc0;
            var now = Time.realtimeSinceStartupAsDouble;
            diagnosticsWindowStartRealtime = now;
            diagnosticsNextHeapSampleRealtime = now;
            diagnosticsSkipHitchFrames = 5;

            var resStatus = LovePlusOfflineContent.GetInstalledResourceStatus(Application.persistentDataPath);
            var resVer = string.IsNullOrWhiteSpace(resStatus.ContentVersion) ? "local/editor" : "v" + resStatus.ContentVersion;
            LovePlusDiagnosticLogger.Info(
                "BOOT",
                $"Bootstrap.Awake | targetFps={Application.targetFrameRate} | resource={resVer} (patches={resStatus.AppliedPatchCount}) | extra={DescribeExtraResourceState()}");
        }

        private void TickRuntimeDiagnostics()
        {
            if (!Application.isPlaying) return;
            var svc = LovePlusDiagnosticLogger.RuntimeService;
            if (svc == null) return;

            var now = Time.realtimeSinceStartupAsDouble;
            if (now >= diagnosticsNextHeapSampleRealtime)
            {
                diagnosticsNextHeapSampleRealtime = now + 2.0;
                diagnosticsCachedHeapBytes = GC.GetTotalMemory(false);
            }

            // 1. Track DemoPlayMode & UI screen changes with zero per-frame allocations when unchanged.
            if (activePlayMode != diagnosticsLastMode)
            {
                var prevStr = diagnosticsLastModeString;
                diagnosticsLastMode = activePlayMode;
                diagnosticsLastModeString = activePlayMode.ToString();
                diagnosticsSkipHitchFrames = Math.Max(diagnosticsSkipHitchFrames, 2);
                var uiNow = DescribeCurrentUiContext();
                diagnosticsLastUiContext = uiNow;
                var slotStr = persistentSession?.HasLoadedSave == true
                    ? $"{persistentSession.SlotName}(rev{persistentSession.Revision})"
                    : "none";
                svc.Log("FLOW", DiagnosticLevel.Info,
                    $"模式切换: {prevStr} -> {diagnosticsLastModeString} | ui={uiNow} | slot={slotStr}");
            }
            else if ((Time.frameCount & 15) == 0)
            {
                var uiNow = DescribeCurrentUiContext();
                if (!string.Equals(uiNow, diagnosticsLastUiContext, StringComparison.Ordinal))
                {
                    var prevUi = diagnosticsLastUiContext;
                    diagnosticsLastUiContext = uiNow;
                    svc.Log("FLOW", DiagnosticLevel.Info,
                        $"界面切换: {prevUi} -> {uiNow} (mode={diagnosticsLastModeString})");
                }
            }

            // 2. Track active ScenarioRuntime object & block without allocating when unchanged.
            var rt = scenarioDriver != null ? scenarioDriver.Runtime : null;
            var curObj = rt?.CurrentScenarioObject;
            var curBlk = rt?.CurrentBlockLabel;
            if (!ReferenceEquals(curObj, diagnosticsLastScriptObj) ||
                !string.Equals(curBlk, diagnosticsLastBlockLabel, StringComparison.Ordinal))
            {
                diagnosticsLastScriptObj = curObj;
                diagnosticsLastBlockLabel = curBlk;
                diagnosticsCachedScriptLoc = curObj != null
                    ? $"{curObj.DiagnosticLabel}#{curObj.index}@{curBlk ?? "-"}"
                    : "-";
            }

            var loadingLabel = startupSequence != null && startupSequence.IsLoading ? "StartupOrSlotLoading" : "-";
            svc.Heartbeat(
                Time.frameCount,
                diagnosticsLastModeString,
                diagnosticsLastUiContext,
                diagnosticsCachedScriptLoc,
                loadingLabel,
                diagnosticsCachedHeapBytes);

            // 3. Hook presentation controllers once initialized & emit one-time startup timing breakdown.
            if (demoInitialized)
            {
                EnsurePresentationDiagnosticHooks(svc);
                if (!diagnosticsStartupSummaryLogged && titleRoot != null && titleRoot.activeInHierarchy)
                {
                    diagnosticsStartupSummaryLogged = true;
                    var timingReport = new StringBuilder(768);
                    LovePlusStartupTimingHistory.AppendReport(timingReport);
                    svc.Log("BOOT", DiagnosticLevel.Info, timingReport.ToString().TrimEnd());
                }
            }

            // 4. Single-frame hitch detector & 60s performance/memory heartbeat.
            var dt = Time.unscaledDeltaTime;
            if (diagnosticsSkipHitchFrames > 0)
            {
                diagnosticsSkipHitchFrames--;
                diagnosticsPrevGc0 = GC.CollectionCount(0);
                diagnosticsPrevGc1 = GC.CollectionCount(1);
                diagnosticsPrevGc2 = GC.CollectionCount(2);
                return;
            }

            if (dt > 0f && dt < 30f)
            {
                diagnosticsWindowFrames++;
                diagnosticsWindowElapsed += dt;
                if (dt > diagnosticsWindowMaxDt) diagnosticsWindowMaxDt = dt;
                RecordWorstFrameSample(dt);

                if (dt >= HitchThresholdSeconds)
                {
                    var gc0 = GC.CollectionCount(0);
                    var gc1 = GC.CollectionCount(1);
                    var gc2 = GC.CollectionCount(2);
                    svc.LogPerfHitch(
                        dt * 1000.0,
                        Math.Max(0, gc0 - diagnosticsPrevGc0),
                        Math.Max(0, gc1 - diagnosticsPrevGc1),
                        Math.Max(0, gc2 - diagnosticsPrevGc2),
                        diagnosticsLastModeString,
                        curObj != null ? diagnosticsCachedScriptLoc : diagnosticsLastUiContext);
                    diagnosticsPrevGc0 = gc0;
                    diagnosticsPrevGc1 = gc1;
                    diagnosticsPrevGc2 = gc2;
                }
            }

            if (now - diagnosticsWindowStartRealtime >= PerfHeartbeatIntervalSeconds && diagnosticsWindowFrames >= 30)
            {
                EmitPerformanceHeartbeat(svc, now);
            }
        }

        private void RecordWorstFrameSample(float dt)
        {
            // Keep top-24 slowest frame durations in ascending order (index 0 is smallest of the top 24).
            if (dt <= diagnosticsWorstFrameDts[0]) return;
            var pos = 0;
            while (pos + 1 < diagnosticsWorstFrameDts.Length && diagnosticsWorstFrameDts[pos + 1] < dt)
            {
                diagnosticsWorstFrameDts[pos] = diagnosticsWorstFrameDts[pos + 1];
                pos++;
            }
            diagnosticsWorstFrameDts[pos] = dt;
        }

        private void EmitPerformanceHeartbeat(LovePlusDiagnosticLogService svc, double now)
        {
            var avgFps = diagnosticsWindowElapsed > 0.001
                ? (float)(diagnosticsWindowFrames / diagnosticsWindowElapsed)
                : 0f;
            var onePercentIndex = Mathf.Clamp(
                diagnosticsWorstFrameDts.Length - Math.Max(1, diagnosticsWindowFrames / 100),
                0,
                diagnosticsWorstFrameDts.Length - 1);
            var onePercentDt = diagnosticsWorstFrameDts[onePercentIndex] > 0f
                ? diagnosticsWorstFrameDts[onePercentIndex]
                : diagnosticsWindowMaxDt;
            var onePercentLowFps = onePercentDt > 0.0001f ? (1f / onePercentDt) : avgFps;

            var gc0Now = GC.CollectionCount(0);
            var gc0Delta = Math.Max(0, gc0Now - diagnosticsWindowStartGc0);
            var heapMb = GC.GetTotalMemory(false) / (1024L * 1024L);
            var allocMb = Profiler.GetTotalAllocatedMemoryLong() / (1024L * 1024L);

            string cacheSummary = null;
            if (LovePlusResources.TryGetLooseExtraDiagnostics(out var looseDiag) &&
                (looseDiag.CacheHits > 0 || looseDiag.FirstDecodes > 0))
            {
                cacheSummary = string.Format(
                    CultureInfo.InvariantCulture,
                    "looseTex(hit={0},dec={1},evict={2})",
                    looseDiag.CacheHits,
                    looseDiag.FirstDecodes,
                    looseDiag.Evictions);
            }

            svc.LogPerfHeartbeat(
                avgFps,
                onePercentLowFps,
                diagnosticsWindowMaxDt * 1000f,
                heapMb,
                allocMb,
                gc0Delta,
                cacheSummary);

            diagnosticsWindowStartRealtime = now;
            diagnosticsWindowElapsed = 0.0;
            diagnosticsWindowFrames = 0;
            diagnosticsWindowMaxDt = 0f;
            diagnosticsWindowStartGc0 = gc0Now;
            diagnosticsPrevGc0 = gc0Now;
            diagnosticsPrevGc1 = GC.CollectionCount(1);
            diagnosticsPrevGc2 = GC.CollectionCount(2);
            Array.Clear(diagnosticsWorstFrameDts, 0, diagnosticsWorstFrameDts.Length);
        }

        private void EnsurePresentationDiagnosticHooks(LovePlusDiagnosticLogService svc)
        {
            if (diagnosticsPresentationHooked) return;
            diagnosticsPresentationHooked = true;

            if (cameraPresentation != null)
            {
                cameraPresentation.SelectorChanged += sel =>
                    LovePlusDiagnosticLogger.RuntimeService?.LogAssetEvent("CAM", $"preset:{sel}", DiagnosticAssetSource.RomDirect, "script", (int)sel);
                cameraPresentation.DirectSelectorChanged += sel =>
                    LovePlusDiagnosticLogger.RuntimeService?.LogAssetEvent("CAM", $"preset:{sel}", DiagnosticAssetSource.RomDirect, "direct", (int)sel);
            }

            if (eventSpritePresentation != null)
            {
                eventSpritePresentation.EventSpriteApplied += (res, key) =>
                    LovePlusDiagnosticLogger.RuntimeService?.LogAssetEvent(
                        "CG",
                        key ?? (res != null ? $"selector:{res.RequestedSelector}" : "event-sprite"),
                        eventSpritePresentation.IsUsingHighDefinitionAsset ? DiagnosticAssetSource.LooseExtra : DiagnosticAssetSource.RomDirect,
                        $"mask={eventSpritePresentation.EventSpriteMaskIndex} var={eventSpritePresentation.EventSpriteVariant}",
                        res != null ? (int)res.RequestedSelector : -1);
                eventSpritePresentation.EventSpriteUnavailable += (sel, girl, reason) =>
                    LovePlusDiagnosticLogger.RuntimeService?.LogAssetEvent(
                        "CG",
                        $"selector:{sel}:girl:{girl}",
                        DiagnosticAssetSource.Missing,
                        reason,
                        (int)sel);
            }

            if (screenPresentation != null)
            {
                screenPresentation.FadeRequested += (fadeOut, mode, ms) =>
                    LovePlusDiagnosticLogger.Info("PRES", $"ScreenFade: {(fadeOut ? "OUT(遮蔽)" : "IN(显现)")} mode={mode} dur={ms}ms");
            }
        }

        private void NotifyDiagnosticsLowMemory()
        {
            var svc = LovePlusDiagnosticLogger.RuntimeService;
            if (svc == null) return;
            var heapMb = GC.GetTotalMemory(false) / (1024L * 1024L);
            var allocMb = Profiler.GetTotalAllocatedMemoryLong() / (1024L * 1024L);
            svc.Log("PERF", DiagnosticLevel.Warn,
                $"收到系统 Application.lowMemory 低内存告警! managedHeap={heapMb}MB | unityAlloc={allocMb}MB | mode={diagnosticsLastModeString} | script={diagnosticsCachedScriptLoc}");
            svc.Flush(timeoutMs: 600, flushToDisk: true);
        }

        private void NotifyDiagnosticsApplicationPause(bool paused)
        {
            if (!paused)
                diagnosticsSkipHitchFrames = Math.Max(diagnosticsSkipHitchFrames, 3);
            LovePlusDiagnosticLogger.NotifyApplicationPaused(paused);
        }

        private void NotifyDiagnosticsApplicationQuit()
        {
            LovePlusDiagnosticLogger.ShutdownClean();
        }
    }
}
