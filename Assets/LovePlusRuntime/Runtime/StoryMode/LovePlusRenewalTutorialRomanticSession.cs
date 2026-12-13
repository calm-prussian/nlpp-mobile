using System;

namespace LovePlus.Scenario
{
    public readonly struct LovePlusRenewalRomanticTuning
    {
        public static readonly LovePlusRenewalRomanticTuning Native =
            new LovePlusRenewalRomanticTuning(1f, 1f, 1f, 4f, 0, false, false);

        public static readonly LovePlusRenewalRomanticTuning MobileEasy =
            new LovePlusRenewalRomanticTuning(2.5f, 1.3f, 0.25f, 1f, 4, true, true);

        public readonly float GoodGainMultiplier;
        public readonly float NormalGainMultiplier;
        public readonly float OveruseDrainMultiplier;
        public readonly float MovementThresholdSquared;
        public readonly int GoodPartCount;
        public readonly bool ForgivingGoldenRelease;
        public readonly bool ResetRegionOnRelease;

        public LovePlusRenewalRomanticTuning(
            float goodGainMultiplier,
            float normalGainMultiplier,
            float overuseDrainMultiplier,
            float movementThresholdSquared,
            int goodPartCount,
            bool forgivingGoldenRelease,
            bool resetRegionOnRelease)
        {
            GoodGainMultiplier = goodGainMultiplier;
            NormalGainMultiplier = normalGainMultiplier;
            OveruseDrainMultiplier = overuseDrainMultiplier;
            MovementThresholdSquared = movementThresholdSquared;
            GoodPartCount = goodPartCount;
            ForgivingGoldenRelease = forgivingGoldenRelease;
            ResetRegionOnRelease = resetRegionOnRelease;
        }
    }

    /// <summary>
    /// Shared56c7e4/56f4f0 gauge engine. The public constructor preserves the
    /// tutorial contract; OrdinaryRomanticSession enables its original final
    /// feeling effect. Input, capacities and clocks are identical native code.
    /// </summary>
    public class LovePlusRenewalTutorialRomanticSession
    {
        public const int MaxKisses = 5;
        private readonly int girl;
        private readonly int context;
        private readonly LovePlusRenewalVoiceCatalog voices;
        private readonly bool[] good = new bool[7];
        private readonly float[] capacity = new float[7];
        private readonly bool[] pending = new bool[5];
        private readonly int[] pendingRegion = new int[5];
        private readonly int[] pendingReaction = new int[5];
        private double elapsed;
        private double idleReset;
        private double regionReset;
        private double voiceUntil;
        private byte lastRegion;
        private bool voiceWaiting;
        private int voiceKind;
        private int overuseCount;
        private int pendingReleaseOutcome;
        private int pendingReleasePart;
        private bool published;
        private float finalSeconds;
        private bool finalPeriod;
        private double nextTouchEffect;
        private int strokeParticleCount;
        private double nextFinalCue;
        private readonly bool tutorial;
        private readonly LovePlusRenewalRomanticTuning tuning;

        public LovePlusRenewalTutorialRomanticSession(int girl, int initialKisses, int context,
            LovePlusRenewalVoiceCatalog voices, LovePlusRenewalRomanticTuning? tuning = null)
            : this(girl, initialKisses, context, voices, true, tuning)
        {
        }

        protected LovePlusRenewalTutorialRomanticSession(int girl, int initialKisses, int context,
            LovePlusRenewalVoiceCatalog voices, bool tutorial, LovePlusRenewalRomanticTuning? tuning = null)
        {
            if (girl < 0 || girl > 2 || initialKisses < 0 || initialKisses > MaxKisses || context < 0 || context > 3)
                throw new ArgumentOutOfRangeException("Original romantic session input is invalid.");
            this.girl = girl; this.context = context;
            this.tutorial = tutorial;
            this.tuning = tuning ?? LovePlusRenewalRomanticTuning.Native;
            this.voices = voices ?? throw new ArgumentNullException(nameof(voices));
            DurationSeconds = P(0x2bc);
            Gauge = initialKisses * P(0x238) + 0.5f;
            Kisses = initialKisses;
            finalSeconds = P(0x2d8);
            nextTouchEffect = 1f / P(0x358);
            RerollRegions();
        }
        public int NativeState { get; private set; }
        public float Gauge { get; private set; }
        public int Kisses { get; private set; }
        public uint Result { get; private set; }
        public bool Completed => published;
        public bool FilledForPractice { get; private set; }
        public float DurationSeconds { get; }
        public float RemainingSeconds => Math.Max(0, DurationSeconds - (float)elapsed);
        public float FinalSeconds => finalSeconds;
        public bool FinalPeriod => finalPeriod;
        public byte HitRegion => lastRegion;

