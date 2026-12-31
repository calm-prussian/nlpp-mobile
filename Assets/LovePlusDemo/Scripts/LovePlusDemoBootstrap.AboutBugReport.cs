using System;
using System.IO;
using System.Linq;
using System.Text;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusDebugFrameRate debugFrameRate;
        private Func<bool> debugEnvironmentOverride;

        public bool IsDefaultDebugBuild =>
            debugEnvironmentOverride?.Invoke() ?? LovePlusGameSettingsState.IsDefaultDebugEnvironment();

        public bool IsDebugModeEnabled =>
            (gameSettings ?? LovePlusGameSettingsStore.Load()).IsDebugModeEnabled(IsDefaultDebugBuild);

        public bool IsFpsOverlayEnabled =>
            IsDebugModeEnabled && (gameSettings ?? LovePlusGameSettingsStore.Load()).ShowDebugFps;

        public bool IsDebugGalleryUnlockEnabled =>
            IsDebugModeEnabled && (gameSettings ?? LovePlusGameSettingsStore.Load()).DebugUnlockAllGallery;

        public bool IsExperimentalVrCameraEnabled =>
            (gameSettings ?? LovePlusGameSettingsStore.Load()).EnableExperimentalVrCamera;

        private void ShowTitleAboutPage()
        {
            CreateGameSettingsOverlay();
            if (TryTitleSettingsTransition(ShowTitleAboutPage)) return;
            settingsOverlay?.ShowAbout(LovePlusGameSettingsHost.Title, RefreshTitleOptionsLayout, titleOptionsRoot);
        }

        private void ShowLoverAboutPage()
        {
            CreateGameSettingsOverlay();
            settingsOverlay?.ShowAbout(
                LovePlusGameSettingsHost.Myroom,
                () =>
                {
                    RestoreLoverRoomMenuAfterOverlay();
                    if (loverRoomShellRoot != null && loverRoomShellRoot.activeInHierarchy)
                        ShowLoverSettingsMenu(loverSettingsFromSkip);
                },
                loverInventoryRoot,
                loverRoomPageHeader);
        }

        public void RefreshDebugFeatureAvailability()
        {
            var debugEnabled = IsDebugModeEnabled;

            if (debugFrameRate != null)
                debugFrameRate.gameObject.SetActive(IsFpsOverlayEnabled);

            if (!debugEnabled)
            {
                friendProgressPanel?.Hide();
                debugClockDialog?.Hide();
            }

            if (eventGalleryUi != null)
            {
                var unlockAll = IsDebugGalleryUnlockEnabled;
                if (eventGalleryUi.AllContentAvailable != unlockAll)
                {
                    eventGalleryUi.SetAllContentAvailable(unlockAll);
                    if (capsuleCatalog != null && capsuleProgress != null)
                        BindCapsuleGalleryPage();
                }
            }

            RefreshTitleOptionsLayout();

            foreach (var widgets in scenarioHudInstances)
            {
                if (widgets == null) continue;
                UpdateHudBadgeDebugInteractivity(widgets, isLoverHomeHud: false, debugEnabled);
            }

            if (loverHomeHud != null)
                UpdateHudBadgeDebugInteractivity(loverHomeHud, isLoverHomeHud: true, debugEnabled);

            if (travelHomeHud != null)
                UpdateHudBadgeDebugInteractivity(travelHomeHud, isLoverHomeHud: false, debugEnabled);
        }

        private void UpdateHudBadgeDebugInteractivity(ScenarioHudWidgets widgets, bool isLoverHomeHud, bool debugEnabled)
        {
            if (widgets.SeasonBadge != null && widgets.SeasonBadge.TryGetComponent<Button>(out var seasonButton))
                seasonButton.interactable = debugEnabled;

            if (widgets.ModeBadge != null && widgets.ModeBadge.TryGetComponent<Button>(out var modeButton))
            {
                if (isLoverHomeHud)
                {
                    modeButton.interactable = debugEnabled;
                }
                else
                {
                    var loverTime = CurrentLoverScriptTime;
                    modeButton.interactable = debugEnabled &&
                        (CanOpenFriendProgress() || (loverTime.HasValue && CanInspectRealtimeScript));
                }
            }
        }

        public string BuildApplicationBugReport()
        {
            LovePlusDiagnosticLogBuffer.EnsureInstalled();
            var sb = new StringBuilder(4096);
            var settingsSnapshot = gameSettings ?? LovePlusGameSettingsStore.Load();
            var buildLabel = Application.isEditor && IsDefaultDebugBuild
                ? "Unity Editor (Debug)"
                : (IsDefaultDebugBuild ? "Development / Debug" : "Release");

            sb.AppendLine("=== LovePlus Unity Bug 诊断报告 ===");
            sb.AppendLine($"生成时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
            sb.AppendLine($"应用版本: v{Application.version} | Unity {Application.unityVersion} | 构建类型: {buildLabel} | 调试模式: {(IsDebugModeEnabled ? "开启" : "关闭")}");
            sb.AppendLine($"运行平台: {Application.platform} | 操作系统: {SystemInfo.operatingSystem}");
            sb.AppendLine($"设备硬件: {SystemInfo.deviceModel} | CPU: {SystemInfo.processorType} ({SystemInfo.processorCount}核) | RAM: {SystemInfo.systemMemorySize} MB");
            sb.AppendLine($"图形显示: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize} MB) | 分辨率: {Screen.width}x{Screen.height} | SafeArea: {Screen.safeArea.x:0},{Screen.safeArea.y:0},{Screen.safeArea.width:0}x{Screen.safeArea.height:0}");
            sb.AppendLine($"显示设置: 高清CG={(settingsSnapshot.UseHighDefinitionCg ? "开" : "关")} | 高清背景={(settingsSnapshot.UseHighDefinitionBackgrounds ? "开" : "关")} | 背景虚化={(settingsSnapshot.BlurSceneBackgrounds ? "开" : "关")} | UI字体={settingsSnapshot.InterfaceFontId} | 剧情字体={settingsSnapshot.StoryFontId} | 扩展资源={DescribeExtraResourceState()}");
            sb.AppendLine($"3D画质设置: 目标帧率={settingsSnapshot.TargetFps} FPS (刷新率={Screen.currentResolution.refreshRateRatio.value:0.#}Hz) | 3D分辨率={settingsSnapshot.ResolutionPercent}% | 抗锯齿={(settingsSnapshot.WorldSamples > 1 ? $"MSAA {settingsSnapshot.WorldSamples}x" : "关")} | 头发画质={settingsSnapshot.HairQuality} | 角色描边={(settingsSnapshot.EnableCharacterOutline ? "开" : "关")} | 实验性优化={settingsSnapshot.Optimizations} | 实验VR摄影={(settingsSnapshot.EnableExperimentalVrCamera ? "开" : "关")}");

            sb.AppendLine();
            sb.AppendLine("=== 当前上下文与存档信息 ===");
            sb.AppendLine($"当前模式: {activePlayMode} | 画面: {DescribeCurrentUiContext()}");
            AppendSessionDiagnosticSection(sb);

            sb.AppendLine();
            sb.AppendLine("=== 最新运行日志 ===");
            sb.AppendLine(LovePlusDiagnosticLogBuffer.FormatRecentLogs(60));
            return sb.ToString().TrimEnd();
        }

        private string DescribeExtraResourceState()
        {
            try
            {
                var root = ResolveDebugExtraContainerRoot();
                if (string.IsNullOrEmpty(root)) return "未挂载外部目录";
                if (Directory.Exists(Path.Combine(root, "extra"))) return "extra开启";
                if (Directory.Exists(Path.Combine(root, "extra.disabled"))) return "extra关闭";
                return "extra未安装";
            }
            catch
            {
                return "未知";
            }
        }

        private string DescribeCurrentUiContext()
        {
            if (titleRoot != null && titleRoot.activeInHierarchy) return "标题画面";
            if (loverTravelRoot != null && loverTravelRoot.activeInHierarchy) return "旅行主页";
            if (loverHomeRoot != null && loverHomeRoot.activeInHierarchy)
                return IsSkipHome ? "恋人房间 (SKIP)" : "恋人房间 (REAL)";
            if (loverRoomShellRoot != null && loverRoomShellRoot.activeInHierarchy)
                return loverInventoryRoot != null ? $"恋人子菜单 ({loverInventoryRoot.name})" : "恋人子页面";
            if (roomRoot != null && roomRoot.activeInHierarchy) return "朋友房间";
            if (dialogueRoot != null && dialogueRoot.activeInHierarchy) return "剧情演出画面";
            return FriendModeDebugObservationSource();
        }

        private void AppendSessionDiagnosticSection(StringBuilder sb)
        {
            try
            {
                var isSkip = IsSkipHome && skipSession?.Progression?.LoverMode?.IsActive == true;
                var isTravel = !isSkip && loverTravelSession != null && !loverTravelSession.IsDisposed;
                var isLover = isSkip || isTravel || persistentSession?.Progression?.LoverMode?.IsActive == true;

                if (isLover)
                {
                    var loverReport = CaptureLoverDebugData()?.BuildBugReportText();
                    if (!string.IsNullOrWhiteSpace(loverReport))
                    {
                        sb.AppendLine(loverReport);
                        return;
                    }
                }

                if (persistentSession?.HasLoadedSave == true &&
                    persistentSession.Progression?.FriendMode?.IsActive == true)
                {
                    friendProgressDatabase ??= LovePlusFriendConditionDatabase.LoadFromResources();
                    var selectedGirl = Enumerable.Range(0, 3)
                        .OrderByDescending(g => persistentSession.Progression.Relationship((uint)g).NativeCandidateScore)
                        .First();
                    var friendReport = new LovePlusFriendProgressDebug(
                        persistentSession.Progression,
                        persistentSession.ScenarioState,
                        persistentSession.StoryMode,
                        friendProgressDatabase,
                        selectedGirl,
                        CaptureFriendProgressRuntimeInfo(isLover: false)).BuildBugReportText();
                    if (!string.IsNullOrWhiteSpace(friendReport))
                    {
                        sb.AppendLine(friendReport);
                        return;
                    }
                }

                if (persistentSession?.HasLoadedSave == true)
                {
                    sb.AppendLine($"已加载存档槽: {persistentSession.SlotName} (rev {persistentSession.Revision}) | StoryPhase={persistentSession.StoryMode?.Phase}");
                }
                else
                {
                    sb.AppendLine("当前尚未进入活跃游戏存档（例如位于标题界面）。");
                }
            }
            catch (Exception error)
            {
                sb.AppendLine("采集存档上下文时出现异常: " + LovePlusDiagnosticLogBuffer.SanitizeText(error.Message));
            }
        }
    }
}
