using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverRecipeMenuBank loverHomeRecipeMenu;

        private LovePlusLoverRecipeMenuBank EnsureLoverHomeRecipeMenu()
            => loverHomeRecipeMenu ?? (loverHomeRecipeMenu = new LovePlusLoverRecipeMenuBank());

        private void ForgetLoverHomeRecipeMenu()
        {
            loverHomeRecipeMenu?.Dispose();
            loverHomeRecipeMenu = null;
        }

        private void PrepareLoverRecipeScene(DemoPlayMode mode)
        {
            if (mode == DemoPlayMode.LoverDate && loverDateSession != null) return;
            if (mode == DemoPlayMode.ScheduledEvent && persistentSession.Progression.LoverMode.IsActive) return;
            if (mode == DemoPlayMode.Skip && skipSession != null) return;
            if (mode == DemoPlayMode.LoverDeferredEvent && loverDeferred != null) return;
            if (mode == DemoPlayMode.LoverArchiveReplay && loverArchiveEvent != null) return;
            //Other scene parents have not yet been proved to borrow the same
            //Draw. Retire our observation, not manufacture a native empty bank.
            ForgetLoverHomeRecipeMenu();
        }
    }
}