        // 0: no gain, 1: slower gain, 2: faster gain. Preview a moving sample
        // after the normal region transition, without consuming capacity/RNG.
        public byte StrokeGainPreview(byte region, float sampleSeconds)
        {
            if (NativeState != 1 || elapsed + sampleSeconds >= DurationSeconds) return 0;
            var mask = LovePlusRenewalParameters.HitMask(region);
            if (mask == 0 || (mask & ~0x7eu) != 0) return 0;
            byte gain = 2;
            for (var part = 1; part <= 6; part++)
            {
                if ((mask & (1u << part)) == 0) continue;
                var baseAmount = sampleSeconds * StrokeRate(part);
                var next = NextGauge(Gauge, baseAmount * PositiveGainMultiplier(part));
                if (capacity[part] - baseAmount < 0 || next <= Gauge) return 0;
                if (!good[part]) gain = 1;
            }
            return gain;
        }

        private float StrokeRate(int part) => good[part] ? P(0x2cc) : P(0x244) / P(0x240);
        private float PositiveGainMultiplier(int part) => good[part] ? tuning.GoodGainMultiplier : tuning.NormalGainMultiplier;
        private float NextGauge(float current, float amount)
        {
            var maxGauge = P(0x238) * 6;
            var next = current + amount;
            if (next < maxGauge) return next;
            if (amount > 0 && (tuning.GoodGainMultiplier > 1f || tuning.NormalGainMultiplier > 1f))
                return Math.Max(current, maxGauge - 0.01f);
            return current;
        }
        public event Action<ulong> VoiceRequested;
        public event Action<double> ResponseTimerStarted;
        public event Action<uint> SoundRequested;
        public event Action AcceptedInput;
        public event Action<uint> Finished;
        public event Action<int> FeelingChanged;
        public event Action<int, bool> HeartChanged;
        public event Action<int, int> TouchEffectRequested;
        public event Action<int> TimeBonusRequested;
        public event Action StrokeMoved;

        protected bool EndRound(bool fillForPractice = false)
        {
            if (NativeState != 1) return false;
            if (fillForPractice)
            {
                Kisses = MaxKisses;
                Gauge = Kisses * P(0x238);
                FilledForPractice = true;
            }
            NativeState = 2;
            Result = Gauge >= P(0x238) ? 2u : 1u;
            return true;
        }

