using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FashionFeedbackCheckCommandSmokeTest
    {
        private static int checks;
        private static LovePlusLoverFashionCheckContext.Sources Sources(bool? player=true) => new LovePlusLoverFashionCheckContext.Sources
        {
            PlayerPresent=player,HistoryPresent=false,ReadAbilityAxis=axis=>252,
            CaptureAppearance=girl=>new LovePlusLoverFashionCheckAppearance(()=>99,()=>0x17),
            ReadReplay=()=>0,ResetCharacterPhysics=()=>{}
        };
        private static NativeCommandRegistry Registry()
        {var registry=new NativeCommandRegistry();LovePlusFashionFeedbackCheckCommands.ConfigureDefault(registry);return registry;}
        [MenuItem("LovePlus/Tests/Fashion Feedback Check Commands")]
        public static void RunFromCommandLine()=>Debug.Log("FASHION_FEEDBACK_CHECK_COMMANDS_PASS checks="+RunChecks());
        public static int RunChecks()
        {
            checks=0;
            Need(LovePlusLoverFashionCheckContext.CurrentGlobalContext==null,"Another test leaked its original global check.");
            var proof=JObject.Parse(File.ReadAllText("tools/data/fashion_feedback_check_native.json"));
            Need((string)proof["code_sha256"]=="6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c","Wrong ARM proof identity.");
            CheckOpcode(proof);CheckSigned(proof);CheckHistory(proof);CheckSingleton();CheckSources();CheckBindingsAndResume();
            Need(LovePlusLoverFashionCheckContext.CurrentGlobalContext==null,"FashionCheck global survived all root cleanups.");
            return checks;
        }
        private static void CheckOpcode(JObject proof)
        {
            foreach(var row in proof["matrix"])
            {
                var source=Sources();source.ReadReplay=()=>(byte)row["replay"];
                var check=new LovePlusLoverFashionCheckContext(source);
                if((bool)row["global_present"])check.Start(0);
                source.PlayerPresent=false; //Old captured mask stays7; a new182 uses missing Player.
                var runtime=new ScenarioRuntime(new ScenarioGameState(),Registry());
                LovePlusFashionFeedbackCheckCommands.Bind(runtime,new LovePlusFashionFeedbackCheckCommands.Inputs
                {ProcessPresent=(bool)row["process"],ProcessOwner=new object(),Context=check});
                var observed=false;
                runtime.NativeCommandExecuted+=(command,result)=>
                {
                    observed=true;
                    Need(result.ReturnValue==(uint)row["result"],"Native return differs before cleanup.");
                    var global=LovePlusLoverFashionCheckContext.CurrentGlobalContext;
                    Need((global!=null)==((uint)row["global_after"]!=0),"Wrong global presence after native.");
                    if(global!=null)
                    {
                        var isNew=(uint)row["global_after"]==0xcb1000;
                        Need(global.Current.SelectableTypes==(byte)row[isNew?"mask_new":"mask_old"],"Wrong captured/global mask after native.");
                        if(!isNew)Need(global.Current.WasConsumed==((byte)row["consumed_old"]!=0),"Consumed flag differs from original.");
                    }
                    if((bool)row["process"])
                        Need((check.Current!=null)==((uint)row["process_child"]!=0),"Process child and global slot were conflated.");
                };
                Run(runtime,(uint)row["id"],row["args"].ToObject<uint[]>());
                Need(observed&&runtime.Status==ScenarioRuntimeStatus.Completed&&runtime.ReturnValue==(uint)row["result"],"Opcode/global/arity differs: "+row+" / "+runtime.Error);
                Need(runtime.RegisteredAsyncCommands.Count==0,"FashionCheck command registered a waiter.");
                LovePlusFashionFeedbackCheckCommands.Retire(runtime);check.End();
            }
        }
        private static void CheckSigned(JObject proof)
        {
            foreach(var row in proof["signed"])
            {
                var source=Sources();var reads=0;
                source.ReadAbilityAxis=axis=>{reads++;return(short)row["axes"][axis];};
                source.CaptureAppearance=girl=>row["field58"].Type==JTokenType.Null?null:
                    new LovePlusLoverFashionCheckAppearance(()=>(short)row["field58"],()=>0x17);
                var check=new LovePlusLoverFashionCheckContext(source);check.Start(0);
                Need(reads==4&&check.Current.SelectableTypes==(byte)row["mask"]&&!check.Current.WasConsumed,"Raw signed16 producer differs from3a51c4.");
                check.End();
            }
        }
        private static void CheckHistory(JObject proof)
        {
            foreach(var row in proof["end"])
            {
                var state=new ScenarioGameState();var history=new LovePlusLoverFashionHistory(state);
                history.InitializeNewSave();var source=Sources();source.History=history;
                source.HistoryPresent=(bool)row["record_present"];source.ReadReplay=()=>(byte)row["replay"];
                source.ReadClock=()=>Clock(2026);
                var check=new LovePlusLoverFashionCheckContext(source);check.Start(0);
                if((bool)row["consumed"])check.Consume(1);
                check.End();check.End();
                Need(history.TryRead(0,out var actual)&&Fields(actual).SequenceEqual(row["clock"].Select(x=>(uint)x)),"Original category4/replay/clock gate mismatch.");
            }
            var game=new ScenarioGameState();var h=new LovePlusLoverFashionHistory(game);h.InitializeNewSave();
            var s=Sources();s.HistoryPresent=true;s.History=h;s.ReadClock=()=>Clock(2030);
            var owner=new LovePlusLoverFashionCheckContext(s);owner.Start(0);owner.Consume(1);
            owner.Start(0);owner.Consume(2);owner.End();
            Need(h.TryRead(0,out var first)&&h.TryRead(1,out var second)&&first.year==2030&&second.year==2030,"Replacement or same-day repeated evaluation was deduplicated.");
            var unknown=new ScenarioGameState();var partial=new LovePlusLoverFashionHistory(unknown);
            s=Sources();s.HistoryPresent=true;s.History=partial;s.ReadClock=()=>Clock(2031);
            owner=new LovePlusLoverFashionCheckContext(s);owner.Start(0);owner.Consume(1);owner.End();
            Need(partial.KnownMask==1&&partial.TryRead(0,out var clock)&&clock.year==2031&&!partial.TryRead(1,out _),"Actual append manufactured old unknown history.");
        }
        private static void CheckSingleton()
        {
            var a=new LovePlusLoverFashionCheckContext(Sources());var b=new LovePlusLoverFashionCheckContext(Sources());
            a.Start(0);b.Start(1);
            Need(ReferenceEquals(LovePlusLoverFashionCheckContext.CurrentGlobalContext,b),"Latest constructor did not publish the global child.");
            a.End();Need(LovePlusLoverFashionCheckContext.CurrentGlobalContext==null&&b.Current!=null,"Older original destructor conditionally preserved a newer global slot.");
            var empty=new LovePlusLoverFashionCheckContext(Sources());
            a.Start(0);empty.End();Need(ReferenceEquals(LovePlusLoverFashionCheckContext.CurrentGlobalContext,a),"No-child End cleared another owner's global.");
            var flags=1u;var field=(short)99;var source=Sources();
            source.CaptureAppearance=girl=>new LovePlusLoverFashionCheckAppearance(()=>field,()=>flags);
            a.End();a=new LovePlusLoverFashionCheckContext(source);a.Start(0);
            flags=0x56;field=-1;
            Need(a.ReadAppearanceFlag(0)==0&&a.ReadAppearanceFlag(1)==1&&a.ReadAppearanceFlag(2)==1&&a.ReadAppearanceFlag(4)==1,"Captured Fashion fields stopped being live.");
            Need(a.ReadAccessoryAppeal()==2,"Global accessory query ignored live field58.");
            a.End();b.End();
        }
        private static void CheckSources()
        {
            var source=Sources(false);var reads=0;source.ReadAbilityAxis=axis=>{reads++;throw new Exception("NULL Player read Ability");};
            source.CaptureAppearance=girl=>new LovePlusLoverFashionCheckAppearance(()=>throw new Exception("NULL Player read field58"),()=>0x17);
            var check=new LovePlusLoverFashionCheckContext(source);check.Start(0);
            Need(reads==0&&check.Current.SelectableTypes==0&&check.ReadAppearanceFlag(4)==1,"NULL Player lost live Fashion fields or read Ability.");
            source.PlayerPresent=null;Need(check.ReadSelectableTypes()==0,"Query eagerly demanded Player presence.");check.End();
            Reject<NotSupportedException>(()=>check.Start(0));check.Abort();
            source=Sources();source.ReadAbilityAxis=axis=>null;check=new LovePlusLoverFashionCheckContext(source);
            Reject<NotSupportedException>(()=>check.Start(0));check.Abort();
            source=Sources();source.CaptureAppearance=girl=>throw new Exception("Invalid girl acquired Fashion");
            check=new LovePlusLoverFashionCheckContext(source);check.Start(uint.MaxValue);
            Need(check.Current.SelectableTypes==3,"Invalid girl incorrectly erased Player-enabled clothing/hair topics.");check.End();
            source=Sources();var physics=0;source.AllocateChild=()=>false;source.PlayerPresent=null;
            source.ResetCharacterPhysics=()=>physics++;check=new LovePlusLoverFashionCheckContext(source);check.Start(0);
            Need(physics==1&&check.Current==null,"Allocation failure skipped182's physical tail or created a child.");
            source=Sources();var old=new LovePlusLoverFashionCheckContext(source);old.Start(0);
            source.AllocateChild=()=>false;source.ResetCharacterPhysics=()=>{Need(old.Current==null,"Physics ran before the old child ended.");physics++;};
            old.Start(0);Need(old.Current==null&&physics==2,"Failed replacement retained the old child.");
            source=Sources();check=new LovePlusLoverFashionCheckContext(source);check.Start(0);
            Reject<InvalidOperationException>(()=>check.RebindSources(Sources()));check.End();check.RebindSources(Sources());check.Start(0);check.End();
        }
        private static void CheckBindingsAndResume()
        {
            var key=new object();var runtime=new ScenarioRuntime(new ScenarioGameState(),Registry());var factories=0;
            LovePlusFashionFeedbackCheckCommands.Bind(runtime,new LovePlusFashionFeedbackCheckCommands.Inputs
            {ProcessPresent=true,ProcessOwner=key,CreateContext=()=>{factories++;return new LovePlusLoverFashionCheckContext(Sources());}});
            Need(LovePlusFashionFeedbackCheckCommands.CurrentForProcess(runtime)==null&&factories==0,"Getter allocated the native child.");
            Run(runtime,183);Need(runtime.ReturnValue==0&&factories==0,"Query allocated FashionCheck.");
            Invoke(runtime,182,0);var check=LovePlusFashionFeedbackCheckCommands.CurrentForProcess(runtime);
            LovePlusFashionFeedbackCheckCommands.BeginAdmittedRoot(runtime);
            Need(check?.Current!=null&&factories==1,"Begin-root destroyed the admitted child.");
            var commands=Registry();ScenarioAsyncTicket ticket=null;
            commands.Register(65000,c=>ScenarioCommandResult.Suspended(ticket=new ScenarioAsyncTicket(ScenarioTicketKind.Timer,1)));
            var waiting=new ScenarioRuntime(new ScenarioGameState(),commands);
            var waitingOwner=new object();var s=Sources();
            LovePlusFashionFeedbackCheckCommands.Bind(waiting,new LovePlusFashionFeedbackCheckCommands.Inputs
            {ProcessPresent=true,ProcessOwner=waitingOwner,Context=new LovePlusLoverFashionCheckContext(s)});
            waiting.Start(Object(new[]{Call(182,0,0),Call(65000,10),Call(183,20)},20));
            var held=LovePlusFashionFeedbackCheckCommands.CurrentForProcess(waiting);
            Need(waiting.Status==ScenarioRuntimeStatus.Suspended&&held.Current.SelectableTypes==7,"Wait did not retain the live check.");
            waiting.Resume(ticket,0);Need(waiting.Status==ScenarioRuntimeStatus.Completed&&held.Current==null&&waiting.ReturnValue==7,"Resume changed the result or root completion retained FashionCheck.");
            LovePlusFashionFeedbackCheckCommands.EndRoot(waiting);LovePlusFashionFeedbackCheckCommands.Retire(waiting);
            //Replacing a completed binding makes its old VM unable to consume
            //or clear the new check, despite the shared original Process key.
            LovePlusFashionFeedbackCheckCommands.EndRoot(runtime);
            var next=new ScenarioRuntime(new ScenarioGameState(),Registry());
            LovePlusFashionFeedbackCheckCommands.Bind(next,new LovePlusFashionFeedbackCheckCommands.Inputs
            {ProcessPresent=true,ProcessOwner=key,CreateContext=()=>new LovePlusLoverFashionCheckContext(Sources())});
            Invoke(next,182,0);var actual=LovePlusFashionFeedbackCheckCommands.CurrentForProcess(next);
            Run(runtime,184,1);Need(runtime.Status==ScenarioRuntimeStatus.Faulted&&actual.Current.SelectableTypes==7,"Old VM consumed a later Process binding.");
            LovePlusFashionFeedbackCheckCommands.EndRoot(runtime);Need(ReferenceEquals(LovePlusLoverFashionCheckContext.CurrentGlobalContext,actual),"Old root cleanup cleared the new binding.");
            LovePlusFashionFeedbackCheckCommands.RetireProcess(key);
            Reject<InvalidOperationException>(()=>LovePlusFashionFeedbackCheckCommands.Bind(new ScenarioRuntime(new ScenarioGameState(),Registry()),
                new LovePlusFashionFeedbackCheckCommands.Inputs{ProcessPresent=true,ProcessOwner=key}));
            //Normal End reports unknown source; abort then clears without
            //retrying a writer or demanding a retired validation callback.
            var failState=new ScenarioGameState();var source=Sources();source.ReadReplay=()=>null;
            var faultCheck=new LovePlusLoverFashionCheckContext(source);var faultVm=new ScenarioRuntime(failState,Registry());
            LovePlusFashionFeedbackCheckCommands.Bind(faultVm,new LovePlusFashionFeedbackCheckCommands.Inputs
            {ProcessPresent=true,ProcessOwner=new object(),Context=faultCheck});
            Invoke(faultVm,182,0);Invoke(faultVm,184,1);
            Reject<NotSupportedException>(()=>LovePlusFashionFeedbackCheckCommands.EndRoot(faultVm));
            source.Validate=()=>throw new InvalidOperationException("Retired sources");
            LovePlusFashionFeedbackCheckCommands.AbortRoot(faultVm);LovePlusFashionFeedbackCheckCommands.AbortRoot(faultVm);
            Need(faultCheck.Current==null&&LovePlusLoverFashionCheckContext.CurrentGlobalContext==null&&
                !failState.TryReadNativeValue(LovePlusLoverFashionHistory.KnownMaskKey,out _),"Abort retried unknown history or manufactured a timestamp.");
            //Binding data must not remove an already installed archive wrapper.
            var wrappers=0;commands=Registry();commands.TryGetHandler(183,out var handler);
            commands.Register(183,c=>{wrappers++;return handler(c);},replace:true);
            var wrapped=new ScenarioRuntime(new ScenarioGameState(),commands);
            LovePlusFashionFeedbackCheckCommands.Bind(wrapped,new LovePlusFashionFeedbackCheckCommands.Inputs{ProcessPresent=false});
            Run(wrapped,183);Need(wrappers==1&&wrapped.ReturnValue==0,"Bind replaced the existing archive wrapper.");
            LovePlusFashionFeedbackCheckCommands.Retire(wrapped);
        }
        //Unity-only actual controller/solver regression. The CPU RunChecks
        //does not instantiate GameObjects or execute this method.
        public static void RunNativePartResetFromCommandLine()=>Debug.Log(
            "FASHION_FEEDBACK_NATIVE_PART_RESET_PASS checks="+RunNativePartResetChecks());
        public static int RunNativePartResetChecks()
        {
            var count=0;
            Action<bool,string> require=(ok,message)=>{count++;if(!ok)throw new InvalidOperationException(message);};
            const System.Reflection.BindingFlags members=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var host=new GameObject("FashionCheck actual native part2 reset");host.SetActive(false);
            try
            {
                var controller=host.AddComponent<LovePlus.Models.LovePlusNativePhysicsController>();
                var type=typeof(LovePlus.Models.LovePlusNativePhysicsController);
                var boundType=type.GetNestedType("BoundGroup",System.Reflection.BindingFlags.NonPublic);
                var groups=(System.Collections.IList)type.GetField("groups",members).GetValue(controller);
                var reset=type.GetField("reset",members);reset.SetValue(controller,false);
                var solvers=new Dictionary<int,LovePlus.Models.LovePlusNativePhysicsSolver>();
                var expected=new Dictionary<int,Vector3[]>();var disturbed=new Dictionary<int,Vector3[]>();
                foreach(var part in new[]{0,2,3,8})
                {
                    var bones=new Transform[2];
                    for(var index=0;index<2;index++)
                    {
                        bones[index]=new GameObject("part"+part+"_bone"+index).transform;
                        bones[index].SetParent(host.transform,false);bones[index].localPosition=new Vector3(part+1+index,2+index,3);
                    }
                    var definition=new LovePlus.Models.LovePlusPhysicsGroup
                    {
                        part=part,source="explicit native part fixture",
                        bones=new[]{new LovePlus.Models.LovePlusPhysicsBone{id=0},new LovePlus.Models.LovePlusPhysicsBone{id=1}},
                        springs=new[]{new LovePlus.Models.LovePlusPhysicsSpring{a=0,b=1}},
                        spheres=Array.Empty<LovePlus.Models.LovePlusPhysicsCollider>(),capsules=Array.Empty<LovePlus.Models.LovePlusPhysicsCollider>()
                    };
                    var solver=new LovePlus.Models.LovePlusNativePhysicsSolver(definition,new[]{Vector3.zero,Vector3.right*2});
                    var displaced=new[]{new Vector3(900+part,800,700),new Vector3(600+part,500,400)};
                    Array.Copy(displaced,solver.Positions,2);
                    foreach(var field in new[]{"previous","velocity","increment","acceleration"})
                    {
                        var values=(Vector3[])typeof(LovePlus.Models.LovePlusNativePhysicsSolver).GetField(field,members).GetValue(solver);
                        for(var index=0;index<values.Length;index++)values[index]=Vector3.one*(11+part);
                    }
                    var bound=Activator.CreateInstance(boundType,true);
                    Action<string,object> set=(name,value)=>boundType.GetField(name).SetValue(bound,value);
                    set("Definition",definition);set("Bones",bones);set("Spheres",Array.Empty<Transform>());
                    set("Capsules",Array.Empty<Transform[]>());set("Solver",solver);set("Targets",new Vector3[2]);
                    set("SphereTargets",Array.Empty<Vector3>());set("CapsuleTargets",Array.Empty<Vector3[]>());
                    groups.Add(bound);solvers[part]=solver;disturbed[part]=displaced;
                    expected[part]=bones.Select(bone=>{var local=bone.localPosition*100f;return new Vector3(-local.x,local.y,local.z);}).ToArray();
                }
                controller.ResetNativePart(2);
                foreach(var part in new[]{0,2,3,8})
                {
                    var solver=solvers[part];var positions=part==2?expected[part]:disturbed[part];
                    for(var index=0;index<2;index++)
                    {
                        require(solver.Positions[index]==positions[index],"ResetNativePart touched another original part or did not reset part2.");
                        var previous=(Vector3[])typeof(LovePlus.Models.LovePlusNativePhysicsSolver).GetField("previous",members).GetValue(solver);
                        require(previous[index]==(part==2?expected[part][index]:Vector3.one*(11+part)),"Reset changed another part's previous pose.");
                    }
                    foreach(var field in new[]{"velocity","increment","acceleration"})
                    {
                        var values=(Vector3[])typeof(LovePlus.Models.LovePlusNativePhysicsSolver).GetField(field,members).GetValue(solver);
                        require(values.All(value=>value==(part==2?Vector3.zero:Vector3.one*(11+part))),"Part-specific reset changed an unrelated solver motion history.");
                    }
                    var length=(float[])typeof(LovePlus.Models.LovePlusNativePhysicsSolver).GetField("lengths",members).GetValue(solver);
                    require(length[0]==2,"Part reset recreated the solver or changed binding spring rest lengths.");
                }
                require(!(bool)reset.GetValue(controller),"Part reset scheduled an entire-character global reset.");
                foreach(var part in new[]{0,2,3,8})Array.Copy(disturbed[part],solvers[part].Positions,2);
                controller.ResetNativePart(8);controller.ResetNativePart(-1);controller.ResetNativePart(int.MaxValue);
                foreach(var part in new[]{0,2,3,8})
                    require(solvers[part].Positions.SequenceEqual(disturbed[part]),"Invalid native part index was reset or treated as a mask.");
                require(!(bool)reset.GetValue(controller),"Invalid part changed the global reset state.");
            }
            finally{UnityEngine.Object.DestroyImmediate(host);}
            return count;
        }
        private static LovePlusLoverDateStageRules.Clock Clock(uint year)=>new LovePlusLoverDateStageRules.Clock
        {year=year,month=11,day=17,weekday=2,hour=8,minute=9,second=10,millisecond=111};
        private static uint[] Fields(LovePlusLoverDateStageRules.Clock c)=>new uint[]{c.year,c.month,c.day,c.weekday,c.hour,c.minute,c.second,c.millisecond};
        private static ScenarioOperation Call(uint id,int offset,params uint[] args)=>new ScenarioOperation
        {op="call_native",function_id=id,argument_count=args.Length,source_offsets=new[]{offset,offset+1},
            arguments=args.Select((word,index)=>new ScenarioArgument{push_index=index,value=new ScenarioExpression{kind="constant",value=word}}).ToArray()};
        private static ScenarioObjectIr Object(ScenarioOperation[] calls,int resultOffset)
        {
            var value=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=resultOffset};
            return new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock
            {label="main",operations=calls,state_out=new ScenarioBlockState{accumulator=value,condition_flag=new ScenarioExpression{kind="constant",value=0}},
                terminator=new ScenarioTerminator{op="return",value=value}}}};
        }
        //Component-only dispatch keeps a Process live without pretending a
        //completed root still owns children. Actual VM/wait/END is tested above.
        private static ScenarioCommandResult Invoke(ScenarioRuntime runtime,uint id,params uint[] args)
        {
            var constructor=typeof(NativeCommandContext).GetConstructors(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Single();
            var command=(NativeCommandContext)constructor.Invoke(new object[]{runtime,Call(id,0,args),args});
            return LovePlusFashionFeedbackCheckCommands.Execute(command);
        }
        private static void Run(ScenarioRuntime runtime,uint id,params uint[] args)=>runtime.Start(Object(new[]{Call(id,0,args)},0));
        private static void Need(bool value,string message){checks++;if(!value)throw new InvalidOperationException(message);}
        private static void Reject<T>(Action action)where T:Exception
        {checks++;try{action();}catch(T){return;}throw new InvalidOperationException("Expected original unknown/retired boundary: "+typeof(T).Name);}
    }
}
