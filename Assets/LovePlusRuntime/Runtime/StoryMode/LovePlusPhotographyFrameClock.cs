using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    // Transient Task88 clocks, original1866d8 tail189790..189cbc.
    // These clocks never represent permanent Lover feeling or wall-clock time.
    public sealed class LovePlusPhotographyFrameClock
    {
        public float Elapsed, Remaining, SpeechCooldown, ActionTimer, FaceTimer;
        public float HeadAim, ChestAim, HipAim, NotFacing, StableObservation;
        public float UnraisedChest, CameraModeTime, ActionDelay, SecondaryDelay, BaselineDelay;
        public int SavedFace = -1, SavedFaceSecondary = -1;
        public uint Counter;

        /// <returns>Whether the original temporary face must be restored to the
        /// owner's current baseline face, using the normal model/face ABI.</returns>
        public bool Advance(float seconds, bool suspended, bool facing, bool aimActive,
            bool headHit, bool chestHit, bool hipHit, byte cameraMode)
        {
            if (seconds < 0 || float.IsNaN(seconds) || float.IsInfinity(seconds))
                throw new ArgumentOutOfRangeException(nameof(seconds));
            if (!suspended) Remaining = FloorZero(F(Remaining - seconds));
            Elapsed = F(seconds + Elapsed);
            SpeechCooldown = FloorZero(F(SpeechCooldown - seconds));
            ActionTimer = FloorZero(F(ActionTimer - seconds));
            var restoreFace = false;
            if (SavedFace != -1 || SavedFaceSecondary != -1)
            {
                FaceTimer = F(FaceTimer - seconds);
                if (FaceTimer < 0)
                {
                    FaceTimer = 0;
                    SavedFace = SavedFaceSecondary = -1;
                    restoreFace = true;
                }
            }
            NotFacing = facing ? 0 : F(seconds + NotFacing);
            HeadAim = AdvanceRegion(HeadAim, aimActive && headHit, seconds, 5);
            ChestAim = AdvanceRegion(ChestAim, aimActive && chestHit, seconds, 5);
            HipAim = AdvanceRegion(HipAim, aimActive && hipHit, seconds, 5);
            StableObservation = F(seconds + StableObservation);
            UnraisedChest = AdvanceRegion(UnraisedChest, !aimActive && chestHit, seconds, 1);
            CameraModeTime = AdvanceRegion(CameraModeTime, cameraMode == 2 || cameraMode == 4, seconds, 2);
            ActionDelay = FloorZero(F(ActionDelay - seconds));
            SecondaryDelay = FloorZero(F(SecondaryDelay - seconds));
            BaselineDelay = FloorZero(F(BaselineDelay - seconds));
            Counter = unchecked(Counter + 1);
            return restoreFace;
        }

        private static float AdvanceRegion(float value, bool active, float seconds, float maximum)
        {
            var next = active ? F(seconds + value) : F(value - F(seconds * .5f));
            return next < maximum ? FloorZero(next) : maximum;
        }
        private static float FloorZero(float value) => value <= 0 ? 0 : value;
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
