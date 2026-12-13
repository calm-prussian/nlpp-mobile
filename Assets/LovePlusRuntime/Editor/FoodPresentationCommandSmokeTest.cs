using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    //Exercises production default/Manager registration through real VM calls.
    //Original arithmetic/model matrices are covered by the three companion
    //native-backed suites; these checks cover request and owner integration.
    public static class FoodPresentationCommandSmokeTest
    {
        private static int checks;
        private static readonly int[] ids = { 564,565,567,568,569,572,573,582,623,624,625,697,700,741,742,743,753,754 };
        private static readonly uint[] keys = { 0xb6fa3d11,0xb13d7c9b,0x5135b61b,0x138e5521,0x08abcef8,0x846c2350,0x4ec036ab,0x8bd11494 };
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            Defaults(); QueriesAndPlayer(); MissingLoadReceivers(); RequestStateFailure(); RetiredRegistration();
            return "LOVEPLUS_FOOD_PRESENTATION_COMMAND_PASS checks="+checks+
                " 18-real-defaults/arity/KVS-dirty-preserve/zero-arg-Player/initialized-native1/retired-VM; UI=existing device=0";
        }

        private static ScenarioRuntime Vm(NativeCommandRegistry registry) => new(new ScenarioGameState(), registry)
            { RejectGenericPortableCommands = true };

        private static void Defaults()
        {
            foreach (var id in ids)
            for (var count = 0; count <= 7; count++)
            {
                var registry = LovePlusNativeCommands.CreateDefault(null); var vm = Vm(registry);
                LovePlusFoodDrawCommands.Bind(vm,new LovePlusFoodDrawCommands.Inputs
                    { ManagerPresent=false,FoodChildPresent=false,ReadPlayerGirl=()=>0 });
                foreach(var key in keys) { vm.ProcessKvs.Register(key);vm.ProcessKvs.Publish(key,77); }
                var rng=vm.GameState.CaptureRandomState();
                var result=Query(vm,id,Enumerable.Repeat(1u,count).ToArray());
                Need(result==(id==567 || id==568 && count==1 ? 77u : (uint)count),"Absent receiver changed original return: "+id+"/"+count);
                Need(vm.GameState.CaptureRandomState().SequenceEqual(rng),"Absent receiver consumed RNG.");
                if(id==565) Need(keys.All(vm.ProcessKvs.ContainsKey),"565 without global removed keys.");
            }
            foreach(var id in new[]{572,582,623,624,625,697,700,741,742,743,753,754})
            {
                var registry=LovePlusNativeCommands.CreateDefault(null);var vm=Vm(registry);
                LovePlusFoodDrawCommands.Bind(vm,new LovePlusFoodDrawCommands.Inputs
                    {ProcessPresent=false,ManagerPresent=null,FoodChildPresent=null,ProcessKvsPresent=null});
                var args=id==700?new uint[6]:id==582||id==754?new uint[3]:id==741||id==753?new uint[2]:new uint[1];
                Need(Query(vm,id,args)==args.Length,"Original absent Process did not short-circuit: "+id);
            }
        }

        private static void QueriesAndPlayer()
        {
            var registry=LovePlusNativeCommands.CreateDefault(null);var vm=Vm(registry);uint actualGirl=0;var reads=0;
            using(var manager=new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(),0,
                m=>m.CompleteInitialLoad(m.PendingTicket),m=>m.CompleteFoodsetPresentation(m.PendingTicket),()=>{}))
            {
                manager.Configure(registry,vm); manager.ReceiveTableOffsetGirl(0);
                LovePlusFoodDrawCommands.TryGetBoundInputs(vm,out var input);
                input.ReadPlayerGirl=()=>{reads++;return actualGirl;};
                Query(vm,564,2);Need(reads==0,"Explicit564 queried Player.");
                Query(vm,564);Need(reads==1,"Zero564 did not reread Player.");
                Query(vm,569,1);
                Need(manager.Dishes.SelectMany(d=>d.Parts).Select(p=>p.ModelId).SequenceEqual(
                    LovePlusLoverFoodManagerData.Create(1,0,LovePlusLoverItemInventory.CreateNew()).SelectMany(d=>d.Parts).Select(p=>p.ModelId)),
                    "Zero564 retained the preceding explicit girl.");
                actualGirl=1;Query(vm,564);Query(vm,569,1);Need(reads==2,"Player getter was cached.");
                Need(manager.Dishes.SelectMany(d=>d.Parts).Select(p=>p.ModelId).SequenceEqual(
                    LovePlusLoverFoodManagerData.Create(1,1,LovePlusLoverItemInventory.CreateNew()).SelectMany(d=>d.Parts).Select(p=>p.ModelId)),
                    "Changed Player did not reach real food model selection.");
                Query(vm,572,1,0);Query(vm,573,0);
                Need(vm.ProcessKvs.Read(0x846c2350)==manager.ReadRemainingPieces(0) &&
                    vm.ProcessKvs.TryReadPending(0x846c2350,out var dirty)&&!dirty,"573 did not publish real remaining count.");
                manager.TemporaryRequested+=()=>{};
                Query(vm,623,2,0,1);var pending=manager.PendingTicket;
                Need(vm.RegisteredAsyncCommands.Count==0 && manager.CompleteTemporaryPresentation(pending),"623 invented native wait or lost ticket.");
                Query(vm,573,uint.MaxValue);var retained=vm.ProcessKvs.Read(0x846c2350);
                Need(retained>0,"Original temporary producer did not create portions.");
                Query(vm,623,0);Query(vm,573,uint.MaxValue);
                Need(vm.ProcessKvs.Read(0x846c2350)==retained && manager.TemporaryFood==null,"623 release reset retained count.");
                input.FoodChildPresent=false;vm.ProcessKvs.Publish(0x846c2350,77);Query(vm,573,0);
                Need(vm.ProcessKvs.Read(0x846c2350)==77 && vm.ProcessKvs.TryReadPending(0x846c2350,out dirty)&&dirty,
                    "573 missing child did not preserve old word+dirty.");
                input.FoodChildPresent=true;vm.ProcessKvs.Remove(0x846c2350);Query(vm,573,0);
                Need(!vm.ProcessKvs.ContainsKey(0x846c2350),"573 created an unregistered result key.");
                Query(vm,565);Need(keys.All(k=>!vm.ProcessKvs.ContainsKey(k)),"565 retained original result keys.");
            }
        }

        private static void MissingLoadReceivers()
        {
            foreach(var id in new[]{564,569})
            {
                var registry=LovePlusNativeCommands.CreateDefault(null);var vm=Vm(registry);
                LovePlusFoodDrawCommands.Bind(vm,new LovePlusFoodDrawCommands.Inputs
                    {ManagerPresent=false,FoodChildPresent=false,ReadPlayerGirl=()=>0});
                var key=id==564?0xb6fa3d11u:0x5135b61bu;
                if(id==569)vm.ProcessKvs.Register(key);
                Need(vm.Start(Program(Call(id,0,id==564?Array.Empty<uint>():new uint[]{1}),Call(1,1)))==ScenarioRuntimeStatus.Suspended,
                    "native1 fabricated completion without receiver for "+id);
                var ticket=vm.PendingTicket;
                Need(!LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(vm,ticket),"Unpublished result completed wait.");
                vm.ProcessKvs.Publish(key,1);
                Need(LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(vm,ticket)&&vm.Resume(ticket,0)==ScenarioRuntimeStatus.Completed,
                    "Actual KVS publication did not finish native1 for "+id);
            }
        }

        private static void RetiredRegistration()
        {
            foreach(var id in ids)
            {
                var old=LovePlusNativeCommands.CreateDefault(null);var vm=Vm(old);
                using(var manager=new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(),0,_=>{},_=>{},()=>{}))
                {
                    manager.Configure(old,vm);var replacement=Vm(LovePlusNativeCommands.CreateDefault(null));
                    manager.Configure(LovePlusNativeCommands.CreateDefault(null),replacement);
                    Need(vm.Start(Program(Call(id,0)))==ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException,
                        "Retired registration reached reconfigured FoodDraw: "+id);
                }
            }
        }

        private static void RequestStateFailure()
        {
            foreach(var native in new[]{569,661})
            {
            var registry=LovePlusNativeCommands.CreateDefault(null);var vm=Vm(registry);var shows=0;
            using(var manager=new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(),0,_=>{},_=>shows++,()=>{}))
            {
                manager.Configure(registry,vm);manager.BeginInitialize();var initial=manager.PendingTicket;
                vm.ProcessKvs.Publish(0x5135b61b,77);
                Need(Query(vm,native,1)==1 && manager.State==3 && ReferenceEquals(manager.PendingTicket,initial) && shows==0 &&
                    manager.TryReadProcessValue(0x5fb9cab4,out var failure)&&failure==(native==569?0x2du:0x2eu) &&
                    vm.ProcessKvs.Read(0x5135b61b)==77 && vm.ProcessKvs.TryReadPending(0x5135b61b,out var dirty)&&dirty,
                    "Original state3 message2d failure replaced/raised an existing resource task.");
                Need(manager.CompleteInitialLoad(initial),"Pending initialization was damaged by rejected569.");
                manager.BeginFoodset(1);var food=manager.PendingTicket;
                Need(Query(vm,native,1)==1 && manager.State==6 && ReferenceEquals(manager.PendingTicket,food) && shows==1,
                    "Original state6 message2d failure replaced the active food load.");
            }
            }
        }

        private static uint Query(ScenarioRuntime vm,int id,params uint[] args)
        {
            Need(vm.Start(Program(Call(id,0,args)))==ScenarioRuntimeStatus.Completed,"Food VM "+id+" failed: "+vm.Error);
            return vm.ReturnValue;
        }
        private static ScenarioOperation Call(int id,int offset,params uint[] args)=>new()
        {
            op="call_native",function_id=id,argument_count=args.Length,source_offsets=new[]{offset},
            arguments=args.Select((v,i)=>new ScenarioArgument{push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray()
        };
        private static ScenarioObjectIr Program(params ScenarioOperation[] operations)
        {
            var result=new ScenarioExpression{kind="operation_result",source_offset=operations.Last().source_offsets[0]};
            return new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},
                blocks=new[]{new ScenarioBasicBlock{label="main",operations=operations,
                    state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},
                    terminator=new ScenarioTerminator{op="return",value=result}}}};
        }
        private static void Need(bool value,string message){checks++;if(!value)throw new InvalidOperationException(message);}
    }
}
