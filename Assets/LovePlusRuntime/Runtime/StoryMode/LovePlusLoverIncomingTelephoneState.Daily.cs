using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverIncomingTelephoneState
    {
        public void ObserveInvitationMisses(byte meetingMisses, byte dateMisses)
        {
            state.WriteNativeValue(Key + 12, meetingMisses); state.WriteNativeValue(Key + 13, dateMisses);
            state.WriteNativeValue(Key, state.ReadNativeValue(Key) | 16);
        }

        public bool TryReadInvitationMisses(out byte meetingMisses, out byte dateMisses)
        {
            meetingMisses = dateMisses = 0;
            if ((state.ReadNativeValue(Key) & 16) == 0 || !state.TryReadNativeValue(Key + 12, out var first) ||
                !state.TryReadNativeValue(Key + 13, out var second)) return false;
            if (first > 255 || second > 255) throw new InvalidRecordException("Invalid telephone missed-invitation counter.");
            meetingMisses = (byte)first; dateMisses = (byte)second; return true;
        }

        //5d5a34/5d5a08 acceptance or5d596c/5d5928 missed ring. The byte
        //increment wraps before the original2/3 miss threshold comparison.
        public void RecordInvitationAttempt(byte incomingKind, bool accepted)
        {
            if (incomingKind != 1 && incomingKind != 2) throw new ArgumentOutOfRangeException(nameof(incomingKind));
            if (!TryReadInvitationMisses(out var meetingMisses, out var dateMisses) ||
                !TryReadDailyCounters(out var meetingCooldown, out var dateCooldown, out var counts))
                throw new UnavailableRecordException("Original telephone invitation counters are unavailable.");
            if (incomingKind == 1)
            {
                if (!accepted) meetingMisses = unchecked((byte)(meetingMisses + 1));
                if (accepted || meetingMisses >= 2)
                { meetingMisses = 0; meetingCooldown = (byte)(state.NextRandom(3) + 2); }
            }
            else
            {
                if (!accepted) dateMisses = unchecked((byte)(dateMisses + 1));
                if (accepted || dateMisses >= 3)
                { dateMisses = 0; dateCooldown = (byte)(state.NextRandom(4) + 5); }
            }
            ObserveDailyCounters(meetingCooldown, dateCooldown, counts);
            ObserveInvitationMisses(meetingMisses, dateMisses);
        }

        //54afc8 reads previous Action record0's +20 EventProcessed. The new
        //Action bank starts0;4ce32c copies it only after exactly one elapsed day.
        public void ObservePreviousMorningProcessed(byte value)
        {
            state.WriteNativeValue(Key + 11, value);
            state.WriteNativeValue(Key, state.ReadNativeValue(Key) | 8);
        }

        public bool TryReadPreviousMorningProcessed(out byte value)
        {
            value = 0;
            if ((state.ReadNativeValue(Key) & 8) == 0 || !state.TryReadNativeValue(Key + 11, out var raw)) return false;
            if (raw > 255) throw new InvalidRecordException("Invalid previous morning event state.");
            value = (byte)raw; return true;
        }

        //5d5ebc bytes30/31 and35..39. A separate availability bit prevents an
        //old save's missing cooldown/counter bank from becoming a new-game zero.
        public void ObserveDailyCounters(byte invitationCooldown, byte alternativeCooldown, byte[] biorhythmCounts)
        {
            if (biorhythmCounts == null || biorhythmCounts.Length != 5) throw new ArgumentException(nameof(biorhythmCounts));
            state.WriteNativeValue(Key + 4, invitationCooldown);
            state.WriteNativeValue(Key + 5, alternativeCooldown);
            for (var i = 0; i < 5; i++) state.WriteNativeValue(Key + 6 + (uint)i, biorhythmCounts[i]);
            state.WriteNativeValue(Key, state.ReadNativeValue(Key) | 4);
        }

        public bool TryReadDailyCounters(out byte invitationCooldown, out byte alternativeCooldown, out byte[] biorhythmCounts)
        {
            invitationCooldown = alternativeCooldown = 0; biorhythmCounts = null;
            if ((state.ReadNativeValue(Key) & 4) == 0) return false;
            var values = new byte[7];
            for (var i = 0; i < 7; i++)
            {
                if (!state.TryReadNativeValue(Key + 4 + (uint)i, out var value)) return false;
                if (value > 255) throw new InvalidRecordException("Invalid telephone daily counter.");
                values[i] = (byte)value;
            }
            invitationCooldown = values[0]; alternativeCooldown = values[1];
            biorhythmCounts = new byte[5]; Array.Copy(values, 2, biorhythmCounts, 0, 5);
            return true;
        }

        //5d9158(realTime=1,days)→5d5b28. Invoked on the staged RTC owner after
        //appointment day advancement, never by an ordinary Home redraw.
        public void AdvanceRealTimeDay(uint days, LovePlusLoverAppointmentState appointments, DateTime now)
        {
            if (appointments == null) throw new ArgumentNullException(nameof(appointments));
            if (!TryReadDailyCounters(out var invitation, out var alternative, out var counts))
                throw new UnavailableRecordException("Original telephone daily counters are unavailable.");
            var record = new LovePlusLoverDateParentReturn(state);
            record.ObserveTimeBand(7);
            invitation = days < invitation ? (byte)(invitation - days) : (byte)0;
            alternative = days < alternative ? (byte)(alternative - days) : (byte)0;
            for (var i = 0; i < 5; i++)
            {
                if (counts[i] == 0) record.SetFlag(32 + i, 0);
                else counts[i] = 0;
            }
            foreach (var bit in new[] { 0, 18, 37, 42, 21, 22, 23, 24, 39, 41 }) record.SetFlag(bit, 0);
            ObserveDailyCounters(invitation, alternative, counts);
            //7312a8 uses active slot3, NOT slot2, and otherwise retains the
            //caller's zero clock. Its day delta is compared as unsigned32.
            var special = appointments.Record(3);
            var clock = special.IsActive ? special.Date.Value : new DateTime(2000, 1, 1);
            if (unchecked((uint)(now.Date - clock.Date).Days) < 2) record.SetFlag(42, 1);
        }
    }
}
