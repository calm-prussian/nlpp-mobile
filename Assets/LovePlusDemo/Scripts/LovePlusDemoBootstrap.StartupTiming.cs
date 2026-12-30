using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo
{
    internal static class LovePlusStartupTimingHistory
    {
        private static readonly object Sync = new object();
        private static readonly List<(string Phase, double Milliseconds)> Phases =
            new List<(string Phase, double Milliseconds)>(24);

        public static double AwakeRealtimeSeconds { get; private set; } = -1.0;
        public static double PostCopyrightLoadingStartedSeconds { get; private set; } = -1.0;
        public static double TitleVisibleSeconds { get; private set; } = -1.0;
        public static double TitleGirl3dReadySeconds { get; private set; } = -1.0;

        public static void NoteAwake(double realtimeSeconds)
        {
            lock (Sync)
            {
                if (AwakeRealtimeSeconds < 0.0)
                    AwakeRealtimeSeconds = realtimeSeconds;
            }
        }

        public static void NotePostCopyrightLoadingStarted(double realtimeSeconds)
        {
            lock (Sync)
            {
                if (PostCopyrightLoadingStartedSeconds < 0.0)
                    PostCopyrightLoadingStartedSeconds = realtimeSeconds;
            }
        }

        public static void NoteTitleVisible(double realtimeSeconds)
        {
            lock (Sync)
            {
                if (TitleVisibleSeconds < 0.0)
                    TitleVisibleSeconds = realtimeSeconds;
            }
        }

        public static void NoteTitleGirl3dReady(double realtimeSeconds)
        {
            lock (Sync)
            {
                if (TitleGirl3dReadySeconds < 0.0)
                    TitleGirl3dReadySeconds = realtimeSeconds;
            }
        }

        public static void RecordPhase(string phase, double milliseconds)
        {
            if (string.IsNullOrEmpty(phase)) return;
            lock (Sync)
            {
                for (var i = 0; i < Phases.Count; i++)
                {
                    if (string.Equals(Phases[i].Phase, phase, StringComparison.Ordinal))
                    {
                        Phases[i] = (phase, milliseconds);
                        return;
                    }
                }
                if (Phases.Count < 48)
                    Phases.Add((phase, milliseconds));
            }
        }

        public static void AppendReport(StringBuilder sb)
        {
            if (sb == null) return;
            double awake, loadingStart, titleVisible, girlReady;
            (string Phase, double Milliseconds)[] snapshot;
            lock (Sync)
            {
                awake = AwakeRealtimeSeconds;
                loadingStart = PostCopyrightLoadingStartedSeconds;
                titleVisible = TitleVisibleSeconds;
                girlReady = TitleGirl3dReadySeconds;
                snapshot = Phases.ToArray();
            }

            sb.AppendLine("【启动阶段耗时拆解】");
            if (awake >= 0.0)
                sb.Append("引擎唤醒 (Awake前): ").Append((awake * 1000.0).ToString("F0", CultureInfo.InvariantCulture)).AppendLine(" ms");
            if (titleVisible > 0.0)
            {
                sb.Append("启动至标题总耗时: ").Append(titleVisible.ToString("F2", CultureInfo.InvariantCulture)).AppendLine(" s");
                if (awake >= 0.0 && titleVisible >= awake)
                    sb.Append("脚本总阶段 (Awake→标题): ").Append(((titleVisible - awake) * 1000.0).ToString("F0", CultureInfo.InvariantCulture)).AppendLine(" ms");
            }
            if (loadingStart >= 0.0 && titleVisible >= loadingStart)
            {
                var netLoadingMs = (titleVisible - loadingStart) * 1000.0;
                sb.Append("版权后 Loading 净等待: ")
                  .Append((netLoadingMs / 1000.0).ToString("F2", CultureInfo.InvariantCulture))
                  .Append(" s (")
                  .Append(netLoadingMs.ToString("F0", CultureInfo.InvariantCulture))
                  .AppendLine(" ms)");
            }
            if (girlReady > 0.0)
            {
                sb.Append("标题 3D 角色就绪时刻: ").Append(girlReady.ToString("F2", CultureInfo.InvariantCulture)).Append(" s");
                if (titleVisible > 0.0)
                    sb.Append(" (标题后 +").Append(Math.Max(0.0, girlReady - titleVisible).ToString("F2", CultureInfo.InvariantCulture)).Append(" s)");
                sb.AppendLine();
            }

            if (snapshot.Length == 0)
            {
                sb.AppendLine("(无细分阶段记录)");
                return;
            }

            for (var i = 0; i < snapshot.Length; i++)
            {
                var item = snapshot[i];
                var shortName = item.Phase.StartsWith("startup/", StringComparison.Ordinal)
                    ? item.Phase.Substring("startup/".Length)
                    : item.Phase;
                sb.Append("  · ").Append(FormatPhaseLabel(shortName)).Append(": ")
                  .Append(item.Milliseconds.ToString("F0", CultureInfo.InvariantCulture)).AppendLine(" ms");
            }

            if (LovePlus.Content.LovePlusResources.TryGetLooseExtraDiagnostics(out var looseDiag) &&
                (looseDiag.FirstDecodes > 0 || looseDiag.PrewarmCandidates > 0))
            {
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "直读贴图缓存: 预热候选 {0} (过滤 {1}) | 命中 {2} | 首解 {3} | 重解 {4} | 淘汰 {5}\n",
                    looseDiag.PrewarmCandidates,
                    looseDiag.PrewarmFilteredOut,
                    looseDiag.CacheHits,
                    looseDiag.FirstDecodes,
                    looseDiag.DuplicateDecodes,
                    looseDiag.Evictions);
            }
        }

        private static string FormatPhaseLabel(string key) => key switch
        {
            "copyright" => "版权声明页总长",
            "setup-selection" => "资源路径检查",
            "content-validation" => "目录扫描与分卷校验",
            "content-scan" => "外部资源扫描",
            "content-mount" => "资源索引挂载",
            "persistent-session" => "存档会话读取",
            "font" => "主字体加载",
            "world-prerequisites" => "3D 场景与材质目录",
            "world-ready" => "3D 世界根节点",
            "title-and-selection-ui" => "标题/选档/日程 UI",
            "gameplay-ui" => "对白/房间/设置 UI",
            "catalogs-and-binding" => "剧本与资源绑定",
            "character-libraries" => "后台角色贴图库",
            "characters-and-standby" => "后台角色预热",
            _ => key,
        };
    }

    public sealed partial class LovePlusDemoBootstrap
    {
        private Action<string, double> startupTimingListener;

        private void EnableStartupTiming()
        {
            LovePlusStartupTimingHistory.NoteAwake(Time.realtimeSinceStartupAsDouble);
            if (startupTimingListener != null) return;
            var logToConsole = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                {
                    if (intent.Call<bool>("getBooleanExtra", "loveplus.startup_timing", false))
                    {
                        logToConsole = true;
                        intent.Call("removeExtra", "loveplus.startup_timing");
                    }
                }
            }
            catch
            {
            }
#endif
            startupTimingListener = (phase, milliseconds) =>
            {
                if (phase == null || !phase.StartsWith("startup/", StringComparison.Ordinal))
                    return;
                LovePlusStartupTimingHistory.RecordPhase(phase, milliseconds);
                if (logToConsole)
                {
                    Debug.Log("LOVEPLUS_STARTUP_TIMING: " + phase + " ms=" +
                        milliseconds.ToString("F1", CultureInfo.InvariantCulture));
                }
            };
            LovePlusModelLoadTiming.Sampled += startupTimingListener;
        }
    }
}
