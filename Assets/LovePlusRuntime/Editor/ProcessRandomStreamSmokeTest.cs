using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ProcessRandomStreamSmokeTest
    {
        public static void RunFromCommandLine()
        {
            // Expected words executed from original 0x6ebdb8/0x71d108, with the
            // 3DS millisecond clock at epoch and at epoch + 123456789 ms.
            AssertClock(new DateTime(2000, 1, 1),
                new uint[] { 2257, 1852986230, 3523154831, 939736684 });
            AssertClock(new DateTime(2000, 1, 2, 10, 17, 36, 789),
                new uint[] { 1192561151, 664758428, 2636366221, 3901411746 });

            var process = new ScenarioRandomStream(42);
            var firstSlot = new ScenarioGameState();
            firstSlot.BindRandomStream(process);
            var saved = firstSlot.CaptureSnapshot();
            firstSlot.NextRandom(37);
            var afterPlay = firstSlot.CaptureRandomState();
            var loadedSlot = ScenarioGameState.FromSnapshot(saved);
            loadedSlot.BindRandomStream(process);
            Require(loadedSlot.CaptureRandomState().SequenceEqual(afterPlay), "ordinary load rewound process RNG");
            loadedSlot.NextRandom(37);
            Require(firstSlot.CaptureRandomState().SequenceEqual(loadedSlot.CaptureRandomState()), "slots must share stream");

            var checkpoint = loadedSlot.CaptureSnapshot();
            var expected = loadedSlot.NextRandom(137);
            loadedSlot.RestoreSnapshot(checkpoint);
            Require(firstSlot.CaptureRandomState().SequenceEqual(checkpoint.random_state_words), "rollback must update shared stream");
            Require(loadedSlot.NextRandom(137) == expected, "checkpoint replay changed RNG result");
            var resumed = ScenarioGameState.FromSnapshot(checkpoint);
            resumed.BindRandomStream(process, restoreSnapshotState: true);
            Require(resumed.NextRandom(137) == expected, "pending checkpoint load changed RNG result");
            var copy = resumed.CaptureRandomState();
            copy[0] ^= 1;
            Require(!copy.SequenceEqual(resumed.CaptureRandomState()), "capture exposed mutable stream");
            Require(new ScenarioGameState().NextRandom(137) == new ScenarioGameState().NextRandom(137),
                "headless default lost deterministic isolation");
            //L+ activity/serial voices reseed the existing process owner with
            //day-of-month. A bound slot must observe the same write and draw.
            resumed.ReseedRandom(25);
            Require(firstSlot.CaptureRandomState().SequenceEqual(resumed.CaptureRandomState()),
                "L+ reseed detached the shared process owner");
            Require(firstSlot.NextRandom(207) == ScenarioGameState.NativeDateSeededRandom(25, 207),
                "L+ reseed changed the native first draw");
            Require(firstSlot.CaptureRandomState().SequenceEqual(resumed.CaptureRandomState()),
                "L+ reseed stopped sharing subsequent draws");
            Debug.Log("LOVEPLUS_PROCESS_RANDOM_STREAM_SMOKE_OK clock-native-parity,slot-reload,shared-stream,checkpoint-retry");
        }

        private static void AssertClock(DateTime date, uint[] expected)
        {
            var state = new ScenarioGameState();
            state.BindRandomStream(ScenarioRandomStream.FromLocalClock(date));
            Require(state.CaptureRandomState().SequenceEqual(expected), "native clock seed mismatch: " + date.ToString("O"));
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
