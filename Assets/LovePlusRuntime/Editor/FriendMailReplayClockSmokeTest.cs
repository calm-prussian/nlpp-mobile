using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendMailReplayClockSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var send = typeof(LovePlusFriendModeMailReplyResolver).GetMethod("SendProactive");
            Require(send.GetParameters().Any(p => p.Name == "originalLocalClock"),
                "Replay cannot control workstation time at the real send entry point");
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var comparisons = 0;
            var clockDifferences = 0;
            for (var rollOffset = 0; rollOffset < 64; rollOffset++)
            {
                string previous = null;
                foreach (var hour in new[] { 0, 8, 14, 23 })
                {
                    var clock = new DateTime(2026, 1, 10, hour, 30, 0);
                    var first = Run(rollOffset, clock);
                    Require(first == Run(rollOffset, clock), "Identical explicit-clock send changed state/RNG");
                    if (previous != null && previous != first) clockDifferences++;
                    previous = first;
                    comparisons++;
                }
            }
            Require(clockDifferences > 0, "Fixture did not exercise original clock-dependent mail");
            Debug.Log("LOVEPLUS_FRIEND_MAIL_REPLAY_CLOCK_OK comparisons=" + comparisons +
                " clock_differences=" + clockDifferences);

            string Run(int rollOffset, DateTime clock)
            {
                var progression = new LovePlusProgressionState(day: 9);
                progression.FriendMode.Communications.ReceiveNative(1, 448, 0, 0);
                progression.Relationship(1).SetCharacterType(0);
                var state = new ScenarioGameState();
                for (var index = 0; index < rollOffset; index++) state.NextRandom(100);
                state.WriteBitFlag(0x8B000005u, 1);
                send.Invoke(null, new object[] { progression, 1, 1, state, catalog, -1, clock });
                return LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                    progression, state, 1, DateTimeOffset.UnixEpoch));
            }
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("Friend mail replay clock: " + detail);
        }
    }
}
