using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScenarioAppearanceSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int stage;
        private static double deadline;
        private static string failure;
        private static string oldSaveRoot;
        private static bool oldOptionsEnabled;
        private static EnterPlayModeOptions oldOptions;
        private static readonly string Output = Path.GetFullPath("build/appearance-regression-20260930");

        public static void RunFromCommandLine()
        {
            LovePlusFriendCoordinateSmokeTest.RunFromCommandLine();
            LovePlusNativeMp3StateSmokeTest.RunFromCommandLine();
            Directory.CreateDirectory(Output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(Output, "editor-saves"));
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = 0;
                deadline = EditorApplication.timeSinceStartup + 180;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                if (failure != null) Debug.LogError("LOVEPLUS_SCENARIO_APPEARANCE_FAILED: " + failure);
                else Debug.Log("LOVEPLUS_SCENARIO_APPEARANCE_OK");
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Appearance stage " + stage);
                var host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                if (stage == 0)
                {
                    if (Get<LovePlusTitlePresentationController>(host, "titlePresentation").Phase != LovePlusTitlePhase.TouchStart) return;
                    Replay(host, "a142", 68, 11);
                    stage = 1;
                    return;
                }
                var driver = Get<ScenarioRuntimeDriver>(host, "scenarioDriver");
                var session = Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession");
                if (driver == null || session.IsAppearanceLoading || driver.Runtime.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
                if (stage % 2 == 1 && !session.HasLoadedExternalModel)
                {
                    typeof(LovePlusDemoBootstrap).GetMethod("OnScenarioAdvance", Private).Invoke(host, null);
                    return;
                }
                var girl = stage % 2 == 1 ? 2u : 0u;
                var fashion = Get<LovePlusFashionPresentationController>(host, "fashionPresentation");
                var materials = session.ActiveVisual == null ? Array.Empty<Material>() : session.ActiveVisual
                    .GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().ToArray();
                var snapshot = new
                {
                    stage, variant = session.CurrentVariantId, session.IsActive,
                    components = session.ActiveFashionComponentIds,
                    fashion = fashion.CaptureState(girl),
                    materials = materials.Select(m => new { m.name, shader = m.shader.name,
                        lighting = m.GetTag("LovePlusLightingProgram", false),
                        hair = m.HasProperty("_HairColor") ? m.GetColor("_HairColor").ToString() : "",
                        constant0 = m.HasProperty("_NativeConstant0") ? m.GetColor("_NativeConstant0").ToString() : "",
                        constant1 = m.HasProperty("_NativeConstant1") ? m.GetColor("_NativeConstant1").ToString() : "",
                        texture = m.mainTexture == null ? "null" : m.mainTexture.name })
                };
                File.WriteAllText(Path.Combine(Output, "stage-" + stage + ".json"), JsonConvert.SerializeObject(snapshot, Formatting.Indented));
                Debug.Log("LOVEPLUS_APPEARANCE_REPRO: " + stage + " " + session.CurrentVariantId + " components=" + string.Join(",", session.ActiveFashionComponentIds));
                if (!session.CurrentVariantId.StartsWith(girl == 2 ? "fsp:nene:" : "fsp:manaka:", StringComparison.Ordinal))
                    throw new InvalidOperationException("School coordinate did not replace baseline outfit: " + session.CurrentVariantId);
                var expectedSkin = LovePlusNativeMaterialState.Constant0((int)girl, 0, 0);
                if (materials.Where(m => m.GetTag("LovePlusConstant0Usage", false) != "0" && m.HasProperty("_NativeConstant0"))
                    .Any(m => m.GetColor("_NativeConstant0") != expectedSkin))
                    throw new InvalidOperationException("Published school model did not receive character skin state.");
                if (stage < 4)
                {
                    stage++;
                    Replay(host, stage % 2 == 1 ? "a142" : "t051", stage % 2 == 1 ? 68 : 0, stage % 2 == 1 ? 11 : 0);
                }
                else Finish();
            }
            catch (Exception exception) { failure = exception.ToString(); Finish(); }
        }

        private static void Replay(LovePlusDemoBootstrap host, string script, int index, int selector)
        {
            var catalog = Get<LovePlusScenarioPlayerCatalogDocument>(host, "scriptBankCatalog");
            Set(host, "selectedScriptBankEntry", catalog.RequireEntry("script/" + script));
            Set(host, "scriptBankObjectIndex", index);
            Set(host, "scriptBankEntrySelector", selector);
            if (stage < 2) Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession").ReleasePreparedResources();
            Get<LovePlusFashionPresentationController>(host, "fashionPresentation").InitializeCharacter(script[0] == 'a' ? 2u : 0u);
            typeof(LovePlusDemoBootstrap).GetMethod("StartScriptBankReplay", Private).Invoke(host, null);
        }

        private static T Get<T>(object host, string field) => (T)host.GetType().GetField(field, Private).GetValue(host);
        private static void Set(object host, string field, object value) => host.GetType().GetField(field, Private).SetValue(host, value);
        private static void Finish()
        {
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
