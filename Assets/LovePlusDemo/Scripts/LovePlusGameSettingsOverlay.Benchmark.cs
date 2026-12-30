using System;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusGameSettingsOverlay
    {
        private const double BenchmarkDurationSeconds = 10.0;
        private const int BenchmarkWarmupFrames = 3;
        private const int BenchmarkMaxSamples = 4096;

        private static readonly string[] BenchmarkGirlNames = { "爱花", "凛子", "宁宁" };

        private GameObject benchmarkPage;
        private RectTransform benchmarkArea;
        private RectTransform benchmarkPanel;
        private ScrollRect benchmarkScroll;
        private Text benchmarkReportText;
        private Text benchmarkLiveSummaryText;
        private LovePlusTexturedButton benchmarkDateRunButton;
        private LovePlusTexturedButton benchmarkDateGirlButton;
        private LovePlusTexturedButton benchmarkRunButton;
        private LovePlusTexturedButton benchmarkCopyButton;
        private GameObject benchmarkHudRoot;
        private Text benchmarkHudLabel;
        private GameObject debugBenchmarkEntry;
        private bool benchmarkOpenedFromDebugMenu;
        private int benchmarkSelectedGirl = -1;

        public Func<bool> CanRunAutomatedDateBenchmarkProvider { get; set; }
        public Func<int> DefaultAutomatedDateGirlProvider { get; set; }
        public Action<int, bool, LovePlusGameSettingsHost> StartAutomatedDateBenchmarkHandler { get; set; }

        private bool benchmarkRunning;
        private int benchmarkWarmupRemaining;
        private double benchmarkStartTime;
        private double benchmarkLastFrameTimestamp;
        private int benchmarkSampleCount;
        private readonly double[] benchmarkFrameSamples = new double[BenchmarkMaxSamples];
        private readonly double[] benchmarkSortScratch = new double[BenchmarkMaxSamples];
        private long benchmarkStartManagedBytes;
        private int benchmarkStartGcGen0;
        private string lastCompletedBenchmarkSummary;
        private float benchmarkCopyFeedbackUntil;

        private double benchmarkLiveWindowStart;
        private int benchmarkLiveFrames;
        private double benchmarkLiveMaxFrame;
        private double benchmarkLiveLastTimestamp;

        internal bool IsBenchmarkSampling => benchmarkRunning;

        public void OpenBenchmarkFromTools() => OpenBenchmarkPage(fromDebugMenu: false);

        public void OpenBenchmarkFromDebugMenu() => OpenBenchmarkPage(fromDebugMenu: true);

        public void SetExternalBenchmarkReport(string summary)
        {
            if (string.IsNullOrWhiteSpace(summary)) return;
            lastCompletedBenchmarkSummary = summary;
            if (benchmarkPage != null && benchmarkPage.activeInHierarchy)
            {
                RefreshBenchmarkReportText();
                if (benchmarkScroll != null)
                {
                    Canvas.ForceUpdateCanvases();
                    benchmarkScroll.verticalNormalizedPosition = 1f;
                }
            }
        }

        private void OpenBenchmarkPage(bool fromDebugMenu)
        {
            if (!IsVisible || benchmarkPage == null) return;
            StopBenchmarkRunIfActive(restorePanel: true);
            benchmarkOpenedFromDebugMenu = fromDebugMenu;
            if (benchmarkSelectedGirl < 0 || benchmarkSelectedGirl > 2)
                benchmarkSelectedGirl = Mathf.Clamp(DefaultAutomatedDateGirlProvider?.Invoke() ?? 0, 0, 2);
            RefreshAutomatedDateBenchmarkControls();
            ResetBenchmarkLiveWindow();
            RefreshBenchmarkReportText();
            ShowSubpage(benchmarkPage);
            if (benchmarkScroll != null)
            {
                Canvas.ForceUpdateCanvases();
                benchmarkScroll.verticalNormalizedPosition = 1f;
            }
        }

        private void RefreshAutomatedDateBenchmarkControls()
        {
            var canRunDate = CanRunAutomatedDateBenchmarkProvider?.Invoke() == true &&
                             StartAutomatedDateBenchmarkHandler != null;
            if (benchmarkDateRunButton != null)
            {
                benchmarkDateRunButton.interactable = canRunDate;
                benchmarkDateRunButton.Label.text = canRunDate
                    ? "自动约会: LiveHouse"
                    : "自动约会 (需调试模式)";
            }
            if (benchmarkDateGirlButton != null)
            {
                var girlIdx = Mathf.Clamp(benchmarkSelectedGirl < 0 ? 0 : benchmarkSelectedGirl, 0, 2);
                benchmarkDateGirlButton.interactable = canRunDate;
                benchmarkDateGirlButton.Label.text = "女主:" + BenchmarkGirlNames[girlIdx];
            }
        }

        private void CycleAutomatedDateBenchmarkGirl()
        {
            if (benchmarkSelectedGirl < 0 || benchmarkSelectedGirl > 2)
                benchmarkSelectedGirl = Mathf.Clamp(DefaultAutomatedDateGirlProvider?.Invoke() ?? 0, 0, 2);
            benchmarkSelectedGirl = (benchmarkSelectedGirl + 1) % 3;
            Play(cursorSound);
            RefreshAutomatedDateBenchmarkControls();
        }

        private void StartAutomatedLiveHouseDateBenchmark()
        {
            if (benchmarkRunning || StartAutomatedDateBenchmarkHandler == null) return;
            if (CanRunAutomatedDateBenchmarkProvider?.Invoke() != true) return;
            if (benchmarkSelectedGirl < 0 || benchmarkSelectedGirl > 2)
                benchmarkSelectedGirl = Mathf.Clamp(DefaultAutomatedDateGirlProvider?.Invoke() ?? 0, 0, 2);
            Play(confirmSound);
            StartAutomatedDateBenchmarkHandler(benchmarkSelectedGirl, benchmarkOpenedFromDebugMenu, navigationHost);
        }

        private void BackFromBenchmarkPage()
        {
            if (benchmarkRunning)
            {
                FinishBenchmarkSampling(cancelled: true);
                return;
            }
            if (benchmarkOpenedFromDebugMenu && debugMenuRoot != null)
            {
                ShowSubpage(debugMenuRoot);
                return;
            }
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
            if (toolsPage != null)
            {
                OpenTools();
                return;
            }
#endif
            CloseSubpage();
        }

        private void BuildBenchmarkPage()
        {
            benchmarkPage = CreateRectObject("Developer Benchmark Page", overlayRoot.transform);
            Stretch((RectTransform)benchmarkPage.transform);
            benchmarkPage.AddComponent<Image>().color = Color.clear;

            var safe = (RectTransform)CreateRectObject("Benchmark Safe Area", benchmarkPage.transform).transform;
            Stretch(safe);
            safe.gameObject.AddComponent<LovePlusSafeArea>();

            benchmarkArea = (RectTransform)CreateRectObject("Benchmark Area", safe).transform;
            Stretch(benchmarkArea);
            benchmarkArea.offsetMin = new Vector2(0f, 34f);
            benchmarkArea.offsetMax = new Vector2(0f, -34f);

            benchmarkPanel = LovePlusWindowFrame.Create(
                benchmarkArea,
                "Benchmark Panel",
                LovePlusWindowStyle.TelephonePlus,
                Vector2.zero,
                new Vector2(226f, 432f)).rectTransform;

            SettingsLabel(benchmarkPanel, "Benchmark Title", "性能与启动基准测试", 14,
                new Vector2(0f, 194f), new Vector2(204f, 22f), TextAnchor.MiddleCenter);

            benchmarkLiveSummaryText = SettingsLabel(benchmarkPanel, "Benchmark Live Summary", "实时状态采集中…", 9,
                new Vector2(0f, 173f), new Vector2(204f, 20f), TextAnchor.MiddleCenter);
            benchmarkLiveSummaryText.color = new Color32(34, 118, 116, 255);

            AddSolidImage("Benchmark Header Divider", benchmarkPanel, new Color32(188, 206, 206, 255),
                new Vector2(0f, 161f), new Vector2(200f, 1f));

            var viewportObj = CreateRectObject("Benchmark Report Viewport", benchmarkPanel);
            var viewportRect = (RectTransform)viewportObj.transform;
            SetRect(viewportRect, new Vector2(0f, 22f), new Vector2(202f, 266f));
            viewportObj.AddComponent<Image>().color = new Color32(243, 250, 250, 210);
            viewportObj.AddComponent<RectMask2D>();

            benchmarkReportText = SettingsLabel(viewportRect, "Benchmark Report Body", string.Empty, 9,
                Vector2.zero, new Vector2(192f, 266f), TextAnchor.UpperLeft);
            benchmarkReportText.verticalOverflow = VerticalWrapMode.Overflow;
            benchmarkReportText.horizontalOverflow = HorizontalWrapMode.Wrap;
            benchmarkReportText.lineSpacing = 1.18f;
            benchmarkReportText.raycastTarget = false;
            var bodyRect = benchmarkReportText.rectTransform;
            bodyRect.anchorMin = new Vector2(0f, 1f);
            bodyRect.anchorMax = Vector2.one;
            bodyRect.pivot = new Vector2(0.5f, 1f);
            bodyRect.anchoredPosition = Vector2.zero;
            bodyRect.offsetMin = new Vector2(5f, 0f);
            bodyRect.offsetMax = new Vector2(-5f, 0f);
            bodyRect.sizeDelta = new Vector2(-10f, 266f);
            var fitter = benchmarkReportText.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            benchmarkScroll = viewportObj.AddComponent<ScrollRect>();
            benchmarkScroll.viewport = viewportRect;
            benchmarkScroll.content = bodyRect;
            benchmarkScroll.horizontal = false;
            benchmarkScroll.movementType = ScrollRect.MovementType.Clamped;

            AddSolidImage("Benchmark Footer Divider", benchmarkPanel, new Color32(188, 206, 206, 255),
                new Vector2(0f, -116f), new Vector2(200f, 1f));

            benchmarkDateRunButton = LovePlusTexturedButton.Create(
                benchmarkPanel, font, "Benchmark Start LiveHouse Date", "自动约会: LiveHouse",
                new Vector2(-26f, -135f), new Vector2(146f, 25f), StartAutomatedLiveHouseDateBenchmark, fontSize: 10);

            benchmarkDateGirlButton = LovePlusTexturedButton.Create(
                benchmarkPanel, font, "Benchmark Date Girl", "女主:爱花",
                new Vector2(74f, -135f), new Vector2(50f, 25f), CycleAutomatedDateBenchmarkGirl, fontSize: 9);

            benchmarkRunButton = LovePlusTexturedButton.Create(
                benchmarkPanel, font, "Benchmark Start 10s", "开始 10 秒当前画面实测",
                new Vector2(0f, -166f), new Vector2(198f, 25f), StartTenSecondBenchmark, fontSize: 10);

            benchmarkCopyButton = LovePlusTexturedButton.Create(
                benchmarkPanel, font, "Benchmark Copy Report", "复制报告",
                new Vector2(-51f, -196f), new Vector2(94f, 24f), CopyBenchmarkReportToClipboard, fontSize: 10);

            LovePlusTexturedButton.Create(
                benchmarkPanel, font, "Benchmark Back", "返回",
                new Vector2(51f, -196f), new Vector2(94f, 24f), BackFromBenchmarkPage, fontSize: 10);

            // Floating mini HUD shown on its own isolated sub-Canvas while sampling unobstructed gameplay.
            benchmarkHudRoot = new GameObject("Benchmark Active Pill", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            var hudRect = (RectTransform)benchmarkHudRoot.transform;
            hudRect.SetParent(safe, false);
            hudRect.anchorMin = hudRect.anchorMax = hudRect.pivot = new Vector2(0.5f, 1f);
            hudRect.anchoredPosition = new Vector2(0f, -6f);
            hudRect.sizeDelta = new Vector2(214f, 26f);
            var pillBg = benchmarkHudRoot.AddComponent<Image>();
            pillBg.color = new Color32(20, 32, 36, 216);

            benchmarkHudLabel = SettingsLabel(hudRect, "Benchmark HUD Label", "采样中…", 10,
                new Vector2(-28f, 0f), new Vector2(146f, 22f), TextAnchor.MiddleLeft);
            benchmarkHudLabel.color = Color.white;

            LovePlusTexturedButton.Create(
                hudRect, font, "Benchmark Stop Early", "停止",
                new Vector2(76f, 0f), new Vector2(50f, 20f),
                () => FinishBenchmarkSampling(cancelled: false), fontSize: 9);

            benchmarkHudRoot.SetActive(false);
            benchmarkPage.SetActive(false);
        }

        private void ResetBenchmarkLiveWindow()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            benchmarkLiveWindowStart = now;
            benchmarkLiveLastTimestamp = now;
            benchmarkLiveFrames = 0;
            benchmarkLiveMaxFrame = 0.0;
        }

        private void StartTenSecondBenchmark()
        {
            if (benchmarkRunning || benchmarkPage == null) return;
            Play(confirmSound);
            benchmarkRunning = true;
            benchmarkWarmupRemaining = BenchmarkWarmupFrames;
            benchmarkSampleCount = 0;
            benchmarkStartTime = 0.0;
            benchmarkLastFrameTimestamp = Time.realtimeSinceStartupAsDouble;

            // Temporarily hide the settings window and restore gameplay HUD/dialogue/L+ panels
            // so the 10-second capture measures the exact unobstructed gameplay workload.
            if (benchmarkArea != null) benchmarkArea.gameObject.SetActive(false);
            if (blocker != null) blocker.enabled = false;
            var pageBg = benchmarkPage.GetComponent<Image>();
            if (pageBg != null) pageBg.raycastTarget = false;
            SetHostObjectsTemporaryBenchmarkVisibility(visible: true);
            if (benchmarkHudRoot != null)
            {
                benchmarkHudRoot.SetActive(true);
                benchmarkHudLabel.text = "准备采样当前画面…";
            }
        }

        private void FinishBenchmarkSampling(bool cancelled)
        {
            if (!benchmarkRunning) return;
            benchmarkRunning = false;

            if (benchmarkHudRoot != null) benchmarkHudRoot.SetActive(false);
            SetHostObjectsTemporaryBenchmarkVisibility(visible: false);
            var pageBg = benchmarkPage != null ? benchmarkPage.GetComponent<Image>() : null;
            if (pageBg != null) pageBg.raycastTarget = true;
            if (blocker != null) blocker.enabled = true;
            if (benchmarkArea != null) benchmarkArea.gameObject.SetActive(true);

            if (!cancelled && benchmarkSampleCount >= 5)
            {
                var endBytes = GC.GetTotalMemory(false);
                var endGc0 = GC.CollectionCount(0);
                lastCompletedBenchmarkSummary = BuildCompletedBenchmarkSummary(
                    benchmarkSampleCount,
                    Math.Max(0L, endBytes - benchmarkStartManagedBytes),
                    Math.Max(0, endGc0 - benchmarkStartGcGen0));
                Debug.Log("LOVEPLUS_BENCHMARK_RESULT:\n" + lastCompletedBenchmarkSummary);
            }

            ResetBenchmarkLiveWindow();
            RefreshBenchmarkReportText();
            if (benchmarkScroll != null)
            {
                Canvas.ForceUpdateCanvases();
                benchmarkScroll.verticalNormalizedPosition = 1f;
            }
        }

        private void StopBenchmarkRunIfActive(bool restorePanel)
        {
            if (!benchmarkRunning) return;
            benchmarkRunning = false;
            if (benchmarkHudRoot != null) benchmarkHudRoot.SetActive(false);
            if (restorePanel)
            {
                SetHostObjectsTemporaryBenchmarkVisibility(visible: false);
                var pageBg = benchmarkPage != null ? benchmarkPage.GetComponent<Image>() : null;
                if (pageBg != null) pageBg.raycastTarget = true;
                if (blocker != null) blocker.enabled = true;
                if (benchmarkArea != null) benchmarkArea.gameObject.SetActive(true);
            }
        }

        private void SetHostObjectsTemporaryBenchmarkVisibility(bool visible)
        {
            if (hiddenHostObjects == null || hiddenHostObjectStates == null) return;
            var count = Math.Min(hiddenHostObjects.Length, hiddenHostObjectStates.Length);
            for (var i = 0; i < count; i++)
            {
                var obj = hiddenHostObjects[i];
                if (obj == null) continue;
                obj.SetActive(visible && hiddenHostObjectStates[i]);
            }
        }

        private void TickBenchmark()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (benchmarkRunning)
            {
                var dt = now - benchmarkLastFrameTimestamp;
                benchmarkLastFrameTimestamp = now;
                if (benchmarkWarmupRemaining > 0)
                {
                    benchmarkWarmupRemaining--;
                    if (benchmarkWarmupRemaining == 0)
                    {
                        benchmarkStartTime = now;
                        benchmarkStartManagedBytes = GC.GetTotalMemory(false);
                        benchmarkStartGcGen0 = GC.CollectionCount(0);
                    }
                    return;
                }

                if (dt > 0.0 && benchmarkSampleCount < BenchmarkMaxSamples)
                    benchmarkFrameSamples[benchmarkSampleCount++] = dt;

                var elapsed = now - benchmarkStartTime;
                var remaining = Math.Max(0.0, BenchmarkDurationSeconds - elapsed);
                if (benchmarkHudLabel != null && (benchmarkSampleCount == 1 || benchmarkSampleCount % 12 == 0))
                {
                    var liveAvgFps = elapsed > 0.05 ? benchmarkSampleCount / elapsed : 0.0;
                    benchmarkHudLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "实测中 {0:F1}s | 均 {1:F0} FPS",
                        remaining,
                        liveAvgFps);
                }

                if (elapsed >= BenchmarkDurationSeconds || benchmarkSampleCount >= BenchmarkMaxSamples)
                    FinishBenchmarkSampling(cancelled: false);
                return;
            }

            if (currentSubpage != benchmarkPage || benchmarkPage == null || !benchmarkPage.activeInHierarchy)
                return;

            if (benchmarkCopyFeedbackUntil > 0f && Time.unscaledTime >= benchmarkCopyFeedbackUntil)
            {
                benchmarkCopyFeedbackUntil = 0f;
                if (benchmarkCopyButton != null) benchmarkCopyButton.Label.text = "复制报告";
            }

            var frameDt = now - benchmarkLiveLastTimestamp;
            benchmarkLiveLastTimestamp = now;
            if (frameDt > 0.0)
            {
                benchmarkLiveFrames++;
                if (frameDt > benchmarkLiveMaxFrame) benchmarkLiveMaxFrame = frameDt;
            }

            var windowElapsed = now - benchmarkLiveWindowStart;
            if (windowElapsed >= 0.5 && benchmarkLiveSummaryText != null)
            {
                var fps = benchmarkLiveFrames / windowElapsed;
                var maxMs = benchmarkLiveMaxFrame * 1000.0;
                var heapMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
                var displayHz = QueryCurrentDisplayRefreshRateHz();
                benchmarkLiveSummaryText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "当前 {0:F0} FPS (max {1:F1}ms) | 屏幕 {2:F0}Hz | 堆 {3:F1}MB",
                    fps,
                    maxMs,
                    displayHz,
                    heapMb);
                benchmarkLiveWindowStart = now;
                benchmarkLiveFrames = 0;
                benchmarkLiveMaxFrame = 0.0;
            }
        }

        private string BuildCompletedBenchmarkSummary(int count, long netManagedBytesDelta, int gcGen0Delta)
        {
            var totalSeconds = 0.0;
            var over167 = 0;
            var over333 = 0;
            for (var i = 0; i < count; i++)
            {
                var d = benchmarkFrameSamples[i];
                benchmarkSortScratch[i] = d;
                totalSeconds += d;
                if (d > 1.0 / 59.0) over167++;
                if (d > 1.0 / 29.5) over333++;
            }
            Array.Sort(benchmarkSortScratch, 0, count);

            var avgSeconds = totalSeconds / count;
            var avgFps = totalSeconds > 0.0 ? count / totalSeconds : 0.0;
            var minDt = benchmarkSortScratch[0];
            var maxDt = benchmarkSortScratch[count - 1];
            var p50Ms = PercentileSorted(benchmarkSortScratch, count, 0.50) * 1000.0;
            var p95Ms = PercentileSorted(benchmarkSortScratch, count, 0.95) * 1000.0;
            var p99Ms = PercentileSorted(benchmarkSortScratch, count, 0.99) * 1000.0;

            var worstOnePercentCount = Math.Max(1, count / 100);
            var worstSum = 0.0;
            for (var i = count - worstOnePercentCount; i < count; i++)
                worstSum += benchmarkSortScratch[i];
            var onePercentLowFps = worstSum > 0.0 ? worstOnePercentCount / worstSum : 0.0;

            var maxFps = minDt > 0.0 ? 1.0 / minDt : 0.0;
            var minFps = maxDt > 0.0 ? 1.0 / maxDt : 0.0;
            var kbPerFrame = netManagedBytesDelta / 1024.0 / count;
            var endHeapMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);

            var sb = new StringBuilder(512);
            sb.AppendLine("【最近一次 10 秒真实场景实测】");
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "采样时长: {0:F2} s ({1} 帧)\n", totalSeconds, count);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "平均帧率: {0:F1} FPS (均耗时 {1:F2} ms)\n", avgFps, avgSeconds * 1000.0);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "1% Low : {0:F1} FPS | 最低/最高: {1:F1} / {2:F1} FPS\n", onePercentLowFps, minFps, maxFps);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "帧耗时分位: P50 {0:F2}ms | P95 {1:F2}ms | P99 {2:F2}ms | Max {3:F2}ms\n",
                p50Ms, p95Ms, p99Ms, maxDt * 1000.0);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "掉帧统计: >16.7ms {0}帧 ({1:F1}%) | >33.3ms {2}帧\n",
                over167, over167 * 100.0 / count, over333);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "托管内存: {0:F1} MB | 净增量 {1:F2} KB/帧 | GC 次数 {2}",
                endHeapMb, kbPerFrame, gcGen0Delta);
            return sb.ToString();
        }

        private static double PercentileSorted(double[] sorted, int count, double p)
        {
            if (count <= 0) return 0.0;
            var idx = Mathf.Clamp(Mathf.CeilToInt((float)(count * p)) - 1, 0, count - 1);
            return sorted[idx];
        }

        private static double QueryCurrentDisplayRefreshRateHz()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var windowManager = activity?.Call<AndroidJavaObject>("getWindowManager");
                using var display = windowManager?.Call<AndroidJavaObject>("getDefaultDisplay");
                using var mode = display?.Call<AndroidJavaObject>("getMode");
                if (mode != null)
                {
                    var hz = mode.Call<float>("getRefreshRate");
                    if (hz > 1f) return hz;
                }
            }
            catch
            {
            }
