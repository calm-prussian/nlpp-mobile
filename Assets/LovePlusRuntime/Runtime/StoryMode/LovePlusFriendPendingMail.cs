using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusFriendPendingMailSnapshot
    {
        public int native_mail_id;
        public int girl_selector;
        public int remaining_ticks;
        public uint parent_sequence;
    }

    /// <summary>
    /// Mail owner +0x4114/+0x4121: delayed incoming requests, not sent mail.
    /// 27c11c -> 276254 produces; 283e14 -> 280190 -> 277800 consumes.
    /// No appointment/pre-reserved-mail semantics are inferred here.
    /// </summary>
    public sealed partial class LovePlusFriendPendingMail
    {
        private readonly List<LovePlusFriendPendingMailSnapshot> entries =
            new List<LovePlusFriendPendingMailSnapshot>();

        public int Count => entries.Count;
        public long ElapsedUnits { get; private set; }
        public bool SuppressNextPulse { get; private set; }

        // FUN_00288120 prefix. Child-page pause and shutdown do not latch
        // f8; context[0x4c][1] outside slots 1..3 does. All three skip the clock.
        // Keep that raw clock status distinct from Unity scenarioSessionActive.
        // Friend Mail Home freezes it (4b0b48/42), Home unfreezes (4d9230).
        // f9's 4b3098 page-message writer belongs to RealTime, not Friend.
        public IReadOnlyList<LovePlusFriendMail> UpdateOwner(
            LovePlusProgressionState progression, int ownerSlot,
            bool childPagePaused = false, bool closed = false, bool ownerStateBlocked = false,
            LovePlusFriendMailNativeCatalog catalog = null, ScenarioGameState state = null,
            DateTime? observedClock = null)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (ownerSlot < 0 || ownerSlot > LovePlusCalendarState.OriginalDayPartCount)
                throw new ArgumentOutOfRangeException(nameof(ownerSlot));
            if (!progression.FriendMode.IsActive || childPagePaused || closed)
                return Array.Empty<LovePlusFriendMail>();
            if (ownerStateBlocked && (ownerSlot <= LovePlusFriendModeNativeContract.MailOwnerBlockBypassSlotMinExclusive ||
                ownerSlot >= LovePlusFriendModeNativeContract.MailOwnerBlockBypassSlotMaxExclusive))
            {
                SuppressNextPulse = true;
                return Array.Empty<LovePlusFriendMail>();
            }
            return AdvanceOwner(progression, catalog: catalog, state: state, ownerSlot: ownerSlot, observedClock: observedClock);
        }

        public LovePlusFriendPendingMailSnapshot[] Capture() => entries.Select(value =>
            new LovePlusFriendPendingMailSnapshot
            {
                native_mail_id = value.native_mail_id,
                girl_selector = value.girl_selector,
                remaining_ticks = value.remaining_ticks,
                parent_sequence = value.parent_sequence
            }).ToArray();

        public bool Enqueue(int mailId, int girl, ScenarioGameState state, uint parentSequence = 0)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            Validate(mailId, girl, 0);
            // Native producer draws BEFORE dedup, even when the request is discarded.
            var delay = LovePlusFriendModeNativeContract.PendingMailDelayBase +
                (int)state.NextRandom(LovePlusFriendModeNativeContract.PendingMailDelayRandomBound);
            if (entries.Any(value => value.native_mail_id == mailId && value.girl_selector == girl))
                return false;
            if (entries.Count == LovePlusFriendModeNativeContract.PendingMailCapacity)
                entries.RemoveAt(0);
            entries.Add(new LovePlusFriendPendingMailSnapshot
            {
                native_mail_id = mailId, girl_selector = girl, remaining_ticks = delay,
                parent_sequence = parentSequence
            });
            return true;
        }

        // Original Friend owner contributes a fixed 30,000,000 units per
        // update (27e470), not elapsed offline/calendar time. Keep this API
        // deterministic; the Unity host calls it once per active owner update.
        public IReadOnlyList<LovePlusFriendMail> AdvanceOwner(
            LovePlusProgressionState progression, int updates = 1,
            bool slotChanged = false, bool suppressed = false,
            LovePlusFriendMailNativeCatalog catalog = null, ScenarioGameState state = null, int? ownerSlot = null,
            DateTime? observedClock = null)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (updates < 0) throw new ArgumentOutOfRangeException(nameof(updates));
            var delivered = new List<LovePlusFriendMail>();
            if (!progression.FriendMode.IsActive) return delivered;
            SuppressNextPulse |= suppressed;
            ElapsedUnits += LovePlusFriendModeNativeContract.MailOwnerUpdateUnits * updates;
            var ticks = ElapsedUnits / LovePlusFriendModeNativeContract.MailCountdownUnit;
            if (ticks == 0 && !slotChanged) return delivered;
            ElapsedUnits %= LovePlusFriendModeNativeContract.MailCountdownUnit;
            // f8 survives sub-tick calls, then clears on the FIRST consumer
            // pulse. A batch of N updates must agree with N single updates:
            // skip one tick, not all whole ticks accumulated by the batch.
            if (SuppressNextPulse && !slotChanged) ticks--;
            SuppressNextPulse = false;
            if (ticks == 0 && !slotChanged) return delivered;
            for (var i = 0; i < entries.Count;)
            {
                var entry = entries[i];
                // Native tests zero BEFORE applying the slot-change flush.
                if (entry.remaining_ticks == 0)
                {
                    i++;
                    continue;
                }
                if (!slotChanged && ticks < entry.remaining_ticks)
                {
                    entry.remaining_ticks -= (int)ticks;
                    i++;
                    continue;
                }
                catalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
                var mail = LovePlusGeneratedMailReceiver.TryReceive(progression, state,
                    entry.girl_selector, entry.native_mail_id,
                    ownerSlot ?? progression.Calendar.DayPart, entry.parent_sequence, observedClock);
                if (mail != null)
                {
                    LovePlusFriendMailCallbackState.ApplyIncomingEffects(progression, entry.girl_selector,
                        catalog.Condition(entry.native_mail_id).RelationshipDelta);
                    delivered.Add(mail);
                }
                // Receiver failure does not retain/retry the native queue entry.
                entries.RemoveAt(i);
            }
            return delivered;
        }

        // 280190: signed division truncates toward zero; a zero result is +1.
        public static int IncomingFeelingDelta(int rawDelta)
        {
            var result = rawDelta / LovePlusFriendModeNativeContract.MailIncomingFeelingDivisor;
            return result == 0 ? LovePlusFriendModeNativeContract.MailIncomingFeelingZeroResult : result;
        }

        // RTM 288120 -> 27e470 accumulates into +0x80 without running 283e14
        // while active travel (731308) or travel-return suspension (0400088e==8)
        // blocks delivery. Keep 190+ years exact while leaving headroom below
        // long.MaxValue for subsequent owner updates.
        internal const long MaxAccumulatedSeconds = 6000000000L;
        internal const long MaxAccumulatedUnits =
            MaxAccumulatedSeconds * LovePlusFriendModeNativeContract.MailCountdownUnit +
            (LovePlusFriendModeNativeContract.MailCountdownUnit - 1);

        internal void Restore(LovePlusFriendPendingMailSnapshot[] saved, long elapsedUnits,
            bool suppressNextPulse = false)
        {
            if (elapsedUnits < 0 || elapsedUnits > MaxAccumulatedUnits ||
                (saved?.Length ?? 0) > LovePlusFriendModeNativeContract.PendingMailCapacity)
                throw new FormatException("Invalid pending-mail owner snapshot.");
            var keys = new HashSet<(int, int)>();
            foreach (var entry in saved ?? Array.Empty<LovePlusFriendPendingMailSnapshot>())
            {
                if (entry == null) throw new FormatException("Null pending-mail entry.");
                try
                {
                    Validate(entry.native_mail_id, entry.girl_selector, entry.remaining_ticks);
                }
                catch (ArgumentException exception)
                {
                    throw new FormatException("Invalid pending-mail entry.", exception);
                }
                if (!keys.Add((entry.native_mail_id, entry.girl_selector)))
                    throw new FormatException("Duplicate pending-mail entry.");
            }
            entries.Clear();
            foreach (var entry in saved ?? Array.Empty<LovePlusFriendPendingMailSnapshot>())
                entries.Add(new LovePlusFriendPendingMailSnapshot
                {
                    native_mail_id = entry.native_mail_id, girl_selector = entry.girl_selector,
                    remaining_ticks = entry.remaining_ticks, parent_sequence = entry.parent_sequence
                });
            ElapsedUnits = elapsedUnits;
            SuppressNextPulse = suppressNextPulse;
        }

        private static void Validate(int mailId, int girl, int ticks)
        {
            if (mailId <= 0 || mailId > LovePlusFriendMailNativeCatalog.OriginalConditionCount ||
                girl < 0 || girl >= LovePlusProgressionState.GirlCount || ticks < 0 || ticks > ushort.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(mailId));
        }
    }
}
