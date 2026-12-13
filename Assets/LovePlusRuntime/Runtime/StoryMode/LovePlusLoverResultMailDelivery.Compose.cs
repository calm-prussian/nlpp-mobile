using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverResultMailDelivery
    {
        public System.Collections.Generic.IReadOnlyList<LovePlusFriendMail> PollSkipPending(DateTime now, bool slotChanged)
        {
            if (skipOwner == null) throw new InvalidOperationException("Skip pending mail requires its actual Home owner.");
            var delivered = progression.FriendMode.Communications.PendingMail.AdvanceSkip(slotChanged, entry =>
            {
                //283e14 calls280190(request,0): eligibility was settled when
                //queued. A later Feeling/slot change must not discard the reply.
                return new LovePlusSkipMailDelivery(skipOwner,state,progression).Receive(entry.native_mail_id,
                    entry.girl_selector,now,false,entry.parent_sequence);
            }, out var consumed);
            if (slotChanged) new LovePlusLoverMailNotificationState(state).ObservePrivateFlag(14,false);
            LastPollChangedDelivery = consumed || slotChanged;
            return delivered;
        }

        internal bool EligibleForCompose(LovePlusFriendMailConditionRecord row,DateTime now,bool holiday,int? recipient = null)
            => row.NativeMailId != 1823 && (skipOwner != null
                ? new LovePlusSkipMailDelivery(skipOwner,state,progression).Eligible(row,progression.LoverMode.GirlId,now,5)
                : Eligible(row,now,holiday,false,checkDateSeeded:false,recipient:recipient));
        private LovePlusFriendMail StoreRealtimeReceipt(LovePlusFriendMailConditionRecord row, int girl, DateTime now,
            bool holiday, uint parent = 0, bool requireKnownName = true)
        {
            var lover = progression.LoverMode;
            var box = progression.FriendMode.Communications;
            var stage = RealtimeMailFeelingStage(girl);
            var freezePlayerName = row.SenderSelector(girl) == lover.GirlId &&
                box.CanStore(LovePlusFriendMailDirection.Incoming);
            var nameKind = 0;
            var nameCode = 0;
            if (freezePlayerName && !LovePlusLoverPlayerNameSession.TryReadCurrent(state, out nameKind, out nameCode))
            {
                if (requireKnownName) return null;
                freezePlayerName = false; // Keep a previously queued legacy reply receivable.
            }
            LovePlusGeneratedMail.Result generated=null;
            if(LovePlusGeneratedMailReceiver.IsGenerated(row.NativeMailId))
            {
                var id=row.NativeMailId;
                var bit=id>=1826?id-1814:id==1824?11:id>=1820&&id<=1822?id-1812:-1;
                var include=bit<0?0ul:128ul|(1ul<<bit);var exclude=bit<0?128ul:0ul;
                var season = LovePlusFriendMailNativeCatalog.Season(now.Month);
                var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
                if (band == 0) band = 6;
                var school=false;var after=false;
                if(band>=2&&band<=4)
                {if(holiday)after=true;else if(now.DayOfWeek == DayOfWeek.Saturday){school=band<4;after=band>2;}else{school=true;after=band==4;}}
                var context=new[]{stage,RealtimeMailRelationship(girl).character,season,band,1,1,holiday?1:0,school?1:0,after?1:0,0};
                generated=LovePlusGeneratedMail.LoadFromResources().Generate(girl,include,exclude,context,box.GeneratedMailHistory,state.NextRandom);
                if(string.IsNullOrEmpty(generated.Text))return null;
            }
            var mail=box.TryReceiveNative(girl,row.NativeMailId,progression.Calendar.Day,progression.Calendar.DayPart,parent);
            if(mail==null)return null;
            if (freezePlayerName) mail.ObserveNativePlayerName(nameKind, nameCode);
            mail.ObserveNativeTimestamp(now);
            mail.ObserveLoverAtReceipt(girl == lover.GirlId);
            if(generated!=null)mail.SetGeneratedSelections(generated.Selections);
            var style=(int)row.Raw[15];
            if(style==2)
            {if(stage==4){var draw=(int)state.NextRandom(4);style=draw==3?1:draw+14;}else style=stage==2||stage==3?(int)state.NextRandom(3)+17:0;}
            mail.NativeBodyStyle = style;
            mail.NativeRealtimeReceipt = true;
            if (girl == lover.GirlId) lover.ApplyDateFeelingDelta(row.RelationshipDelta);
            else progression.Relationship((uint)girl).AddFeeling(row.RelationshipDelta);
            progression.FriendMode.MailCallbacks.Add10(-1);
            var flags=new LovePlusLoverMailNotificationState(state);
            flags.ObserveComposeReceived(row.NativeMailId,girl);
            flags.ObservePrivateFlag(14,true);flags.ObservePrivateFlag(8,true);flags.ObservePrivateFlag(9,false);
            if(row.SetsNativeMailState2A)flags.ObservePrivateFlag(42,true);
            if (row.NativeMailId == 0x707)
                state.WriteNativeValue(LovePlusLoverMailNotificationState.ContactWeekdayKey + (uint)girl, (uint)now.DayOfWeek);
            new LovePlusLoverMailDateEffects(state).ObserveDateReplyEnabled(mail,row.ReplyOptionIds[0]!=0 || row.NativeMailId == 0x454);
            return mail;
        }
    }
}
