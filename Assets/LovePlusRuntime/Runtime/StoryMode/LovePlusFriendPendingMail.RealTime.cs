using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusFriendPendingMail
    {
        internal IReadOnlyList<LovePlusFriendMail> ConsumeSkip(long ticks, bool changed, bool slotChanged,
            bool suppressed, Func<LovePlusFriendPendingMailSnapshot,LovePlusFriendMail> receive)
        {
            var result = new List<LovePlusFriendMail>();
            if (ticks < 1 && !changed || suppressed && !changed) return result;
            for (var i=0;i<entries.Count;)
            {
                var entry=entries[i];
                if (entry.remaining_ticks==0) { i++; continue; }
                if (!slotChanged && ticks<entry.remaining_ticks)
                { entry.remaining_ticks-=(int)ticks; i++; continue; }
                var mail=receive(entry); if(mail!=null)result.Add(mail);
                entries.RemoveAt(i);
            }
            return result;
        }

        internal void ClearForDate() => Restore(Array.Empty<LovePlusFriendPendingMailSnapshot>(),0);
        //27e470 uses 30,000,000 units per active Skip owner update.283e14
        //flushes positive delays on the actual slot-change bit, never RTC time.
        public IReadOnlyList<LovePlusFriendMail> AdvanceSkip(bool slotChanged,
            Func<LovePlusFriendPendingMailSnapshot, LovePlusFriendMail> receive, out bool consumed)
        {
            if (receive == null) throw new ArgumentNullException(nameof(receive));
            consumed = false;
            ElapsedUnits += 30000000;
            var ticks = ElapsedUnits / 1000000000;
            ElapsedUnits %= 1000000000;
            var result = new List<LovePlusFriendMail>();
            if (ticks == 0 && !slotChanged) return result;
            if (SuppressNextPulse && !slotChanged) { SuppressNextPulse = false; return result; }
            SuppressNextPulse = false;
            for (var index = 0; index < entries.Count;)
            {
                var entry = entries[index];
                if (entry.remaining_ticks == 0) { index++; continue; }
                if (!slotChanged && ticks < entry.remaining_ticks)
                { entry.remaining_ticks -= (int)ticks; index++; continue; }
                var mail = receive(entry);
                if (mail != null) result.Add(mail);
                entries.RemoveAt(index); consumed = true;
            }
            return result;
        }

        //27c11c: RTM delay uses the current Lover category AFTER the reply effects.
        public bool EnqueueRealTime(int mailId, int girl, int feelingCategory,
            ScenarioGameState state, uint parentSequence = 0)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            Validate(mailId, girl, 0);
            if (feelingCategory < 0 || feelingCategory > 4) throw new ArgumentOutOfRangeException(nameof(feelingCategory));
            var bound = feelingCategory < 2 ? 30 : feelingCategory == 2 ? 15 : feelingCategory == 3 ? 5 : 10;
            var delay = (feelingCategory == 4 ? 20 : bound) + (int)state.NextRandom((uint)bound);
            if (feelingCategory != 4) delay *= 60;
            //Allocation deduplicates only after the original delay draw.
            if (entries.Any(value => value.native_mail_id == mailId && value.girl_selector == girl)) return false;
            if (entries.Count == LovePlusFriendModeNativeContract.PendingMailCapacity) entries.RemoveAt(0);
            entries.Add(new LovePlusFriendPendingMailSnapshot
            { native_mail_id = mailId, girl_selector = girl, remaining_ticks = delay, parent_sequence = parentSequence });
            return true;
        }

        //27e470/283e14. RTM slot changes never flush the delayed queue.
        //The consumer removes an expired request even when receipt rejects it.
        public IReadOnlyList<LovePlusFriendMail> AdvanceRealTime(TimeSpan elapsed, bool clockChanged,
            Func<LovePlusFriendPendingMailSnapshot, LovePlusFriendMail> receive, out bool consumed)
        {
            if (receive == null) throw new ArgumentNullException(nameof(receive));
            consumed = false;
            AccumulateRealTime(elapsed);
            var seconds = ElapsedUnits / 1000000000;
            var delivered = new List<LovePlusFriendMail>();
            if (seconds == 0 && !clockChanged) return delivered;
            var suppress = SuppressNextPulse && !clockChanged;
            SuppressNextPulse = false;
            ElapsedUnits %= 1000000000;
            if (suppress) return delivered;
            for (var i = 0; i < entries.Count;)
            {
                var entry = entries[i];
                if (entry.remaining_ticks == 0) { i++; continue; }
                if (seconds < entry.remaining_ticks)
                { entry.remaining_ticks -= (int)seconds; i++; continue; }
                var result = receive(entry);
                if (result != null) delivered.Add(result);
                entries.RemoveAt(i);
                consumed = true;
            }
            return delivered;
        }

        internal void AccumulateRealTime(TimeSpan elapsed)
        {
            const long Unit = LovePlusFriendModeNativeContract.MailCountdownUnit;
            var addSeconds = 0L;
            var addRemainder = (long)LovePlusFriendModeNativeContract.MailOwnerUpdateUnits;
            if (elapsed.Ticks >= 0)
            {
                var milliseconds = elapsed.Ticks / TimeSpan.TicksPerMillisecond;
                addSeconds = milliseconds / 1000L;
                addRemainder = (milliseconds % 1000L) * 1000000L;
            }
            var currentSeconds = ElapsedUnits / Unit;
            var remainder = (ElapsedUnits % Unit) + addRemainder;
            var carry = remainder / Unit;
            remainder %= Unit;
            var totalSeconds = addSeconds >= MaxAccumulatedSeconds - currentSeconds - carry
                ? MaxAccumulatedSeconds
                : currentSeconds + addSeconds + carry;
            ElapsedUnits = totalSeconds * Unit + remainder;
        }
    }
}
