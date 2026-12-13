using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TutorialPopupSmokeTest
    {
        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            TutorialGuideSaveSmokeTest.RunFromCommandLine();
            RetrospectSessionSmokeTest.RunFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var cases = 0;
            foreach (var buttons in new ushort[] { 1, 2, 6 })
            foreach (var result in buttons == 2 ? new uint[] { 1, 2 } : new uint[] { 1 })
            {
                var state = new ScenarioGameState(); state.WriteGlobal(0, 99);
                var guide = LovePlusGuideState.CreateNew();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands);
                var presented = new List<LovePlusTutorialPopupSession.Request>();
                var current = true;
                var owner = new LovePlusTutorialPopupSession(guide, runtime, () => current, presented.Add);
                owner.Configure(commands);
                Need(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1021, buttons, uint.MaxValue, 1, 32)) == 4,
                    "1021 did not preserve its arity/nonblocking return.");
                var request = presented.Single();
                Need(request.ImageIndex == -1 && request.TextIndex == 268 && request.TitleIndex == 267 &&
                    guide.HasSeenTutorial(268), "Original popup operands or early Guide write differ.");
                Need(owner.PollBusy() && state.ReadGlobal(0) == 99, "Popup completed before a choice.");
                Need(owner.BeginClose(request, result) && owner.PollBusy() && state.ReadGlobal(0) == 99,
                    "Button selection completed before the actual close.");
                Need(!owner.BeginClose(request, result), "Popup submitted twice.");
                Need(owner.FinishClose(request) && !owner.PollBusy() && state.ReadGlobal(0) == result,
                    "Closed popup did not publish the original argument0 result.");
                state.WriteGlobal(0, 71);
                Need(!owner.PollBusy() && state.ReadGlobal(0) == 71, "A repeated poll republished an old answer.");
                owner.Open(32, 1, -1, buttons);
                Need(presented.Count == 1 && !owner.PollBusy(), "A seen guide reopened or waited.");
                owner.Open(32, 2, -1, buttons); var stale = owner.Visible;
                current = false;
                Need(!owner.BeginClose(stale, result) && !owner.FinishClose(stale), "A retired slot callback was accepted.");
                owner.Dispose();
                Need(!owner.BeginClose(stale, result), "A disposed callback revived its owner.");
                cases++;
            }
            {
                var guide = LovePlusGuideState.CreateNew();
                var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
                var pages = new List<LovePlusTutorialPopupSession.Request>();
                using var owner = new LovePlusTutorialPopupSession(guide, runtime, () => true, pages.Add);
                for (uint item = 1; item <= 17; item++) owner.Open(0, item, -1, 1);
                Need(guide.HasSeenTutorial(LovePlusLplusPresentation.GuideTextIndex(0, 17)) && !owner.PollBusy() && pages.Count == 1,
                    "Full queue did not preserve early history and the absent last handle.");
                for (var item = 0; item < 16; item++)
                {
                    var page = owner.Visible;
                    Need(page != null && owner.BeginClose(page, 1) && owner.FinishClose(page), "Queued page could not close in order.");
                }
                Need(owner.Visible == null && pages.Count == 16, "The 16-record queue lost or duplicated a page.");
            }
            foreach (var count in new[] { 0, 1, 2, 3 })
            {
                var state = new ScenarioGameState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands);
                using var owner = new LovePlusTutorialPopupSession(null, runtime, () => true,
                    _ => throw new InvalidOperationException("Short1021 accessed a menu owner."));
                owner.Configure(commands);
                Need(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1021,
                    Enumerable.Repeat(17u, count).ToArray())) == count, "Short1021 read an absent Guide or lost arity.");
            }
            Debug.Log("LOVEPLUS_TUTORIAL_POPUP_RUNTIME_OK selections=" + cases + " queue16, early seen, stale callbacks, arity0..4");
        }

        public static ScenarioObjectIr Program(uint[] arguments)
        {
            var popup = LoverDateScriptSmokeTest.Call(1021, arguments); popup.source_offsets = new[] { 10 };
            var wait = LoverDateScriptSmokeTest.Call(1, 71, 72); wait.source_offsets = new[] { 20 };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 20 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { popup, wait },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            };
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
