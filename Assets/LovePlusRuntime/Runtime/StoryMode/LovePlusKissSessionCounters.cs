using System;

namespace LovePlus.Scenario
{
    /// <summary>Player Conversation+22/+42; counts Kiss entry, not attempts or completion.</summary>
    public static class LovePlusKissSessionCounters
    {
        private const uint Known = 0xa5f67108, Total = 0xa5f67109, Pending = 0xa5f6710a, Additional = 0xa5f6710b, PendingKnown = 0xa5f6710c;
        public const uint CafeThresholdFlag = 0x0400001d;

        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var values = state.SnapshotNativeValues();
            for (var key = Known; key <= PendingKnown; key++)
                if (values.ContainsKey(key)) throw new InvalidOperationException("Kiss session counters already exist.");
            state.WriteNativeValue(Known, 1);
            state.WriteNativeValue(Total, 0); state.WriteNativeValue(Pending, 0); state.WriteNativeValue(Additional, 0);
        }

        public static bool TryRead(ScenarioGameState state, out ushort total, out ushort pending)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            total = pending = 0;
            var totalKnown = TryReadCounter(state, Total, out var a);
            var pendingKnown = TryReadCounter(state, Pending, out var b);
            if (!totalKnown || !pendingKnown) return false;
            total = a; pending = b; return true;
        }

        private static bool TryReadCounter(ScenarioGameState state, uint key, out ushort value)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            value = 0;
            var known = state.ReadNativeValue(Known) == 1 ||
                key == Pending && state.ReadNativeValue(PendingKnown) == 1;
            if (!known || !state.SnapshotNativeValues().ContainsKey(key)) return false;
            var raw = state.ReadNativeValue(key);
            if (raw > 65530) throw new FormatException("Invalid native Kiss entry counter.");
            value = (ushort)raw;
            return true;
        }

        //3e6264/3e6290 convert both sums to ushort BEFORE clamping.
        public static bool TryApplyDelta(ScenarioGameState state, short delta)
        {
            if (!TryRead(state, out var total, out var pending)) return false;
            state.WriteNativeValue(Total, (uint)Math.Min(65530, (int)unchecked((ushort)(total + delta))));
            state.WriteNativeValue(Pending, (uint)Math.Min(65530, (int)unchecked((ushort)(pending + delta))));
            return true;
        }

        public static void RecordStarted(ScenarioGameState state)
        {
            // Each preserved field keeps its own knownness. A missing pending
            // count must neither erase a known total nor manufacture pending=0.
            var totalKnown = TryReadCounter(state, Total, out var total);
            var pendingKnown = TryReadCounter(state, Pending, out var pending);
            var nextTotal = totalKnown ? (uint)Math.Min(65530, (int)unchecked((ushort)(total + 1)))
                : checked(state.ReadNativeValue(Additional) + 1);
            var nextPending = (uint)Math.Min(65530, (int)unchecked((ushort)(pending + 1)));
            state.WriteNativeValue(totalKnown ? Total : Additional, nextTotal);
            if (pendingKnown) state.WriteNativeValue(Pending, nextPending);
        }

        //3e6258 writes only +42; it establishes that field even when +22 is unknown.
        public static void ClearPendingForCallingName(ScenarioGameState state)
        {
            if(state==null)throw new ArgumentNullException(nameof(state));
            state.WriteNativeValue(Pending,0);state.WriteNativeValue(PendingKnown,1);
        }

        public static uint ReadKnownAdditionalStarts(ScenarioGameState state) => state.ReadNativeValue(Additional);

        internal static void RestoreImported(ScenarioGameState state, ushort total, ushort pending)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.WriteNativeValue(Known, 1);
            state.WriteNativeValue(Total, Math.Min(65530u, (uint)total));
            state.WriteNativeValue(Pending, Math.Min(65530u, (uint)pending));
            state.WriteNativeValue(Additional, 0);
            state.WriteNativeValue(PendingKnown, 1);
        }

        //3a6f18: an already-set flag is a known no-op even on an old save.
        //false means an unavailable historical owner, never a known zero count.
        public static bool TryConsumeCafeThreshold(ScenarioGameState state, out bool consumed)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            consumed = false;
            if (state.ReadBitFlag(CafeThresholdFlag) != 0) return true;
            if (!TryReadCounter(state, Pending, out var pending)) return false;
            if (pending <= 9) return true;
            state.WriteBitFlag(CafeThresholdFlag, 1);
            state.WriteNativeValue(Pending, 0);
            consumed = true; return true;
        }
    }
}
