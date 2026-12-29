using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private DateTime? lidClosedAtUtc;
        private double? pendingLidWakeSeconds;

        /// <summary>
        /// Captures screen-off / background suspend duration inside OnApplicationPause without
        /// launching scripts or voices synchronously inside the lifecycle callback itself.
        /// </summary>
        private void RecordApplicationLidPause(bool paused)
        {
            if (paused)
            {
                if (!lidClosedAtUtc.HasValue)
                    lidClosedAtUtc = DateTime.UtcNow;
                return;
            }

            if (!lidClosedAtUtc.HasValue)
                return;

            var elapsed = Math.Max(0.0, (DateTime.UtcNow - lidClosedAtUtc.Value).TotalSeconds);
            lidClosedAtUtc = null;
            if (elapsed >= 1.0)
                pendingLidWakeSeconds = elapsed;
        }

        private void ConsumePendingLidWakeInLplus(LovePlusLplusHomeSession session)
        {
            if (!pendingLidWakeSeconds.HasValue || session == null)
                return;
            if (session.NativeState != 9)
                return;
            if (scenarioDriver?.Runtime?.Status is ScenarioRuntimeStatus.Running or ScenarioRuntimeStatus.Suspended)
                return;

            var elapsed = pendingLidWakeSeconds.Value;
            pendingLidWakeSeconds = null;
            var reaction = session.NotifyLidReopened(elapsed, DateTime.Now);
            if (reaction != LovePlusLidWakeReaction.Ignored)
                Debug.Log($"LOVEPLUS_LID_WAKE_LPLUS: elapsed={elapsed:F1}s, reaction={reaction}");
        }

        private void TickPendingLidWakeOutsideLplus()
        {
            if (!pendingLidWakeSeconds.HasValue || applicationPaused)
                return;
            if (activePlayMode == DemoPlayMode.LplusHome && lplusHomeSession != null)
                return; // Consumed inside RunLplusHome on its next frame.

            var elapsed = pendingLidWakeSeconds.Value;
            // Only consume when idle in Lover Real-Time Home; if inside a mid-line dialogue script,
            // match 3DS FUN_00699dac seamless resume and discard the pending wake token.
            if (scenarioSessionActive)
            {
                pendingLidWakeSeconds = null;
                return;
            }

            pendingLidWakeSeconds = null;
            if (loverHomeRoot == null || !loverHomeRoot.activeInHierarchy)
                return;
            if (persistentSession?.Progression?.LoverMode?.IsActive != true)
                return;

            if (elapsed >= LovePlusLplusHomeSession.ShortLidSleepThresholdSeconds)
            {
                var now = LoverLocalNow;
                RefreshLoverHomeClockDeliveries(now, deliverMail: true);
                if (elapsed >= 300.0 && loverHomeStatus != null)
                {
                    var girl = persistentSession.Progression.LoverMode.GirlId;
                    loverHomeStatus.text = ResolveLoverHomeWakeGreetingText(girl, now.Hour);
                }
                Debug.Log($"LOVEPLUS_LID_WAKE_HOME: elapsed={elapsed:F1}s");
            }
        }

        public static string ResolveLoverHomeWakeGreetingText(int girlId, int hour)
        {
            var morning = hour >= 5 && hour < 11;
            var night = hour >= 18 || hour < 5;
            return girlId switch
            {
                1 => morning ? "凛子：「あっ、おはよ。……ちゃんと起きれた？」"
                   : night   ? "凛子：「おかえり。……遅くまでお疲れさま。」"
                             : "凛子：「あ、戻ってきた。……待ってたんだからね。」",
                2 => morning ? "寧々：「おはよう♪ 今日もいい一日にしようね。」"
                   : night   ? "寧々：「おかえりなさい♪ ゆっくり休んでね。」"
                             : "寧々：「おかえり♪ ふふ、ちょうど会いたいなって思ってたところ。」",
                _ => morning ? "愛花：「おはようございます！ 今日も一緒に頑張りましょうね♪」"
                   : night   ? "愛花：「おかえりなさい。今日もお疲れさまでした♪」"
                             : "愛花：「あっ、おかえりなさい！ 待っていましたよ♪」",
            };
        }
    }
}