#endif
            try
            {
                var hz = Screen.currentResolution.refreshRateRatio.value;
                if (hz > 1.0) return hz;
            }
            catch
            {
            }
            return 60.0;
        }

        private void RefreshBenchmarkReportText()
        {
            if (benchmarkReportText == null) return;
            var sb = new StringBuilder(1024);

            sb.AppendLine("【设备与当前画质规格】");
            sb.Append("版本: ").Append(Application.version)
              .Append(" | 图形: ").AppendLine(SystemInfo.graphicsDeviceType.ToString());
            sb.Append("设备: ").Append(SystemInfo.deviceModel)
              .Append(" (").Append(SystemInfo.processorCount).AppendLine(" 核)");
            var displayHz = QueryCurrentDisplayRefreshRateHz();
            var activeAa = ActiveWorldSamplesProvider?.Invoke() ?? settings.WorldSamples;
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "屏幕视口: {0}x{1} @ 物理 {2:F1} Hz | 目标 {3} FPS\n",
                Screen.width, Screen.height, displayHz, settings.TargetFps);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "3D 规格: {0}% 分辨率 | MSAA {1}x(实效{2}x) | 描边:{3}\n",
                settings.ResolutionPercent,
                settings.WorldSamples,
                activeAa,
                settings.EnableCharacterOutline ? "开" : "关");
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "头发画质: {0} | 实验优化: {1}\n",
                settings.HairQuality,
                (int)settings.Optimizations == 0 ? "无" : settings.Optimizations.ToString());

            sb.AppendLine();
            if (!string.IsNullOrEmpty(lastCompletedBenchmarkSummary))
            {
                sb.AppendLine(lastCompletedBenchmarkSummary);
            }
            else
            {
                sb.AppendLine("【真实场景帧率实测】");
                sb.AppendLine("· 点击「自动约会: LiveHouse」（调试模式可用）将使用隔离临时存档副本，把男友力拉满（6/6/6/6 心）后自动前往十羽野 LiveHouse，依次跑完碰面、LiveHouse 主场景、街区逛街、餐厅点餐进食与返程告别，按阶段与全程统计 FPS、1% Low、P95/P99 与掉帧。");
                sb.AppendLine("· 点击「开始 10 秒当前画面实测」则在当前画面下无遮挡采样 10 秒。");
            }

            sb.AppendLine();
            LovePlusStartupTimingHistory.AppendReport(sb);
            benchmarkReportText.text = sb.ToString();
        }

        private void CopyBenchmarkReportToClipboard()
        {
            RefreshBenchmarkReportText();
            if (benchmarkReportText == null) return;
            GUIUtility.systemCopyBuffer = benchmarkReportText.text;
            Play(confirmSound);
            if (benchmarkCopyButton != null)
            {
                benchmarkCopyButton.Label.text = "已复制 ✓";
                benchmarkCopyFeedbackUntil = Time.unscaledTime + 1.8f;
            }
        }
    }
}
