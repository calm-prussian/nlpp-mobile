using System;

namespace LovePlus.Scenario
{
    /// <summary>Persistent5d5ebc last-observed clock+18 and follow-up kind+4a.
    /// The candidate is only the highest-priority5d9224→5d7444 date branch.</summary>
    public sealed partial class LovePlusLoverIncomingTelephoneState
    {
        private const uint Key = 0x4c500020;
        private readonly ScenarioGameState state;
        internal sealed class UnavailableRecordException : NotSupportedException
        {
            public UnavailableRecordException(string message) : base(message) { }
        }
        internal sealed class InvalidRecordException : FormatException
        {
            public InvalidRecordException(string message) : base(message) { }
        }
        public LovePlusLoverIncomingTelephoneState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }

        public void InitializeNewSave()
        {
            RequireCanInitialize(state);
            ObserveClock(new DateTime(2000, 1, 1));
            ObserveLastFollowup(0);
            ObserveDailyCounters(0, 0, new byte[5]);
            ObservePreviousMorningProcessed(0);
            ObserveInvitationMisses(0, 0);
        }
        internal static void RequireCanInitialize(ScenarioGameState state)
        {
            for (uint offset = 0; offset < 14; offset++)
                if (state.TryReadNativeValue(Key + offset, out _))
                    throw new InvalidOperationException("Incoming telephone owner or partial records already exist.");
        }
        public void ObserveClock(DateTime now)
        {
            var clock = LovePlusLoverTelephoneManagerSession.NativeClock(now);
            state.WriteNativeValue(Key + 1, (uint)clock); state.WriteNativeValue(Key + 2, (uint)(clock >> 32));
            state.WriteNativeValue(Key, state.ReadNativeValue(Key) | 1);
        }
        public void ObserveLastFollowup(byte kind)
        {
            state.WriteNativeValue(Key + 3, kind);
            state.WriteNativeValue(Key, state.ReadNativeValue(Key) | 2);
        }
        public bool TryRead(out DateTime clock, out byte lastFollowup)
        {
            clock = default; lastFollowup = 0;
            if ((state.ReadNativeValue(Key) & 3) != 3 ||
                !state.TryReadNativeValue(Key + 1, out var low) || !state.TryReadNativeValue(Key + 2, out var high) ||
                !state.TryReadNativeValue(Key + 3, out var kind)) return false;
            var raw = low | (ulong)high << 32;
            var epoch = new DateTime(2000, 1, 1);
            if (raw > (ulong)((DateTime.MaxValue.Ticks - epoch.Ticks) / TimeSpan.TicksPerMillisecond))
                throw new InvalidRecordException("Invalid incoming telephone clock.");
            if (kind > 255) throw new InvalidRecordException("Invalid telephone follow-up kind.");
            clock = epoch.AddTicks(checked((long)raw * TimeSpan.TicksPerMillisecond));
            lastFollowup = (byte)kind; return true;
        }

        public byte SelectDateFollowup(LovePlusLoverAppointmentState appointments, byte lastFollowup)
        {
            if (appointments == null) throw new ArgumentNullException(nameof(appointments));
            var record = new LovePlusLoverDateParentReturn(state);
            if (Read(record, 41) || Read(record, 40)) return 0;
            if (lastFollowup != 19 && appointments.Record(1).Status == 6) return 19;
            if (appointments.Record(0).Status != 6) return 0;
            var kinds = new byte[] { 22, 21, 20, 23, 18, 17 };
            var flags = new[] { 30, 29, 28, 31, 26, 25 };
            for (var i = 0; i < kinds.Length; i++)
                if (lastFollowup != kinds[i] && Read(record, flags[i])) return kinds[i];
            return 0;
        }
        internal static bool Read(LovePlusLoverDateParentReturn record, int bit)
        {
            if (!record.TryReadFlag(bit, out var value))
                throw new UnavailableRecordException("Original telephone flag is unavailable: " + bit);
            return value;
        }
    }
}
