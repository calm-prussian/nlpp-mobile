using System;

namespace LovePlus.Scenario
{
    /// <summary>561698 global eyes owner; 57637c selects row7 during tutorial.
    /// Changing mode preserves frame/time, as in the original process globals.</summary>
    public sealed class LovePlusRenewalPersonEyes
    {
        private double lastAdvance;
        private readonly float[] scalar = new float[1];
        public int Frame { get; private set; }
        public int Mode { get; private set; } = 7;
        public int Value => LovePlusRenewalParameters.PersonEyes(Mode, Frame);

        public void SelectTutorial() => Mode = 7;

        // 57637c: ordinary renewal still uses the shared eye-pattern owner.
        // 8a7000 means resources loaded; 8a7001 alone is the tutorial flag.
        // The caller provides 3645f0's real map/date person-eye level.
        public void SelectOrdinary(int personEyeLevel, LovePlusRenewalVoiceCatalog voices)
        {
            if (voices == null) throw new ArgumentNullException(nameof(voices));
            var level = Math.Max(0, Math.Min(4, personEyeLevel));
            var roll = (int)(voices.NextRandom() % 100) + 1;
            var cumulative = 0;
            Mode = 9;
            for (var index = 0; index < 9; index++)
            {
                cumulative = (int)(cumulative + LovePlusRenewalParameters.At(level * 40 + index * 4));
                // Strict < is material at each exact cumulative boundary.
                if (roll < cumulative) { Mode = index; return; }
            }
        }

        // 561760 captures this environment class when Touch first enters.
        public int EnvironmentClass => Mode < 3 ? 0 : Mode < 6 ? 1 : 2;

        private float Round(float value) { scalar[0] = value; return scalar[0]; }

        public int Read(double monotonicSeconds)
        {
            if (double.IsNaN(monotonicSeconds) || double.IsInfinity(monotonicSeconds) || monotonicSeconds < lastAdvance)
                throw new ArgumentOutOfRangeException(nameof(monotonicSeconds));
            // One step per call, strict >, no catch-up loop. Timestamp begins
            // at zero with the native BSS owner, not when a stage starts.
            //561698 converts elapsed nanoseconds to f32, multiplies by
            //f32(1e-9), then compares two f32 registers. Mono may otherwise
            //retain an extended intermediate in a float-vs-double expression.
            var nanoseconds = Round((float)((monotonicSeconds - lastAdvance) * 1000000000.0));
            var elapsed = Round(nanoseconds * 1e-9f);
            var threshold = Round(LovePlusRenewalParameters.At(0x324 + Mode * 4) * 0.01f);
            if (elapsed > threshold)
            {
                Frame = (Frame + 1) % 120;
                lastAdvance = monotonicSeconds;
            }
            return Value;
        }
    }
}
