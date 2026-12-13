using System;

namespace LovePlus.Scenario
{
    // Controller deadlines/history (0x1fd6ec / 0x1fe31c). The caller ticks
    // this before the model owner, as in the original character update.
    public sealed class LovePlusNativeMotionManagerState
    {
        public bool AutoIdle { get; private set; }
        public bool WaitLocked { get; set; }
        public bool AutoReturn { get; set; } = true;
        public int WaitMilliseconds { get; private set; } = 500;
        public int WaitElapsed { get; private set; }
        public int IdleElapsed { get; private set; }
        public uint StandbySelector { get; private set; }
        private readonly Func<int, int> random;
        private Func<int, int> processRandom;
        private readonly int idleSpan, idleMinimum;

        public LovePlusNativeMotionManagerState(Func<int, int> random = null)
        {
            var defaults = LovePlusNativeMotionCatalog.NativeDefaults;
            StandbySelector = defaults.standby_selector;
            idleSpan = defaults.idle_wait_span;
            idleMinimum = defaults.idle_wait_minimum;
            this.random = random ?? LovePlusNativePresentationRandom.Next;
        }

        public void BindProcessRandom(Func<int, int> nextRandom) => processRandom = nextRandom;

        public void Select(uint selector, bool autoIdle, bool suppressAutomaticIdle = false)
        {
            WaitMilliseconds = 500;
            AutoIdle = autoIdle && !suppressAutomaticIdle;
            if (autoIdle) StandbySelector = selector;
        }

        public void Queue(int waitMilliseconds)
        {
            WaitMilliseconds = waitMilliseconds;
            WaitElapsed = 0;
        }

        public void StartedQueued(int waitMilliseconds)
        {
            WaitMilliseconds = waitMilliseconds;
            WaitElapsed = 0;
        }

        // True means the original manager enters completion/queue dispatch.
        public bool Tick(int elapsedMilliseconds, LovePlusNativeMotionOwnerState owner, bool pendingStart, int interruptAfterMilliseconds = 0)
        {
            var milliseconds = Math.Min(67, Math.Max(0, elapsedMilliseconds));
            if (AutoIdle && !pendingStart)
            {
                IdleElapsed += milliseconds;
                if (IdleElapsed > WaitMilliseconds)
                {
                    owner?.ReleasePhase();
                    IdleElapsed = 0;
                    WaitMilliseconds = (processRandom ?? random)(idleSpan) + idleMinimum;
                }
            }
            if (owner == null || AutoIdle || pendingStart) return false;
            if (owner.Complete) return true;
            //1fe508: a positive first-slot deadline interrupts even an
            //unfinished body and bypasses the ordinary phase/wait-lock gate.
            if (interruptAfterMilliseconds > 0)
            {
                WaitElapsed = unchecked(WaitElapsed + milliseconds);
                if (WaitElapsed < interruptAfterMilliseconds) return false;
                WaitElapsed = 0;
                return true;
            }
            if (owner.Kind == 1 && !WaitLocked)
            {
                WaitElapsed += milliseconds;
                if (WaitElapsed >= WaitMilliseconds) owner.ReleasePhase();
            }
            return false;
        }

        public void ReturnToStandby() => IdleElapsed = 0;
    }

    public static class LovePlusNativePresentationRandom
    {
        private static uint[] state;
        private static ScenarioRandomStream processStream;
        public static ScenarioRandomStream BoundProcessRandom => processStream;

        // Native 0x8a8348 shares one process-wide xorshift128 instance across
        // script commands, motion auto-idle, periodic blink holds, idle gaze
        // switches and eye sway. Bind the live process stream when hosted.
        public static void BindProcessRandom(ScenarioRandomStream stream) => processStream = stream;

        // 0x71d140, followed by unsigned remainder in 0x6ebcb4.
        public static int Next(int maximum)
        {
            var words = processStream != null
                ? processStream.StateWords
                : (state ?? (state = (uint[])LovePlusNativeMotionCatalog.NativeDefaults.random_seed.Clone()));
            var temporary = words[0] ^ (words[0] << 11);
            var value = temporary ^ (temporary >> 8) ^ words[3] ^ (words[3] >> 19);
            words[0] = words[1]; words[1] = words[2]; words[2] = words[3]; words[3] = value;
            return maximum == 0 ? unchecked((int)value) : (int)(value % (uint)maximum);
        }

        public static float NextFloat(float maximum = 1)
        {
            var bits = ((uint)Next(0) & 0x3fffffffu) | 0x3f800000u;
            var value = BitConverter.Int32BitsToSingle(unchecked((int)bits)) - 1f;
            return maximum > 0 ? value * maximum : value;
        }
    }
}
