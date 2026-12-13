using System;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFoodOffsetHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var root = new GameObject("1080 actual Bootstrap and Quiz FoodDraw"); root.SetActive(false);
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>(); var driver = root.AddComponent<ScenarioRuntimeDriver>();
                Set(host, "scenarioDriver", driver); Mode(host, "ScheduledEvent");
                for (uint girl = 0; girl < 3; girl++)
                {
                    var state = new ScenarioGameState(); var progression = new LovePlusProgressionState();
                    progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl), progression.Calendar.OriginalDate);
                    var commands = LovePlusNativeCommands.CreateDefault(null); driver.Initialize(state, commands);
                    var vm = driver.Runtime; vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                    var day = LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 11, 14, 12, 0, 0));
                    using var quiz = new LovePlusLoverQuizActivity(commands, vm, progression.LoverMode, day,
                        m => m.CompleteInitialLoad(m.PendingTicket), m => m.CompleteFoodsetPresentation(m.PendingTicket), () => 0);
                    Set(host, "loverQuizActivity", quiz); Set(host, "activeScenarioState", state);
                    Invoke(host, "ConfigureFoodOffsetCommands", commands, vm, progression.LoverMode, (Action)(() => { }));
                    var scene = Get<LovePlusFoodTableOffsetCommands.Scene>(host, "foodOffsetScene");
                    var publishes = 0; Action<uint> observe = value => { Need(value == girl, "Bootstrap borrowed another displayed girl."); publishes++; };
                    scene.CurrentGirlPublished += observe;
                    Need(vm.Start(Program(Call(33, 0, girl))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1 && publishes == 1 &&
                        quiz.FoodManager.TableOffsetY == LovePlusFoodTableOffsetCommands.OriginalTableOffset(girl), "Actual Bootstrap33 did not produce Scene83 before food existed.");
                    publishes = 0;
                    quiz.FoodManager.BeginInitialize(); quiz.FoodManager.BeginFoodset(316);
                    Need(vm.Start(Program(Call(1080, 0, 0))) == ScenarioRuntimeStatus.Completed && publishes == 1 &&
                        quiz.FoodManager.TableOffsetY == LovePlusFoodTableOffsetCommands.OriginalTableOffset(girl) &&
                        quiz.FoodManager.FoodsetPosition[1] == quiz.FoodManager.TableOffsetY, "Actual Bootstrap did not deliver Scene83 to its real FoodDraw: " + vm.Error);
                    Need(vm.Start(Program(Call(1080, 0, uint.MaxValue))) == ScenarioRuntimeStatus.Completed && publishes == 1 &&
                        quiz.FoodManager.FoodsetPosition[1] == 0 && quiz.FoodManager.TableOffsetY == LovePlusFoodTableOffsetCommands.OriginalTableOffset(girl),
                        "Actual nonzero1080 erased cache or broadcast instead of writing Y.");
                    scene.CurrentGirlPublished -= observe;
                    quiz.Dispose();
                    Need(vm.Start(Program(Call(1080, 0, 0))) == ScenarioRuntimeStatus.Faulted, "Disposed actual FoodDraw accepted an old VM callback.");
                    Set(host, "loverQuizActivity", null);
                }
                //No persistentSession is installed. These controlled host modes
                //must use the actual supplied Relationship, never a live player.
                foreach (var mode in new[] { "ScheduledEvent", "Skip" })
                {
                    var state = new ScenarioGameState(); var progression = new LovePlusProgressionState();
                    if (mode == "Skip") progression.LoverMode.CompleteConfession(2, progression.Relationship(2), progression.Calendar.OriginalDate);
                    var commands = LovePlusNativeCommands.CreateDefault(null); driver.Initialize(state, commands);
                    var vm = driver.Runtime; vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                    Set(host, "activeScenarioState", state); Mode(host, mode);
                    Invoke(host, "ConfigureFoodOffsetCommands", commands, vm, progression.LoverMode, (Action)(() => { }));
                    var scene = Get<LovePlusFoodTableOffsetCommands.Scene>(host, "foodOffsetScene");
                    uint? published = null; Action<uint> observer = v => published = v; scene.CurrentGirlPublished += observer;
                    Need(scene.FoodDraw == null && vm.Start(Program(Call(1080, 0, 0))) == ScenarioRuntimeStatus.Completed &&
                        published == (mode == "Skip" ? 2u : uint.MaxValue), "Friend/Skip incorrectly needed a rendered/guessed Lover.");
                    scene.CurrentGirlPublished -= observer;
                    driver.Initialize(new ScenarioGameState(), commands);
                    Need(vm.Start(Program(Call(1080, 0, 1))) == ScenarioRuntimeStatus.Faulted, "Replaced Bootstrap VM revived a Scene binding.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("LOVEPLUS_FOOD_OFFSET_HOST_PASS checks=" + checks + " actual-Bootstrap/three-real-Quiz-FoodDraw/Scene83/typed-Relationship/private-Friend-Skip/no-persistent-root/cache/retirement; natural-qualification=0 pixels=separate-food-suite device=0");
        }
        private static void Mode(object host, string name)
        {
            var field = host.GetType().GetField("activePlayMode", Private); field.SetValue(host, Enum.Parse(field.FieldType, name));
        }
        private static void Set(object host, string name, object value) => host.GetType().GetField(name, Private).SetValue(host, value);
        private static T Get<T>(object host, string name) => (T)host.GetType().GetField(name, Private).GetValue(host);
        private static void Invoke(object host, string name, params object[] args) => host.GetType().GetMethod(name, Private).Invoke(host, args);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
