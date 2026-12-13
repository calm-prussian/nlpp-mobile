using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Component differential: actual original owner/ABI fixtures,
    /// independent Friend/Lover saves, raw16 abilities and supplied live owners.
    /// Does not substitute for the real Cafe collector or phone acceptance.</summary>
    public static class HerNameCommandSmokeTest
    {
        private const uint NamesBase = 0x4c510161;
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int checks;

        [MenuItem("LovePlus/Tests/Her Name Command Contract")]
        public static void RunFromCommandLine() => Debug.Log("HER_NAME_COMMANDS_PASS checks=" + RunChecks());

        public static int RunChecks()
        {
            checks=0;
            var native=JObject.Parse(File.ReadAllText("tools/data/her_name_command_native.json"));
            Need((string)native["code_sha256"]==CodeHash,"Unverified original HerName evidence.");
            var text=LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            CheckCandidates();
            CheckSignedAbilities(native);
            CheckBanksAndSave(native,text);
            CheckConstruction(native);
            CheckUnknownAndOwnerInputs(text);
            CheckAbi();
            CheckUnboundSelectedGirl(text);
            return checks;
        }

        private static ScenarioGameState State(byte name=5)
        {
            var state=new ScenarioGameState();LovePlusLoverHerNameSession.InitializeNewPlayer(state);
            for(uint girl=0;girl<3;girl++)state.WriteNativeValue(NamesBase+girl,name);
            return state;
        }
        private static LovePlusLoverModeState Lover(int girl,int mode=2,byte name=5)
        {
            var progression=new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl,progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
            var snapshot=progression.LoverMode.CaptureSnapshot();
            snapshot.native_mode=mode;snapshot.shared.character_type=0;snapshot.shared.byte_50=name;
            snapshot.feeling=255;snapshot.friendship=65535;
            return LovePlusLoverModeState.FromSnapshot(snapshot);
        }
        private static LovePlusLoverHerNameSession.Inputs Input(int girl) => new LovePlusLoverHerNameSession.Inputs
        {
            RelationshipPresent=true,PlayerPresent=true,BitPresent=true,U8Present=true,MapPresent=true,
            ReadGlobalMapCount=(group,spot)=>0,ReadAbilityAxis=axis=>0,ReadU8Flag=flag=>0,ReadBitFlag=flag=>0,
            WriteBitFlag=(flag,value)=>{},ClearPendingKiss=()=>{},ReadSelectedGirl=()=>girl,NextRandom=bound=>0
        };
        private static void SelectName(LovePlusLoverHerNameSession session,byte name)
        {
            var index=session.Candidates.ToList().IndexOf(name);
            Need(index>=1,"Real candidate construction did not expose the tested name.");
            session.Select(index+1);
        }

        private static void CheckCandidates()
        {
            var native=JObject.Parse(File.ReadAllText("tools/data/lover_her_name_native.json"));
            foreach(var row in native["candidates"])
            {
                var girl=(int)row["girl"];var current=(byte)row["current"];var input=Input(girl);
                var state=State(current);var before=state.CaptureRandomState();var events=new List<string>();
                uint rng=(uint)row["seed"];var draws=new List<uint>();
                input.NextRandom=bound=>{events.Add("random");draws.Add(bound);rng=unchecked(rng*1664525+1013904223);return bound==0?0:rng%bound;};
                input.ReadGlobalMapCount=(group,spot)=>{Need(group==2&&new[]{10707,10201,10402}.Contains(spot),"Wrong global Map namespace.");return (byte)row["count"];};
                input.ReadU8Flag=flag=>(byte)row["count"];input.ReadBitFlag=flag=>(uint)row["flag"];
                input.ClearPendingKiss=()=>events.Add("pending");input.WriteBitFlag=(flag,value)=>{Need(flag==0x0400001d&&value==0,"Wrong naming flag clear.");events.Add("flag");};
                var session=new LovePlusLoverHerNameSession(state,Lover(girl,2,current),null,inputs:input);
                session.Create((uint)girl);
                Need(session.Candidates.Select(x=>(int)x).SequenceEqual(row["candidates"].Select(x=>(int)x)),"Candidate construction drifted from original ARM.");
                Need(draws.SequenceEqual(row["draws"].Select(x=>(uint)x))&&rng==(uint)row["rng"],"Bounded RNG draw/order mismatch.");
                Need(events.Take(2).SequenceEqual(new[]{"pending","flag"})&&draws.Count==100,"Eligibility ran before the two original clears.");
                Need(state.CaptureRandomState().SequenceEqual(before),"Supplied actual Process RNG was replaced by private Player RNG.");
            }
        }
        private static void CheckSignedAbilities(JObject native)
        {
            foreach(var row in native["signed_abilities"])
            {
                var girl=(int)row["girl"];var input=Input(girl);var reads=0;
                input.ReadAbilityAxis=axis=>{reads++;return (short)row["axes"][axis];};
                var session=new LovePlusLoverHerNameSession(State(),Lover(girl),null,inputs:input);
                session.Create((uint)girl);SelectName(session,(byte)row["name"]);
                Need(session.Result()==(int)row["result"],"Signed16 actual Player Ability differs from original ARM.");
                var special=(int)row["name"]==(girl<2?26:30);
                Need(reads==(special?4:0),"Ordinary or rejected names unnecessarily read missing Ability axes.");
            }
        }
        private static void CheckBanksAndSave(JObject native,LovePlusFriendMailTextCatalog text)
        {
            foreach(var row in native["commit"].Where(row=>(int)row["mode"]>=2))
            {
                var girl=(int)row["girl"];var mode=(int)row["mode"];var state=State(7);var lover=Lover(girl,mode);
                var labels=new Dictionary<int,string>();var session=new LovePlusLoverHerNameSession(state,lover,text,(slot,value)=>labels[slot]=value,Input(girl));
                session.Create((uint)girl);SelectName(session,1);
                Need(session.Result()==(int)row["query"],"Mode2/3 Lover qualification mismatch.");
                session.CommitSelected();
                Need(state.ReadNativeValue(NamesBase+(uint)girl)==(uint)row["after"][0]&&lover.RecordByte50==(byte)row["after"][1],"Commit mirrored Lover into Friend.");
                var expected=(byte)row["text"]["code"];
                Need(LovePlusLoverHerNameSession.ReadName(state,lover,girl)==expected,"Mode3 read the Lover bank.");
                Need(labels[6+girl]==text.Resolve((ushort)(0x202+girl),expected)&&labels[9]==labels[6+girl],"Post-commit text read the wrong relationship bank.");
                var restoredState=ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                var restoredLover=LovePlusLoverModeState.FromSnapshot(lover.CaptureSnapshot());
                Need(restoredState.ReadNativeValue(NamesBase+(uint)girl)==7&&restoredLover.RecordByte50==1&&
                    LovePlusLoverHerNameSession.ReadName(restoredState,restoredLover,girl)==expected,"Save/load merged independent name records.");
                session.Destroy();Need(!session.IsCreated&&lover.RecordByte50==1,"Destroy erased the chosen persistent name.");
                session.CommitSelected();Need(labels[9]==text.Resolve((ushort)(0x202+girl),expected),"960 without +174 failed to refresh parent names.");
            }
        }
        private static void CheckConstruction(JObject native)
        {
            foreach(var row in native["create_boundaries"])
            {
                var input=Input(0);input.RelationshipPresent=(bool)row["relationship"];input.PlayerPresent=(bool)row["player"];input.BitPresent=(bool)row["bit"];
                var pending=19;uint flag=1;input.ClearPendingKiss=()=>pending=0;input.WriteBitFlag=(key,value)=>flag=value;
                input.NextRandom=bound=>throw new InvalidOperationException("Cancel-only owner drew RNG.");
                input.ReadGlobalMapCount=(group,spot)=>throw new InvalidOperationException("Cancel-only owner read eligibility.");
                var session=new LovePlusLoverHerNameSession(State(),Lover(0),null,inputs:input);
                session.Create((uint)row["girl"]);
                Need(session.Candidates.Count==(int)row["count"]&&session.Candidates[0]==(byte)row["candidate"]&&session.SelectedName==(byte)row["selected"],"Invalid/NULL relation failed the zero-buffer count1 path.");
                Need(pending==(int)row["pending"]&&flag==(uint)row["flag"],"Independent NULL-owner clears diverged.");
                session.Select(1);Need(session.SelectedName==0&&session.Result()==1,"Cancel-only Select did not read the cleared native buffer.");
            }
        }
        private static void CheckUnknownAndOwnerInputs(LovePlusFriendMailTextCatalog text)
        {
            var state=State();var lover=Lover(0);var input=Input(0);var session=new LovePlusLoverHerNameSession(state,lover,null,inputs:input);
            input.ReadGlobalMapCount=(group,spot)=>3;
            Need(session.SpecialEligible(2)&&session.SpecialEligible(3)&&session.SpecialEligible(4),"Actual global Map observation was ignored.");
            input.MapPresent=false;Need(!session.SpecialEligible(2),"Observed NULL Map became an unknown or private Map.");
            input.MapPresent=true;input.ReadGlobalMapCount=(group,spot)=>null;
            Reject<NotSupportedException>(()=>session.SpecialEligible(2));
            input.MapPresent=null;Reject<NotSupportedException>(()=>session.SpecialEligible(2));
            input.MapPresent=false;input.U8Present=false;input.BitPresent=false;
            Need(!session.SpecialEligible(5)&&!session.SpecialEligible(6),"NULL U8/Bit qualified a special name.");
            input=Input(0);input.ReadAbilityAxis=axis=>null;
            session=new LovePlusLoverHerNameSession(state,lover,null,inputs:input);session.Create(0);SelectName(session,0);
            Need(session.Result()==0,"Ordinary name demanded unknown Ability axes.");
            SelectName(session,26);Reject<NotSupportedException>(()=>session.Result());
            input.PlayerPresent=false;Need(session.Result()==1,"Actual NULL Player required Ability data.");
            var partial=lover.CaptureSnapshot();partial.shared.byte_50=null;
            Need(!LovePlusLoverHerNameSession.TryReadName(state,LovePlusLoverModeState.FromSnapshot(partial),0,out _),"Unknown matching Lover name fell back to Friend.");
            var labels=new Dictionary<int,string>();input=Input(-1);input.RelationshipPresent=false;
            session=new LovePlusLoverHerNameSession(state,lover,text,(slot,value)=>labels[slot]=value,input);session.CommitSelected();
            Need(labels.Count==3&&!labels.ContainsKey(9)&&labels[6]==text.Resolve(0x202,0),"Actual NULL relation did not use the three native parent defaults.");
            //A valid requested girl is stored independently of the current
            //Lover. Native331 can build Friend-based candidates for another girl.
            input=Input(0);session=new LovePlusLoverHerNameSession(state,lover,null,inputs:input);session.Create(1);
            Need(session.RequestedGirl==1&&session.Candidates.Count==12&&session.Result()==1,"Requested girl was silently replaced by the active Lover.");
            Reject<InvalidOperationException>(()=>session.RebindInputs(Input(0)));
            session.Destroy();session.RebindInputs(Input(0));session.Create(0);
            Need(session.RequestedGirl==0,"Retired child prevented rebinding the next actual VM owners.");
            var retired=false;input=Input(0);input.Validate=()=>{if(retired)throw new InvalidOperationException("Retired owner");};
            session=new LovePlusLoverHerNameSession(state,lover,null,inputs:input);session.Create(0);retired=true;
            Reject<InvalidOperationException>(()=>session.Select(2));Reject<InvalidOperationException>(()=>session.CommitSelected());
            session.Destroy();Need(!session.IsCreated,"Parent retirement could not clean the old local child.");
        }
        private static void CheckUnboundSelectedGirl(LovePlusFriendMailTextCatalog text)
        {
            foreach(var mode in new[]{0,1,2,3})
            {
                var labels=new Dictionary<int,string>{{9,"prior selected name"}};
                var lover=Lover(2);
                //Raw runtime modes0/1 may retain a record, but are not legal
                //save snapshots. Do not weaken the save codec for this probe.
                typeof(LovePlusLoverModeState).GetField("<NativeMode>k__BackingField",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(lover,mode);
                var session=new LovePlusLoverHerNameSession(State(),lover,text,(slot,value)=>labels[slot]=value);
                session.CommitSelected();
                Need(labels.Count==4&&(mode==2||mode==3?labels[9]==labels[8]:labels[9]=="prior selected name"),
                    "Unbound component borrowed GirlId outside original7268c4 modes2/3.");
            }
        }
        private static void CheckAbi()
        {
            foreach(var native in new uint[]{331,332,333,928,959,960})
                foreach(var args in new[]{Array.Empty<uint>(),new uint[]{0},new uint[]{17,19,0}})
                {
                    var input=Input(0);input.PlayerPresent=false;var state=State();
                    var session=new LovePlusLoverHerNameSession(state,Lover(0),null,inputs:input);
                    var commands=new NativeCommandRegistry();ScenarioAsyncTicket shown=null;
                    session.Configure(commands,owner=>ScenarioCommandResult.Suspended(shown=new ScenarioAsyncTicket(ScenarioTicketKind.Choice,1,
                        resumeValueBinding:ScenarioResumeValueBinding.ArgumentSlot0,choiceListKind:ScenarioChoiceListKind.NativeMenu)));
                    var runtime=new ScenarioRuntime(state,commands);Run(runtime,native,args);
                    if(native==959)
                    {
                        Need(runtime.Status==ScenarioRuntimeStatus.Suspended&&shown!=null,"959 did not cross its direct native blocking boundary.");
                        runtime.Resume(shown,1);
                    }
                    Need(runtime.Status==ScenarioRuntimeStatus.Completed&&runtime.ReturnValue==(native==333?1u:(uint)args.Length),"Original arity/query return drifted: "+native+" / "+runtime.Error);
                    if(native==331)Need(session.IsCreated==(args.Length>0),"331 zero-arity created a child.");
                }
            var defaultState=State();var defaultSession=new LovePlusLoverHerNameSession(defaultState,Lover(0),null,inputs:Input(0));
            defaultSession.Create(0);defaultSession.Select(3);
            var defaultCommands=new NativeCommandRegistry();defaultSession.Configure(defaultCommands,null);
            var defaultVm=new ScenarioRuntime(defaultState,defaultCommands);Run(defaultVm,332,Array.Empty<uint>());
            Need(defaultSession.SelectedName==defaultSession.Candidates[1]&&defaultVm.ReturnValue==0,"332 default one-based1 was not clamped to2.");
            defaultSession.Select(3);Run(defaultVm,332,new uint[]{uint.MaxValue});
            Need(defaultSession.SelectedName==defaultSession.Candidates[1]&&defaultVm.ReturnValue==1,"332 signed invalid index was not clamped to2.");
        }
        private static void Run(ScenarioRuntime runtime,uint native,uint[] args)
        {
            var value=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=0};
            runtime.Start(new ScenarioObjectIr
            {
                entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},
                blocks=new[]{new ScenarioBasicBlock
                {
                    label="main",operations=new[]{new ScenarioOperation
                    {
                        op="call_native",function_id=native,argument_count=args.Length,source_offsets=new[]{0,1},
                        arguments=args.Select((word,index)=>new ScenarioArgument{push_index=index,value=new ScenarioExpression{kind="constant",value=word}}).ToArray()
                    }},
                    state_out=new ScenarioBlockState{accumulator=value,condition_flag=new ScenarioExpression{kind="constant",value=0}},
                    terminator=new ScenarioTerminator{op="return",value=value}
                }}
            });
        }
        private static void Need(bool value,string message){checks++;if(!value)throw new InvalidOperationException(message);}
        private static void Reject<T>(Action action)where T:Exception
        {checks++;try{action();}catch(T){return;}throw new InvalidOperationException("Unknown/retired HerName owner was accepted.");}
    }
}
