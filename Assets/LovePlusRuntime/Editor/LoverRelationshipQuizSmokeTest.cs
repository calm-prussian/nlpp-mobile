using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverRelationshipQuizSmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifyReceipts(); VerifyNativeEffectCounters(); VerifyEffectLifetimes(); VerifyAnswers(); VerifySelections(); VerifyOriginalRoutes();
            Debug.Log("LOVEPLUS_RELATIONSHIP_QUIZ_OK:120 original category3 acquisitions/birthday writes,1224 original effect-counter decrements, real RTC expiry/save,210 dynamic answer layouts,144 selections,18 original937 routes including original knowledge84 random-category branch, isolation and disk save.");
        }
        private static ScenarioGameState NewState()
        {
            var state = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(state);
            LovePlusCameraWork.InitializeNewPlayer(state);
            LovePlusLoverSharedStock.InitializeNewPlayer(state);
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusLoverGiftHistory(state).InitializeNewSave();
            new LovePlusLoverReceivedGiftState(state).InitializeNewSave();
            new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
            return state;
        }
        private static LovePlusProgressionState Progression(int girl,int? variant=null)
        {
            var p = new LovePlusProgressionState();
            if(variant.HasValue)p.Relationship((uint)girl).SetCharacterType(Enumerable.Range(0,4).First(type=>
                LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl,type)&&
                LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)girl,type)==variant.Value));
            p.LoverMode.CompleteConfession(girl,p.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
            var document=LovePlusSaveCodec.Capture(p,new ScenarioGameState(),0);
            document.progression.profile_confession_date=new DateTime(2012,1,1).ToString("O");
            return LovePlusSaveCodec.Restore(document).Progression;
        }
        private static void Seed(ScenarioGameState state,uint seed)
        {
            var snapshot=state.CaptureSnapshot();snapshot.random_state_words=new uint[4];snapshot.random_state_words[0]=seed;
            for(var i=1;i<4;i++)snapshot.random_state_words[i]=unchecked(snapshot.random_state_words[i-1]*1812433253u+1);
            state.RestoreSnapshot(snapshot);
        }
        private static void FullHistory(ScenarioGameState state,LovePlusLoverModeState lover,int firstGift=464)
        {
            var stats=new LovePlusLoverStatisticsState(state);
            stats.RecordDateStartCounters(0);
            stats.RecordDateLocation(201,LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012,12,31)));
            new LovePlusLoverGiftHistory(state).RecordFirstGift((ushort)firstGift);
            var received=new LovePlusLoverReceivedGiftState(state);
            received.Receive(lover.Inventory,42,LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012,4,15)));
            received.SetStatus(59,17);
        }
        private static void VerifyReceipts()
        {
            var proof=JObject.Parse(File.ReadAllText("tools/data/lover_received_gift_native.json"));
            foreach(var row in proof["receipts"])
            {
                var state=NewState();var inventory=LovePlusLoverItemInventory.CreateNew();
                var commands=new NativeCommandRegistry();LovePlusLoverItemSession.Register(commands);
                var vm=new ScenarioRuntime(state,commands);
                var item=(int)row["item"];
                LovePlusLoverItemSession.AttachForDate(vm,inventory,new LovePlusLoverDateStageRules.Clock
                    {year=(uint)row["year"],month=(byte)row["month"],day=(byte)row["day"]});
                LoverDateScriptSmokeTest.Execute(vm,LoverDateScriptSmokeTest.Call(352,(uint)item,3));
                VerifyReceipt(state,inventory,item,row["before"]);
                LoverDateScriptSmokeTest.Execute(vm,LoverDateScriptSmokeTest.Call(894,17,(uint)item,3));
                VerifyReceipt(state,inventory,item,row["after"]);
                LoverDateScriptSmokeTest.Execute(vm,LoverDateScriptSmokeTest.Call(894,17,(uint)((item+1)%60),3));
                Need(new LovePlusLoverReceivedGiftState(state).FirstBirthdayGift==(int)row["preserved"],"First birthday gift overwritten");
                Need(state.ReadBitFlag(0x04000699)==1,"Acquisition flag not recorded");
                Need(LoverDateScriptSmokeTest.Execute(vm,LoverDateScriptSmokeTest.Call(911,(uint)item,3))==1,"Category3 ownership query failed");
            }
            foreach(var row in proof["ties"])
            {
                var state=NewState();var history=new LovePlusLoverReceivedGiftState(state);var inventory=LovePlusLoverItemInventory.CreateNew();
                foreach(var item in row["items"].Values<int>())history.Receive(inventory,item,LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012,4,15)));
                Need(history.LatestGift()==(int)row["latest"],"Original descending same-day receipt tie differs");
            }
            var unavailable=new LovePlusLoverReceivedGiftState(new ScenarioGameState());
            Need(!unavailable.IsAvailable,"Legacy receipt history manufactured");
            var rejected=false;try{unavailable.LatestGift();}catch(NotSupportedException){rejected=true;}
            Need(rejected,"Legacy receipt lookup accepted unknown data");
            var meetingState=NewState();var meetingLover=Progression(1).LoverMode;var meeting=new LovePlusLoverReceivedGiftState(meetingState);
            meetingState.WriteBitFlag(0x8b000003,1);meeting.BindSharedLoverOwner(meetingLover);Need(meeting.AlternateFirstMeeting,"Shared owner missed original first meeting flag");
            meetingLover.AddFriendshipDelta(100);meetingState.WriteBitFlag(0x8b000003,0);meeting.BindSharedLoverOwner(meetingLover);
            Need(meeting.AlternateFirstMeeting,"Shared owner refreshed outside original level1 branch");
        }
        private static void VerifyReceipt(ScenarioGameState state,LovePlusLoverItemInventory inventory,int item,JToken row)
        {
            var value=new LovePlusLoverReceivedGiftState(state);var raw=value.ReadReceipt(item);
            Need(inventory.specialAccessoryOwned[item]==((int)row["owned"]!=0) &&
                new[]{(byte)raw,(byte)(raw>>8),(byte)(raw>>16)}.SequenceEqual(row["record"].Values<byte>()) &&
                value.ReadStatus(item)==(int)row["status"] && value.FirstBirthdayGift==(int)row["birthday"] &&
                value.IsFirstReceiptMarked(item)==((int)row["first_receipt"]!=0) && value.LatestGift()==(int)row["latest"] &&
                value.ReadEffectCounter(item)==(int)row["effect"],"Original category3 mutation differs: "+row);
        }
        private static void VerifyNativeEffectCounters()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_received_gift_native.json"));
            foreach (var row in proof["decays"])
            {
                var state = new ScenarioGameState();
                var before = row["before"].Values<short>().ToArray();
                var after = row["after"].Values<short>().ToArray();
                for (var index = 0; index < before.Length; index++)
                    state.WriteNativeValue(LovePlusOriginalAbilityEffectResolver.ModifierStateKey(index), unchecked((uint)(ushort)before[index]));
                LovePlusOriginalAbilityEffectResolver.AdvanceModifierCounters(state, (int)row["days"]);
                for (var index = 0; index < after.Length; index++)
                    Need(unchecked((short)state.ReadNativeValue(LovePlusOriginalAbilityEffectResolver.ModifierStateKey(index))) == after[index],
                        "Original48e1dc differs: days=" + row["days"] + " index=" + index);
            }

        }
        private static void VerifyEffectLifetimes()
        {
            var progression = Progression(1);
            progression.FriendMode.Complete(1);
            var story = new LovePlusStoryModeState();
            story.BeginOpening(); story.CompleteOpening(); story.CompleteFriendMode();
            var live = NewState();
            new LovePlusLoverDateParentReturn(live).InitializeNewSave();
            new LovePlusLoverMailFeelingClock(live).InitializeNewSave();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(live);
            var host = new LovePlusStoryModeSession(progression, live, story, LovePlus.Demo.LovePlusStoryModeDemoContent.Create());
            var first = new DateTime(2012, 4, 9, 17, 30, 0);
            host.InitializeLoverHome(observedTime: first);
            new LovePlusLoverReceivedGiftState(live).Receive(progression.LoverMode.Inventory, 0,
                LovePlusLoverDateStageRules.Clock.FromDateTime(first));
            Need(LovePlusOriginalAbilityEffectResolver.ResolveDelta(10, 0, 3, new LovePlusScheduleAction(0), live, false) == 15,
                "Received item did not reach the actual positive ability modifier owner.");
            host.ObserveLoverClock(first.AddDays(1));
            Need(new LovePlusLoverReceivedGiftState(live).ReadEffectCounter(0) == 29,
                "RTC rollover did not expire the shared inventory effect owner.");
            var save = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(progression, live, 1, DateTimeOffset.UnixEpoch, story))));
            host = new LovePlusStoryModeSession(save.Progression, save.ScenarioState, save.StoryMode,
                LovePlus.Demo.LovePlusStoryModeDemoContent.Create());
            host.ObserveLoverClock(first.AddDays(1));
            Need(new LovePlusLoverReceivedGiftState(save.ScenarioState).ReadEffectCounter(0) == 29,
                "Reload lost or twice consumed the observed effect deadline.");
            host.ObserveLoverClock(first.AddDays(30));
            Need(new LovePlusLoverReceivedGiftState(save.ScenarioState).ReadEffectCounter(0) == 0 &&
                LovePlusOriginalAbilityEffectResolver.ResolveDelta(10, 0, 3, new LovePlusScheduleAction(0), save.ScenarioState, false) == 10,
                "Expired received item still changed the actual ability calculation.");
            Need(save.Progression.LoverMode.Inventory.specialAccessoryOwned[0] &&
                new LovePlusLoverReceivedGiftState(save.ScenarioState).LatestGift() == 0,
                "Effect expiry erased permanent gift ownership or receipt history.");
        }
        private static LovePlusLoverQuizCatalog LabelCatalog()
        {
            var catalog=JsonConvert.DeserializeObject<LovePlusLoverQuizCatalog>(JsonConvert.SerializeObject(LovePlusLoverQuizCatalog.Load()));
            Func<int,int,string[]> table=(id,size)=>Enumerable.Range(0,size).Select(i=>id.ToString("x")+":"+i).ToArray();
            catalog.months=table(0x103,12);catalog.days=table(0x102,31);catalog.giftNames=table(0x404,513);
            catalog.receivedGiftNames=table(0x40a,60);catalog.spotNames=table(0x301,200);catalog.rinkoFirstMeeting=new[]{"6106:11","6106:10"};
            foreach(var q in catalog.relationshipQuestions)for(var i=0;i<3;i++)q.answers[i]=q.textIds[i+1]==65535?null:q.tableId.ToString("x")+":"+q.textIds[i+1];
            return catalog;
        }
        private static void VerifyAnswers()
        {
            var catalog=LabelCatalog();var proof=JObject.Parse(File.ReadAllText("tools/data/lover_relationship_quiz_native.json"));
            foreach(var row in proof["answers"])
            {
                var state=NewState();var lover=Progression((int)row["girl"]).LoverMode;
                FullHistory(state,lover,(int)row["firstgift"]);state.WriteBitFlag(0x8b000000,(uint)row["meeting"]);
                new LovePlusLoverReceivedGiftState(state).BindSharedLoverOwner(lover);Seed(state,(uint)row["seed"]);
                var question=catalog.relationshipQuestions[(int)row["girl"]*15+(int)row["index"]];
                var answers=LovePlusLoverRelationshipQuiz.Answers(state,lover,catalog,question,(int)row["count"],new DateTime(2012,1,1));
                Need(answers.Take((int)row["count"]).SequenceEqual(row["answers"].Values<string>()),"Original dynamic answers differ: "+row);
                Need(state.CaptureRandomState().SequenceEqual(row["random_state"].Values<uint>()),"Dynamic answer RNG differs: "+row);
            }
        }
        private static void VerifySelections()
        {
            var proof=JObject.Parse(File.ReadAllText("tools/data/lover_relationship_quiz_native.json"));ScenarioGameState state=null;
            foreach(var row in proof["selections"])
            {
                if((int)row["turn"]==0)
                {
                    state=NewState();if((bool)row["available"])FullHistory(state,Progression((int)row["girl"]).LoverMode);Seed(state,1234);
                }
                var stats=new LovePlusLoverStatisticsState(state);int index;
                do{index=(int)state.NextRandom(15);}while(!LovePlusLoverRelationshipQuiz.IsEligible(state,index)||stats.ContainsQuizQuestion((ushort)(0x500+index),9));
                stats.RecordQuizQuestion((ushort)(0x500+index));
                Need(index==(int)row["index"]&&state.CaptureRandomState().SequenceEqual(row["random_state"].Values<uint>()),"Original relationship selection/history differs: "+row);
            }
        }
        private static void VerifyOriginalRoutes(string root = null)
        {
            root=root??Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var scan=LoverQuizSmokeTest.ScanOriginalContent(root);var catalog=LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var routes=JObject.Parse(File.ReadAllText("unity-assets/content/LovePlusDemo/Runtime/LoverQuiz/catalog.json"))["routes"];
            foreach(var route in routes)
            foreach(var knowledge in new[]{83,84})
            {
                var token=Convert.ToUInt64((string)route["token"],16);var loaded=LovePlusScenarioPlayerLoader.LoadRoute(scan,catalog,token);
                var live=NewState();var p=Progression((int)route["girl"],(int)((token>>16)&255));
                p.LoverMode.ApplyClockFeeling(192); //Explicit native owner input to reach the subject menu in this route fixture.
                //Original937 checks native96(knowledge)<84 after the third
                //request for her subject; higher knowledge changes it to9.
                new LovePlusPlayerAbilityState(live).Set(1,knowledge);
                FullHistory(live,p.LoverMode);LovePlusLoverActivityStatistics.InitializeNewRelationship(live);
                var before=JsonConvert.SerializeObject(live.CaptureSnapshot());var transaction=new LovePlusLoverQuizTransaction(live,p.LoverMode);
                var presentation=new Presentation();var commands=LovePlusNativeCommands.CreateDefault(presentation,sceneDataCatalog:loaded.Presentations);
                commands.CompatibilityFallbackApplied+=(_,fallback)=>throw new InvalidOperationException("Relationship quiz fallback "+fallback.FunctionId);
                var vm=new ScenarioRuntime(transaction.State,commands,new SceneDataPresentationDispatchHandler(loaded.Presentations,presentation),loaded.Scripts) { RejectGenericPortableCommands = true };
                LovePlusLoverQuizContext.ConfigureStandalone(commands,vm,transaction.Lover,new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(2012,12,31,LovePlusOriginalCalendarDateSeed.Id),lover:transaction.Lover,nativeDateContextPresent:false),p.ProfileConfessionDate);
                ulong foodClock=0;
                using var activity=new LovePlusLoverQuizActivity(commands,vm,transaction.Lover,
                    LovePlusLoverDayState.CreateFreshClock(new DateTime(2012,12,31)),
                    value=>value.CompleteInitialLoad(value.PendingTicket),value=>value.CompleteFoodsetPresentation(value.PendingTicket),
                    ()=>foodClock,setTextSlot:(slot,text)=>{});
                LoverQuizSmokeTest.ConfigurePhotographyFixture(commands,activity);
                activity.FoodManager.TemporaryRequested+=()=>activity.FoodManager.CompleteTemporaryPresentation(activity.FoodManager.PendingTicket);
                var choiceTrace=new List<string>();
                vm.NativeCommandExecuted+=(context,result)=>
                {
                    if(context.Operation.function_id==787||context.Operation.function_id==783)
                        choiceTrace.Add("native"+context.Operation.function_id+"("+string.Join(",",context.Arguments)+") category="+LovePlusLoverQuizRuntime.Session(vm).Category);
                };
                var status=vm.Start(loaded.ScenarioObject,0);var answers=0;var subjects=0;
                for(var step=0;status==ScenarioRuntimeStatus.Suspended&&step<10000;step++)
                {
                    var ticket=vm.PendingTicket;foodClock+=100000000;
                    if(!ReferenceEquals(ticket,activity.Costume.PendingTicket))activity.Costume.Advance();
                    uint choice=1;
                    if(ticket.Label=="quizShow")
                    {
                        var quiz=LovePlusLoverQuizRuntime.Session(vm);
                        var expectedCategory=knowledge<84?p.LoverMode.GirlId+5:9;
                        Need(quiz.Category==expectedCategory,"Original sixth-subject knowledge branch differs; knowledge="+knowledge+" category="+quiz.Category+" choices="+string.Join(" | ",choiceTrace));
                        choice=(uint)quiz.CorrectChoiceIndex+1;answers++;
                    }
                    else if(LovePlusLoverQuizMenu.IsRelationshipSubjectMenu(presentation.Choices)){choice=ticket.EncodeChoiceIndex(5);subjects++;}
                    if(presentation.Choices!=null)choiceTrace.Add(string.Join(";",presentation.Choices.Select(c=>c.RecordId+"="+c.Text))+" selected="+choice);
                    if(ReferenceEquals(ticket,activity.Costume.PendingTicket))
                    {
                        for(var frame=0;frame<300&&ReferenceEquals(ticket,activity.Costume.PendingTicket);frame++)
                        {foodClock+=100000000;activity.Costume.Advance();}
                        Need(activity.Costume.PendingTicket==null,"Costume reaction deadline did not complete.");choice=activity.Costume.ResumeValue;
                    }
                    if(ReferenceEquals(ticket,activity.FoodInput.PendingTicket))
                    {
                        for(var frame=0;frame<300&&ReferenceEquals(ticket,activity.FoodInput.PendingTicket);frame++)
                        {foodClock+=100000000;activity.FoodInput.AdvanceTouch(false,false,0,0);}
                        Need(activity.FoodInput.PendingTicket==null,"Relationship quiz food deadline did not complete.");choice=activity.FoodInput.ResumeValue;
                    }
                    presentation.Choices=null;status=vm.Resume(ticket,choice);
                }
                Need(status==ScenarioRuntimeStatus.Completed&&answers>=3&&subjects>=1,"Original sixth-subject route failed: "+route+" status="+status+" error="+vm.Error);
                Need(JsonConvert.SerializeObject(live.CaptureSnapshot())==before,"Quiz leaked before END");transaction.Commit(vm);
                var store=new LovePlusJsonSaveStore(Path.Combine(root,"build/lover-implementation-20261024/relationship-quiz-save"));
                store.Save("quiz",LovePlusSaveCodec.Capture(p,live,1));Need(store.TryLoad("quiz",out var saved),"Quiz disk save missing");
                var restored=LovePlusSaveCodec.Restore(saved);
                Need(new LovePlusLoverReceivedGiftState(restored.ScenarioState).LatestGift()==42&&new LovePlusLoverGiftHistory(restored.ScenarioState).TryReadFirstGift(out var first)&&first==464,"Saved relationship history lost");
            }
        }
        private static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        private sealed class Presentation:IScenarioPresentationSink, IScenarioMotionQueuePresentationSink, IScenarioFacePresentationSink
        {
            public readonly LovePlusMotionPlaybackQueue Motions = new LovePlusMotionPlaybackQueue();
            public readonly LovePlusNativeFaceCommandState Faces = new LovePlusNativeFaceCommandState();
            public void EnqueueMotionCommand(uint selector, IReadOnlyList<uint> arguments) => Motions.Request(selector, arguments, true, true);
            public void SetFaceCommand(LovePlusFaceCommand command) => Faces.Request(command, true, false);

            public IReadOnlyList<SceneChoiceCandidate> Choices;
            public void PlayVoice(uint value){} public void PlayMotion(uint value,bool queued) => Motions.Request(value, null, queued); public void SetFace(uint value,bool queued) => SetFaceCommand(new LovePlusFaceCommand(value, queued));
            public void SetBackground(uint value){} public void ShowDialogue(SceneDialogueLine line){}
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices){Choices=choices;}
        }
    }
}