        public void Step(double seconds, bool held, byte hitRegion, float movementSquared,
            bool sceneMatches, bool voicePlaying)
        {
            if (seconds < 0 || double.IsNaN(seconds) || double.IsInfinity(seconds) || hitRegion > 24 ||
                float.IsNaN(movementSquared) || movementSquared < 0)
                throw new ArgumentOutOfRangeException("Invalid original romantic input sample.");
            if (published) return;
            elapsed += seconds;
            if (NativeState == 0)
            {
                NativeState = 1;
                elapsed = 0;
                SoundRequested?.Invoke(0x010003c6);
                return;
            }
            if (NativeState == 2)
            {
                published = true;
                //56d2d8..56d30c ->26aaf8. Even a failed ordinary session
                //records its actual heart-derived delta; tutorial skips it.
                if (!tutorial) FeelingChanged?.Invoke(unchecked((short)(int)(P(0x2d0) * Kisses)));
                Finished?.Invoke(Result);
                return;
            }
            var moving = held && movementSquared >= tuning.MovementThresholdSquared; // 56ff70 compares squared integer-pixel delta against 4.
            if (moving) StrokeMoved?.Invoke();
            var candidate = moving ? hitRegion : (byte)0;
            var changed = false;
            if (lastRegion != candidate &&
                (lastRegion == 0 || (!held && tuning.ResetRegionOnRelease) || elapsed - regionReset >= P(0x2d4)))
            { lastRegion = candidate; changed = true; }
            if (lastRegion == candidate || changed) regionReset = elapsed;
            var mask = moving ? LovePlusRenewalParameters.HitMask(lastRegion) : 0;
            if (!finalPeriod && finalSeconds != 0 && elapsed > DurationSeconds - finalSeconds)
            {
                finalPeriod = true;
                RerollRegions();
                nextFinalCue = elapsed + 1;
                SoundRequested?.Invoke(0x41000012);
            }
            else if (finalPeriod && elapsed >= nextFinalCue && elapsed < DurationSeconds)
            {
                nextFinalCue = elapsed + 1;
                SoundRequested?.Invoke(0x41000012);
            }
            if (elapsed >= DurationSeconds)
            {
                EndRound();
                return;
            }
            if (mask == 0)
            {
                if (elapsed - idleReset >= P(0x23c))
                {
                    idleReset = elapsed;
                    pending[1] = true;
                    pendingReaction[1] = Kisses < 3 ? 11 : Kisses < 5 ? 12 : 13;
                }
            }
            else
            {
                idleReset = elapsed;
                var part = PickPart(mask);
                if (part < 1 || part > 6) throw new InvalidOperationException("Romantic mask contains an unsupported body region.");
                if (changed && good[part]) strokeParticleCount = (int)P(0x35c);
                if (!changed)
                {
                    AcceptedInput?.Invoke();
                    var baseAmount = (float)seconds * StrokeRate(part);
                    var previousCapacity = capacity[part];
                    capacity[part] -= baseAmount;
                    if (good[part] && previousCapacity > P(0x24c) + P(0x36c) && capacity[part] < P(0x24c) + P(0x36c))
                    {
                        TouchEffectRequested?.Invoke(3, 1);
                        SoundRequested?.Invoke(0x41000018);
                    }
                    pending[4] = true;
                    pendingRegion[4] = part;
                    pendingReaction[4] = good[part] ? 15 : 16;
                    var amount = capacity[part] < 0
                        ? -baseAmount * P(0x25c) * tuning.OveruseDrainMultiplier
                        : baseAmount * PositiveGainMultiplier(part);
                    if (capacity[part] < 0) pendingReaction[4] = 16;
                    var previousGauge = Gauge;
                    Gauge = NextGauge(Gauge, amount);
                    if (Gauge < 0) { Gauge = 0; pendingReaction[4] = 17; }
                    var previous = Kisses;
                    Kisses = (int)(Gauge / P(0x238));
                    if (previous != Kisses)
                    {
                        if (amount > 0)
                            for (var slot = previous; slot < Kisses; slot++) HeartChanged?.Invoke(slot, true);
                        else
                            for (var slot = previous - 1; slot >= Kisses; slot--) HeartChanged?.Invoke(slot, false);
                        if (amount > 0) SoundRequested?.Invoke(0x41000017);
                        SoundRequested?.Invoke(amount > 0 ? 0x41000010u : 0x41000011u);
                    }
                    if (elapsed >= nextTouchEffect)
                    {
                        nextTouchEffect = elapsed + 1f / P(good[part] ? 0x358 : 0x354);
                        TouchEffectRequested?.Invoke(amount >= 0 ? 4 : 5, strokeParticleCount);
                        strokeParticleCount = Math.Max((int)P(good[part] ? 0x364 : 0x368),
                            strokeParticleCount - (int)P(0x360));
                        SoundRequested?.Invoke(0x41000018);
                    }
                    if (amount < 0 && (int)(previousGauge / 10) != (int)(Gauge / 10))
                        SoundRequested?.Invoke(0x100034a);
                    if (good[part])
                    {
                        if (capacity[part] >= P(0x24c)) pendingReleaseOutcome = 0;
                        else
                        {
                            var bonusMinCapacity = tuning.ForgivingGoldenRelease ? 0f : P(0x248);
                            pendingReleaseOutcome = capacity[part] >= bonusMinCapacity ? 1 : 2;
                            pendingReleasePart = part;
                            pending[4] = false;
                        }
                    }
                }
            }
            if (mask == 0 || changed)
            {
                // +1f0 is evaluated only on release/region change. Keeping the
                // pointer in place cannot repeatedly award the release bonus.
                if (pendingReleaseOutcome == 1)
                {
                    finalSeconds += P(0x260);
                    TimeBonusRequested?.Invoke((int)P(0x260));
                    TouchEffectRequested?.Invoke(0, 1);
                    overuseCount = 0;
                    pending[2] = true; pendingRegion[2] = pendingReleasePart; pendingReaction[2] = 14;
                    SoundRequested?.Invoke(0x100034b);
                }
                else if (pendingReleaseOutcome == 2)
                {
                    overuseCount++;
                    pending[3] = true; pendingRegion[3] = pendingReleasePart;
                    pendingReaction[3] = overuseCount < 3 ? 16 : 17;
                    TouchEffectRequested?.Invoke(2, 1);
                    SoundRequested?.Invoke(0x100034a);
                }
                pendingReleaseOutcome = 0;
                for (var part = 1; part <= 6; part++)
                    if (capacity[part] < (good[part] ? P(0x24c) : 0)) { RerollRegions(); break; }
            }
            PumpVoice(sceneMatches, voicePlaying);
        }

