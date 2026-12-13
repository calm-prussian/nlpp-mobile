using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusExamCorrectHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var folder = Path.Combine(Path.GetTempPath(), "loveplus-exam-" + Guid.NewGuid().ToString("N"));
            var root = new GameObject("Exam actual reviewed binding"); root.SetActive(false);
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var fashion = root.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(LovePlusFashionDocument.FromJson(File.ReadAllText("build/LovePlusContentFull/v1/performance/unity_fashion_v1.json")));
                var audio = root.AddComponent<UnityScenarioAudioSink>();
                audio.Initialize(LovePlus.Scenario.Editor.NativeAudioVolumeSmokeTest.Document(), null);
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder),
                    localNowProvider: () => new DateTime(2026, 11, 13, 9, 0, 0));
                session.StartNewGame(LovePlusPlayerProfile.CreateDefault(), deleteExistingSave: false);
                Set(host, "persistentSession", session); Set(host, "scenarioDriver", driver); Set(host, "fashionPresentation", fashion);
                Set(host, "audioPresentation", audio);
                Set(host, "activePlayMode", Enum.Parse(typeof(LovePlusDemoBootstrap).GetNestedType("DemoPlayMode", BindingFlags.NonPublic), "ScheduledEvent"));
                foreach (var replay in new byte?[] { null, 0, 1, 2 })
                {
                    //null is the real ordinary Friend host with no Lover-only
                    //adapter. Typed modes are explicit binding boundary inputs.
                    var game = session.ScenarioState;
                    var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                    var commands = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                    driver.Initialize(game, commands);
                    var runtime = driver.Runtime; runtime.RejectGenericPortableCommands = true;
                    runtime.BindScriptInputs(new DateTime(2026, 11, 13, 9, 0, 0), session.StoryMode.Profile);
                    if (replay.HasValue) runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay.Value);
                    Set(host, "activeScenarioState", game);
                    Invoke(host, "ConfigureReviewedStateQueryOwners", commands);
                    Need(Run(runtime, Call(1078, 0x87654321u), Call(1079)) == (replay == 1 ? 0u : 0x87654321u),
                        "Formal reviewed binding lost actual shared raw score or replay gate.");
                    Need(Run(runtime, Call(1079)) == 0, "New admitted root retained the previous exam score.");
                    Need(before == JsonConvert.SerializeObject(game.CaptureSnapshot()), "Exam counter polluted save fields or RNG.");
                    if (runtime.LoverScriptProcess == null) runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                    else runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay.Value);
                    Reject(() => Run(runtime, Call(1079)), "Changed Process kept the old exam binding.");
                    Need(Run(runtime, Call(1078)) == 0, "Zero-argument setter inspected the retired owner.");
                    driver.Initialize(game, commands);
                    Reject(() => Run(runtime, Call(1078, 7)), "A previous VM retained its exam writer.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            Debug.Log("LOVEPLUS_EXAM_CORRECT_HOST_PASS checks=" + checks +
                " actual reviewed Friend/typed owner binding; new-root/reset/replaced Process/retired VM/no save or RNG; natural_scene=0 device=0");
        }
        private static uint Run(ScenarioRuntime runtime, params ScenarioOperation[] operations)
        {
            for (var i = 0; i < operations.Length; i++) operations[i].source_offsets = new[] { i };
            var result = new ScenarioExpression { kind = "operation_result", source_offset = operations.Length - 1 };
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            var status = runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            });
            if (status != ScenarioRuntimeStatus.Completed) throw new InvalidOperationException("Exam host root failed.", runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Set(object host, string name, object value) => host.GetType().GetField(name, Private).SetValue(host, value);
        private static void Invoke(object host, string name, params object[] args) => host.GetType().GetMethod(name, Private).Invoke(host, args);
        private static void Reject(Action action, string message)
        {
            var rejected = false; try { action(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, message);
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
