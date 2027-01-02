using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverResultMailDelivery
    {
        private static readonly int[] RealtimeFixedNoticeIds = { 0x532, 0x545, 0x563 };
        private static readonly int[] RealtimeQuestNoticeIds = { 1, 2, 3, 4, 5, 13, 14, 15, 17 };
        private static readonly uint[] ContactNoticeFlags = { 0x94003179, 0x8b0031c3, 0x8100313f };
        // code.bin 0x0070d3f0 / DAT_007e391a: representative start hour for each RTM band 0..6.
        private static readonly int[] RealtimeBandStartHours = { 0, 5, 8, 12, 15, 18, 21 };

        private bool IsKnownUnreceived(int id, int girl) =>
            new LovePlusLoverMailNotificationState(state).TryReadReceived(id, girl, out var received) && !received;

        // code.bin 0x0027e04c (called from 0x0027e470 before current-clock 0x00285b08/0x0027e744):
        // when RTM resumes after skipping >1 time band or >=12 hours, replay missed bands
        // (capped at yesterday..today, skipping band 1 / 05:00) at each band's representative
        // start hour so midnight holiday/birthday notices (0x5b8 Christmas 0:00, 0x59c Birthday 0:00)
        // and other band-specific notices arrive with their original timestamps.
        private DateTime ReplayMissedRealtimeBands(
            LovePlusLoverDateMailRequests.Snapshot bank,
            DateTime previous,
            DateTime now,
            bool currentHoliday,
            bool currentCalendarBusy,
            List<LovePlusFriendMail> delivered,
            LovePlusLoverCalendar calendar,
            LovePlusLoverSchedulePlanState schedule,
            out int catchupDeliveredCount)
        {
            catchupDeliveredCount = 0;
            if (previous.Year <= 2000 || now <= previous) return previous;
            var totalDays = (now.Date - previous.Date).Days;
            if (totalDays < 0) return previous;

            var nowBand = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            var prevBand = LovePlusLoverTelephoneRules.TimeBandForHour(previous.Hour);
            var bandDelta = nowBand - prevBand;
            if (bandDelta < 0) bandDelta += 7;
            if (bandDelta <= 1 && (now - previous).Ticks < 12L * TimeSpan.TicksPerHour) return previous;

            var startDaysBack = totalDays;
            var firstDayBandAnchor = prevBand;
            if (totalDays >= 2)
            {
                startDaysBack = 1;
                firstDayBandAnchor = nowBand;
            }

            var hasRelationshipDays = new LovePlusLoverStatisticsState(state).TryReadClockTotal(0x10, out var currentRelationshipDays);
            var schoolTrip = state.ReadBitFlag(0x01000012u) != 0 ||
                state.ReadBitFlag(0x02000012u) != 0 || state.ReadBitFlag(0x03000012u) != 0;
            var stepPrev = previous;
            var countBefore = delivered.Count;

            for (var daysBack = startDaysBack; daysBack >= 0; daysBack--)
            {
                var endBand = daysBack == 0 ? nowBand - 1 : 6;
                if (endBand < 0) break;
                var startBand = daysBack == startDaysBack ? firstDayBandAnchor + 1 : 0;
                if (startBand >= 7) continue;

                var replayDate = now.Date.AddDays(-daysBack);
                uint? replayRelationshipDays = hasRelationshipDays
                    ? (daysBack <= currentRelationshipDays ? currentRelationshipDays - (uint)daysBack : currentRelationshipDays)
                    : (uint?)null;

                for (var replayBand = startBand; replayBand <= endBand; replayBand++)
                {
                    if (replayBand == 1) continue; // 0027e04c skips band 1 (05:00).
                    var replayNow = new DateTime(replayDate.Year, replayDate.Month, replayDate.Day,
                        RealtimeBandStartHours[replayBand], 0, 0);
                    ResetRealtimeReceiptWindow();
                    if (replayNow.Date != stepPrev.Date)
                        ResetRealtimeRequestDay(bank, stepPrev, replayNow);
                    stepPrev = replayNow;
                    if (HasActiveTravelOn(replayNow)) continue;

                    var replayHoliday = ResolveReplayHoliday(replayNow, now, currentHoliday, calendar);
                    var replayBusy = ResolveReplayCalendarBusy(replayNow, replayBand, currentCalendarBusy, calendar, schoolTrip);
                    DeliverRealtimeEventNotices(replayNow, replayHoliday, replayBusy, changedBand: true,
                        delivered, calendar, replayNow.Date == now.Date ? schedule : null, replayRelationshipDays);
                }
            }

            catchupDeliveredCount = delivered.Count - countBefore;
            return stepPrev;
        }

        private static bool ResolveReplayHoliday(DateTime replayNow, DateTime currentNow, bool currentHoliday,
            LovePlusLoverCalendar calendar)
        {
            if (calendar != null)
                return replayNow.DayOfWeek == DayOfWeek.Sunday || calendar.IsSchoolHoliday(replayNow);
            return replayNow.Date == currentNow.Date ? currentHoliday : replayNow.DayOfWeek == DayOfWeek.Sunday;
        }

        private static bool ResolveReplayCalendarBusy(DateTime replayNow, int replayBand, bool currentCalendarBusy,
            LovePlusLoverCalendar calendar, bool schoolTrip)
        {
            if (calendar == null) return currentCalendarBusy;
            return LovePlusLoverTelephoneRules.IsCalendarBusy(
                replayBand,
                query => calendar.TryIsDay(replayNow, query, out var match) && match,
                true,
                schoolTrip);
        }

        private void DeliverRealtimeEventNotices(DateTime now, bool holiday, bool calendarBusy, bool changedBand,
            List<LovePlusFriendMail> delivered, LovePlusLoverCalendar calendar, LovePlusLoverSchedulePlanState schedule,
            uint? relationshipDaysOverride = null)
        {
            var lover = progression.LoverMode;
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue || !lover.Friendship.HasValue) return;
            var girl = lover.GirlId;
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            bool Deliver(int id, bool once, bool qualify = true)
            {
                return TryDeliverRealtimeNotice(id, girl, now, holiday, calendarBusy, delivered, once, qualify);
            }

            var sources = new LovePlusSkipMailEventSources(state, progression, now, calendar, schedule,
                (id, recipient, qualify) => ReceiveRealtimeNotice(id, recipient, now, holiday, calendarBusy, delivered, false, qualify),
                (recipient, kind) => ReceiveRealtimeEventRequest(kind, recipient, now, holiday, calendarBusy, delivered),
                (kind, recipient) =>
                {
                    if (kind == 15)
                        new LovePlusLoverMailDateEffects(state).ClearDateReplyState(progression.FriendMode.Communications.Mail);
                    var requests = LovePlusLoverDateMailRequests.FromGameState(state);
                    requests.SubmitHostRequest((byte)kind, (byte)recipient);
                    requests.StoreInGameState(state);
                    LastPollChangedDelivery = true;
                }, () => LastPollChangedDelivery = true, relationshipDaysOverride);
            sources.ProduceRealtimePersonalityNotice();
            // 27e810 runs the active ToDo notices before the fixed notices.
            DeliverRealtimeQuestNotices(now.Date, changedBand, girl, id => Deliver(id, true));

            // 27e744 calls 287cac at 27e824, 27ea44, 27ea58 and 27ea6c.
            // 0x531 uses selector zero and does not admit the RTM mode bit.
            foreach (var id in RealtimeFixedNoticeIds) Deliver(id, true);
            DeliverStagedRealtimePhotoMail(girl, now, holiday, calendarBusy, delivered, calendar, relationshipDaysOverride);
            sources.ProduceRealtimeCalendarNotices();
            sources.ProduceRealtimeFlagNotices();
            if (changedBand)
            {
                if (band == 5)
                    for (var contact = 0; contact < ContactNoticeFlags.Length; contact++)
                        if (state.ReadBitFlag(ContactNoticeFlags[contact]) != 0)
                            TryDeliverRealtimeNotice(0x707, contact, now, holiday, calendarBusy, delivered, once: true);
                sources.ProduceRealtimeBandNotices();
                DeliverRealtimeWeekdayNotices(now, band, (id, once) => Deliver(id, once));
                DeliverRealtimeContactMail(now, holiday, calendarBusy, delivered);
                sources.ProduceRealtimeRelationshipFollowups();
            }
        }

        private void DeliverRealtimeNoticesAndOrdinaryMail(DateTime now, bool holiday, bool calendarBusy, bool changedBand,
            List<LovePlusFriendMail> delivered, LovePlusLoverCalendar calendar, LovePlusLoverSchedulePlanState schedule,
            int catchupDeliveredCount = 0)
        {
            var lover = progression.LoverMode;
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue || !lover.Friendship.HasValue) return;
            var girl = lover.GirlId;
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            bool Deliver(int id, bool once, bool qualify = true)
            {
                return TryDeliverRealtimeNotice(id, girl, now, holiday, calendarBusy, delivered, once, qualify);
            }

            DeliverRealtimeEventNotices(now, holiday, calendarBusy, changedBand, delivered, calendar, schedule);
            DeliverRealtimeTravelMail(now, Deliver);

            // 288518 and 2885cc. Earlier deliveries (including 27e04c catch-up +0xf4
            // and fixed notices) claim the window before the ordinary category is selected.
            var flags = new LovePlusLoverMailNotificationState(state);
            if (catchupDeliveredCount > 0 || !flags.TryReadPrivateFlag(14, out var receivedThisWindow) || receivedThisWindow || now.Hour < 7) return;
            state.NextRandom(3); // 2885f0 draws before replacing the result with the active Lover.
            if (band == 2 && girl == 1 && LovePlusFriendQuestState.IsActive(state, 0x91)) return;
            var stage = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value);
            var kind = stage == 3 && state.NextRandom(100) < 5 || stage == 4 && state.NextRandom(100) < 10 ? 4 : 3;
            var choice = SelectRealtimeMail(kind, girl, now, holiday);
            if (choice == null && kind == 4) choice = SelectRealtimeMail(3, girl, now, holiday);
            if (choice == null || calendarBusy || !Eligible(choice, now, holiday, useNativeHistory: true)) return;
            var receipt = StoreRealtimeReceipt(choice, girl, now, holiday);
            if (receipt != null) delivered.Add(receipt);
        }

        private void DeliverRealtimeQuestNotices(DateTime today, bool changedBand, int girl, Action<int> deliver)
        {
            // 284998–285580 enumerates active records in ID order. Only the
            // IDs represented in the RTM jump table can produce band notices.
            const int maximumDaysUntilDeadline = 30 - 7; // 284a04–284a14
            if (changedBand)
            {
                foreach (var quest in RealtimeQuestNoticeIds)
                {
                    if (!LovePlusFriendQuestState.IsActive(state, quest) ||
                        !LovePlusFriendQuestState.TryGetDeadlineDate(state, quest, out var deadline) ||
                        (deadline - today).Days > maximumDaysUntilDeadline) continue;

                    var mailId = quest switch
                    {
                        1 => ResolveRealtimeQuestOneNotice(),
                        13 => 0x448,
                        14 => 0x449,
                        15 => 0x441,
                        17 => 0x442,
                        _ => 0x430 + quest // 2 through 5
                    };
                    deliver(mailId);
                }
            }

            // 2854fc–285574 checks active quest 18 even without a band change.
            // A cleared story bit re-arms its history without removing the mail.
            const int quest18MailId = 0x443;
            if (!LovePlusFriendQuestState.IsActive(state, 18)) return;
            if (state.ReadBitFlag(0x90000368) != 0)
            {
                deliver(quest18MailId);
                return;
            }
            var history = new LovePlusLoverMailNotificationState(state);
            if (history.TryReadReceived(quest18MailId, girl, out var received) && !received) return;
            history.ObserveReceived(quest18MailId, girl, false);
            LastPollChangedDelivery = true;
        }

        private int ResolveRealtimeQuestOneNotice()
        {
            // 3c2f0c returns the record's finished bit in query result +20.
            var variant = state.ReadU8Flag(0x0400021d);
            return variant != 0 && LovePlusFriendQuestState.IsFinished(state, 1)
                ? 0x42c + (byte)(variant - 1)
                : 0x42c;
        }

        private void DeliverStagedRealtimePhotoMail(int girl, DateTime now, bool holiday, bool calendarBusy,
            List<LovePlusFriendMail> delivered, LovePlusLoverCalendar calendar, uint? relationshipDaysOverride)
        {
            // 0x0027e744 (0x27ea74..0x27eafc): right after fixed notices 0x532/0x545/0x563,
            // deliver the staged Photo Mail (mailbox + 0x426e) when FUN_00284228(..., param_5: 1)
            // and FUN_00280190 both pass.
            if (skipOwner != null || !LovePlusPhotoMailRules.TryReadStaged(state, out var stagedMailId, out var extraByte))
                return;
            if (!LovePlusPhotoMailRules.CanDeliverStaged(state, progression, stagedMailId, now, holiday, calendar, relationshipDaysOverride))
                return;
            var mail = ReceiveRealtimeNotice(stagedMailId, girl, now, holiday, calendarBusy, delivered, once: false, qualify: true);
            if (mail == null) return;
            mail.StageNativeAttachmentCapture();
            if (stagedMailId is 0x590 or 0x597)
                mail.ObserveNativeDownloadedGroup(extraByte);
            LovePlusPhotoMailRules.ConsumeStaged(state);
            if (state.TryReadNativeValue(0x4c4d0f04u, out var stagedSlot) && stagedSlot != 0xffu)
                state.WriteNativeValue(0x4c4d0f04u, 0xffu);
            LastPollChangedDelivery = true;
        }

        private bool TryDeliverRealtimeNotice(int id, int girl, DateTime now, bool holiday, bool calendarBusy,
            List<LovePlusFriendMail> delivered, bool once, bool qualify = true)
            => ReceiveRealtimeNotice(id, girl, now, holiday, calendarBusy, delivered, once, qualify) != null;

        private LovePlusFriendMail ReceiveRealtimeNotice(int id, int girl, DateTime now, bool holiday, bool calendarBusy,
            List<LovePlusFriendMail> delivered, bool once, bool qualify)
        {
            // 280190 exempts the calendar-event rows from the usual calendar conflict.
            if (id < 1 || id > catalog.Conditions.Count ||
                calendarBusy && (id < 0x59a || id >= 0x5d1) || once && !IsKnownUnreceived(id, girl)) return null;
            var row = catalog.Condition(id);
            if (qualify && !Eligible(row, now, holiday, useNativeHistory: true, recipient: girl)) return null;
            var mail = StoreRealtimeReceipt(row, girl, now, holiday);
            if (mail != null) delivered.Add(mail);
            return mail;
        }

        private int ReceiveRealtimeEventRequest(int kind, int girl, DateTime now, bool holiday, bool calendarBusy,
            List<LovePlusFriendMail> delivered)
        {
            var choice = SelectRealtimeMail(kind, girl, now, holiday);
            if (choice == null) return 0;
            TryDeliverRealtimeNotice(choice.NativeMailId, girl, now, holiday, calendarBusy, delivered, once: false);
            return choice.NativeMailId;
        }

        private void DeliverRealtimeContactMail(DateTime now, bool holiday, bool calendarBusy, List<LovePlusFriendMail> delivered)
        {
            var weekKey = LovePlusLoverMailNotificationState.ContactWeekKey;
            if (!state.TryReadNativeValue(weekKey, out var weeks)) return;
            var lover = progression.LoverMode.GirlId;
            for (var girl = 0; girl < 3; girl++)
            {
                var bit = 1u << girl;
                if (girl == lover || (weeks & (bit | bit << 3)) != 0 ||
                    !state.TryReadNativeValue(LovePlusLoverMailNotificationState.ContactWeekdayKey + (uint)girl, out var weekday) ||
                    weekday != (uint)now.DayOfWeek) continue;
                var choice = SelectRealtimeMail(102, girl, now, holiday);
                if (choice == null) continue;
                // 2863f8/286418 records a selection even if 280190 declines storage.
                weeks |= bit;
                state.WriteNativeValue(weekKey, weeks);
                LastPollChangedDelivery = true;
                TryDeliverRealtimeNotice(choice.NativeMailId, girl, now, holiday, calendarBusy, delivered, once: false);
            }
        }

        private void DeliverRealtimeWeekdayNotices(DateTime now, int band, Func<int, bool, bool> deliver)
        {
            // 2861c4 first examines the active Lover's weekday pools. A pool
            // stops on successful storage, including when an earlier ID fails.
            bool First(int first, int last)
            {
                for (var id = first; id <= last; id++) if (deliver(id, true)) return true;
                return false;
            }

            switch (now.DayOfWeek)
            {
                case DayOfWeek.Tuesday:
                case DayOfWeek.Thursday:
                    if (band == 5) First(0x4dc, 0x4e5);
                    break;
                case DayOfWeek.Wednesday:
                    if (band == 3) First(0x4e6, 0x4ef);
                    break;
                case DayOfWeek.Sunday:
                    if (band == 3)
                    {
                        First(0x533, 0x53c);
                        First(0x546, 0x54d);
                    }
                    if (band == 6)
                    {
                        var girl = progression.LoverMode.GirlId;
                        var flags = new LovePlusLoverMailNotificationState(state);
                        if (flags.TryReadReceived(0x51a, girl, out var seen))
                        {
                            if (!seen) deliver(0x51a, false);
                            else if (!First(0x4f0, 0x517)) deliver(0x51b, true);
                        }
                    }
                    break;
            }
        }

        private LovePlusFriendMailConditionRecord SelectRealtimeMail(int kind, int girl, DateTime now, bool holiday)
        {
            // 281cac tests the table in ID order and draws uniformly from the
            // eligible rows. Receipt runs its own qualification in 280190.
            var candidates = new List<LovePlusFriendMailConditionRecord>();
            foreach (var row in catalog.Conditions)
            {
                if (row.TriggerCategory != kind || row.ReplyToMailId != 0 || row.NativeMailId == 1823) continue;
                if (Eligible(row, now, holiday, useNativeHistory: true, recipient: girl)) candidates.Add(row);
            }
            if (candidates.Count > 0) return candidates[(int)state.NextRandom((uint)candidates.Count)];
            if (kind == 4)
            {
                var flags = new LovePlusLoverMailNotificationState(state);
                for (var id = 424; id <= 443; id++) flags.ObserveReceived(id, girl, false);
                for (var id = 703; id <= 722; id++) flags.ObserveReceived(id, girl, false);
            }
            return null;
        }
    }
}