        private void PumpVoice(bool sceneMatches, bool voicePlaying)
        {
            if (voiceWaiting)
            {
                if (elapsed >= voiceUntil && !voicePlaying) voiceWaiting = false;
                return;
            }
            if (voiceKind != 0)
            {
                var kind = voiceKind; voiceKind = 0;
                voiceWaiting = true; voiceUntil = elapsed + 2;
                ResponseTimerStarted?.Invoke(2);
                var token = kind == 1 ? voices.Select(girl, 11, 0, context, pendingReaction[kind]) :
                    voices.Select(girl, 10, pendingRegion[kind], 0, pendingReaction[kind]);
                if (token != 0) VoiceRequested?.Invoke(token);
                return;
            }
            if (!sceneMatches) return;
            for (var kind = 1; kind <= 4; kind++)
                if (pending[kind]) { pending[kind] = false; voiceKind = kind; return; }
        }

        private int PickPart(uint mask)
        {
            var count = 0;
            for (var part = 0; part < 11; part++) if ((mask & (1u << part)) != 0) count++;
            var index = (int)(voices.NextRandom() % count);
            for (var part = 0; part < 11; part++)
                if ((mask & (1u << part)) != 0 && index-- == 0) return part;
            throw new InvalidOperationException("Empty original romantic hit mask.");
        }

        private void RerollRegions()
        {
            if (finalPeriod)
            {
                for (var part = 1; part <= 6; part++) { good[part] = true; capacity[part] = 1000000; }
                return;
            }
            var minGood = tuning.GoodPartCount > 0 ? Math.Min(6, tuning.GoodPartCount) : (int)P(0x264);
            var maxGood = tuning.GoodPartCount > 0 ? minGood : (int)P(0x268);
            var count = (int)(voices.NextRandom() % (maxGood - minGood + 1)) + minGood;
            for (var part = 1; part <= 6; part++) good[part] = part <= count;
            var swaps = (int)(voices.NextRandom() % 90) + 10;
            for (var index = 0; index < swaps; index++)
            {
                var a = (int)(voices.NextRandom() % 6) + 1;
                var b = (int)(voices.NextRandom() % 6) + 1;
                var saved = good[a]; good[a] = good[b]; good[b] = saved;
            }
            for (var part = 1; part <= 6; part++)
                capacity[part] = P(0x26c + girl * 0x18 + (part - 1) * 4) *
                    P(good[part] ? 0x2b4 : 0x2b8) * 0.0001f * P(0x2c0);
        }
        private static float P(int offset) => LovePlusRenewalParameters.At(offset);
    }
}
