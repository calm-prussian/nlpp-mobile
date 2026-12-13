using System;
namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        private void DisposeScriptResources()
        {
            RetireMemorialInputArchive();
            var photo = Photography;
            var present = presentTravelPhotograph;
            presentTravelPhotograph = null;
            try { present?.Invoke(null); }
            finally
            {
                photo?.RetireNativeGyroOwner();
                Photography = null;
                FoodInput?.Dispose(); FoodInput = null;
                FoodManager?.Dispose(); FoodManager = null;
                FoodMenu?.Dispose(); FoodMenu = null;
            }
        }

        //Cancellation releases only transaction-owned runtime resources; it
        //does not publish a partial record or advance the persistent task.
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            if (runtime != null)
            {
                runtime.ExecutionResumed -= RecordChoice;
                runtime.NativeCommandExecuted -= ObserveScriptNative;
            }
            runtime = null;
            recordedSwimsuit = null;
            RetireScenePresentation();
            scriptBackground = null;
            activeToken = 0;
            fashionCheck?.End();
            DisposeScriptResources();
            LovePlusProcessKvsCommands.RetireProcess(Process);
        }
    }
}
