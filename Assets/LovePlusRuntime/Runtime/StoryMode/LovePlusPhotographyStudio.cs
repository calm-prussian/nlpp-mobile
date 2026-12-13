using System;

namespace LovePlus.Scenario
{
    // Thin render-facing view of the same C2 mode and flag slots used by
    // the ordinary script and its backup. Isolated camera tasks own a bank.
    public sealed class LovePlusPhotographyStudio
    {
        private LovePlusOrdinaryScenePresentationState state = new LovePlusOrdinaryScenePresentationState();

        public void BindPresentation(LovePlusOrdinaryScenePresentationState owner) =>
            state = owner ?? throw new ArgumentNullException(nameof(owner));

        public byte CurrentSlot => state.ActiveIndex;
        public byte UpdatePhase => state.RenderStatus;
        public byte Mode => state.GetMode(CurrentSlot);
        public bool CameraFlag => state.GetFlag(CurrentSlot) != 0;
        public bool PrimaryVisible => Mode == 1 || Mode == 3 || Mode == 4;
        public bool SecondaryVisible => Mode == 2 || Mode == 3;
        public bool UsesFlatSubstitute => Mode == 4;

        public void Change3DMode(bool enabled) => state.Change3DMode(enabled);

        public byte[] CaptureNativeBank()
        {
            var result = new byte[9];
            for (var index = 0; index < 4; ++index)
            {
                result[index] = state.GetMode(index);
                result[index + 4] = state.GetFlag(index);
            }
            result[8] = UpdatePhase;
            return result;
        }
    }
}
