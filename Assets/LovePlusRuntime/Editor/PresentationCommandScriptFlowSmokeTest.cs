using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    //Actual formal entry/CFG with captured parent inputs. Actor/audio/resource
    //completion and unrelated nested roots are explicit service boundaries.
    //No reviewed handler or its result is replaced; graphics are tested apart.
    public static class PresentationCommandScriptFlowSmokeTest
    {
        private static readonly long[] Targets={28,520,593,657,954,1037,1057,1077,1080,1110};
        private static readonly string[] Girls={"t","k","a"};
        private static int checks,cases;
        public static void RunFromCommandLine()
        {
            checks=cases=0;
            var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var raw=File.ReadAllBytes(Path.Combine(root,"tools/data/presentation_command_formal_flow.json"));
            Need(Sha(raw)=="a946161c7d921ef02caa19aa263a2276b216e10fd25e3d2818fb4570d5735f9e","Formal presentation evidence changed.");
            var proof=JObject.Parse(System.Text.Encoding.UTF8.GetString(raw));
            Need((string)proof["schema"]=="loveplus-presentation-command-formal-flow-v1"&&(int)proof["verified_scripts"]==577&&
                Sha(File.ReadAllBytes(Path.Combine(root,"extracted/partition0/exefs/code.bin")))==(string)proof["code_sha256"],"Original input changed.");
            var content=Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT")??Path.Combine(root,"build/LovePlusContentFull/v1");
            var catalog=File.ReadAllBytes(Path.Combine(content,"catalog.json"));Need(Sha(catalog)==(string)proof["catalog_sha256"],"Formal content catalog changed.");
            var declarations=JObject.Parse(System.Text.Encoding.UTF8.GetString(catalog))["packages"].SelectMany(p=>p["files"]).ToDictionary(f=>(string)f["path"]);
            var docs=new Dictionary<string,ScenarioIrDocument>();
            foreach(var row in proof["sources"])
            {
                var name=(string)row["script"];var original=Path.Combine(root,"extracted/partition0/romfs/script/bin/script",name);
                Need((bool)row["original_ir_equal"]&&Sha(File.ReadAllBytes(original+".sbin2"))==(string)row["sbin"]&&Sha(File.ReadAllBytes(original+".dbin2"))==(string)row["dbin"],"Original bank changed:"+name);
                var relative="scenarios/script/"+name+".scenario.json.gz";var bytes=File.ReadAllBytes(Path.Combine(content,relative));
                Need(Sha(bytes)==(string)row["ir"]&&(string)declarations[relative]["sha256"]==(string)row["ir"]&&bytes.Length==(int)declarations[relative]["size"],"Export/catalog mismatch:"+name);
                using var memory=new MemoryStream(bytes);using var gzip=new GZipStream(memory,CompressionMode.Decompress);using var reader=new StreamReader(gzip);
                var doc=ScenarioIrDocument.FromJson(reader.ReadToEnd());Need(doc.source.Replace('\\','/').EndsWith("/script/"+name+".sbin2",StringComparison.Ordinal),"Non-retail input.");docs.Add(name,doc);
            }
            foreach(var row in (JObject)proof["scene_data"])Need(Sha(File.ReadAllBytes(Path.Combine(content,row.Key)))==(string)row.Value,"SceneData source changed.");
            var scenes=new SceneDataPresentationCatalog();
            using(var pack=new SceneDataPackReader(File.ReadAllText(Path.Combine(content,"scene-data/scene_data_index_v1.json")),Path.Combine(content,"scene-data/loveplus_scene_data_v1.pack")))
                foreach(var doc in docs)scenes.Add(doc.Value,pack.ReadScene("lp2:script:"+doc.Key));
            Need(proof["sites"].Count()==71&&proof["counts"].Count()==10,"Formal71/10 scope changed.");
            foreach(var row in proof["sites"])
            {
                var obj=docs[(string)row["script"]].RequireObject((int)row["object"]);
                var op=obj.blocks.SelectMany(b=>b.operations).Single(o=>o.op=="call_native"&&o.source_offsets[0]==(int)row["offset"]);
                Need(op.function_id==(long)row["native"]&&op.argument_count==row["arguments"].Count(),"Original target operation changed.");
            }
            Need(proof["sites"].Count(r=>!r["selectors"].Any())==2,"Unreachable t999 boundaries changed.");
            var coverage=new HashSet<string>();var failures=new List<Exception>();
            void Route(string name,int index,int selector,int girl,long target,int hits=1,int choice=1,int lcd=0)
            {
                try{using var fixture=new Fixture(docs,scenes,proof,name,index,girl,target,hits,choice,lcd);fixture.Run(selector,coverage);}
                catch(Exception error){var wrapped=new InvalidOperationException($"Formal presentation route {name}/{index} selector={selector} target={target} choice={choice} lcd={lcd}",error);failures.Add(wrapped);Debug.LogException(wrapped);}
            }
            for(var girl=0;girl<3;girl++)
            {
                var prefix=Girls[girl];Route(prefix+"072",382,0,girl,28);
                foreach(var obj in new[]{0,10,11})Route(prefix+"954",obj,0,girl,28);
                foreach(var obj in new[]{52,54})Route(prefix+"912",obj,0,girl,520);
                foreach(var choice in new[]{1,2})Route(prefix+"970",31,4,girl,657,choice:choice);
                Route("p971",25,22,girl,1037);
                Route(prefix+"972",0,5,girl,1110,2);Route(prefix+"973",0,1,girl,1110,2);
                for(var obj=0;obj<3;obj++)foreach(var lcd in new[]{0,1,2})Route(prefix+"950",obj,1,girl,1057,lcd:lcd);
                foreach(var selector in new[]{175,185})Route("p970",1,selector,girl,1080,2);
            }
            Route("a009",60,0,2,593);Route("t085",59,0,0,593,2);
            for(var obj=0;obj<6;obj++)Route("p086",obj,0,0,1077);
            if(failures.Count!=0)throw new AggregateException("Formal presentation routes failed; passed="+cases,failures);
            var reached=proof["sites"].Where(r=>coverage.Contains(Site((string)r["script"],(int)r["object"],(int)r["offset"]))).Select(r=>(long)r["native"]).ToHashSet();
            Need(Targets.All(reached.Contains),"Not all ten actual handlers were reached.");
            Debug.Log($"LOVEPLUS_PRESENTATION_FORMAL_PASS checks={checks} cases={cases} executed_sites={coverage.Count} static=71 banks=29; original-CFG/SceneData/choice/timer; captured-parent-inputs/unrelated-terminal-services=1 natural=0 graphics=separate device=0");
        }
        private sealed class Fixture:IDisposable,IScenarioScriptResolver,IScenarioPresentationSink
        {
            private readonly ScenarioScriptCatalog scripts=new ScenarioScriptCatalog();private readonly ScenarioRuntime vm;
            private readonly ScenarioGameState state=new ScenarioGameState();private readonly string name;private readonly int index,girl,choice,lcd,hits;
            private readonly long stop;private readonly Dictionary<ulong,string> names;
            private readonly CameraPresentationCommandSmokeTest.CameraSink camera=new CameraPresentationCommandSmokeTest.CameraSink();
            private readonly LovePlusMessageControlState message=new LovePlusMessageControlState();
            private readonly LovePlusScriptTextBank bank=new LovePlusScriptTextBank();private readonly LovePlusLoverDateTextScope textScope;
            private readonly LovePlusLoverFoodManagerState food;private readonly LovePlusPhotographySession photo;
            private readonly List<string> trace=new List<string>();private readonly HashSet<string> sites=new HashSet<string>();
            private readonly List<string> actualLines=new List<string>(),expectedLines=new List<string>();private bool disposed;private int targetHits,menuResponses;
            public Fixture(Dictionary<string,ScenarioIrDocument> docs,SceneDataPresentationCatalog scenes,JObject proof,string name,int index,int girl,long stop,int hits,int choice,int lcd)
            {
                this.name=name;this.index=index;this.girl=girl;this.stop=stop;this.hits=hits;this.choice=choice;this.lcd=lcd;
                names=docs.SelectMany(d=>d.Value.objects.Select(o=>(o.route.Key,Name:d.Key))).ToDictionary(x=>x.Key,x=>x.Name);
                foreach(var doc in docs)foreach(var obj in doc.Value.objects)scripts.Add(doc.Key==name&&obj.index==index||doc.Key=="p004"||doc.Key=="p065"?obj:Terminal(obj));
                foreach(var group in proof["calls"].Where(r=>(string)r["script"]==name&&(int)r["object"]==index).GroupBy(r=>((ulong)(uint)r["high"]<<32)|(uint)r["low"]))
                {
                    var r=group.First();var high=(uint)r["high"];var low=(uint)r["low"];if(scripts.TryResolve(high,low,out _))continue;
                    var terminal=Terminal(new ScenarioObjectIr{index=(int)r["target_object"],route=new ScenarioDispatchRoute{dispatch_route_high=high,dispatch_route_low=low},entry_points=group.Select(e=>(int)e["selector"]).Distinct().Select(s=>new ScenarioEntryPoint{selector=s,target="end"}).ToArray()});
                    scripts.Add(terminal);names.Add(terminal.route.Key,"terminal:"+(string)r["target_script"]);
                }
                state.BindRandomStream(new ScenarioRandomStream(28));LovePlusCameraWork.InitializeNewPlayer(state);LovePlusLoverSharedStock.InitializeNewPlayer(state);
                var payload=new byte[LovePlusDownloadedSpotEventState.SourceSize];Array.Copy(BitConverter.GetBytes(6),0,payload,0x1e4,4);
                var spots=new short[]{201,203,204,306,402,403};for(var i=0;i<6;i++){Array.Copy(BitConverter.GetBytes(spots[i]),0,payload,0x1e8+i*4,2);payload[0x1ea+i*4]=(byte)(i+1);}
                new LovePlusDownloadedSpotEventState(state).ImportOriginalSource(payload);
                var commands=LovePlusNativeCommands.CreateDefault(this,camera:camera,sceneDataCatalog:scenes,createAllWaitTicket:()=>null);
                vm=new ScenarioRuntime(state,commands,new SceneDataPresentationDispatchHandler(scenes,this),this){RejectGenericPortableCommands=true,LoverScriptProcess=new LovePlusLoverScriptProcessState()};
                vm.BindScriptInputs(new DateTime(2026,11,14,12,0,0),new LovePlusPlayerProfile("男","主","かい","めい",3,14));
                var catalog=LovePlusFriendMailTextCatalog.LoadFromResources();textScope=new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(new LovePlusDialogueProfile("男","主","男主","候补","僕","彼女","愛花","寧々","凛子")),catalog,bank);
                var hardware=new LovePlusHardwarePositionState();hardware.Initialize();if(lcd==1)hardware.ObserveDefault(1);
                message.SetSkipEnabled(false);
                LovePlusPresentationControlCommands.Bind(vm,new LovePlusPresentationControlCommands.Inputs{MessagePresent=true,Message=message,HardwarePosition=hardware,
                    StaffRoll=()=>lcd==2?new LovePlusStaffRollLcdObservation(true,1):new LovePlusStaffRollLcdObservation(false),TextPresent=true,SetText=textScope.SetNativeSlot,ResolveText=catalog.Resolve,Validate=Validate});
                LovePlusGirlsRoomQueryCommands.Bind(vm,new LovePlusGirlsRoomQueryCommands.Inputs{SharedMapPresent=true,SharedMapState=state,Validate=Validate});
                LovePlusReviewedStateQueryCommands.Bind(vm,new LovePlusReviewedStateQueryCommands.Inputs{ProcessPresent=true,Validate=Validate});
                LovePlusScriptRandomCommands.Bind(vm,new LovePlusScriptRandomCommands.Inputs{Validate=Validate});
                //Retained76..80 read/write this fixture's actual Bit/U8 banks.
                //TIME and statistics remain unobserved: those commands are not
                //part of the retained parent-prefix endpoints below.
                LovePlusSharedFlagCommands.Bind(vm,new LovePlusSharedFlagCommands.Inputs
                {BitOwnerPresent=true,U8OwnerPresent=true,BitState=state,U8State=state,Validate=Validate});
                LovePlusCameraPresentationCommands.Bind(vm,new LovePlusCameraPresentationCommands.Inputs{ProcessOwner=vm.LoverScriptProcess,CameraAxis=()=>girl,Validate=Validate});
                photo=new LovePlusPhotographySession(state);photo.InitializeSceneFilm();LovePlusCameraPresentationCommands.BindPhotography(vm,()=>photo,()=>{photo.Create();return photo;},Validate);
                food=ScriptRandomAndFoodOffsetCommandSmokeTest.FreshFood((uint)girl);food.SetFoodsetTransform(2,9,4,10,20,30);
                var scene=new LovePlusFoodTableOffsetCommands.Scene();scene.ObserveFoodDraw(food);
                LovePlusFoodTableOffsetCommands.Bind(vm,new LovePlusFoodTableOffsetCommands.Inputs{FoodDraw=()=>food,CurrentGirl=()=>(uint)girl,PublishCurrentGirl=scene.PublishCurrentGirl,Validate=Validate});
                //Only non-target actor/audio/resource/menu endpoints. Keep actual
                //RNG/flags/camera selection/timers and every reviewed command.
                var keep=Targets.Concat(new long[]{1,2,5,26,27,29,76,77,78,79,80,82,519}).ToHashSet();
                foreach(var native in docs.Values.SelectMany(d=>d.objects).SelectMany(o=>o.blocks).SelectMany(b=>b.operations).Where(o=>o.op=="call_native").Select(o=>o.function_id).Distinct().Where(n=>!keep.Contains(n)))
                    commands.Register((uint)native,c=>ScenarioCommandResult.Completed((uint)c.Arguments.Count),replace:true);
                commands.Register(90,_=>ScenarioCommandResult.Completed((uint)girl),replace:true); //Captured parent heroine.
                foreach(var id in new uint[]{949,950})commands.Register(id,_=>ScenarioCommandResult.Completed(1),replace:true); //Omitted camera-task completion input.
                commands.Register(6,c=>{trace.Add("fade:"+string.Join(",",c.Arguments));return ScenarioCommandResult.Completed((uint)c.Arguments.Count);},replace:true);
                commands.CompatibilityFallbackApplied+=(_,f)=>throw new InvalidOperationException("Unexpected fallback:"+f.FunctionId);
                vm.OperationExecuting+=o=>
                {
                    //A single choice_option can be the original menu prompt
                    //page; only grouped records are shown as selectable options.
                    if(o.op=="dispatch_id")
                        expectedLines.Add(scenes.RequireDispatchBinding(vm.CurrentScenarioObject).Resolve(o).Records.Single().id);
                };
                vm.NativeCommandExecuted+=(c,r)=>
                {
                    var n=c.Operation.function_id;if(!Targets.Contains(n))return;
                    sites.Add(Site(names[vm.CurrentScenarioObject.route.Key],vm.ObjectIndex,c.Operation.source_offsets[0]));trace.Add(n+"("+string.Join(",",c.Arguments)+")="+r.ReturnValue);
                    Need(!r.IsSuspended&&r.ReturnValue==(n==1057?(lcd==0?0u:1u):(uint)c.Arguments.Count),"Original result/arity changed:"+trace.Last());
                    if(n==520)Need(message.SkipEnabled,"Original520(1) did not enable this Message.");
                    if(n==28)Need(camera.DirectChanges>0,"Original group did not use direct camera path.");
                    if(n==593)Need(camera.Jumps>0,"Original jump did not reach camera.");
                    if(n==657)Need(LovePlusScriptRandomCommands.ReadOverride(vm)==(choice==1?uint.MaxValue:0u),"Original choice did not write its actual fixed/default random value.");
                    if(n==954)Need(photo.Capacity==1&&photo.Remaining==1,"Original festival did not set single-shot film.");
                    if(n==1037)Need(photo.IsCreated&&photo.Capacity==5&&photo.Remaining==5,"Original festival did not restore its same camera/old remaining.");
                    if(n==1077){var count=(int)c.RequireLastArgument()-64;Need(bank.TryRead(32,out var v)&&v==catalog.Resolve(0x100,count)+catalog.Resolve(0x100,29),"Original headcount did not feed the shared text bank.");}
                    if(n==1080){var expected=c.RequireLastArgument()!=0?0:girl==1?-3.5f:girl==2?4:0;Need(Math.Abs(food.FoodsetPosition[1]-expected)<.0001f&&food.FoodsetRotation.All(v=>v==0),"Original table offset did not reach actual Foodset TRS.");}
                    if(n==1110)Need(photo.ExitControlRestricted==(c.RequireLastArgument()!=0),"Original photo return control state differs.");
                    if(n==stop)targetHits++;
                };
                vm.Debugger.PauseOnEntry=true;
            }
            public void Run(int selector,HashSet<string> coverage)
            {
                var status=vm.Start(scriptsObject(),selector);var steps=0;
                while(targetHits<hits&&steps++<30000)
                {
                    if(status==ScenarioRuntimeStatus.DebugPaused)status=vm.ResumeDebug(ScenarioDebugRunMode.StepOperation);
                    else if(status==ScenarioRuntimeStatus.Suspended)
                    {
                        var ticket=vm.PendingTicket;Need(ticket!=null,"Original wait lost its ticket.");
                        if(ticket.Kind==ScenarioTicketKind.Choice)
                        {
                            //970/31 first selects the random-settings category,
                            //then chooses default or fixed0 from its second menu.
                            var response=stop==657&&menuResponses++==0?1:choice;
                            Need(response>0&&response<=ticket.Payload,"Captured menu response outside original options.");
                            status=vm.Resume(ticket,(uint)response);
                        }
                        else if(ticket.Kind==ScenarioTicketKind.Dialogue||ticket.Kind==ScenarioTicketKind.Timer)status=vm.Resume(ticket,0);
                        else throw new InvalidOperationException("Unproved component endpoint:"+ticket.Kind);
                    }
                    else break;
                }
                Need(targetHits==hits,"Original prefix did not reach declared target boundary: status="+status+" error="+vm.Error+" trace="+string.Join(";",trace));
                if(stop==1057)
                {
                    while(status==ScenarioRuntimeStatus.DebugPaused&&steps++<30000)status=vm.ResumeDebug(ScenarioDebugRunMode.StepOperation);
                    Need(status==ScenarioRuntimeStatus.Completed&&trace.Any(t=>t=="fade:"+(lcd==0?"9":"11")+",2311"),"Original LCD did not choose its actual fade endpoint.");
                }
                Need(actualLines.SequenceEqual(expectedLines),"Original SceneData page order differs.");foreach(var s in sites)coverage.Add(s);cases++;
            }
            private ScenarioObjectIr scriptsObject(){var key=names.Single(p=>p.Value==name&&scripts.TryResolve((uint)(p.Key>>32),(uint)p.Key,out var o)&&o.index==index).Key;scripts.TryResolve((uint)(key>>32),(uint)key,out var obj);return obj;}
            private void Validate(){if(disposed)throw new ObjectDisposedException("Formal presentation owner");}
            public bool TryResolve(uint high,uint low,out ScenarioObjectIr obj)=>scripts.TryResolve(high,low,out obj);
            public void ShowDialogue(SceneDialogueLine line){Need(!string.IsNullOrWhiteSpace(line.Text),"Original SceneData line empty.");actualLines.Add(line.RecordId);}
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> values){Need(values.Count>0,"Original choice empty.");}
            public void PlayVoice(uint v){}public void PlayMotion(uint v,bool q){}public void SetFace(uint v,bool q){}public void SetBackground(uint v){}
            public void Dispose(){disposed=true;textScope.Dispose();bank.Dispose();message.Dispose();food.Dispose();if(vm.Status is ScenarioRuntimeStatus.DebugPaused or ScenarioRuntimeStatus.Suspended)vm.ReportExternalFailure(new OperationCanceledException("Declared original prefix boundary"));}
        }
        private static ScenarioObjectIr Terminal(ScenarioObjectIr source)=>new ScenarioObjectIr{index=source.index,route=source.route,entry_points=source.entry_points.Select(e=>new ScenarioEntryPoint{selector=e.selector,target="end"}).ToArray(),blocks=new[]{new ScenarioBasicBlock{label="end",operations=Array.Empty<ScenarioOperation>(),state_out=new ScenarioBlockState{accumulator=Constant(0),condition_flag=Constant(0)},terminator=new ScenarioTerminator{op="return",value=Constant(0)}}}};
        private static ScenarioExpression Constant(uint v)=>new ScenarioExpression{kind="constant",value=v};
        private static string Site(string n,int i,int o)=>n+":"+i+":"+o;
        private static string Sha(byte[] data){using var s=SHA256.Create();return string.Concat(s.ComputeHash(data).Select(b=>b.ToString("x2")));}
        private static void Need(bool value,string detail){checks++;if(!value)throw new InvalidOperationException(detail);}
    }
}
