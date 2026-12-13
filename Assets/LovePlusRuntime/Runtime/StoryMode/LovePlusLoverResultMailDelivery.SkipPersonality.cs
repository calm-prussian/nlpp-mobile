using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverResultMailDelivery
    {
        /// <summary>288058 through the real Skip MailHost+50/+54 owners.
        /// This deliberately accepts only the four original personality rows.</summary>
        public Attempt DeliverSkipPersonalityChange(int oldType, int newType, DateTime clock, byte slot, byte weekday)
        {
            var lover = progression.LoverMode;
            if (!IsAvailable || lover?.IsActive != true || !lover.Feeling.HasValue ||
                !lover.CharacterType.HasValue || slot > 4 || weekday > 6)
                throw new InvalidOperationException("Original Skip personality mail owners are unavailable.");
            var across = oldType >= 0 && oldType < 2 && (newType == 2 || newType == 3) ||
                (oldType == 2 || oldType == 3) && newType >= 0 && newType < 2;
            var alternate = state.NextRandom(2) != 0;
            var id = across ? alternate ? 477 : 488 : alternate ? 478 : 489;
            var row = catalog.Condition(id);
            var result = new Attempt { SelectedId = id };
            if (row.Raw[15] != 1 || row.UsesClockProbability || row.UsesDateSeededProbability || row.SetsNativeMailState2A)
                throw new NotSupportedException("Skip personality condition no longer matches its original four-row contract.");
            var notifications = new LovePlusLoverMailNotificationState(state);
            if (row.Dedupe)
            {
                if (notifications.TryReadReceived(id, lover.GirlId, out var alreadyReceived))
                {
                    if (alreadyReceived) return result;
                }
                else if (progression.FriendMode.Communications.Mail.Any(existing =>
                    existing.NativeMailId == id && existing.GirlSelector == lover.GirlId)) return result;
            }
            var stage = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value);
            var characterClass = LovePlusFriendMailNativeCatalog.CharacterTypeClass(lover.GirlId, lover.CharacterType.Value);
            var band = slot < 4 ? slot + 2 : 6; //54b81c; completed day maps to6.
            var season = clock.Month >= 3 && clock.Month <= 5 ? 0 : clock.Month >= 6 && clock.Month <= 8 ? 1 : clock.Month >= 9 && clock.Month <= 11 ? 2 : 3;
            var mask = row.EligibilityMask;
            //27dfb0 uses the independent weekday, and280750 treats only Sunday
            //as holiday in Skip. Host+50 bypasses RTM's before07/calendar gates.
            if ((mask & (1u << stage)) == 0 || (mask & (1u << (5 + characterClass))) == 0 ||
                (mask & (1u << (9 + band - 1))) == 0 || (mask & (1u << (weekday == 0 ? 16 : 15))) == 0 ||
                (mask & (1u << (17 + season))) == 0 || (mask & (1u << 23)) == 0) return result;
            var mail = progression.FriendMode.Communications.TryReceiveNative(lover.GirlId, id,
                progression.Calendar.Day, progression.Calendar.DayPart);
            if (mail == null) return result;
            if (row.SenderSelector(lover.GirlId) == lover.GirlId &&
                LovePlusLoverPlayerNameSession.TryReadCurrent(state, out var nameKind, out var nameCode))
                mail.ObserveNativePlayerName(nameKind, nameCode);
            mail.ObserveNativeTimestamp(clock);
            mail.ObserveLoverAtReceipt(true);
            mail.NativeBodyStyle = 1;
            mail.NativeRealtimeReceipt = false; //280190 clears incoming+2d bit7.
            var delta = row.RelationshipDelta / 4; //Signed truncation towards zero.
            lover.ApplyDateFeelingDelta(delta == 0 ? 1 : delta);
            progression.FriendMode.MailCallbacks.Add10(-1);
            notifications.ObserveComposeReceived(id, lover.GirlId);
            notifications.ObservePrivateFlag(14, true);
            notifications.ObservePrivateFlag(8, true);
            notifications.ObservePrivateFlag(9, false);
            new LovePlusLoverMailDateEffects(state).ObserveDateReplyEnabled(mail, row.ReplyOptionIds[0] != 0);
            result.Received = mail;
            return result;
        }
    }
}
