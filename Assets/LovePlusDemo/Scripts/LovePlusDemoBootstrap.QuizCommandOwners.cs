using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private ScenarioRuntime reviewedQuizRuntime;

        //Called after the real Process observation and relationship transaction
        //are installed. Friend exams use this path as well as Lover learning.
        private void ConfigureReviewedQuizOwners(ScenarioRuntime runtime, LovePlusLoverModeState lover,
            DateTime? confessionDate, Action validate)
        {
            if (!ReferenceEquals(reviewedQuizRuntime, runtime)) RetireReviewedQuizOwners();
            reviewedQuizRuntime = runtime;
            LovePlusQuizCommands.BindProcessFromObservedRuntime(runtime, lover, confessionDate, validate);
        }

        private void RetireReviewedQuizOwners()
        {
            //Retire this VM's callbacks, retaining the child when a Date/Travel
            //parent Process is carried into its next script or stage.
            LovePlusQuizCommands.Retire(reviewedQuizRuntime);
            reviewedQuizRuntime = null;
        }
    }
}
