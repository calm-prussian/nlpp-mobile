using System;

namespace LovePlus.Scenario
{
    public enum LovePlusLidWakeReaction
    {
        Ignored = 0,
        SeamlessShortPause = 1,
        DeferredToTimeTool = 2,
        WakeIdleReaction = 3,
        WakeGreetingVoice = 4,
    }

    public sealed partial class LovePlusLplusHomeSession
    {
        public const double ShortLidSleepThresholdSeconds = 30.0;
        public const double LongLidSleepGreetingThresholdSeconds = 900.0; // 15 minutes

        /// <summary>
        /// Simulates reopening the 3DS lid on mobile (where Application.runInBackground = false
        /// suspends Unity during screen-off / app-switch, unlike 3DS FUN_0069a938 DisableSleep in task 0x6c):
        /// - Short pause (&lt; 30s): seamlessly accumulates idle time without interrupting active state.
        /// - Due alarm/timer: defers cleanly so TimeTools.Tick immediately rings the alert.
        /// - Long sleep (&gt;= 15 min) or crossed Morning/Day/Night GreetingPeriod: triggers rowKind==8 greeting voice.
        /// - Medium sleep (30s..15m): fast-forwards idleSeconds past 30s so Tick() immediately triggers a natural wake reaction.
        /// </summary>
        public LovePlusLidWakeReaction NotifyLidReopened(double sleepDurationSeconds, DateTime? resumedClockOverride = null)
        {
            if (disposed || Complete || sleepDurationSeconds <= 0.0 || NativeState != 9 || wait != null)
                return LovePlusLidWakeReaction.Ignored;

            Current.Clock = resumedClockOverride ?? clock();
            if (HasUnpreemptedDueTimeTool())
                return LovePlusLidWakeReaction.DeferredToTimeTool;

            if (sleepDurationSeconds < ShortLidSleepThresholdSeconds)
            {
                idleSeconds = Math.Min(29.0, idleSeconds + sleepDurationSeconds);
                return LovePlusLidWakeReaction.SeamlessShortPause;
            }

            var crossedPeriod = GreetingPeriod(Current.Clock) != LastGreetingPeriod;
            if (GuideRead && (crossedPeriod || sleepDurationSeconds >= LongLidSleepGreetingThresholdSeconds))
            {
                if (voices.SelectGreeting(queryVoices(Current), random))
                {
                    state.WriteNativeValue(GreetingPeriodKey, (uint)GreetingPeriod(Current.Clock));
                    playback = Playback.From(voices.Current, Current.Clock);
                    idleSeconds = 0;
                    if (UpdateActivity())
                        FadeTo(false, 4);
                    else
                        Go(10);
                    return LovePlusLidWakeReaction.WakeGreetingVoice;
                }
            }

            idleSeconds = 30.05;
            return LovePlusLidWakeReaction.WakeIdleReaction;
        }
    }
}
