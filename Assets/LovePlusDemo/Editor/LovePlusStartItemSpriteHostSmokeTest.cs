using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual Bootstrap ItemSprite binding and lifetime. Existing PNG
    /// rendering is covered separately by ItemSpriteOutputSmokeTest; no fake
    /// readiness or item acquisition is used to pass this host check.</summary>
    public static class LovePlusStartItemSpriteHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var folder = Path.Combine(Path.GetTempPath(), "loveplus-item995-" + Guid.NewGuid().ToString("N"));
            var root = new GameObject("995 actual Bootstrap binding"); root.SetActive(false);
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var ui = new GameObject("995 existing UI surface", typeof(RectTransform)); ui.transform.SetParent(root.transform, false);
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder), localNowProvider: () => new DateTime(2026, 11, 14, 12, 0, 0));
                session.StartNewGame(LovePlusPlayerProfile.CreateDefault(), deleteExistingSave: false);
                Set(host, "persistentSession", session); Set(host, "scenarioDriver", driver);
                Set(host, "safeAreaRoot", ui.GetComponent<RectTransform>()); Set(host, "uiFont", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                foreach (var replay in new byte[] { 0, 1, 2 })
                {
                    var state = new ScenarioGameState(); state.BindRandomStream(new ScenarioRandomStream(995));
                    var stateBefore = JsonConvert.SerializeObject(state.CaptureSnapshot());
                    var liveBefore = JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot());
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    driver.Initialize(state, commands);
                    var vm = driver.Runtime; vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay); vm.RejectGenericPortableCommands = true;
                    Invoke(host, "ConfigureScenarioItemSprite", commands, replay);
                    var presenter = Get<LovePlusItemSpritePresenter>(host, "itemSpritePresenter");
                    Need(presenter != null && ReferenceEquals(vm.ItemSpriteProcess, presenter.Process), "Bootstrap995 did not use its actual shared Process+108 owner.");
                    Need(vm.Start(StartItemSpriteCommandSmokeTest.Program(995, new uint[] { 0x10000, 6 })) == ScenarioRuntimeStatus.Completed &&
                        presenter.Process.CurrentRequest == null && vm.ReturnValue == 2, "Bootstrap995 truncated a full-u32 item or started an invalid request.");
                    Need(vm.Start(StartItemSpriteCommandSmokeTest.Program(995, new uint[] { 26, 6 })) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 2 &&
                        vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0 && !presenter.Process.Giving,
                        "Actual995 blocked, called gift business, or forced category6 into Giving mode: " + vm.Error);
                    var request = presenter.Process.CurrentRequest;
                    var metadata = LovePlusInventoryPresentationCatalog.Resolve(6, 26);
                    var text = LovePlusFriendMailTextCatalog.LoadFromResources().Resolve((ushort)metadata.NameTable, metadata.NameEntry);
                    Need(request != null && request.Icon == metadata.IconSelector && request.Name == text && !request.Giving.HasValue &&
                        !string.IsNullOrWhiteSpace(text) && !string.IsNullOrEmpty(metadata.Artwork), "Bootstrap995 failed to reuse actual catalog/PNG/name metadata.");
                    Need(vm.Start(StartItemSpriteCommandSmokeTest.Program(349, Array.Empty<uint>())) == ScenarioRuntimeStatus.Completed && presenter.Process.CloseRequested,
                        "995 and349 did not share the same actual process.");
                    var generation = presenter.Process.ResourceGeneration;
                    Invoke(host, "StopScenarioItemSprite", false);
                    Need(replay == 0 ? !presenter.IsRetired : presenter.IsRetired,
                        "Native END changed the existing live-Home retention/replay-retirement contract.");
                    Invoke(host, "RetireScenarioItemSprite");
                    Need(presenter.IsRetired && presenter.Process.IsRetired && vm.ItemSpriteProcess == null &&
                        !presenter.Process.CompleteItemResource(generation, true), "Retirement retained the actual995 resource owner or callback.");
                    Need(vm.Start(StartItemSpriteCommandSmokeTest.Program(995, Array.Empty<uint>())) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException,
                        "An old995 command revived its retired presenter.");
                    Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == stateBefore && JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot()) == liveBefore,
                        "Actual995 presentation or retirement changed private/live game state or RNG.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            Debug.Log("LOVEPLUS_START_ITEM_SPRITE_HOST_PASS checks=" + checks +
                " actual-Bootstrap/live-replay1-2/shared108/real774-metadata-name-PNG/349/END-retention/exit-retirement/old-VM-and-resource-guard/no-state-or-RNG; graphics=separate-output-suite natural_eligibility=0 device=0");
        }
        private static void Set(object value, string name, object data) => value.GetType().GetField(name, Private).SetValue(value, data);
        private static T Get<T>(object value, string name) => (T)value.GetType().GetField(name, Private).GetValue(value);
        private static object Invoke(object value, string name, params object[] arguments) => value.GetType().GetMethod(name, Private).Invoke(value, arguments);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
