using System;

namespace LovePlus.Scenario
{
    [Flags]
    public enum LovePlusEventBackgroundFrameEffect
    {
        None = 0,
        BindImage = 1,
        ReleaseImage = 2
    }

    /// <summary>
    /// code.bin 3a7cd4/3a7d6c/3a7b00, with 3a775c/3a7a04 fade arithmetic.
    /// Resource/GPU readiness belongs to the host. This is not a coroutine timer:
    /// only one native phase is processed per update, including zero-opacity end.
    /// </summary>
    public sealed class LovePlusEventBackgroundLifecycle
    {
        public int Phase { get; private set; }
        public uint ResourceId { get; private set; }
        public float LinearOpacity { get; private set; }
        public float Alpha { get; private set; }
        public bool CanAcceptStart => LovePlusEventBackgroundLifecycleTable.StartAccepted[Phase];

        // Phase1 is the ready owner after synchronous Unity canvas initialization.
        // Explicit initial fields also support independent native-state replay.
        public LovePlusEventBackgroundLifecycle(int phase = 1, uint resourceId = 0, float linearOpacity = 0f)
        {
            if (phase < 0 || phase >= LovePlusEventBackgroundLifecycleTable.StartPhases.Length)
                throw new ArgumentOutOfRangeException(nameof(phase));
            Phase = phase;
            ResourceId = resourceId;
            LinearOpacity = linearOpacity;
            Alpha = linearOpacity * linearOpacity;
        }

        public bool Start(uint selector)
        {
            if (!CanAcceptStart || !LovePlusEventBackgroundSpriteData.TryResolve(selector, out var entry))
                return false;
            Phase = LovePlusEventBackgroundLifecycleTable.StartPhases[Phase];
            if (ResourceId == entry.ResourceId)
                Phase = 4; // Native repeat-resource path: rebind without load/release.
            ResourceId = entry.ResourceId;
            return true;
        }

        public void End()
        {
            Phase = LovePlusEventBackgroundLifecycleTable.EndPhases[Phase];
        }

        public LovePlusEventBackgroundFrameEffect Tick(long elapsedNanoseconds, bool resourceReady)
        {
            if (elapsedNanoseconds < 0) throw new ArgumentOutOfRangeException(nameof(elapsedNanoseconds));
            switch (Phase)
            {
                case 2:
                    // Canvas/resource package initialization is synchronous in this host.
                    Phase = 1;
                    break;
                case 3:
                    if (resourceReady) Phase = 4;
                    break;
                case 4:
                    LinearOpacity = 0f;
                    Alpha = 0f;
                    Phase = 5;
                    return LovePlusEventBackgroundFrameEffect.BindImage;
                case 5:
                    LinearOpacity += FadeStep(elapsedNanoseconds);
                    if (LinearOpacity >= 1f)
                    {
                        LinearOpacity = 1f;
                        Phase = 6;
                    }
                    Alpha = LinearOpacity * LinearOpacity;
                    break;
                case 7:
                case 8:
                    LinearOpacity -= FadeStep(elapsedNanoseconds);
                    // 3a7a84 is strictly below zero, not <= zero.
                    var finished = LinearOpacity < 0f;
                    if (finished) LinearOpacity = 0f;
                    Alpha = LinearOpacity * LinearOpacity;
                    if (finished)
                    {
                        if (Phase == 7) Phase = 4;
                        else
                        {
                            ResourceId = 0;
                            Phase = 1;
                            return LovePlusEventBackgroundFrameEffect.ReleaseImage;
                        }
                    }
                    break;
            }
            return LovePlusEventBackgroundFrameEffect.None;
        }

        private static float FadeStep(long nanoseconds)
        {
            // Original signed integer division drops fractional milliseconds
            // on EACH update. A >=1 step is replaced, not clamped, after a stall.
            var step = (float)(nanoseconds / LovePlusEventBackgroundLifecycleTable.NanosecondsPerMillisecond) *
                LovePlusEventBackgroundLifecycleTable.FadePerMillisecond;
            return step >= 1f ? LovePlusEventBackgroundLifecycleTable.StalledStep : step;
        }
    }
}
