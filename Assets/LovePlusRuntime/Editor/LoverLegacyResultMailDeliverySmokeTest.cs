using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverLegacyResultMailDeliverySmokeTest
    {
        public static int Verify(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_legacy_result_mail_native.json")));
            var catalog = LovePlusFriendMailNativeCatalog.Parse(
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes")),
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes")));
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes(
                Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes")));
            var count = 0;
            foreach (var mapping in proof["mapping"])
            {
                var id = (int)mapping["mail_id"];
                Need(LovePlusLoverMailNotificationState.TryResolveGlobalBit(id,out var bit) &&
                    (int)mapping["mapping"][0] == -1 && bit == (int)mapping["mapping"][1], "Original received-ID bank differs.");
                for(var girl=0;girl<3;girl++) Need(!string.IsNullOrWhiteSpace(text.ResolveIncoming(girl,id)),"Original incoming body missing.");
            }
            foreach(var row in proof["rows"])
            {
                if((bool)row["full"]) continue; //120 protected records exceed real UI100 protection quota.
                var progression = Create((int)row["girl"],(int)row["character"],(int)row["feeling"]);
                var game = Seed((uint)row["seed"]);
                LovePlusLoverDateMailRequests.InitializeNewSave(game);
                LovePlusLoverResultMailDelivery.InitializeNewSave(game);
                var now = new DateTime(2012,4,(int)row["day"],(int)row["hour"],(int)row["minute"],0);
                var outcome = new LovePlusLoverResultMailDelivery(game,progression,catalog).AttemptRequest(
                    new LovePlusLoverDateMailRequests.Request {girl=(byte)row["girl"],kind=(byte)row["kind"]},now,now.DayOfWeek==DayOfWeek.Sunday,false);
                Need(outcome.SelectedId==(int)row["selected"] && (outcome.Received!=null)==((int)row["received"]!=0),"Original candidate/receipt differs: "+row);
                Need(game.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()),"Original RNG consumption differs.");
                Need(progression.LoverMode.Feeling==(int)row["after_feeling"],"Original RTM Feeling delta differs.");
                var flags = new LovePlusLoverMailNotificationState(game);
                for(var bit=6;bit<63;bit++)
                    Need(flags.TryReadPrivateFlag(bit,out var value) && value==(((uint)row["private_flags"][bit/32]&(1u<<(bit%32)))!=0),"Original private mail flag differs: "+bit);
                if(outcome.Received!=null)
                {
                    Need(outcome.Received.NativeBodyStyle==(int)row["style"] && !outcome.Received.IsRead &&
                        outcome.Received.NativeRealtimeReceipt==true,"Original incoming metadata differs.");
                    Need(flags.TryReadReceived(outcome.SelectedId,out var received) && received,"Received-ID notification missing.");
                    Need(new LovePlusLoverMailDateEffects(game).TryReadDateReplyEnabled(outcome.Received,out var reply) && reply,"Original reply bit missing.");
                }
                count++;
            }
            for(byte kind=11;kind<=14;kind++) VerifyPoll(kind,catalog);
            return count+4;
        }
        private static void VerifyPoll(byte kind,LovePlusFriendMailNativeCatalog catalog)
        {
            var progression=Create(0,3,240);var state=Seed(999);
            LovePlusLoverDateMailRequests.InitializeNewSave(state);LovePlusLoverResultMailDelivery.InitializeNewSave(state);
            var now=new DateTime(2012,4,8,12,0,0);var delivery=new LovePlusLoverResultMailDelivery(state,progression,catalog);
            delivery.Poll(now,true,false);
            var request=LovePlusLoverDateMailRequests.FromGameState(state);request.Submit(kind,0);request.StoreInGameState(state);
            Need(progression.FriendMode.Communications.Mail.Count==0 && request.Count==1,"Pending request was presented as received mail.");
            var expectedCategory=kind==11?8:kind==12?9:kind==14?10:0;
            Need(request.Category==expectedCategory,"Producer category was mistaken for trigger kind.");
            var messages=delivery.Poll(now,true,false);
            Need(messages.Count==1 && LovePlusLoverDateMailRequests.FromGameState(state).Count==0 && delivery.LastPollChangedDelivery,"Original request was not consumed after selection.");
            var expected=kind==11?371:kind==12?373:kind==13?369:221;
            Need(messages[0].NativeMailId==expected,"Category replaced the actual condition trigger kind.");
            var before=JsonConvert.SerializeObject(state.CaptureSnapshot());
            Need(delivery.Poll(now,true,false).Count==0 && before==JsonConvert.SerializeObject(state.CaptureSnapshot()),"Same-clock duplicate delivery.");
            var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression,state,1))));
            var saved=restored.Progression.FriendMode.Communications.Mail.Single();
            Need(saved.NativeMailId==expected && LovePlusLoverDateMailRequests.FromGameState(restored.ScenarioState).Count==0,"Receipt/request persistence differs.");
            Need(new LovePlusLoverMailNotificationState(restored.ScenarioState).TryReadPrivateFlag(42,out var state42) && state42==(kind==14),"Conditional native flag42 failed persistence.");
            //A selected but calendar-rejected candidate consumes its request,
            //without producing an inbox record or setting the receipt flag.
            var blocked=Create(0,3,240);var blockedState=Seed(999);
            LovePlusLoverDateMailRequests.InitializeNewSave(blockedState);LovePlusLoverResultMailDelivery.InitializeNewSave(blockedState);
            var receiver=new LovePlusLoverResultMailDelivery(blockedState,blocked,catalog);receiver.Poll(now,true,false);
            var bank=LovePlusLoverDateMailRequests.FromGameState(blockedState);bank.Submit(kind,0);bank.StoreInGameState(blockedState);
            Need(receiver.Poll(now,true,true).Count==0 && LovePlusLoverDateMailRequests.FromGameState(blockedState).Count==0 && blocked.LoverMode.Feeling==240,"Calendar exclusion falsely received mail.");
        }
        private static LovePlusProgressionState Create(int girl,int character,int feeling)
        {
            var result=new LovePlusProgressionState();result.Relationship((uint)girl).SetCharacterType(character);
            result.LoverMode.CompleteConfession(girl,result.Relationship((uint)girl),new LovePlusOriginalCalendarDate(2012,4,8,LovePlusOriginalCalendarDateSeed.Id));
            result.LoverMode.ApplyClockFeeling(feeling);return result;
        }
        private static ScenarioGameState Seed(uint seed)
        {
            var result=new ScenarioGameState();var snapshot=result.CaptureSnapshot();snapshot.random_state_words=new uint[]{123456789,362436069,521288629,seed};result.RestoreSnapshot(snapshot);return result;
        }
        private static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        public static void RunFromCommandLine()=>Debug.Log("LOVEPLUS_LEGACY_RESULT_MAIL_PASS: "+Verify(Path.GetFullPath(Path.Combine(Application.dataPath,"..")))+" actual ARM/RNG/receipt plus pending->poll->save/restore cases.");
    }
}
