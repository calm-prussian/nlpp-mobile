using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>One transient 288120 MailHost per Skip Home. Persisted Mail
    /// state remains shared; +78/+80/f8/f9/fa retire with this host.</summary>
    public sealed class LovePlusSkipMailHost
    {
        private const uint Clock = 0x4c4d0400;
        private readonly LovePlusSkipSession skip;
        private readonly LovePlusFriendMailNativeCatalog catalog;
        private ScenarioGameState workingState;
        private LovePlusLoverAppointmentState workingAppointments;
        private ScenarioGameState State => workingState ?? skip.State;
        private LovePlusLoverAppointmentState Appointments => workingAppointments ?? skip.Appointments;
        private int previousSlot = -1, cachedRequestCount;
        private DateTime? previousClock;
        private long elapsed;
        private bool suppressed, datePaused, retired;
        public bool LastPollChanged { get; private set; }
        public bool NeedsPersistence { get; private set; }
        public byte LastChanges { get; private set; }
        public bool ProductionUnavailable => !LovePlusSkipMailEventSources.HasPersistedOwner(skip.State);

        public LovePlusSkipMailHost(LovePlusSkipSession skip)
        {
            this.skip = skip ?? throw new ArgumentNullException(nameof(skip));
            catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
        }

        //3b157c ->289028 drops delayed mail when DatePlay actually starts.
        public void SetDatePaused(bool paused)
        {
            if (retired) return;
            if (paused && !datePaused) skip.Progression.FriendMode.Communications.PendingMail.ClearForDate();
            datePaused = paused;
        }
        public void Retire() => retired = true;

        public IReadOnlyList<LovePlusFriendMail> Poll(DateTime now, bool timeSourceFrozen,
            bool savePaused, LovePlusSkipMailEventSources.AuxiliaryOwners auxiliary,
            bool appointmentBusy = false, ScenarioGameState workingState = null,
            LovePlusLoverAppointmentState workingAppointments = null,
            Action<ScenarioGameState,int> afterPublish = null, Action<ScenarioGameState> beforePublish = null)
        {
            if(this.workingState!=null)throw new InvalidOperationException("MailHost cannot reenter its pulse.");
            this.workingState=workingState ?? skip.State;
            this.workingAppointments=workingAppointments ?? skip.Appointments;
            try { return PollCore(now,timeSourceFrozen,savePaused,auxiliary,appointmentBusy,afterPublish,beforePublish); }
            finally { this.workingState=null;this.workingAppointments=null; }
        }

        private IReadOnlyList<LovePlusFriendMail> PollCore(DateTime now,bool timeSourceFrozen,
            bool savePaused,LovePlusSkipMailEventSources.AuxiliaryOwners auxiliary,
            bool appointmentBusy,Action<ScenarioGameState,int> afterPublish,Action<ScenarioGameState> beforePublish)
        {
            LastPollChanged = NeedsPersistence = false; LastChanges = 0;
            if (retired || skip.ReturnCompleted || datePaused || savePaused) return Array.Empty<LovePlusFriendMail>();
            var slot = skip.Plan.CurrentSlot;
            if ((slot == 0 || slot > 3) && timeSourceFrozen)
            { suppressed = true; return Array.Empty<LovePlusFriendMail>(); }
            var oldClock = previousClock ?? LovePlusLoverResultMailDelivery.ReadTime(State,Clock+3);
            var changes = Changes(previousSlot,slot,skip.Plan.Weekday,oldClock,now);
            var bank = LovePlusLoverDateMailRequests.FromGameState(State) ??
                throw new NotSupportedException("Original normal mail request bank is unknown.");
            var dayDifference = (now.AddHours(-5).Date-oldClock.AddHours(-5).Date).Days; //70d024
            elapsed += 30000000; //27e470: independent of hardware-clock delta.
            if (elapsed < 1000000000 && changes == 0 && bank.Count == cachedRequestCount)
            {
                var value=State.ReadU8Flag(0x0400088e);
                if(dayDifference>0 && value!=0)
                {
                    var earlyInput=skip.Progression.CaptureMailPulseSnapshot();
                    var early=State.ForkForMailPulse();early.BeginMailPulse(earlyInput);
                    early.WriteU8Flag(0x0400088e,(uint)Math.Max(0,(long)value-dayDifference));
                    early.SealMailPulse(skip.Progression.CaptureMailPulseSnapshot(), publishesProgression:false);
                    beforePublish?.Invoke(early);State.ApplyMailPulse(early);afterPublish?.Invoke(early,0);
                    LastPollChanged=NeedsPersistence=true;
                }
                previousClock = now; previousSlot = slot; return Array.Empty<LovePlusFriendMail>();
            }

            //Unknown legacy owners cannot consume RNG or partly publish mail.
            //Commands may hold the live relationship/mail objects, so only the
            //audited fields are merged in place after this entire pulse passes.
            var input=skip.Progression.CaptureMailPulseSnapshot();
            var state=State.ForkForMailPulse();
            var progression=LovePlusProgressionState.FromSnapshot(input);
            state.BeginMailPulse(input);
            var receiver = new LovePlusSkipMailDelivery(skip,state,progression);
            var flags = new LovePlusLoverMailNotificationState(state);
            var delivered = new List<LovePlusFriendMail>();
            bank = LovePlusLoverDateMailRequests.FromGameState(state);
            var source = new LovePlusSkipMailEventSources(skip,
                (id,girl,check) => receiver.Receive(id,girl,now,check),
                (girl,kind) => { var attempt=receiver.Attempt(girl,(byte)kind,now);
                    if(attempt.Received!=null)delivered.Add(attempt.Received); return attempt.SelectedId; },
                (kind,girl) =>
                {
                    if(kind==15)new LovePlusLoverMailDateEffects(state).ClearDateReplyState(progression.FriendMode.Communications.Mail);
                    bank.SubmitHostRequest((byte)kind,(byte)girl);
                },state,progression,Appointments);
            ResetObservedDay(state,progression,flags,source,changes,ref bank);
            if (dayDifference>0)
            {
                var value=state.ReadU8Flag(0x0400088e);
                if(value!=0)state.WriteU8Flag(0x0400088e,(uint)Math.Max(0,(long)value-dayDifference));
            }
            var consumedUnits = false;
            var nextCount = (changes&4)!=0?0:cachedRequestCount;
            var travel = Appointments.Record(3);
            if (appointmentBusy || travel.IsActive && travel.Date?.Date==now.Date)
                LovePlusLoverResultMailDelivery.WriteTime(state,Clock+3,now);
            // 002882d4 suspends while 0400088e==8 and TimeBandForHour(now.Hour) is in 1..5.
            else if (state.ReadU8Flag(0x0400088e) != 8 || LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour) is < 1 or > 5)
            {
                var pending = progression.FriendMode.Communications.PendingMail;
                delivered.AddRange(pending.ConsumeSkip(elapsed/1000000000,changes!=0,(changes&8)!=0,
                    suppressed,entry=>receiver.Receive(entry.native_mail_id,entry.girl_selector,now,false,entry.parent_sequence)));
                consumedUnits = elapsed>=1000000000 || changes!=0;
                if ((changes&8)!=0)flags.ObservePrivateFlag(14,false);
                var lastAttempt = LovePlusLoverResultMailDelivery.ReadTime(state,Clock+3);
                if (changes!=0 || bank.Count!=cachedRequestCount || (now-lastAttempt).TotalMinutes>=5)
                {
                    var snapshot=bank.CaptureSnapshot(); var requests=snapshot.requests.ToList();
                    for(var i=0;i<requests.Count;)
                    {
                        var request=requests[i];
                        if(request.kind==0 || request.kind>102) { requests.RemoveAt(i); continue; }
                        var attempt=receiver.Attempt(request.girl,request.kind,now);
                        if(attempt.Received!=null)delivered.Add(attempt.Received);
                        if(attempt.SelectedId==0) { i++; continue; }
                        if(request.kind==15 || request.kind==16)flags.ObservePrivateFlag(request.kind==15?58:59,false);
                        requests.RemoveAt(i);
                    }
                    bank=new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                        { category=snapshot.category,requests=requests.ToArray() });
                    nextCount=bank.Count;
                    LovePlusLoverResultMailDelivery.WriteTime(state,Clock+3,now);
                    if(previousSlot>=0)
                    {
                        var hasEventOwner = LovePlusSkipMailEventSources.HasPersistedOwner(state);
                        delivered.AddRange(hasEventOwner ? source.Poll(now,changes,auxiliary) : source.PollFixedNotices(changes));
                        if(!Private(flags,14) && (slot==0 || slot==4))
                        {
                            state.NextRandom(3); //Still consumed before replacing with the active Lover.
                            var girl=progression.LoverMode.GirlId;
                            var blocked=slot==0 && girl==1 && LovePlusFriendQuestState.IsActive(state,0x91);
                            if(!blocked)
                            {
                                var lover=progression.LoverMode;
                                var stage=LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value,lover.Feeling.Value);
                                var kind=(byte)3;
                                if(stage==3 && state.NextRandom(100)<5 || stage==4 && state.NextRandom(100)<10)kind=4;
                                var attempt=receiver.Attempt(girl,kind,now,skipUnknownHistory:!hasEventOwner);
                                if(attempt.Received!=null)delivered.Add(attempt.Received);
                                if(attempt.SelectedId==0 && kind==4)
                                { attempt=receiver.Attempt(girl,3,now,skipUnknownHistory:!hasEventOwner); if(attempt.Received!=null)delivered.Add(attempt.Received); }
                            }
                        }
                    }
                }
            }
            bank.StoreInGameState(state);
            LovePlusLoverResultMailDelivery.WriteTime(state,Clock+1,now);
            if(delivered.Count>0)new LovePlusMailRingtoneState(state).RefreshUnlocks(progression.LoverMode.GirlId);
            var needsPersistence=changes!=0 || delivered.Count!=0 || state.HasMailStateChanges(State,Clock+1,Clock+2) ||
                progression.FriendMode.Communications.PendingMail.Count!=skip.Progression.FriendMode.Communications.PendingMail.Count;
            state.SealMailPulse(progression.CaptureMailPulseSnapshot());
            beforePublish?.Invoke(state);
            Publish(state,progression);
            afterPublish?.Invoke(state,delivered.Count);
            if(consumedUnits) { elapsed%=1000000000; suppressed=false; }
            previousClock=now; previousSlot=slot; cachedRequestCount=nextCount;
            LastChanges=changes; LastPollChanged=true;
            NeedsPersistence=needsPersistence;
            return delivered;
        }

        public static byte Changes(int previousSlot,int slot,byte weekday,DateTime previous,DateTime now)
        {
            byte result=0;
            if(previousSlot>=0 && previousSlot!=slot)
            { result|=8; if(slot<previousSlot) { result|=4; if(weekday==0)result|=32; } }
            if(previous.Year!=now.Year)result|=1;
            if((result&1)!=0 || previous.Month!=now.Month)result|=2;
            if((now.Date-previous.Date).Days>180 || LovePlusFriendMailNativeCatalog.Season(previous.Month)!=
                LovePlusFriendMailNativeCatalog.Season(now.Month))result|=16;
            return result;
        }

        private void ResetObservedDay(ScenarioGameState state,LovePlusProgressionState progression,
            LovePlusLoverMailNotificationState flags,LovePlusSkipMailEventSources source,byte changes,
            ref LovePlusLoverDateMailRequests bank)
        {
            if((changes&4)!=0)
            {
                flags.ObservePrivateFlag(15,false);
                var snapshot=bank.CaptureSnapshot();
                bank=new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                    { category=snapshot.category>2?(byte)0:snapshot.category,requests=Array.Empty<LovePlusLoverDateMailRequests.Request>() });
                flags.ResetReceivedForDateChange(catalog, changes, skip: true);
                foreach(var pair in new[]{(0x0400011fu,0x04000120u),(0x04000121u,0x04000122u)})
                    if(state.ReadBitFlag(pair.Item1)!=0) { state.WriteBitFlag(pair.Item1,0);state.WriteBitFlag(pair.Item2,1); }
                state.WriteBitFlag(0x04000114,0);
                new LovePlusLoverDateArchiveHistory(state).AdvanceMailDays(1);
            }
            if((changes&8)!=0) { flags.ObservePrivateFlag(14,false);flags.ObservePrivateFlag(15,false); }
            if((changes&2)!=0)
            {
                flags.ObservePrivateFlag(60,false);
                flags.ObserveReceived(0x654,progression.LoverMode.GirlId,false);
                if(progression.LoverMode.Appearance==null)throw new NotSupportedException("Original appearance owner is unknown.");
                progression.LoverMode.Appearance.flags_20c&=~0x200u;
            }
            // The fixed notices and ordinary selection read their own inputs.
            // Only the complete event owner can advance its cooldown and week.
            if(LovePlusSkipMailEventSources.HasPersistedOwner(state))source.AdvanceMailDay(changes);
        }

        private static bool Private(LovePlusLoverMailNotificationState flags,int bit) =>
            flags.TryReadPrivateFlag(bit,out var value)?value:throw new NotSupportedException("Original Mail flag is unknown: "+bit);

        private void Publish(ScenarioGameState state,LovePlusProgressionState progression)
        {
            State.ApplyMailPulse(state);
            skip.Progression.FriendMode.Communications.ApplyMailPulse(progression.FriendMode.Communications);
            var prepared=progression.FriendMode.MailCallbacks; var callbacks=skip.Progression.FriendMode.MailCallbacks;
            callbacks.Restore(prepared.Value10,prepared.Value1C,prepared.Previous10,prepared.Previous1C);
            callbacks.RestorePersonality(prepared.PersonalityKind,prepared.PersonalityChange);
            skip.Progression.LoverMode.ApplyMailPulse(progression.LoverMode);
            for(uint girl=0;girl<3;girl++)
            {
                var current=skip.Progression.Relationship(girl);
                current.AddFeeling(progression.Relationship(girl).Feeling-current.Feeling);
            }
        }
    }
}
