using System;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTextQueryAutoSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            var root = new GameObject("native-auto-contract");
            try
            {
                var presenter = root.AddComponent<LovePlusDialoguePresenter>();
                var sink = root.AddComponent<UnityScenarioPresentationSink>();
                sink.ForceAutoMessageChanged += presenter.SetForceAutoMessage;
                var commands = LovePlusNativeCommands.CreateDefault(sink);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                foreach (var id in new[] { 519, 1056 })
                {
                    Call(runtime, id, 1); Need(presenter.ForceAutoMessage, "AUTO aliases must enable the same TalkWindow flag.");
                    Call(runtime, id); Need(presenter.ForceAutoMessage, "Zero arguments must leave the force flag unchanged.");
                    Call(runtime, id, 1, 0); Need(!presenter.ForceAutoMessage, "Last argument alone controls AUTO.");
                    Call(runtime, id, 0, uint.MaxValue); Need(presenter.ForceAutoMessage, "Full nonzero argument enables AUTO.");
                }
                foreach (var bind in new[] { false, true })
                {
                    var control = new LovePlusMessageControlState();
                    presenter.BindNativeMessageControl(bind ? control : null);
                    var completed = 0;
                    Set(presenter, "scenarioLineActive", true);
                    Set(presenter, "scenarioLineReadyForAdvance", false);
                    Set(presenter, "scenarioLineAdvance", (Action)(() => completed++));
                    Tick(presenter, 2000000000, false);
                    Need(completed == 0, "Incomplete text must not accumulate AUTO time.");
                    Set(presenter, "scenarioLineReadyForAdvance", true);
                    Tick(presenter, 8000000000, true);
                    Need(completed == 0, "Busy voice must not consume the one-second delay.");
                    Tick(presenter, 850000000, false);
                    Need(completed == 0, "The old 0.85-second deadline must not advance native AUTO.");
                    Tick(presenter, 2000000000, true);
                    Set(presenter, "scenarioPaused", true);
                    Tick(presenter, 3000000000, false);
                    Set(presenter, "scenarioPaused", false);
                    Tick(presenter, 149999999, false);
                    Need(completed == 0, "Voice/pause must not consume remaining idle time.");
                    Tick(presenter, 1, false);
                    Need(completed == 1, "Exactly one second of voice-idle time advances once.");
                    Tick(presenter, 1000000000, false);
                    Need(completed == 1, "A completed line must not dispatch its callback twice.");
                }
                var message = new LovePlusMessageControlState();
                presenter.BindNativeMessageControl(message);
                Set(presenter, "autoModeEnabled", true);
                presenter.SetForceAutoMessage(false);
                Need(presenter.AutoModeEnabled && message.SkipEnabled, "Native force-off must preserve player AUTO and520.");
                Set(presenter, "autoModeEnabled", false);
                message.SetSkipEnabled(false);
                var advances = 0;
                Set(presenter, "scenarioLineActive", true);
                Set(presenter, "scenarioLineReadyForAdvance", true);
                Set(presenter, "scenarioLineAdvance", (Action)(() => advances++));
                message.BeginLine(); Tick(presenter, 1000000000, false);
                Need(advances == 1 && !presenter.ForceAutoMessage, "520(false) retains its independent automatic timer.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            return "LOVEPLUS_TEXT_QUERY_AUTO_PASS checks=" + checks + " registry-alias/arity/presenter/voice-idle/pause/once/520/player-preference";
        }
        private static void Call(ScenarioRuntime runtime, int id, params uint[] args)
        {
            var value = LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(id, args));
            Need(value == args.Length,
                "Native AUTO must preserve opcode87 argument count: " + id);
        }
        private static void Tick(LovePlusDialoguePresenter presenter, ulong delta, bool busy) =>
            typeof(LovePlusDialoguePresenter).GetMethod("TickScenarioAutomatic", Private).Invoke(presenter, new object[] { delta, busy });
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Private).SetValue(owner, value);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
