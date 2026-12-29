using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual InfoPlate view and Bootstrap wait-provider component tests.</summary>
    public static class LovePlusLplusAuxiliaryUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static int checks;
        public static void RunChromeFromCommandLine()
        {
            LovePlusLplusStatusArtPreflight.Validate();
            RunFromCommandLine();
            HudProjection();
            LovePlusLplusToolPanelSmokeTest.RunFromCommandLine();
            Debug.Log(LovePlus.Scenario.Editor.LplusKeywordCompletionSmokeTest.RunChecks());
            Debug.Log(LovePlus.Scenario.Editor.LplusConversationIntegrationSmokeTest.RunChecks());
            Debug.Log("LOVEPLUS_LPLUS_CHROME_PASS: title/footer/status/menu/settings/request/alarm/timer/lifetime");
        }
        private static void HudProjection()
        {
            var node = new GameObject("Lplus HUD Projection Checks", typeof(RectTransform));
            try
            {
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ??
                    Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                var hud = new LovePlusLplusHud(node.transform, font);
                for (var flags = 0; flags < 16; flags++)
                {
                    hud.Refresh((flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, (flags & 8) != 0, 356_000);
                    bool Active(string name) => hud.Root.transform.Find(name).gameObject.activeSelf;
                    Need(Active("Lplus Mail Indicator") == ((flags & 1) != 0) &&
                        Active("Lplus Call Indicator") == ((flags & 2) != 0) &&
                        Active("Lplus Alarm Indicator") == ((flags & 4) != 0) &&
                        Active("Lplus Countdown") == ((flags & 8) != 0), "HUD status slots were coupled or always visible: " + flags);
                }
                hud.Refresh(false, false, false, true, 0);
                var value = hud.Root.GetComponentsInChildren<Text>().Single();
                Need(value.text == "00:00:00" && value.fontSize == 12 && value.transform.parent.GetComponent<RectTransform>().anchoredPosition == new Vector2(0, -35),
                    "Enabled timer at zero disappeared or its digits were not centered.");
                var icon = hud.Root.GetComponentsInChildren<RawImage>().Single(x => x.name == "Lplus Countdown Icon").rectTransform;
                Need(icon.sizeDelta == new Vector2(20,20) && Mathf.Abs(icon.anchoredPosition.x - 10 + value.rectTransform.anchoredPosition.x + value.rectTransform.rect.width / 2) < .01f &&
                    Mathf.Abs(value.rectTransform.anchoredPosition.x - value.rectTransform.rect.width / 2 - icon.anchoredPosition.x - 10 - 2) < .01f,
                    "The countdown group was not centered as a whole or its icon gap was not two units.");
                hud.Refresh(false, false, false, true, 3_661_000);
                Need(value.text == "01:01:01" && hud.Root.GetComponentsInChildren<RawImage>(true).All(x => !x.raycastTarget),
                    "Countdown formatting or status-only input behavior changed.");
                Debug.Log("LOVEPLUS_LPLUS_HUD_PROJECTION_PASS combinations=16 zero/centering/hour/minute/second/read-only-input");
                var state = new ScenarioGameState(); LovePlusLplusHomeSession.InitializeNewSave(state);
                LovePlusLplusSettings.EnableTouchHintsForFirstPortableUse(state);
                Need(state.LplusShared.ReadBits(0x30, 0x1000000) == 0, "First portable touch use did not enable caption display.");
                state.LplusShared.ObserveBits(0x30, 0x1000000, 0x1000000);
                LovePlusLplusSettings.EnableTouchHintsForFirstPortableUse(state);
                Need(state.LplusShared.ReadBits(0x30, 0x1000000) != 0, "Re-entering L+ overwrote an explicit display preference.");
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }
        public static void RunFromCommandLine()
        {
            checks = 0;
            StatusView(); ObjectInterruptAndShadow(); ActualRegisteredWait(); ActualCamera();
            Debug.Log("LOVEPLUS_LPLUS_AUXILIARY_UI_PASS checks=" + checks +
                " actual-InfoPlate/temporary-script-text/Refresh/activity-mode-boundary/Bootstrap-native1/CameraManager32; pixels=0 natural-route=0 device=0");
        }
        private sealed class Wait : LovePlusLplusHomeSession.IWait { public bool Complete { get; set; } = true; }
        private sealed class Host : LovePlusLplusHomeSession.IHost
        {
            public Wait Playback;
            public LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context context) => new Wait();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context context) => new Wait();
            public LovePlusLplusHomeSession.IWait Fade(bool show) => new Wait();
            public LovePlusLplusHomeSession.IDialog ShowGuide(int id, int buttons) => throw new InvalidOperationException("Guide should already be read.");
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context context) => new Wait();
            public ulong SelectObjectScript(LovePlusLplusHomeSession.Context context) => 0x1403840000100000UL;
            public LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context context, LovePlusLplusHomeSession.Playback content)
            { Playback = new Wait { Complete = false }; return Playback; }
            public void Release(LovePlusLplusHomeSession.Context context) { }
        }
        private static void StatusView()
        {
            var node = new GameObject("Lplus Auxiliary UI Checks", typeof(RectTransform), typeof(Canvas));
            try
            {
                node.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                var statuses = LovePlusLpmStatusTextCatalog.LoadFromResources();
                var now = new DateTime(2026, 11, 16, 12, 0, 0); var host = new Host();
                var state = new ScenarioGameState(); LovePlusLplusHomeSession.InitializeNewSave(state);
                state.WriteNativeValue(LovePlusLplusHomeSession.GuideStateKey, 1);
                using var session = new LovePlusLplusHomeSession(0, state, host, () => now,
                    at => new LovePlusLplusTimetable(0, at, 0, _ => 0),
                    _ => Array.Empty<ushort>(), _ => 0, _ => { }, () => (0u, (short)0));
                using var panel = new LovePlusLplusHomePanel(node.transform, font,
                    (category, id) => category == 0x4000 ? statuses.ResolveItem(id) : text.Resolve((ushort)category, id),
                    () => { }, tools: () => { });
                var label = panel.Root.GetComponentsInChildren<Text>(true).Single(x => x.name == "Lplus Activity");
                panel.Refresh(session);
                Need(panel.Root.GetComponentsInChildren<LovePlusTitleBar>(true).Length == 1,
                    "L+ must use the shared title bar rather than a floating activity label.");
                var footer = panel.Root.GetComponentsInChildren<LovePlusTexturedButton>(true);
                Need(footer.Any(x => x.name == "Lplus Exit" &&
                        x.GetComponent<LovePlusArcButtonGraphic>() != null) &&
                    footer.Any(x => x.name == "Lplus Tools" && x.Label.text == "菜单" &&
                        x.GetComponent<LovePlusArcButtonGraphic>() != null),
                    "L+ main actions must be the shared arced footer buttons.");
                Need(!label.enabled && !session.ScriptState.Status.IsKnown,
                    "Unpublished startup InfoPlate became a fabricated label or faulted its task.");
                for (var i = 0; i < 80 && session.NativeState != 9; i++) session.Tick(0);
                Need(session.NativeState == 9 && session.ScriptState.Status.IsKnown, "Actual task did not reach its initial status producer.");
                panel.Refresh(session);
                Need(footer.Single(x => x.name == "Lplus Exit").Label.text == "返回",
                    "Idle activity state 9 must display Pos_LPM_Btn_MOD ('返回'), not '结束对话'.");
                var dateLabel = panel.Root.GetComponentsInChildren<Text>(true).Single(x => x.name == "Lplus Date");
                Need(dateLabel.text == "11/16（一） PM 12:00", "L+ title did not show its live date, weekday and 12-hour clock.");
                Need(label.text == statuses.ResolveItem(session.Current.ActivityLabel), "Base InfoPlate is not actual TRB4000 text.");
                session.Tick(31);
                for (var i = 0; i < 40 && host.Playback == null; i++) session.Tick(0);
                Need(session.Current.Mode == 1 && host.Playback != null && !host.Playback.Complete,
                    "Object script did not enter original mode1 presentation boundary.");
                panel.Refresh(session);
                Need(footer.All(x => !x.gameObject.activeSelf),
                    "L+ footer remains visible while the real object-script playback wait is unfinished.");
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                session.ScriptState.Configure(commands, vm, _ => { });
                Need(vm.Start(Program(Call(484, 10, 71))) == ScenarioRuntimeStatus.Completed, "Actual484 did not publish InfoPlate text.");
                for (var i = 0; i < 5; i++)
                {
                    session.Tick(0); panel.Refresh(session);
                    Need(session.ScriptState.Status.TextItem == 24 && label.text == statuses.ResolveItem(24),
                        "Frame Refresh/unfinished script overwrote temporary native484 text.");
                }
                host.Playback.Complete = true; session.Tick(0); session.Tick(0); panel.Refresh(session);
                Need(session.Current.Mode == 0 && session.ScriptState.Status.TextItem == session.Current.ActivityLabel &&
                    label.text == statuses.ResolveItem(session.Current.ActivityLabel),
                    "Actual mode1→mode0 task boundary did not restore base activity text.");
                for (var i = 0; i < 80 && !session.CanExit; i++) session.Tick(0);
                panel.Refresh(session);
                Need(session.CanExit && footer.All(x => x.gameObject.activeSelf),
                    "L+ footer did not return after playback and appearance preparation completed.");
                //Independent mode2 InfoPlate contract; keyword selection and natural
                //keyword-mode entry are covered by the keyword/session suites.
                session.ScriptState.Status.RestoreActivity(session.Current.ActivityLabel, 2); panel.Refresh(session);
                Need(label.text == string.Empty, "Mode2 original empty status is replaced with the base activity by Refresh.");
                session.ScriptState.Status.SetScriptSelector(2); panel.Refresh(session);
                Need(label.text == statuses.ResolveItem(1), "Mode2 temporary status could not be displayed.");
                session.ScriptState.Status.RestoreActivity(session.Current.ActivityLabel, 0); panel.Refresh(session);
                Need(label.text == statuses.ResolveItem(session.Current.ActivityLabel), "Mode2 exit did not restore the base status sink.");
                panel.Dispose(); Need(!panel.Root, "Retired InfoPlate view still exists.");
                Need(vm.Start(Program(Call(484, 10, 71))) == ScenarioRuntimeStatus.Completed,
                    "A disposed view wrongly retired the live script owner.");
                panel.Refresh(session); //Retired renderer must not touch a destroyed Text.
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }
        private sealed class InterruptHost : LovePlusLplusHomeSession.IHost, LovePlusLplusHomeSession.IObjectInterruptHost
        {
            public Wait Playback, FadeOut;
            public int StoppedObjects;
            public LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context context) => new Wait();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context context) => new Wait();
            public LovePlusLplusHomeSession.IWait Fade(bool show) => show ? new Wait() : (FadeOut = new Wait { Complete = false });
            public LovePlusLplusHomeSession.IDialog ShowGuide(int id, int buttons) => throw new InvalidOperationException("Guide should already be read.");
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context context) => new Wait();
            public ulong SelectObjectScript(LovePlusLplusHomeSession.Context context) => 0x0103ba0007000000UL;
            public LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context context, LovePlusLplusHomeSession.Playback content)
            { Playback = new Wait { Complete = false }; return Playback; }
            public void StopObjectScript(LovePlusLplusHomeSession.Context context) { StoppedObjects++; }
            public void Release(LovePlusLplusHomeSession.Context context) { }
        }
        public static void RunObjectInterruptAndShadowFromCommandLine()
        {
            checks = 0;
            ObjectInterruptAndShadow();
            ActualRegisteredWait();
            ActualCamera();
            Debug.Log("LOVEPLUS_LPLUS_OBJECT_INTERRUPT_SHADOW_PASS checks=" + checks);
        }
        private static void ObjectInterruptAndShadow()
        {
            var node = new GameObject("Lplus Object Interrupt & Shadow Checks", typeof(RectTransform), typeof(Canvas));
            try
            {
                node.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ??
                    Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ??
                    Resources.GetBuiltinResource<Font>("Arial.ttf");
                var text = LovePlusFriendMailTextCatalog.TryLoadFromResources();
                var now = new DateTime(2026, 12, 23, 18, 18, 0);
                var host = new InterruptHost();
                var state = new ScenarioGameState();
                LovePlusLplusHomeSession.InitializeNewSave(state);
                state.WriteNativeValue(LovePlusLplusHomeSession.GuideStateKey, 1);
                var overlayBlocked = true;
                using var session = new LovePlusLplusHomeSession(2, state, host, () => now,
                    at => new LovePlusLplusTimetable(2, at, 0, _ => 0),
                    _ => Array.Empty<ushort>(), _ => 0, _ => { }, () => (0u, (short)0));
                using var panel = new LovePlusLplusHomePanel(node.transform, font,
                    (category, id) => text != null ? text.Resolve((ushort)category, id) : $"0x{category:x4}:{id}",
                    () => { if (session.CanInterruptObject && !overlayBlocked) session.RequestInterruptObject(); },
                    tools: () => { },
                    isObjectInterruptBlocked: () => overlayBlocked);
                for (var i = 0; i < 80 && session.NativeState != 9; i++)
                {
                    if (host.FadeOut != null) host.FadeOut.Complete = true;
                    session.Tick(0);
                }
                Need(session.NativeState == 9, "Interrupt check did not reach state 9.");
                session.Tick(31);
                for (var i = 0; i < 20 && host.Playback == null; i++)
                {
                    if (host.FadeOut != null) host.FadeOut.Complete = true;
                    session.Tick(0);
                }
                Need(session.NativeState == 11 && session.CanInterruptObject, "State 11 did not arm UI state 1 interrupt.");
                var exitBtn = panel.Root.GetComponentsInChildren<LovePlusTexturedButton>(true).Single(x => x.name == "Lplus Exit");
                var toolsBtn = panel.Root.GetComponentsInChildren<LovePlusTexturedButton>(true).Single(x => x.name == "Lplus Tools");
                // While script dialogue/overlay is active on single-screen mobile, footer stays suppressed.
                panel.Refresh(session);
                Need(!exitBtn.gameObject.activeSelf && !toolsBtn.gameObject.activeSelf,
                    "UI state 1 button overlapped active single-screen dialogue overlay.");
                // Once dialogue closes (e.g. a954.object[6] 30s off-screen wait), UI state 1 shows Pos_LPM_Btn_MOD ("返回") only.
                overlayBlocked = false;
                panel.Refresh(session);
                Need(exitBtn.gameObject.activeSelf && exitBtn.interactable && exitBtn.Label.text == "返回" &&
                    !toolsBtn.gameObject.activeSelf,
                    "UI state 1 did not show Pos_LPM_Btn_MOD ('返回') without Pos_LPM_Btn_MNU ('菜单').");
                exitBtn.onClick.Invoke();
                panel.Refresh(session);
                Need(!session.CanInterruptObject && !exitBtn.gameObject.activeSelf && host.StoppedObjects == 0 &&
                    host.FadeOut != null && !host.FadeOut.Complete,
                    "Clicking '返回' in state 11 did not hide button and wait for white fade-out.");
                host.FadeOut.Complete = true;
                for (var i = 0; i < 40 && session.NativeState != 9; i++) session.Tick(0);
                panel.Refresh(session);
                Need(host.StoppedObjects == 1 && session.NativeState == 9 && session.CanExit &&
                    exitBtn.gameObject.activeSelf && exitBtn.Label.text == "返回" && toolsBtn.gameObject.activeSelf,
                    "Interrupting state 11 did not stop object script and restore state 9 ('返回' + '菜单') footer.");

                // Native 0x5bda4c..0x5bdac8: actorShadow tracks bone 12 (hip) X/Z + ShadowOffsets[girl], Y=0.
                var rootObj = new GameObject("Shadow Coordinate Check");
                try
                {
                    var bootstrap = rootObj.AddComponent<LovePlusDemoBootstrap>();
                    var coord = new GameObject("Original Coordinate").transform;
                    coord.SetParent(rootObj.transform, false);
                    coord.localPosition = new Vector3(0f, -1.26f, 0f);
                    coord.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    coord.localScale = Vector3.one * 1.55f;
                    var avatar = coord.gameObject.AddComponent<LovePlusCharacterAvatarController>();
                    var visual = new GameObject("Visual");
                    visual.transform.SetParent(coord, false);
                    var hip = new GameObject("bone_12").transform;
                    hip.SetParent(visual.transform, false);
                    hip.localPosition = new Vector3(1.85f, 0.82f, -0.45f);
                    var identity = visual.AddComponent<LovePlus.Models.LovePlusModelIdentity>();
                    identity.InitializeDocument(Newtonsoft.Json.Linq.JObject.Parse(
                        "{\"nodes\":[{\"name\":\"bone_12\",\"extras\":{\"globalBoneId\":12}}]}"));
                    typeof(LovePlusCharacterAvatarController).GetField("activeVisual", Private).SetValue(avatar, visual);
                    typeof(LovePlusDemoBootstrap).GetField("originalCharacterCoordinateRoot", Private).SetValue(bootstrap, coord);
                    typeof(LovePlusDemoBootstrap).GetField("characterAvatar", Private).SetValue(bootstrap, avatar);
                    typeof(LovePlusDemoBootstrap).GetField("actorShadowGirl", Private).SetValue(bootstrap, 2);
                    var shadowPos = (Vector3)typeof(LovePlusDemoBootstrap).GetMethod("ActorShadowPosition", Private).Invoke(bootstrap, null);
                    Need(Mathf.Abs(shadowPos.x - 1.85f) < 1e-4f &&
                        Mathf.Abs(shadowPos.y) < 1e-5f &&
                        Mathf.Abs(shadowPos.z - (-0.45f + 0.02f)) < 1e-4f,
                        "ActorShadowPosition did not follow bone 12 X/Z + ShadowOffsets[2] on floor Y=0: " + shadowPos);
                }
                finally { UnityEngine.Object.DestroyImmediate(rootObj); }
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }
        private static void ActualRegisteredWait()
        {
            foreach (var lplus in new[] { false, true })
            {
                var node = new GameObject("Lplus Actual Native1 Provider Checks"); node.SetActive(false);
                try
                {
                    //Inactive host intentionally avoids Awake/game initialization.
                    var bootstrap = node.AddComponent<LovePlusDemoBootstrap>();
                    typeof(LovePlusDemoBootstrap).GetField("scenarioPresentation", Private)
                        .SetValue(bootstrap, node.AddComponent<UnityScenarioPresentationSink>());
                    var driver = node.AddComponent<ScenarioRuntimeDriver>();
                    var makeWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateScenarioAllWaitTicket", Private);
                    Need(makeWait != null, "Actual Bootstrap cmdAllWait provider was removed.");
                    var commands = LovePlusNativeCommands.CreateDefault(null, createAllWaitTicket: () =>
                        (ScenarioAsyncTicket)makeWait.Invoke(bootstrap, null));
                    driver.Initialize(new ScenarioGameState(), commands);
                    typeof(LovePlusDemoBootstrap).GetField("scenarioDriver", Private).SetValue(bootstrap, driver);
                    var vm = driver.Runtime; vm.RejectGenericPortableCommands = true;
                    var loaded = new TaskCompletionSource<bool>(); var clears = 0;
                    using var table = new LovePlusLplusTableTask(_ => loaded.Task, () => clears++);
                    using var standalone = new LovePlusLplusStandaloneTable(() => table);
                    LovePlusLplusTableCommands.Bind(vm, new LovePlusLplusTableCommands.Inputs
                    { LplusPresent = lplus, Lplus = table, Standalone = standalone });
                    Need(vm.Start(Program(Call(485, 10, 3), Call(1, 20))) == ScenarioRuntimeStatus.Suspended,
                        "Actual Bootstrap native1 provider ignored original table loading: " + vm.Error);
                    var barrier = (ScenarioAllPresentationBarrier)typeof(LovePlusDemoBootstrap)
                        .GetProperty("AllPresentationBarrier", Private).GetValue(bootstrap);
                    var ticket = vm.PendingTicket;
                    Need(ticket != null && barrier.OwnsScopedWait(vm, ticket) && !barrier.IsComplete(ticket),
                        "Actual registered485 predicate was replaced by an immediate/default wait.");
                    loaded.SetResult(true);
                    Need(barrier.IsComplete(ticket) && vm.Resume(ticket) == ScenarioRuntimeStatus.Completed && vm.RegisteredAsyncCommands.Count == 0,
                        "Actual load completion failed to release Bootstrap cmdAllWait.");
                    Need(vm.Start(Program(Call(486, 10))) == ScenarioRuntimeStatus.Completed, "Actual default486 failed.");
                    if (lplus) Need(table.Resource == 0 && clears == 2, "L+486 did not release its actual table immediately.");
                    else
                    {
                        Need(standalone.Current == table && table.RetirementRequested && clears == 1,
                            "Standalone486 synchronously destroyed its table.");
                        standalone.Tick(); Need(standalone.Current == null && clears == 2, "Standalone retirement did not release on the scheduled tick.");
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(node); }
            }
        }
        private static void ActualCamera()
        {
            var node = new GameObject("Lplus Actual Camera32 Checks"); node.SetActive(false);
            try
            {
                var camera = node.AddComponent<LovePlusCameraPresentationController>();
                var commands = LovePlusNativeCommands.CreateDefault(null, camera: camera);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = new LovePlusLoverScriptProcessState() };
                LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs { ProcessOwner = vm.LoverScriptProcess });
                Need(camera.NativeDirectPadEnabled == true, "Fresh CameraManager differs from original22eaa4=1.");
                Need(vm.Start(Program(Call(32, 10, 0x10000))) == ScenarioRuntimeStatus.Completed && camera.NativeDirectPadEnabled == true,
                    "Actual CameraManager native32 did not retain full-word nonzero input.");
                Need(vm.Start(Program(Call(32, 10, 1, 0))) == ScenarioRuntimeStatus.Completed && camera.NativeDirectPadEnabled == false && vm.ReturnValue == 2,
                    "Actual camera32 did not use its last argument/arity.");
                Need(vm.Start(Program(Call(32, 10))) == ScenarioRuntimeStatus.Completed && camera.NativeDirectPadEnabled == false,
                    "Zero-arity native32 changed actual camera state.");
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }
        private static void Need(bool value, string reason)
        { checks++; if (!value) throw new InvalidOperationException(reason); }
    }
}
