using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SkipMailDeliverySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var now=new DateTime(2012,4,9,8,0,0);
            var skip=SkipMailReplySmokeTest.CreateSkipBaseline(0,0,180,now);
            var plan=skip.Plan.Capture();plan.weekday=1;
            typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(skip.Plan,new object[]{plan});
            var state=skip.State; var snapshot=state.CaptureSnapshot();
            snapshot.random_state_words=new uint[]{123456789,362436069,521288629,1};state.RestoreSnapshot(snapshot);
            var flags=new LovePlusLoverMailNotificationState(state);
            for(var id=1;id<=1832;id++)for(var girl=0;girl<3;girl++)flags.ObserveReceived(id,girl,true);
            Need(LovePlusLoverPlayerNameSession.TryReadCurrent(state,out var nameKind,out var nameCode),"New name owner missing.");
            var receiver=new LovePlusSkipMailDelivery(skip);
            var result=receiver.Attempt(0,3,now);
            var mail=result.Received;
            Need(result.SelectedId==1819 && mail!=null && mail.HasGeneratedBody && mail.NativeRealtimeReceipt==false,
                "The original generated random candidate was not actually received.");
            var body=mail.RebuildGeneratedBody();
            Need(!string.IsNullOrWhiteSpace(body) && !body.Contains("▲生成"),"Generated Skip random mail body is missing.");
            Need(mail.NativePlayerNameType==nameKind && mail.NativePlayerNameCode==nameCode,"Receipt did not freeze its actual name.");
            var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(skip.Progression,state,1,storyMode:skip.Story))));
            var saved=restored.Progression.FriendMode.Communications.Mail.Single(value=>value.Id==mail.Id);
            Need(saved.RebuildGeneratedBody()==body && saved.NativePlayerNameType==nameKind && saved.NativePlayerNameCode==nameCode,
                "Generated body/name changed after save and restore.");
            var loverFeeling=skip.Progression.LoverMode.Feeling;
            var otherBefore=skip.Progression.Relationship(1).Feeling;
            var contact=receiver.Receive(0x707,1,now,false);
            Need(contact!=null && state.ReadNativeValue(0x4c4d0e06)==1 &&
                skip.Progression.LoverMode.Feeling==loverFeeling && skip.Progression.Relationship(1).Feeling!=otherBefore,
                "Other girl's contact receipt used the Lover feeling or lost the independent weekday.");
            VerifyHostGeneratedReceipt(now);
            VerifyLegacyFixedNotice(now);
            Debug.Log("LOVEPLUS_SKIP_MAIL_DELIVERY_OK actual1819/generated-body/history/save/name/other-recipient/707-weekday");
        }

        private static void VerifyLegacyFixedNotice(DateTime now)
        {
            var skip = SkipMailReplySmokeTest.CreateSkipBaseline(0, 3, 0, now);
            var snapshot = skip.State.CaptureSnapshot();
            snapshot.native_values = snapshot.native_values.Where(value =>
                value.id < 0x4c4d0e00 || value.id >= 0x4c4d0e1b).ToArray();
            skip.State.RestoreSnapshot(snapshot);
            var auxiliary = new LovePlusSkipMailEventSources.AuxiliaryOwners { calendar = (_, __) => false };
            Need(skip.Mail.Poll(now, false, false, auxiliary).Count == 0,
                "A newly bound Skip host should only observe the initial slot.");

            var plan = skip.Plan.Capture();
            plan.current_slot = 1;
            typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(skip.Plan, new object[] { plan });
            var notice = skip.Mail.Poll(now.AddMinutes(5), false, false, auxiliary).Single();
            Need(notice.NativeMailId == 0x563 && notice.NativeRealtimeReceipt == false &&
                !LovePlusSkipMailEventSources.HasPersistedOwner(skip.State),
                "A known fixed notice should publish in legacy Skip without inventing its missing event state.");
        }

        private static void VerifyHostGeneratedReceipt(DateTime now)
        {
            var skip=SkipMailReplySmokeTest.CreateSkipBaseline(0,0,180,now);
            var plan=skip.Plan.Capture();plan.weekday=1;
            typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(skip.Plan,new object[]{plan});
            var snapshot=skip.State.CaptureSnapshot();
            snapshot.random_state_words=new uint[]{123456789,362436069,521288629,1};
            skip.State.RestoreSnapshot(snapshot);
            var flags=new LovePlusLoverMailNotificationState(skip.State);
            //Explicit exhausted receipt history isolates the generated random
            //family. Run the real Host, source, selector and receipt together;
            //do not inject a pending message or invoke Receive directly.
            for(var id=1;id<=1832;id++)for(var girl=0;girl<3;girl++)flags.ObserveReceived(id,girl,true);
            var ticks=(ulong)now.AddMinutes(-5).Ticks;
            skip.State.WriteNativeValue(0x4c4d0403,(uint)ticks);
            skip.State.WriteNativeValue(0x4c4d0404,(uint)(ticks>>32));
            var owner=skip.Progression.FriendMode.Communications;
            var received=Enumerable.Range(0,34).SelectMany(_=>skip.Mail.Poll(now,false,false,
                new LovePlusSkipMailEventSources.AuxiliaryOwners{calendar=(day,id)=>false})).ToArray();
            var generated=received.Where(mail=>mail.HasGeneratedBody).ToArray();
            Need(generated.Length>0 && generated.All(mail=>mail.NativeRealtimeReceipt==false &&
                !string.IsNullOrWhiteSpace(mail.RebuildGeneratedBody())) && skip.Mail.NeedsPersistence,
                "The active Skip MailHost did not select, receive and publish a generated random message.");
            Need(ReferenceEquals(owner,skip.Progression.FriendMode.Communications) &&
                generated.All(mail=>owner.Mail.Any(saved=>saved.Id==mail.Id)),
                "The generated receipt did not publish into the existing mailbox owner.");
            Debug.Log("LOVEPLUS_SKIP_MAIL_HOST_GENERATED_OK ids="+string.Join(",",generated.Select(mail=>mail.NativeMailId)));
        }
        private static void Need(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
    }
}
