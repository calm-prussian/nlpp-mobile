using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureSharedStateOwners(ScenarioRuntime runtime, LovePlusProgressionState progression,
            LovePlusEventGalleryPlaybackContext gallery, int contextMode, byte replay, Action validateOwner)
        {
            if (gallery != null)
                LovePlusSharedFlagProcessOwners.BindState(runtime, contextMode, replay, validateOwner, counterPresent: false);
            else
                LovePlusSharedFlagProcessOwners.BindProgression(runtime, progression, contextMode, replay, validateOwner);
        }
    }
}
