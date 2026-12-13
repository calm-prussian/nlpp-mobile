using System;

namespace LovePlus.Scenario
{
    /// <summary>Original5a4e10 asynchronous resource phases. Presentation must
    /// finish actual loading and its one-frame transform before state2.</summary>
    public sealed class LovePlusTravelDreamLoadingState
    {
        public int Step { get; set; }
        public uint MainResource { get; set; }
        public byte State { get; set; } = 1;
        public void Advance(byte scene, uint requestedResource, Func<bool> mainPending,
            Func<uint, bool> auxiliaryReady, bool faceTransitioning, Action closeMain,
            Action<uint> requestMain, Action<uint> releaseAuxiliary, Action<uint> requestAuxiliary,
            Action initializeFace, Action initializeFloatingEffects, Action initializeBubbles)
        {
            var bubbles = scene == 2 || scene == 5 || scene == 9 || scene == 12 || scene == 15 || scene == 18;
            switch (Step)
            {
                case 0:
                    if (MainResource == requestedResource) { Step = 2; return; }
                    closeMain();
                    releaseAuxiliary(0x16760000); releaseAuxiliary(0x167b0000); releaseAuxiliary(0x0ff50000);
                    MainResource = requestedResource; requestMain(requestedResource);
                    if (scene == 14) requestAuxiliary(0x16760000);
                    if (bubbles) requestAuxiliary(0x167b0000);
                    if (bubbles || scene == 7) requestAuxiliary(0x0ff50000);
                    Step = 1; return;
                case 1:
                    if (mainPending()) return;
                    if (scene == 14 && !auxiliaryReady(0x16760000)) return;
                    if (bubbles && !auxiliaryReady(0x167b0000)) return;
                    if ((bubbles || scene == 7) && !auxiliaryReady(0x0ff50000)) return;
                    Step = 2; return;
                case 2:
                    initializeFace(); initializeFloatingEffects(); initializeBubbles();
                    Step = 3; return;
                case 3:
                    if (!faceTransitioning) Step = 4;
                    return;
                case 4:
                    Step = 0; State = 2; return;
            }
        }
    }
}
