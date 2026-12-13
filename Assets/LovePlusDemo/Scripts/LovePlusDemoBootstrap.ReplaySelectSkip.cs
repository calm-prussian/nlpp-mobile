using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureReplaySelectSkipCommands(ScenarioRuntime runtime, byte replay, Action validateScene)
        {
            if (runtime == null || validateScene == null) throw new ArgumentNullException();
            //Replay sessions have already supplied their own actual reader
            //and per-node budget, or DateHost's observed null Process+4c.
            //A generic scene binding must not replace either observation.
            if (activePlayMode == DemoPlayMode.LoverArchiveReplay &&
                (loverArchiveEvent != null || loverArchiveDate != null)) return;
            var process = runtime.LoverScriptProcess;
            var stage = runtime.LoverDateStageContext;
            var reader = (process ?? stage?.Process)?.ArchiveReplayReader;
            LovePlusReplaySelectSkipCommands.Bind(runtime, new LovePlusReplaySelectSkipCommands.Inputs
            {
                Replay = replay,
                //Only replay1 with a positive count needs this pointer. Other
                //hosts do not borrow an unrelated diary or infer null from its
                //absence in the portable representation.
                ArchivePresent = reader != null ? true : (bool?)null,
                ArchiveReader = reader,
                Validate = () =>
                {
                    validateScene();
                    if (!ReferenceEquals(runtime.LoverScriptProcess, process) ||
                        !ReferenceEquals(runtime.LoverDateStageContext, stage) || stage?.IsDisposed == true)
                        throw new InvalidOperationException("Replay answer skip belongs to a retired ScriptProcess.");
                }
            });
        }
    }
}
