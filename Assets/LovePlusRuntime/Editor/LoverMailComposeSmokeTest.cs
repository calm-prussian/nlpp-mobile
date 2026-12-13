using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverMailComposeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof=JObject.Parse(File.ReadAllText("tools/data/lover_compose_native.json"));var count=0;
            foreach(var row in proof["rows"])
            {
                var girl=(int)row["girl"];var feeling=(int)row["feeling"];var id=(int)row["reply"];
                var p=new LovePlusProgressionState();p.Relationship((uint)girl).SetCharacterType(0);
                p.LoverMode.CompleteConfession(girl,p.Relationship((uint)girl),new LovePlusOriginalCalendarDate(2012,4,8,LovePlusOriginalCalendarDateSeed.Id));
                p.LoverMode.ApplyClockFeeling(feeling);p.CommitPlayerActive(LovePlusPlayerActiveState.CreateNew());
                var state=new ScenarioGameState();var snapshot=state.CaptureSnapshot();
                snapshot.random_state_words=new uint[]{123456789,362436069,521288629,(uint)row["seed"]};state.RestoreSnapshot(snapshot);
                LovePlusLoverDateMailRequests.InitializeNewSave(state);LovePlusLoverResultMailDelivery.InitializeNewSave(state);
                var now=new DateTime(2012,4,9,8,0,0);
                new LovePlusLoverResultMailDelivery(state,p).Poll(now,false,false);
                var baseline=LovePlusSaveCodec.Capture(p,state,1);
                var tx=new LovePlusLoverMailComposeTransaction(baseline);
                var category=Enumerable.Range(0,4).Single(c=>LovePlusLoverMailComposeTransaction.Options(c,p,state).Contains(id));
                tx.Send(category,id,-1,now,false,false);
                Require(tx.IsCompleted&&p.FriendMode.Communications.PendingMail.Count==0,"Live baseline was mutated.");
                Require(tx.State.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()),"RNG differs: "+row);
                Require(tx.Progression.LoverMode.Feeling==(int)row["after_feeling"],"Feeling differs: "+row);
                var queue=tx.Progression.FriendMode.Communications.PendingMail.Capture();
                Require(queue.Length==row["queued"].Count(),"Queue length differs: "+row);
                if(queue.Length>0)Require(queue[0].native_mail_id==(int)row["queued"][0]["id"]&&queue[0].remaining_ticks==(int)row["queued"][0]["delay"],"Response/delay differs: "+row);
                var callbacks=tx.Progression.FriendMode.MailCallbacks;
                Require(new[]{callbacks.Value10,callbacks.Previous10.Value,callbacks.Value1C,callbacks.Previous1C.Value}.SequenceEqual(row["callbacks"].Values<int>()),"Callbacks differ: "+row);
                Require(JsonConvert.SerializeObject(p.Relationship((uint)girl))==JsonConvert.SerializeObject(tx.Progression.Relationship((uint)girl)),"Lover mail applied Friend affection.");
                Require(tx.Progression.PlayerActive.Effective==30-LovePlusLoverMailComposeTransaction.Cost(id,-1),"AP cost differs.");
                if(feeling==240&&girl==0&&queue.Length>0)
                {
                    var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(tx.Progression,tx.State,2))));
                    var delivery=new LovePlusLoverResultMailDelivery(restored.ScenarioState,restored.Progression);
                    var mails=delivery.Poll(now.AddSeconds(queue[0].remaining_ticks),false,false);
                    if(mails.Count>0&&LovePlusGeneratedMailReceiver.IsGenerated(mails[0].NativeMailId))
                        Require(!string.IsNullOrEmpty(mails[0].RebuildGeneratedBody()),"Generated Lover mail body disappeared after save.");
                    Require(restored.Progression.FriendMode.Communications.PendingMail.Count==0,"Consumed response was retained.");
                }
                count++;
            }
            var s=new ScenarioGameState();var tones=new LovePlusMailRingtoneState(s);tones.EnsureInitialized();
            Require(tones.Available().SequenceEqual(new[]{0})&&!tones.IsNew(0),"Original default tone.");
            var special=new LovePlusLoverSpecialItemState(s);special.InitializeNewSave();special.Acquire(148);
            tones.RefreshUnlocks(0);Require(tones.Available().Count==1,"Acquired is not enabled.");
            special.Enable(148);tones.RefreshUnlocks(0);Require(tones.Available().SequenceEqual(new[]{0,1,2})&&tones.IsNew(2),"Reward148 should unlock exactly two tones.");
            tones.Select(4,2);Require(tones.Selected(4)==2&&!tones.IsNew(2)&&tones.Selected(0)==0,"Independent ringtone categories/new state.");
            Debug.Log("LoverMailComposeSmokeTest PASS "+count+" complete original send/queue/RNG cases, AP isolation, generated receipt and ringtone reward bank.");
        }
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
