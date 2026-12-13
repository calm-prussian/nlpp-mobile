using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Transient5da3a8 Telephone owner. A loaded ScenarioGameState gets
    /// a fresh process owner; its persistent5d5ebc record remains in save data.
    /// Transactions copy this owner and publish only after their real VM END.</summary>
    public sealed partial class LovePlusLoverTelephoneManagerSession
    {
        private static readonly ConditionalWeakTable<ScenarioGameState, LovePlusLoverTelephoneManagerSession> sessions =
            new ConditionalWeakTable<ScenarioGameState, LovePlusLoverTelephoneManagerSession>();
        private LovePlusLoverDateParentReturn.TelephoneManager manager;
        private uint revision;

        public uint Revision => revision;

        public void ValidateRevision(uint expectedRevision)
        {
            if (revision != expectedRevision)
                throw new InvalidOperationException("Telephone process owner changed during the date transaction.");
        }

        private LovePlusLoverTelephoneManagerSession()
        {
            //Actual5da3a8 +440..460 stores, independently executed in fixture.
            manager = new LovePlusLoverDateParentReturn.TelephoneManager();
        }

        public static LovePlusLoverTelephoneManagerSession For(ScenarioGameState live)
        {
            if (live == null) throw new ArgumentNullException(nameof(live));
            return sessions.GetValue(live, _ => new LovePlusLoverTelephoneManagerSession());
        }

        public LovePlusLoverDateParentReturn.TelephoneManager Capture(DateTime observedAt)
        {
            var copy = manager.Copy();
            copy.clock = NativeClock(observedAt);
            return copy;
        }

        internal LovePlusLoverDateParentReturn.TelephoneManager CaptureState() => manager.Copy();

        internal static void RebindAfterRollback(ScenarioGameState previous, ScenarioGameState restored)
        {
            if (sessions.TryGetValue(previous, out var owner)) sessions.Add(restored, owner);
        }

        public void ApplyReturnedManager(LovePlusLoverDateParentReturn.TelephoneManager result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            manager = result.Copy(); revision++;
        }

        public OutgoingCall BeginOutgoing(ScenarioGameState transaction, byte outgoing, DateTime now, ulong token,
            byte? skipWeekday = null, DateTime? capturedClock = null)
        {
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if (outgoing != 1 && outgoing != 2 && outgoing != 3 && outgoing != 4 && outgoing != 5 && outgoing != 6 && outgoing != 7 && outgoing != 9)
                throw new NotSupportedException("This adapter binds only restored outgoing meeting/invitation/change/cancellation/conversation.");
            if (token == 0) throw new InvalidOperationException("Telephone manager requires the actual nonzero script token.");
            if (manager.state_44 == 4) throw new InvalidOperationException("Original telephone script is already running.");
            var record = new LovePlusLoverDateParentReturn(transaction);
            var local = record.CloseIncoming(Capture(capturedClock ?? now));
            local.outgoing_46 = outgoing; local.incoming_47 = 0; //5d7104→5d6920(0).
            record.ObserveTimeBand((uint)LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour));
            local.state_44 = 4; //5d6990 only after selecting the actual token.
            return new OutgoingCall(this, revision, local, skipWeekday);
        }

        public OutgoingCall BeginAnswerphone(ScenarioGameState transaction, DateTime now, ulong token)
        {
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if (token == 0 || !new LovePlusLoverDateParentReturn(transaction).TryReadRecentPriority(out var priority) || priority == 0)
                throw new InvalidOperationException("Telephone manager requires an available original answerphone route.");
            if (manager.state_44 != 0 || manager.outgoing_46 != 0 || manager.incoming_47 != 0)
                throw new InvalidOperationException("Answerphone requires an idle telephone manager.");
            // Selection 5 goes straight to 5d6990 with the idle manager.
            var local = Capture(now);
            local.state_44 = 4;
            return new OutgoingCall(this, revision, local);
        }

        public sealed class OutgoingCall
        {
            private readonly LovePlusLoverTelephoneManagerSession live;
            private readonly uint baseline;
            private readonly byte? skipWeekday;
            private LovePlusLoverDateParentReturn.TelephoneManager local;
            private bool completed, published;
            internal OutgoingCall(LovePlusLoverTelephoneManagerSession live, uint baseline,
                LovePlusLoverDateParentReturn.TelephoneManager local, byte? skipWeekday = null)
            { this.live = live; this.baseline = baseline; this.local = local; this.skipWeekday = skipWeekday; }
            public LovePlusLoverDateParentReturn.TelephoneManager Capture() => local.Copy();
            public byte ReadSpecialDay()
            {
                ValidatePublication();
                if (completed) throw new InvalidOperationException("Telephone script has already completed.");
                return local.condition_45;
            }
            public void SetFlag(ScenarioGameState transaction, int index, uint value)
            {
                ValidatePublication();
                if (completed) throw new InvalidOperationException("Telephone script has already completed.");
                new LovePlusLoverDateParentReturn(transaction).SetFlag(index, value);
            }
            public void ValidatePublication()
            {
                if (published || live.revision != baseline)
                    throw new InvalidOperationException("Telephone process owner changed during the transaction.");
            }
            internal void ClearSkipDateMarker(bool sameSkipDay)
            {
                if (!skipWeekday.HasValue || local.outgoing_46 != 4)
                    throw new InvalidOperationException("A Skip cancellation is required to clear its date marker.");
                //5d6dcc clears the current weekday or the Sunday bit.
                local.skip_79 = (byte)(local.skip_79 & ~(1 << (sameSkipDay ? skipWeekday.Value : 0)));
            }
            public void CompleteOriginalScript(ScenarioGameState transaction, bool draftCommitted, bool sameSkipDay = false)
            {
                ValidatePublication();
                if (completed || local.state_44 != 4)
                    throw new InvalidOperationException("Telephone script completion was already consumed.");
                if (local.outgoing_46 == 0 && local.incoming_47 == 0)
                {
                    var record = new LovePlusLoverDateParentReturn(transaction);
                    if (!record.TryReadRecentPriority(out var priority))
                        throw new InvalidOperationException("Answerphone priority is unavailable at completion.");
                    // 5d8a0c only updates the clock when consuming a pending message.
                    if (priority != 0) record.ObserveRecentCall(0, local.clock);
                }
                //5d8a0c RTM outgoing2 with successful appointment. Native old-mail
                //notification cleanup281aa0 belongs to the mail subsystem.
                if (skipWeekday.HasValue && local.outgoing_46 == 2 && draftCommitted)
                {
                    //5d8ca8 skips the RTM record edits and5d8e20 sets the
                    //transient Sunday bit or current weekday bit from the draft.
                    local.skip_79 |= (byte)(1 << (sameSkipDay ? skipWeekday.Value : 0));
                }
                else if ((local.outgoing_46 == 2 || local.incoming_47 == 2) && draftCommitted)
                {
                    var record = new LovePlusLoverDateParentReturn(transaction);
                    foreach (var bit in new[] { 6, 7, 8, 9, 10, 25, 26, 28, 29, 30, 31, 40 }) record.SetFlag(bit, 0);
                    record.SetFlag(39, 1);
                }
                if (local.outgoing_46 == 3 && draftCommitted)
                {
                    var record = new LovePlusLoverDateParentReturn(transaction);
                    foreach (var bit in new[] { 2, 3, 4, 5, 13, 27, 40 }) record.SetFlag(bit, 0);
                    record.SetFlag(39, 1);
                }
                //5d8180 event0x27 after5d8a0c (also5d83b0 completed-task path).
                local.state_44 = local.condition_45 = local.outgoing_46 = local.incoming_47 = 0;
                local.clock = 0;
                completed = true;
            }
            public void Publish()
            {
                ValidatePublication();
                if (!completed) throw new InvalidOperationException("Telephone manager cannot publish before VM completion.");
                live.ApplyReturnedManager(local); published = true;
            }
        }

        public static ulong NativeClock(DateTime localClock)
        {
            var ticks = DateTime.SpecifyKind(localClock, DateTimeKind.Unspecified).Ticks - new DateTime(2000, 1, 1).Ticks;
            if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(localClock));
            return checked((ulong)(ticks / TimeSpan.TicksPerMillisecond));
        }
    }
}
