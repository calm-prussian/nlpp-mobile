using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusScriptTextBank loverHomeScriptText;

        private LovePlusLoverDateTextScope CreateLoverHomeTextScope()
        {
            if (loverHomeScriptText == null) loverHomeScriptText = new LovePlusScriptTextBank();
            return new LovePlusLoverDateTextScope(dialogueTextResolver,
                LovePlusFriendMailTextCatalog.LoadFromResources(), loverHomeScriptText);
        }

        private void ForgetLoverHomeScriptText()
        {
            loverHomeScriptText?.Dispose();
            loverHomeScriptText = null;
        }

        private void PrepareLoverHomeTextScene(DemoPlayMode mode)
        {
            if (mode == DemoPlayMode.LoverDate && loverDateSession != null) return;
            //Task74 borrows the same Home ScriptProcess/text owner. Its
            //appointment/name/clock writes still run at scene initialization.
            if (mode == DemoPlayMode.CallingDate && callingDateSession != null) return;
            if (mode == DemoPlayMode.DokodemoDate && dokodemoDateSession != null) return;
            if (mode == DemoPlayMode.LoverTelephone && (loverTelephoneTransaction != null ||
                loverIncomingTelephoneTransaction != null || loverInvitationTransaction != null ||
                loverCancellationTransaction != null)) return;
            if (mode == DemoPlayMode.ScheduledEvent && persistentSession.Progression.LoverMode.IsActive) return;
            if (mode == DemoPlayMode.LoverDeferredEvent && loverDeferred != null) return;
            if (mode == DemoPlayMode.LoverArchiveReplay && loverArchiveEvent != null) return;
            if (mode == DemoPlayMode.Skip && skipSession != null) return;
            if (mode == DemoPlayMode.LoverTravel && loverTravelSession != null) return;
            // The retained p939 host launches from the current Home. Original
            // Shop is a child of that Process; retiring it does not clear text.
            if (mode == DemoPlayMode.LoverShop && loverShopTransaction != null) return;
            //Other unverified root transitions discard the display observations.
            ForgetLoverHomeScriptText();
        }
    }
}
