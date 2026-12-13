using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public readonly struct LovePlusCameraJumpParameters
    {
        public readonly short PeriodMilliseconds;
        public readonly short Amplitude;
        public readonly ushort DurationMilliseconds;
        public readonly ushort DelayMilliseconds;
        public LovePlusCameraJumpParameters(short period, short amplitude, ushort duration, ushort delay)
        { PeriodMilliseconds = period; Amplitude = amplitude; DurationMilliseconds = duration; DelayMilliseconds = delay; }
        public static LovePlusCameraJumpParameters Decode(IReadOnlyList<uint> args)
        {
            if (args == null) throw new ArgumentNullException(nameof(args));
            // Original stack pops last argument first: delay, duration, amplitude, period.
            var count = args.Count;
            return new LovePlusCameraJumpParameters(count > 3 ? unchecked((short)args[count - 4]) : count == 3 ? (short)0 : (short)-1,
                count > 2 ? unchecked((short)args[count - 3]) : (short)-1,
                count > 1 ? unchecked((ushort)args[count - 2]) : (ushort)0,
                count > 0 ? unchecked((ushort)args[count - 1]) : (ushort)0);
        }
    }

    // Original232b38/232994 mode3. Time is the host's monotonic nanosecond clock.
    public sealed class LovePlusCameraJumpState
    {
        public readonly long DurationNanoseconds;
        public readonly long PeriodNanoseconds;
        public readonly byte Amplitude;
        public long DelayNanoseconds { get; private set; }
        public long StartedNanoseconds { get; private set; }
        public bool IsCompleted { get; private set; }
        public float LookAtOffsetCentimeters { get; private set; }
        public LovePlusCameraJumpState(LovePlusCameraJumpParameters parameters, long now)
        {
            DurationNanoseconds = (parameters.DurationMilliseconds == 0 ? 333L : parameters.DurationMilliseconds) * 1000000;
            PeriodNanoseconds = (parameters.PeriodMilliseconds == 0 ? 1000L : parameters.PeriodMilliseconds) * 1000000;
            Amplitude = unchecked((byte)(parameters.Amplitude < 0 ? 8 : parameters.Amplitude));
            DelayNanoseconds = parameters.DelayMilliseconds * 1000000L;
            StartedNanoseconds = now;
        }
        public bool Update(long now) => Update(() => now);
        public bool Update(Func<long> clock)
        {
            if (IsCompleted) return true;
            var now = (clock ?? throw new ArgumentNullException(nameof(clock)))();
            var elapsed = unchecked(now - StartedNanoseconds);
            if (DelayNanoseconds > 0)
            {
                if (elapsed >= DelayNanoseconds) { DelayNanoseconds = 0; StartedNanoseconds = clock(); }
                return false;
            }
            if (elapsed >= DurationNanoseconds)
            { LookAtOffsetCentimeters = 0; IsCompleted = true; return true; }
            // 11a43c truncates signed ns/1,000,000 before78f3c0 converts to float.
            var phase = ((float)(elapsed / 1000000L) * 3.1415927410125732f) / (float)(PeriodNanoseconds / 1000000L);
            LookAtOffsetCentimeters = -Math.Abs(LovePlusLoverBiorhythm.SinRadians(phase) * Amplitude);
            return false;
        }
    }
}

namespace LovePlus.Scenario
{
    public readonly struct LovePlusCameraShakeParameters
    {
        public readonly ushort DelayMilliseconds;
        public readonly ushort DurationMilliseconds;
        public readonly byte AmplitudeX;
        public readonly byte AmplitudeY;

        private LovePlusCameraShakeParameters(ushort delay, ushort duration, byte amplitudeX, byte amplitudeY)
        {
            DelayMilliseconds = delay;
            DurationMilliseconds = duration == 0 ? (ushort)333 : duration;
            AmplitudeX = amplitudeX;
            AmplitudeY = amplitudeY;
        }

        public static LovePlusCameraShakeParameters Decode(IReadOnlyList<uint> arguments)
        {
            // 3f6f04: the last four stack values are Y, X, duration, delay.
            // At three arguments X is supplied but Y is zero.
            var count = arguments.Count;
            var delay = count > 0 ? unchecked((ushort)arguments[count - 1]) : (ushort)0;
            var duration = count > 1 ? unchecked((ushort)arguments[count - 2]) : (ushort)0;
            var x = count > 2 ? unchecked((short)arguments[count - 3]) : (short)-1;
            var y = count > 3 ? unchecked((short)arguments[count - 4]) : count == 3 ? (short)0 : (short)-1;
            return new LovePlusCameraShakeParameters(delay, duration,
                unchecked((byte)(x < 0 ? 8 : x)), unchecked((byte)(y < 0 ? 6 : y)));
        }

        public void Sample(int tick, out float x, out float y)
        {
            x = LovePlusLoverBiorhythm.CosRadians(1.2640001773834229f * tick) * AmplitudeY;
            y = LovePlusLoverBiorhythm.CosRadians(1.398990511894226f * tick) * AmplitudeX;
        }
    }

    public static class LovePlusCameraPanCurve
    {
        public const int DurationMilliseconds = 2664;
        public const float LookAtCentimeters = 20f;

        public static float Sample(long elapsedNanoseconds)
        {
            if (elapsedNanoseconds <= 0 || elapsedNanoseconds >= DurationMilliseconds * 1000000L) return 0;
            var wholeMilliseconds = (float)(elapsedNanoseconds / 1000000L);
            return LovePlusLoverBiorhythm.SinRadians((wholeMilliseconds * 6.2831854820251465f) / DurationMilliseconds);
        }
    }
}
