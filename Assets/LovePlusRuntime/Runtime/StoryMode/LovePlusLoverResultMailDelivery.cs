using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>RTM normal-bank mail: 288120 -> 281cac -> 280190.</summary>
    public sealed partial class LovePlusLoverResultMailDelivery
    {
        private const uint ClockKey = 0x4c4d0400;
        private readonly ScenarioGameState state;
        private readonly LovePlusProgressionState progression;
        private readonly LovePlusFriendMailNativeCatalog catalog;
        private readonly LovePlusSkipSession skipOwner;
        private static readonly int[] ClockChance =
        { 10,10,10,10,5,5,5,5,5,5,10,10,10,20,50,60,70,40,70,40,70,40,70,40,
          70,40,70,40,70,50,40,40,40,40,70,70,30,50,30,70,70,70,70,70,50,40,30,20 };
        private static readonly int[] StageChance = { 0,0,10,15,30 };

        public sealed class Attempt
        {
            public int SelectedId { get; internal set; }
            public LovePlusFriendMail Received { get; internal set; }
            //281cac returns the selected ID even if280190 rejects the second
            //probability/calendar/storage gate.288120 consumes that request.
            public bool Consumed => SelectedId != 0;
        }

        public LovePlusLoverResultMailDelivery(ScenarioGameState state, LovePlusProgressionState progression,
            LovePlusFriendMailNativeCatalog catalog = null, LovePlusSkipSession skipOwner = null)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            this.catalog = catalog ?? LovePlusFriendMailNativeCatalog.LoadFromResources();
            this.skipOwner = skipOwner;
        }

        public static void InitializeNewSave(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            for (uint offset = 0; offset < 6; offset++)
                if (state.TryReadNativeValue(ClockKey + offset, out _))
                    throw new InvalidOperationException("Mail delivery clock or residual fields already exist.");
            // The send clock is an independent persisted owner. Validate its
            // residual fields before initializing polling or notification data.
            new LovePlusLoverMailFeelingClock(state).RequireCanInitializeNewSave();
            new LovePlusLoverMailNotificationState(state).RequireCanInitializeNewSave();
            LovePlusSkipMailEventSources.RequireCanInitializeNewSave(state);
            //RTM observed/attempt clocks start at zero. These are host clocks;
            //the separate persistent Mail root+10/+14 is not this polling state.
            var epoch = new DateTime(2000, 1, 1);
            WriteTime(state, ClockKey + 1, epoch);
            WriteTime(state, ClockKey + 3, epoch);
            state.WriteNativeValue(ClockKey + 5, 0);
            new LovePlusLoverMailNotificationState(state).InitializeNewSave();
            new LovePlusLoverMailFeelingClock(state).InitializeNewSave();
            LovePlusSkipMailEventSources.InitializeNewSave(state);
            state.WriteNativeValue(ClockKey, 1);
        }

        public bool LastPollChangedDelivery { get; private set; }

        public bool IsAvailable
        {
            get
            {
                if (state.ReadNativeValue(ClockKey) != 1) return false;
                for (uint offset = 1; offset < 6; offset++)
                    if (!state.TryReadNativeValue(ClockKey + offset, out _)) return false;
                return LovePlusLoverDateMailRequests.FromGameState(state) != null;
            }
        }

        /// <summary>Call only from an idle RTM host. Holiday must be the actual
        /// original calendar holiday predicate; calendarBusy uses5d533c with its final argument1.
        /// Returns the actual stored messages; failed candidates remain queued.</summary>
        public IReadOnlyList<LovePlusFriendMail> Poll(DateTime now, bool holiday, bool calendarBusy,
            LovePlusLoverCalendar calendar = null, LovePlusLoverSchedulePlanState schedule = null,
            bool stagePhotoMail = false)
        {
            LastPollChangedDelivery = false;
            if (!IsAvailable || !progression.LoverMode.IsActive) return Array.Empty<LovePlusFriendMail>();
            // Reject an incomplete meeting owner before mutating another appointment.
            ReadPendingMeeting(out _);
            SettleMissedTravelAppointment(now);
            var bank = LovePlusLoverDateMailRequests.FromGameState(state).CaptureSnapshot();
            var previous = ReadTime(state, ClockKey + 1);
            var lastAttempt = ReadTime(state, ClockKey + 3);
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            var delivered = new List<LovePlusFriendMail>();
            var stepPrev = ReplayMissedRealtimeBands(bank, previous, now, holiday, calendarBusy, delivered,
                calendar, schedule, out var catchupDeliveredCount);
            if (catchupDeliveredCount > 0)
            {
                LastPollChangedDelivery = true;
                bank = LovePlusLoverDateMailRequests.FromGameState(state).CaptureSnapshot();
            }
            var changedDate = stepPrev.Date != now.Date;
            var changedBand = changedDate || LovePlusLoverTelephoneRules.TimeBandForHour(stepPrev.Hour) != band;
            // Sending can advance the observation clock without running 27e744.
            // Keep the next production pulse eligible for that band transition.
            var changedSourceBand = changedBand || lastAttempt.Date != now.Date ||
                LovePlusLoverTelephoneRules.TimeBandForHour(lastAttempt.Hour) != band;
            if (changedBand) ResetRealtimeReceiptWindow();
            var expired = ExpireMeeting(now, previous.Date != now.Date || changedDate, holiday, calendarBusy);
            if (expired.SelectedId != 0) LastPollChangedDelivery = true;
            if (expired.Received != null) delivered.Add(expired.Received);
            WriteTime(state, ClockKey + 1, now);
            //285b08 clears requests across a day boundary and resets categories>2.
            if (changedDate)
            {
                ResetRealtimeRequestDay(bank, stepPrev, now);
            }
            AdvanceRealtimeTravelCounter(now, previous);
            //731308: only active slot3 blocks mail on its calendar date.
            if (HasActiveTravelOn(now))
            {
                progression.FriendMode.Communications.PendingMail.AccumulateRealTime(now - previous);
                WriteTime(state, ClockKey + 3, now);
                LastPollChangedDelivery |= delivered.Count != 0;
                return delivered;
            }
            if (IsRealtimeMailSuspended(band))
            {
                progression.FriendMode.Communications.PendingMail.AccumulateRealTime(now - previous);
                LastPollChangedDelivery |= delivered.Count != 0;
                return delivered;
            }
            delivered.AddRange(AdvancePending(now, previous, holiday, calendarBusy));
            var countChanged = bank.requests.Length != state.ReadNativeValue(ClockKey + 5);
            if (!countChanged && !changedSourceBand && (now - lastAttempt).TotalMinutes < 5)
            {
                LastPollChangedDelivery |= delivered.Count != 0;
                return delivered;
            }
            var pending = bank.requests.ToList();
            for (var index = 0; index < pending.Count;)
            {
                var request = pending[index];
                if (request.kind == 0 || request.kind > 102)
                { pending.RemoveAt(index); LastPollChangedDelivery = true; continue; }
                if (IsSupportedRequest(request.kind) && request.girl == progression.LoverMode.GirlId)
                {
                    LastPollChangedDelivery = true;
                    var result = AttemptRequest(request, now, holiday, calendarBusy);
                    if (result.Received != null) delivered.Add(result.Received);
                    if (result.Consumed)
                    {
                        if (request.kind == 15 || request.kind == 16)
                            new LovePlusLoverMailNotificationState(state).ObservePrivateFlag(request.kind + 43, false);
                        pending.RemoveAt(index);
                    }
                    else index++;
                    continue;
                }
                if (request.girl == progression.LoverMode.GirlId || request.kind == 102)
                {
                    if (ReceiveRealtimeEventRequest(request.kind, request.girl, now, holiday, calendarBusy, delivered) != 0)
                    {
                        LastPollChangedDelivery = true;
                        pending.RemoveAt(index);
                    }
                    else index++;
                    continue;
                }
                index++;
            }
            bank.requests = pending.ToArray();
            StoreBank(bank);
            state.WriteNativeValue(ClockKey + 5, (uint)bank.requests.Length);
            WriteTime(state, ClockKey + 3, now);
            if (stagePhotoMail && skipOwner == null && EnsureRealtimePhotoMailStagedForDay(now, calendar))
                LastPollChangedDelivery = true;
            DeliverRealtimeNoticesAndOrdinaryMail(now, holiday, calendarBusy, changedSourceBand, delivered, calendar, schedule, catchupDeliveredCount);
            LastPollChangedDelivery |= delivered.Count != 0;
            return delivered;
        }

        private void ResetRealtimeReceiptWindow()
        {
            var notifications = new LovePlusLoverMailNotificationState(state);
            for (var bit = 14; bit <= 15; bit++)
            {
                if (!notifications.TryReadPrivateFlag(bit, out var value) || value) LastPollChangedDelivery = true;
                notifications.ObservePrivateFlag(bit, false);
            }
        }

        private void ResetRealtimeRequestDay(LovePlusLoverDateMailRequests.Snapshot bank, DateTime previous, DateTime now)
        {
            LastPollChangedDelivery |= bank.requests.Length != 0 || bank.category > 2;
            bank.requests = Array.Empty<LovePlusLoverDateMailRequests.Request>();
            if (bank.category > 2) bank.category = 0;
            StoreBank(bank);
            state.WriteNativeValue(ClockKey + 5, 0);

            var days = (now.Date - previous.Date).Days;
            byte changes = 0;
            if (now.Year != previous.Year) changes |= 3;
            if (now.Month != previous.Month) changes |= 2;
            if (days > 180 || LovePlusFriendMailNativeCatalog.Season(now.Month) !=
                LovePlusFriendMailNativeCatalog.Season(previous.Month)) changes |= 16;
            if (days >= 7 || now.DayOfWeek < previous.DayOfWeek) changes |= 32;
            var flags = new LovePlusLoverMailNotificationState(state);
            flags.ResetReceivedForDateChange(catalog, changes, skip: false);
            if ((changes & 32) != 0) flags.AdvanceContactWeek();

            // 285ed0–28602c transfers overnight story flags before the next receipt pulse.
            foreach (var bit in new[] { 0x0400011fu, 0x04000121u })
            {
                if (state.ReadBitFlag(bit) == 0) continue;
                state.WriteBitFlag(bit, 0);
                state.WriteBitFlag(bit + 1, 1);
            }
            foreach (var bit in new[] { 0x04000114u, 0x0400063cu, 0x0400069bu })
                if (state.ReadBitFlag(bit) != 0) state.WriteBitFlag(bit, 0);
            if ((changes & 2) != 0)
            {
                // 2860c4–28614c resets the monthly appointment and appearance notices.
                flags.ObservePrivateFlag(0x3c, false);
                flags.ObserveReceived(0x654, progression.LoverMode.GirlId, false);
                if (progression.LoverMode.Appearance is LovePlusLoverAppearanceState appearance)
                    appearance.flags_20c &= ~0x200u;
            }
            LovePlusSkipMailEventSources.AdvanceRealtimeCooldowns(state, days);
            if (LovePlusPhotoMailRules.ClearStagedOnDayChange(state, now))
                LastPollChangedDelivery = true;
        }

        public bool EnsureRealtimePhotoMailStagedForDay(DateTime now, LovePlusLoverCalendar calendar = null) =>
            LovePlusPhotoMailRules.EnsureStagedForDay(state, progression, now, calendar);

        private bool HasActiveTravelOn(DateTime now)
        {
            var trip = progression.LoverMode.Appointments?.Record(3);
            return trip?.IsActive == true && trip.Date?.Date == now.Date;
        }

        private bool IsRealtimeMailSuspended(int band) => state.ReadU8Flag(0x0400088e) == 8 && band >= 1 && band <= 5;

        private void AdvanceRealtimeTravelCounter(DateTime now, DateTime previous)
        {
            var days = (now.AddHours(-5).Date - previous.AddHours(-5).Date).Days; // 27e470/70d024
            var value = state.ReadU8Flag(0x0400088e);
            if (days <= 0 || value == 0) return;
            state.WriteU8Flag(0x0400088e, (uint)Math.Max(0, (long)value - days));
            LastPollChangedDelivery = true;
        }

        public Attempt AttemptRequest(LovePlusLoverDateMailRequests.Request request, DateTime now,
            bool holiday, bool calendarBusy)
        {
            var lover = progression.LoverMode;
            if (request == null || !IsSupportedRequest(request.kind) ||
                lover?.IsActive != true || request.girl != lover.GirlId ||
                !lover.CharacterType.HasValue || !lover.Feeling.HasValue || !lover.Friendship.HasValue)
                throw new InvalidOperationException("Date result delivery requires its active Lover and original date request.");
            var candidates = new List<LovePlusFriendMailConditionRecord>();
            foreach (var row in catalog.Conditions)
                if (row.TriggerCategory == request.kind && row.ReplyToMailId == 0 &&
                    Eligible(row, now, holiday)) candidates.Add(row);
            var result = new Attempt();
            if (candidates.Count == 0) return result;
            var selected = candidates[(int)state.NextRandom((uint)candidates.Count)];
            result.SelectedId = selected.NativeMailId;
            result.Received = ReceiveSelected(selected, request.kind, now, holiday, calendarBusy);
            return result;
        }

        private LovePlusFriendMail ReceiveSelected(LovePlusFriendMailConditionRecord selected, int requestKind,
            DateTime now, bool holiday, bool calendarBusy, uint parentSequence = 0, int? recipient = null)
        {
            var lover = progression.LoverMode;
            var girl = recipient ?? lover.GirlId;
            //280190's incoming calendar exclusion precedes its second280750.
            if (calendarBusy || !Eligible(selected, now, holiday, recipient: girl)) return null;
            //Result rows use style1; invitation18 uses original style2, whose
            //stationery consumes a draw after successful allocation27bf34.
            if ((selected.Raw[15] != 1 && !(requestKind == 18 && selected.Raw[15] == 2) && selected.Raw[15] != 0) ||
                selected.UsesDateSeededProbability)
                throw new NotSupportedException("Date-result condition requires an additional original owner.");
            var mail = progression.FriendMode.Communications.TryReceiveNative(girl,
                selected.NativeMailId, progression.Calendar.Day, progression.Calendar.DayPart, parentSequence);
            if (mail == null) return null;
            if (selected.SenderSelector(girl) == lover.GirlId &&
                LovePlusLoverPlayerNameSession.TryReadCurrent(state, out var nameKind, out var nameCode))
                mail.ObserveNativePlayerName(nameKind, nameCode);
            mail.ObserveNativeTimestamp(now);
            mail.ObserveLoverAtReceipt(girl == lover.GirlId);
            var style = (int)selected.Raw[15];
            if (style == 2)
            {
                var stage = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value);
                if (stage == 4) { var draw = (int)state.NextRandom(4); style = draw == 3 ? 1 : draw + 14; }
                else style = stage == 2 || stage == 3 ? (int)state.NextRandom(3) + 17 : 0;
            }
            mail.NativeBodyStyle = style;
            mail.NativeRealtimeReceipt = true;
            //RTM280190 applies raw signed delta (the Friend/Skip division is absent).
            if (girl == lover.GirlId) lover.ApplyDateFeelingDelta(selected.RelationshipDelta);
            else progression.Relationship((uint)girl).AddFeeling(selected.RelationshipDelta);
            progression.FriendMode.MailCallbacks.Add10(-1);
            var notifications = new LovePlusLoverMailNotificationState(state);
            notifications.ObserveComposeReceived(selected.NativeMailId, girl);
            notifications.ObservePrivateFlag(14, true);
            //280190 -> 288a88(42,1): condition bit26 sets the existing
            //normal Mail+410c flag, not a new message or request-bank category.
            if (selected.SetsNativeMailState2A) notifications.ObservePrivateFlag(42, true);
            notifications.ObservePrivateFlag(8, true);
            notifications.ObservePrivateFlag(9, false);
            new LovePlusLoverMailDateEffects(state).ObserveDateReplyEnabled(mail,
                selected.ReplyOptionIds[0] != 0 || selected.NativeMailId == 0x454);
            return mail;
        }

        internal void AdvancePendingBeforeSend(DateTime now, bool holiday, bool calendarBusy)
        {
            if (!IsAvailable) throw new InvalidOperationException("Original mail delivery clock is unavailable.");
            var previous = ReadTime(state, ClockKey + 1);
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            if (previous.Date != now.Date || LovePlusLoverTelephoneRules.TimeBandForHour(previous.Hour) != band)
                ResetRealtimeReceiptWindow();
            if (previous.Date != now.Date)
                ResetRealtimeRequestDay(LovePlusLoverDateMailRequests.FromGameState(state).CaptureSnapshot(), previous, now);
            AdvanceRealtimeTravelCounter(now, previous);
            if (HasActiveTravelOn(now) || IsRealtimeMailSuspended(band))
                progression.FriendMode.Communications.PendingMail.AccumulateRealTime(now - previous);
            else AdvancePending(now, previous, holiday, calendarBusy);
            WriteTime(state, ClockKey + 1, now);
        }
        private IReadOnlyList<LovePlusFriendMail> AdvancePending(DateTime now, DateTime previous,
            bool holiday, bool calendarBusy)
        {
            var result = progression.FriendMode.Communications.PendingMail.AdvanceRealTime(now - previous,
                now.Date != previous.Date || LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour) !=
                LovePlusLoverTelephoneRules.TimeBandForHour(previous.Hour), entry =>
                {
                    // 283f98 passes zero to 280190. The send already qualified
                    // this response; the receive-time calendar check still runs.
                    if (calendarBusy && (entry.native_mail_id < 0x59a || entry.native_mail_id >= 0x5d1)) return null;
                    return StoreRealtimeReceipt(catalog.Condition(entry.native_mail_id), entry.girl_selector, now, holiday,
                        entry.parent_sequence, requireKnownName: false);
                }, out var consumed);
            //Countdown/observed-clock advancement is saved by normal Home saves.
            //Only consumed requests force an immediate disk save, not every second.
            LastPollChangedDelivery |= consumed;
            return result;
        }

        private static bool IsSupportedRequest(byte kind) => kind >= 5 && kind <= 16 || kind == 18;

        private bool Eligible(LovePlusFriendMailConditionRecord row, DateTime now, bool holiday, bool checkDedupe = true,
            bool checkDateSeeded = true, bool useNativeHistory = false, int? recipient = null)
        {
            var lover = progression.LoverMode;
            var girl = recipient ?? lover.GirlId;
            var (character, feeling) = RealtimeMailRelationship(girl);
            var stage = LovePlusLoverTelephoneRules.FeelingCategory(character, feeling);
            var band = skipOwner != null ? skipOwner.Plan.CurrentSlot < 4 ? skipOwner.Plan.CurrentSlot + 2 : 6 : LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            if (skipOwner != null) holiday = skipOwner.Plan.Weekday == 0;
            if (skipOwner == null && row.RejectsBeforeSeven && now.Hour < 7) return false;
            if (checkDedupe && row.Dedupe)
            {
                if (useNativeHistory)
                {
                    if (!IsKnownUnreceived(row.NativeMailId, girl)) return false;
                }
                else if (new LovePlusLoverMailNotificationState(state).TryReadReceived(row.NativeMailId, girl, out var seen))
                {
                    if (seen) return false;
                }
                else if (progression.FriendMode.Communications.Mail.Any(m =>
                    m.NativeMailId == row.NativeMailId && m.GirlSelector == girl)) return false;
            }
            if (skipOwner == null && checkDateSeeded && row.UsesDateSeededProbability)
            {
                if (stage < 2) return false;
                var chance = stage * 5 + Math.Max(0, (feeling - 127) / 16) * 3;
                var seed = (uint)(now.Year + now.Month + now.Day + (int)now.DayOfWeek + band);
                if (ScenarioGameState.NativeDateSeededRandom(seed, 100) >= chance) return false;
            }
            //280750 draws BEFORE masks, including for candidates whose Feeling
            //stage does not match. The second receive check draws again.
            if (row.UsesClockProbability && state.NextRandom(100) >= ClockThreshold(now, holiday,
                    stage, lover.Friendship.Value, skipOwner?.Plan.Weekday)) return false;
            var mask = row.EligibilityMask;
            if ((mask & (1u << stage)) == 0) return false;
            var characterClass = LovePlusFriendMailNativeCatalog.CharacterTypeClass(girl, character);
            if ((mask & (1u << (5 + characterClass))) == 0) return false;
            if ((mask & (1u << (9 + (band == 0 ? 6 : band) - 1))) == 0) return false;
            if ((mask & (1u << (holiday ? 16 : 15))) == 0) return false;
            var season = now.Month >= 3 && now.Month <= 5 ? 0 : now.Month >= 6 && now.Month <= 8 ? 1 : now.Month >= 9 && now.Month <= 11 ? 2 : 3;
            return (mask & (1u << (17 + season))) != 0 && (mask & (1u << (skipOwner == null ? 22 : 23))) != 0;
        }

        private (int character, int feeling) RealtimeMailRelationship(int girl)
        {
            var lover = progression.LoverMode;
            if (girl == lover.GirlId) return (lover.CharacterType.Value, lover.Feeling.Value);
            var relationship = progression.Relationship((uint)girl);
            return (relationship.CharacterType, relationship.Feeling);
        }

        internal int RealtimeMailFeelingStage(int girl)
        {
            var (character, feeling) = RealtimeMailRelationship(girl);
            return LovePlusLoverTelephoneRules.FeelingCategory(character, feeling);
        }

        public static int ClockThreshold(DateTime now, bool holiday, int stage, int friendship, byte? weekday = null)
        {
            if (stage < 0 || stage > 4) throw new ArgumentOutOfRangeException(nameof(stage));
            var hour = now.Hour + (now.Minute >= 30 ? 1 : 0);
            var chance = ClockChance[hour * 2 < 48 ? hour * 2 : 0];
            if (holiday && hour >= 8 && hour <= 17) chance = 50;
            else if (!holiday && (weekday ?? (byte)now.DayOfWeek) == 6 && hour == 13) chance = 70;
            else if (!holiday && (weekday ?? (byte)now.DayOfWeek) == 6 && hour >= 14 && hour <= 16) chance = 40;
            return chance + StageChance[stage] + Math.Min(50, LovePlusFriendModeNativeRules.RelationshipRank(friendship) * 5);
        }

        private void StoreBank(LovePlusLoverDateMailRequests.Snapshot bank) =>
            new LovePlusLoverDateMailRequests(bank).StoreInGameState(state);
        internal static void WriteTime(ScenarioGameState target, uint key, DateTime value)
        {
            var ticks = (ulong)value.Ticks;
            target.WriteNativeValue(key, (uint)ticks);
            target.WriteNativeValue(key + 1, (uint)(ticks >> 32));
        }
        internal static DateTime ReadTime(ScenarioGameState target, uint key)
        {
            if (!target.TryReadNativeValue(key, out var low) || !target.TryReadNativeValue(key + 1, out var high))
                throw new NotSupportedException("Original mail delivery timestamp is incomplete.");
            return new DateTime((long)(low | (ulong)high << 32));
        }
    }
}
