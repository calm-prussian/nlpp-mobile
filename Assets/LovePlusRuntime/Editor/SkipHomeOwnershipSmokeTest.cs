using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SkipHomeOwnershipSmokeTest
    {
        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            SkipSessionSmokeTest.RunFromCommandLine();
            LoverMailComposeSmokeTest.RunFromCommandLine();
        }
        private static void Need(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
        public static void RunFromCommandLine()
        {
            var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var folder=Path.Combine(Path.GetTempPath(),"skip-home-"+Guid.NewGuid().ToString("N"));
            try
            {
                var date=new DateTime(2026,11,12,8,0,0);
                var store=new LovePlusJsonSaveStore(folder);
                var parent=new LovePlusPersistentSession(store,localNowProvider:()=>date);
                parent.StartNewGame();parent.StoryMode.BeginOpening();parent.StoryMode.CompleteOpening();
                parent.Progression.FriendMode.Complete(0);
                parent.Progression.LoverMode.CompleteConfession(0,parent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026,1,1,LovePlusOriginalCalendarDateSeed.Id));
                parent.StoryMode.CompleteFriendMode();
                var db=LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
                new LovePlusStoryModeSession(parent.Progression,parent.ScenarioState,parent.StoryMode,LovePlusStoryModeDemoContent.Create(),new LovePlusFriendScheduleEventResolver(db)).InitializeLoverHome(observedTime:date);
                var baseline=parent.Save();
                baseline.guide = null;
                store.Save(parent.SlotName, baseline);
                Need(parent.TryLoad() && parent.Guide == null, "The legacy fixture must start without Guide history.");
                var skip=new LovePlusSkipSession(baseline,date,new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources()),()=>date);
                parent.BeginEvent("lover-skip");
                LovePlusPersistentSession view=null;
                view=parent.CreateSkipHomeView(skip,()=>
                {
                    skip.AdoptHomeState(view.Progression,view.ScenarioState,view.StoryMode);
                    var result=parent.SaveSkipBoundary(skip,baseline);baseline=result;parent.BeginEvent("lover-skip");return result;
                });
                Need(ReferenceEquals(view.ScenarioState,skip.State)&&!ReferenceEquals(parent.ScenarioState,skip.State),"Skip view borrowed RTM state.");
                view.MarkAppointmentChangeHelpSeen();
                view.MarkHelpSeen(43);
                view.MarkTutorialSeen(93);
                Need(ReferenceEquals(view.Guide, parent.Guide) && parent.Guide.HasSeenHelp(43) &&
                    parent.Guide.HasSeenTutorial(93) && parent.HasSeenAppointmentChangeHelp,
                    "Guide and the older cancellation flag must belong to the actual slot from their first write in Skip.");
                view.ScenarioState.WriteGlobal(43,123);
                Need(parent.ScenarioState.ReadGlobal(43)!=123,"Private Home leaked state.");
                var disk=File.ReadAllText(Path.Combine(folder,parent.SlotName+".json"));
                var old=JsonConvert.SerializeObject(parent.ScenarioState.CaptureSnapshot());
                Directory.CreateDirectory(Path.Combine(folder,parent.SlotName+".tmp"));
                try {view.Save();throw new Exception("Blocked save accepted.");}catch(IOException){}
                Need(File.ReadAllText(Path.Combine(folder,parent.SlotName+".json"))==disk&&old==JsonConvert.SerializeObject(parent.ScenarioState.CaptureSnapshot()),"Save failure changed anchor/disk.");
                Directory.Delete(Path.Combine(folder,parent.SlotName+".tmp"));view.Save();
                var loaded=new LovePlusPersistentSession(store);Need(loaded.TryLoad(),"Saved Skip did not reload.");
                Need(loaded.Guide.HasSeenHelp(43) && loaded.Guide.HasSeenTutorial(93) && loaded.HasSeenAppointmentChangeHelp,
                    "Cold load lost the help or tutorial seen for the first time in Skip.");
                Need(loaded.ScenarioState.ReadGlobal(43)==123&&loaded.ScenarioState.ReadNativeValue(0x534b4950)==0,"Cold load retained a private mode flag or lost shared state.");
                Need(skip.State.ReadNativeValue(0x534b4950)==1&&view.Revision==parent.Revision,"Saving retired the running Skip owner.");
                view.BeginLplusHomeCheckpoint();
                view.ScenarioState.WriteGlobal(43,999);
                Need(view.RollbackScheduledEventCheckpoint(),"Common child lost its rollback checkpoint.");
                view.BindSkipHome(skip);
                Need(ReferenceEquals(view.ScenarioState,skip.State) && skip.State.ReadGlobal(43)==123,
                    "Rebinding Skip resurrected a cancelled common child's mutations.");
                var points=skip.Progression.PlayerActive;points.Add(-99);var before=points.Current;
                var mail=new LovePlusLoverMailComposeTransaction(LovePlusSaveCodec.Capture(skip.Progression,skip.State,0,storyMode:skip.Story),skip);
                mail.Send(0,LovePlusLoverMailComposeTransaction.Options(0,mail.Progression,mail.State)[0],-1,date,false,false);
                Need(mail.Progression.PlayerActive.Current==before,"Skip mail consumed Active.");
                VerifyPendingSkipReply(baseline);
                VerifyOriginalSkipMail(baseline);
                skip.ReturnToRealTime();parent.PublishCompletedSkip(skip,baseline);parent.Save();
                Need(parent.ScenarioState.ReadGlobal(43)==123&&parent.ScenarioState.ReadNativeValue(0x534b4950)==0,"Return lost latest saved Home state.");
                Debug.Log("LOVEPLUS_SKIP_HOME_OWNERSHIP_OK save/failure/retry/cold-load/child-rollback/mail-zero-AP/return");
            }
            finally {if(Directory.Exists(folder))Directory.Delete(folder,true);}
        }

        private static void VerifyPendingSkipReply(LovePlusSaveDocument baseline)
        {
            var date=new DateTime(2012,4,9,8,0,0);
            var resolver=new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            foreach(var slotChanged in new[]{false,true})
            {
                var skip=new LovePlusSkipSession(baseline,date,resolver,()=>date);
                var row=LovePlusFriendMailNativeCatalog.LoadFromResources().Condition(729);
                Need((row.EligibilityMask&1)==0,"Pending reply fixture no longer rejects Feeling0.");
                skip.Progression.LoverMode.ApplyClockFeeling(0);
                var pending=skip.Progression.FriendMode.Communications.PendingMail;
                pending.Enqueue(729,skip.Progression.LoverMode.GirlId,skip.State,123);
                var delay=pending.Capture().Single().remaining_ticks;
                var rng=skip.State.CaptureRandomState();
                var delivery=new LovePlusLoverResultMailDelivery(skip.State,skip.Progression,skipOwner:skip);
                var count=0;var updates=0;
                while(pending.Capture().Length!=0&&updates<200)
                {
                    updates++;
                    foreach(var received in delivery.PollSkipPending(date,slotChanged))
                    {
                        Need(received.NativeMailId==729 && received.ParentSequence==123 && received.NativeRealtimeReceipt==false,
                            "Skip pending reply lost its identity, parent or mode.");
                        count++;
                    }
                }
                Need(count==1,"An already queued Skip reply was discarded after Feeling changed.");
                Need(updates==(slotChanged?1:(delay*1000000000L+29999999)/30000000),"Skip pending timer cadence differs.");
                Need(skip.Progression.LoverMode.Feeling==LovePlusFriendPendingMail.IncomingFeelingDelta(row.RelationshipDelta),
                    "Skip pending reply applied the wrong Feeling effect.");
                Need(skip.State.CaptureRandomState().SequenceEqual(rng),"Skip receipt reran eligibility or reply RNG.");
                var flags=new LovePlusLoverMailNotificationState(skip.State);
                Need(flags.TryReadPrivateFlag(14,out var receivedFlag)&&receivedFlag==!slotChanged,
                    "Original slot-change consumer did not clear bit14 after receipt.");
                var feeling=skip.Progression.LoverMode.Feeling;
                Need(delivery.PollSkipPending(date,false).Count==0 && skip.Progression.LoverMode.Feeling==feeling,
                    "Skip pending reply repeated its receipt reward.");
            }
            Debug.Log("LOVEPLUS_SKIP_PENDING_REPLY_OK expiry/slot-flush/changed-feeling/no-redraw/no-double-effect");
        }

        private static void VerifyOriginalSkipMail(LovePlusSaveDocument baseline)
        {
            var proof=JObject.Parse(File.ReadAllText("tools/data/skip_compose_native.json"));
            var resolver=new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            var date=new DateTime(2012,4,9,8,0,0);
            var count=0;
            foreach(var row in proof["rows"])
            {
                // Each native fixture starts with a clean Mail120 and current girl.
                var copy=LovePlusSaveCodec.Restore(baseline);
                var girl=(int)row["girl"];
                if(girl!=copy.Progression.LoverMode.GirlId) continue;
                copy.Progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
                var skip=new LovePlusSkipSession(LovePlusSaveCodec.Capture(copy.Progression,copy.ScenarioState,0,storyMode:copy.StoryMode),date,resolver,()=>date);
                var plan=skip.Plan.Capture();plan.current_slot=(byte)row["slot"];plan.weekday=(byte)row["weekday"];
                typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(skip.Plan,new object[]{plan});
                var snapshot=skip.State.CaptureSnapshot();
                snapshot.random_state_words=new uint[]{123456789,362436069,521288629,(uint)row["seed"]};
                skip.State.RestoreSnapshot(snapshot);
                var tx=new LovePlusLoverMailComposeTransaction(LovePlusSaveCodec.Capture(skip.Progression,skip.State,0,storyMode:skip.Story),skip);
                var id=(int)row["reply"];
                var category=Enumerable.Range(0,4).Single(c=>LovePlusLoverMailComposeTransaction.Options(c,tx.Progression,tx.State,skip.Appointments).Contains(id));
                tx.Send(category,id,-1,date,skip.Plan.Weekday==0,false);
                Need(tx.State.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()),"Skip send RNG differs: "+row);
                Need(tx.Progression.LoverMode.Feeling==(int)row["after_feeling"],"Skip send Feeling differs: "+row);
                var queued=tx.Progression.FriendMode.Communications.PendingMail.Capture();
                Need(queued.Length==row["queued"].Count(),"Skip reply count differs: "+row);
                if(queued.Length!=0) Need(queued[0].native_mail_id==(int)row["queued"][0]["id"] && queued[0].remaining_ticks==(int)row["queued"][0]["delay"],"Skip reply/delay differs: "+row);
                var callbacks=tx.Progression.FriendMode.MailCallbacks;
                Need(new[]{callbacks.Value10,callbacks.Previous10.Value,callbacks.Value1C,callbacks.Previous1C.Value}.SequenceEqual(row["callbacks"].Values<int>()),"Skip send callbacks differ: "+row);
                Need(tx.Progression.PlayerActive.Current==skip.Progression.PlayerActive.Current,"Skip send charged AP.");
                count++;
            }
            Need(count==144,"Skip send matrix lost cases.");
            Debug.Log("LOVEPLUS_SKIP_MAIL_NATIVE_OK "+count+" original complete send/eligibility/queue/RNG cases");
        }
    }
}
