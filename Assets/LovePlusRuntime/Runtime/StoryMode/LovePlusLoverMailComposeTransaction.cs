using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    //6cc4d0 compose table ->6d571c AP/emoji ->288770 ->281fa4 ->27c11c.
    public sealed class LovePlusLoverMailComposeTransaction
    {
        public ScenarioGameState State { get; }
        public LovePlusProgressionState Progression { get; }
        public bool IsCompleted { get; private set; }
        public LovePlusFriendMail Outgoing { get; private set; }
        private readonly LovePlusFriendMailNativeCatalog catalog;
        private readonly LovePlusSkipSession skip;
        private readonly LovePlusLoverAppointmentState appointments;
        public LovePlusLoverMailComposeTransaction(LovePlusSaveDocument baseline, LovePlusSkipSession skip = null)
        {
            var copy = LovePlusSaveCodec.Restore(baseline ?? throw new ArgumentNullException(nameof(baseline)));
            State = copy.ScenarioState; Progression = copy.Progression;
            this.skip = skip;
            if ((State.ReadNativeValue(0x534b4950) != 0) != (skip != null))
                throw new InvalidOperationException("Skip compose requires its actual Home slot and appointment owners.");
            appointments = skip?.Appointments ?? Progression.LoverMode.Appointments;
            catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
        }
        public static IReadOnlyList<int> Options(int category, LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusLoverAppointmentState appointments = null)
        {
            if ((uint)category >= 4) throw new ArgumentOutOfRangeException(nameof(category));
            var result = new List<int>();
            for (var i=0;i<5;i++)
            {
                var id=LovePlusFriendModeNativeContract.ProactiveMailTemplates[category,i];
                if(id==0)continue;
                if(id==5)
                {
                    var flags=new LovePlusLoverMailNotificationState(state);
                    if(!flags.TryReadPrivateFlag(17,out var sent)||sent||(appointments ?? progression.LoverMode.Appointments)?.Record(0)?.Status!=6)continue;
                }
                result.Add(id);
            }
            return result;
        }
        // 6d1414 enumerates only categories whose first 6cc4d0 option exists.
        public static IReadOnlyList<int> AvailableCategories(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusLoverAppointmentState appointments = null)
        {
            return Enumerable.Range(0, 4).Where(category => Options(category, progression, state, appointments).Count > 0).ToArray();
        }
        public static int Cost(int id,int emoji)
        {
            var cost=LovePlusFriendMailNativeCatalog.LoadFromResources().SendInfoAt(id).First;
            return cost+(emoji>=0&&emoji<LovePlusFriendMailCallbackState.EmojiCount?LovePlusFriendModeNativeContract.MailEmoji[emoji,0]:0);
        }
        public void Send(int category,int id,int emoji,DateTime now,bool holiday,bool calendarBusy)
        {
            if(IsCompleted)throw new InvalidOperationException("Mail transaction already completed.");
            var lover=Progression.LoverMode; var points=Progression.PlayerActive;
            var box=Progression.FriendMode.Communications;
            if(!lover.IsActive||!lover.CharacterType.HasValue||!lover.Feeling.HasValue||!lover.Friendship.HasValue||
                !Options(category,Progression,State,appointments).Contains(id))throw new InvalidOperationException("This mail is no longer available.");
            if(!box.CanStore(LovePlusFriendMailDirection.Outgoing))throw new InvalidOperationException("发件记录已满。");
            var cost=Cost(id,emoji);
            if(skip == null && (points==null||points.Effective<cost))throw new InvalidOperationException("行动点数不足。");
            var delivery=new LovePlusLoverResultMailDelivery(State,Progression,catalog,skip);
            if(skip == null) delivery.AdvancePendingBeforeSend(now,holiday,calendarBusy);
            if(skip == null) { var changed=points.Copy(); changed.Add(-cost); Progression.CommitPlayerActive(changed); }
            Outgoing=box.SendNative(lover.GirlId,id,Progression.Calendar.Day,Progression.Calendar.DayPart);
            Outgoing.ObserveNativeTimestamp(now);
            Outgoing.ObserveLoverAtReceipt(true);
            Outgoing.ObserveNativeEmoji(emoji);
            new LovePlusLoverMailFeelingClock(State).RecordSuccessfulSend(now);
            if(skip != null) new LovePlusLoverMailNotificationState(State).ObservePrivateFlag(15,true);
            State.NextRandom(100); //281fa4 always consumes this before its ID switch.
            var candidates=catalog.Conditions.Where(row=>row.ReplyToMailId==id).Take(32).ToList();
            var kind=LovePlusLoverDateMailRequests.FromGameState(State)?.Category ?? 0;
            var extra=Array.Empty<int>();
            if(id==4)extra=kind==3||kind==4?new[]{358,359}:kind==11?new[]{State.NextRandom(2)==0?361:360}:new[]{355,356,357};
            if(id==5)
            {
                extra=kind==3||kind==10?new[]{350}:kind==4?new[]{348,349}:kind==5?new[]{346,347}:
                    kind==6?new[]{344,345}:kind==7?new[]{343}:kind==8?new[]{353}:kind==9?new[]{354}:Array.Empty<int>();
                new LovePlusLoverMailNotificationState(State).ObservePrivateFlag(17,true);
            }
            if(id>=484&&id<=486)
            {
                var pool=new List<int>();
                var start=725+(id-484)*20;
                for(var candidate=start;candidate<start+19;candidate++)
                    if(delivery.EligibleForCompose(catalog.Condition(candidate),now,holiday))pool.Add(candidate);
                if(pool.Count>0)extra=new[]{pool.Count==1?pool[0]:pool[(int)State.NextRandom((uint)pool.Count)]};
            }
            foreach(var response in extra)if(candidates.Count<32)candidates.Add(catalog.Condition(response));
            var eligible=new List<LovePlusFriendMailConditionRecord>();
            foreach(var row in candidates)if(delivery.EligibleForCompose(row,now,holiday))eligible.Add(row);
            if(eligible.Count>0)
            {
                var selected=eligible[(int)State.NextRandom((uint)eligible.Count)];
                var stage=LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value,lover.Feeling.Value);
                if(skip != null) box.PendingMail.Enqueue(selected.NativeMailId,lover.GirlId,State,Outgoing.NativeSequence);
                else box.PendingMail.EnqueueRealTime(selected.NativeMailId,lover.GirlId,stage,State,Outgoing.NativeSequence);
            }
            var effects=catalog.SendInfoAt(id);var callbacks=Progression.FriendMode.MailCallbacks;
            callbacks.Add10(2);callbacks.Add1C(effects.SignedThird);callbacks.Add10(effects.SignedSecond);
            LovePlusLoverMailReplyTransaction.ApplyEmoji(Progression,lover.GirlId,emoji,skip != null);
            IsCompleted=true;
        }
    }

    public sealed partial class LovePlusPersistentSession
    {
        public void PublishCompletedLoverMailCompose(LovePlusLoverMailComposeTransaction transaction,LovePlusSaveDocument baseline)
        {
            if(transaction==null||baseline==null||!transaction.IsCompleted||scheduledEventCheckpoint!=null||
                Progression.ActiveEventId!="lover-mail-compose"||ReferenceEquals(transaction.State,ScenarioState)||
                ReferenceEquals(transaction.Progression,Progression))throw new InvalidOperationException("Only the isolated completed mail may publish.");
            PublishIsolatedLoverResult("lover-mail-compose",transaction.Progression,transaction.State,baseline,alreadyIsolated:true);
        }
    }
}
