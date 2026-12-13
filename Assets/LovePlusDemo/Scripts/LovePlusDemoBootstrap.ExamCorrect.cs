using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        //The ordinary Friend VM also represents a real ScriptProcess, even
        //when it does not need the Lover-specific Process adapter.
        private void ConfigureExamCorrectCommands(ScenarioRuntime runtime, byte replay, Action validateScene)
        {
            if (runtime == null || validateScene == null) throw new ArgumentNullException();
            var process = runtime.LoverScriptProcess;
            var stage = runtime.LoverDateStageContext;
            LovePlusExamCorrectCommands.Bind(runtime, new LovePlusExamCorrectCommands.Inputs
            {
                Replay = replay,
                Validate = () =>
                {
                    validateScene();
                    if (!ReferenceEquals(runtime.LoverScriptProcess, process) ||
                        !ReferenceEquals(runtime.LoverDateStageContext, stage) || stage?.IsDisposed == true)
                        throw new InvalidOperationException("Exam result belongs to a retired ScriptProcess.");
                }
            });
        }
    }
}
