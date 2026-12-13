using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Isolated 288770 ->281fa4 ->288e24 meeting-mail reply.
    /// An existing RTM invitation can be answered in Skip; its independent
    /// draft does not create the RTM CallingDate event or confirmation queue.
    /// Publishing and saving belong to the owning Home event boundary.</summary>
    public sealed class LovePlusLoverMeetingMailReplyTransaction
    {
        public ScenarioGameState State { get; }
        public LovePlusProgressionState Progression { get; }
        public bool IsCompleted { get; private set; }
        public LovePlusFriendMail Outgoing { get; private set; }
        public int ConfirmationId { get; private set; }
        public LovePlusLoverAppointmentState SkipAppointments { get; private set; }
        private readonly LovePlusFriendMailNativeCatalog catalog;
        private readonly LovePlusSkipSession skip;

        public LovePlusLoverMeetingMailReplyTransaction(LovePlusSaveDocument baseline,
            LovePlusFriendMailNativeCatalog catalog = null, LovePlusSkipSession skip = null)
        {
            if (baseline == null) throw new ArgumentNullException(nameof(baseline));
            var restored = LovePlusSaveCodec.Restore(baseline);
            State = restored.ScenarioState;
            Progression = restored.Progression;
            this.skip = skip;
            if ((State.ReadNativeValue(0x534b4950) != 0) != (skip != null))
                throw new InvalidOperationException("Skip meeting replies require their actual Home appointment owner.");
            if (skip != null)
            {
                if (!skip.IsAtHomeBoundary || skip.Appointments == null)
                    throw new InvalidOperationException("The Skip meeting reply is no longer at its Home boundary.");
                SkipAppointments = LovePlusLoverAppointmentState.Restore(skip.Appointments.CaptureSnapshot(), usesSkipDraft: true);
            }
            this.catalog = catalog ?? LovePlusFriendMailNativeCatalog.LoadFromResources();
        }

        public void Send(string incomingId, int replyId, DateTime now, bool holiday, bool calendarBusy, int emoji = -1)
        {
            if (IsCompleted) throw new InvalidOperationException("This meeting reply already completed.");
            var lover = Progression.LoverMode;
            var box = Progression.FriendMode.Communications;
            var mail = box.Mail.SingleOrDefault(value => value.Id == incomingId);
            var effects = new LovePlusLoverMailDateEffects(State);
            if (lover?.IsActive != true || !lover.CharacterType.HasValue || !lover.Feeling.HasValue ||
                mail == null || mail.Direction != LovePlusFriendMailDirection.Incoming ||
                mail.GirlSelector != lover.GirlId || mail.NativeMailId < 545 || mail.NativeMailId > 566 ||
                mail.IsReplied || !effects.TryReadDateReplyEnabled(mail, out var enabled) || !enabled ||
                (replyId != 189 && replyId != 190) || !catalog.Condition(mail.NativeMailId).ReplyOptionIds.Contains((ushort)replyId))
                throw new InvalidOperationException("This meeting invitation can no longer be answered.");
            if (skip != null && (!skip.IsAtHomeBoundary || skip.Plan.CurrentSlot > 4 ||
                skip.Plan.Weekday > 6 || skip.Progression.LoverMode.GirlId != lover.GirlId))
                throw new InvalidOperationException("The Skip meeting reply owner is no longer available.");
            if (!box.CanStore(LovePlusFriendMailDirection.Outgoing))
                throw new InvalidOperationException("The outgoing mailbox has no unprotected space.");
            var send = catalog.SendInfoAt(replyId);
            var cost = send.First + (emoji >= 0 && emoji < LovePlusFriendMailCallbackState.EmojiCount
                ? LovePlusFriendModeNativeContract.MailEmoji[emoji, 0] : 0);
            var active = Progression.PlayerActive;
            if (skip == null && (active == null || active.Effective < cost))
                throw new InvalidOperationException("行动点数不足。");
            //Settle elapsed old requests BEFORE allocating the new countdown.
            if (skip == null)
            {
                new LovePlusLoverResultMailDelivery(State, Progression, catalog).AdvancePendingBeforeSend(now, holiday, calendarBusy);
                var changed = active.Copy();
                changed.Add(-cost);
                Progression.CommitPlayerActive(changed);
            }
            Outgoing = box.SendNative(lover.GirlId, replyId, Progression.Calendar.Day,
                Progression.Calendar.DayPart, mail.NativeSequence);
            Outgoing.ObserveNativeTimestamp(now);
            Outgoing.ObserveLoverAtReceipt(true);
            Outgoing.ObserveNativeEmoji(emoji);
            new LovePlusLoverMailFeelingClock(State).RecordSuccessfulSend(now);
            if (skip != null) new LovePlusLoverMailNotificationState(State).ObservePrivateFlag(15, true);
            ConfirmationId = ApplyReplyCore(State, Progression, mail.NativeMailId, replyId,
                Outgoing.NativeSequence, now, SkipAppointments, skip != null, out var appointments);
            if (skip != null) SkipAppointments = appointments;
            var callbacks = Progression.FriendMode.MailCallbacks;
            callbacks.Add10(2);
            callbacks.Add1C(send.SignedThird);
            callbacks.Add10(send.SignedSecond);
            //288d74 clears the answered incoming record after the send; 6d5980
            //then applies the selected emoji to its cached recipient owner.
            box.MarkReplied(incomingId);
            effects.ObserveDateReplyEnabled(mail, false);
            LovePlusLoverMailReplyTransaction.ApplyEmoji(Progression, lover.GirlId, emoji, skip != null);
            IsCompleted = true;
        }

        //Complete original281fa4 slice, compared against all1320 ARM combinations.
        public static int ApplyReply(ScenarioGameState state, LovePlusProgressionState progression,
            int parentId, int replyId, uint parentSequence, DateTime now)
            => ApplyReplyCore(state, progression, parentId, replyId, parentSequence, now, null, false, out _);

        private static int ApplyReplyCore(ScenarioGameState state, LovePlusProgressionState progression,
            int parentId, int replyId, uint parentSequence, DateTime now,
            LovePlusLoverAppointmentState skipAppointments, bool isSkip,
            out LovePlusLoverAppointmentState appointments)
        {
            if (parentId < 545 || parentId > 566 || replyId != 189 && replyId != 190)
                throw new ArgumentOutOfRangeException(nameof(parentId));
            var lover = progression.LoverMode;
            appointments = isSkip ? skipAppointments ?? throw new ArgumentNullException(nameof(skipAppointments)) : lover.Appointments;
            var girl = lover.GirlId;
            state.NextRandom(100); //281fa4 always draws before its outgoing-ID switch.
            var confirmation = 570;
            if (replyId == 189)
            {
                var offset = parentId - 545;
                var hour = offset % 11 + 9;
                var spot = 11;
                if (offset < 11 && hour < 17)
                {
                    spot = 501;
                    if (hour == 12 || hour == 16 && girl == 1) spot = 505;
                    else if (hour == 16 && girl == 2) spot = 12;
                }
                var category = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value);
                if (isSkip)
                {
                    //5d4c98(2,1) retains the existing draft and all flags. In
                    //particular old bit0 can reserve a weekday DatePlay slot.
                    var snapshot = appointments.CaptureSnapshot();
                    snapshot.draft_kind = 2;
                    snapshot.draft.flags |= 2;
                    appointments = LovePlusLoverAppointmentState.Restore(snapshot, usesSkipDraft: true);
                }
                else appointments.BeginDraft(2, true);
                //288e24 retains the predicate draw but commits regardless of its result.
                LovePlusLoverAppointmentRules.CheckMeeting(2, false, category, bound => (int)state.NextRandom((uint)bound));
                appointments.SelectSpot(spot);
                appointments.SelectDate(now.Date.AddHours(hour));
                if (category == 2 || category == 3) lover.ApplyDateFeelingDelta(16);
                else if (category == 4) lover.ApplyDateFeelingDelta(32);
                appointments.CommitDraft(false);
                //288e24's RTM RTTI branch alone writes aggregate Date+b8.
                if (!isSkip) new LovePlusLoverStatisticsState(state).RecordMeetingMailAccepted();
                confirmation = spot == 11 ? 569 : hour == 16 && girl != 0 ? 567 : 568;
            }
            new LovePlusLoverMailNotificationState(state).ObservePrivateFlag(10, false);
            //Every 567..570 candidate lacks condition bit23. The original
            //Skip flags5 filter therefore stops before candidate/delay RNG.
            if (isSkip) return 0;
            state.NextRandom(1); //The fixed response remains a real candidate selection.
            var after = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value);
            progression.FriendMode.Communications.PendingMail.EnqueueRealTime(confirmation, girl, after, state, parentSequence);
            return confirmation;
        }
    }
}
