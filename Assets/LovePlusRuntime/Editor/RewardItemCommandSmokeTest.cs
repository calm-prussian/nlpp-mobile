using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    //Loaded inventory/date/status patterns are explicit native component inputs.
    //Actual event/UI selection is covered by the separate formal118/121 flow.
    public static class RewardItemCommandSmokeTest
    {
        private static int cases,checks;
        private static readonly DateTime DefaultClock=new DateTime(2026,11,14,15,23,47);
        public static void RunFromCommandLine()
        {
            cases=checks=0;
            var bytes=File.ReadAllBytes("tools/data/reward_items_native.json");
            using var sha=SHA256.Create();
            Need(string.Concat(sha.ComputeHash(bytes).Select(b=>b.ToString("x2")))==
                "551f457388d3d2e86aa225277a688fa399ddae5a4ce225a4b6ed40abd3cda8bb","Frozen original reward fixture changed.");
            var proof=JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            Need((string)proof["schema"]=="loveplus-reward-items-native-v1" &&
                (string)proof["code_sha256"]=="6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c","Original reward oracle changed.");
            foreach(var row in proof["opcode_matrix"]) VerifyGate(row);
            foreach(var row in proof["friend"]) VerifyFriend(row);
            foreach(var row in proof["bingo_me"]) VerifyMe(row);
            foreach(var row in proof["bingo_her"]) VerifyHer(row);
            foreach(var row in proof["receipts"]) VerifyReceipt(row);
            foreach(var row in proof["companions"]) VerifyCompanion(row);
            foreach(var row in proof["lifetime"]) VerifyLifetime(row);
            VerifyUnknownOwners(); VerifyTransactionAndSave(); VerifyClassification(proof["classification"]);
            Debug.Log("LOVEPLUS_REWARD_ITEM_COMMAND_PASS original_cases="+cases+" checks="+checks+
                " raw319/no-status1/no-money/seasonal-date-priority/real-RNG/cyclic-ownership/status-first/unique-owner-lifetime/913-894/JSON-commit/unknown-legacy/foreign-retired; UI=existing pixels=0 device=0");
        }
        private sealed class Fixture
        {
            public ScenarioGameState State;public LovePlusLoverItemInventory Inventory;
            public ScenarioRuntime Vm;public NativeCommandRegistry Commands;
            public LovePlusRewardItemCommands.Inputs Input;
            public Fixture(DateTime? clock=null,byte replay=0)
            {
                State=new ScenarioGameState(); State.ReseedRandom(0x19401950); Inventory=LovePlusLoverItemInventory.CreateNew();
                LovePlusLoverSharedStock.InitializeNewPlayer(State);LovePlusLoverCouponInventory.InitializeNewPlayer(State);
                Commands=LovePlusNativeCommands.CreateDefault(null);
                Vm=new ScenarioRuntime(State,Commands) {RejectGenericPortableCommands=true,LoverScriptProcess=new LovePlusLoverScriptProcessState(replay)};
                var now=clock??DefaultClock;Vm.BindScriptClock(now);Vm.UniqueRandomSeed=()=>new ScenarioUniqueRandom.Seed(now,2,29);
                Input=new LovePlusRewardItemCommands.Inputs {Inventory=Inventory,Replay=replay,Clock=()=>now};
                LovePlusRewardItemCommands.Configure(Commands,Vm,Input);
            }
            public uint Run(int id,params uint[] args)=>Execute(Vm,Call(id,args));
            public void Owned(int category,int item,bool value=true)
            {
                if(category==6) Inventory.owned[item]=value;
                else if(category==1) Inventory.mediaOwned[item]=value;
                else
                {
                    var key=category==4 ? LovePlusLoverCouponInventory.KnownKey+0x10u+(uint)item :
                        LovePlusLoverSharedStock.KnownKey+0x100u+(uint)(category*0x100+item);
                    var old=State.ReadNativeValue(key);
                    State.WriteNativeValue(key,value ? old|0x1000000u : old&~0x1000000u);
                }
            }
            public void AcquiredEventDate(int item)
            {
                var key=LovePlusLoverSharedStock.KnownKey+0x300u+(uint)item;
                State.WriteNativeValue(key,State.ReadNativeValue(key)|0x000e011au);
            }
        }
        private static void VerifyGate(JToken row)
        {
            var f=new Fixture(replay:(byte)row["replay"]);
            f.Input.ProcessPresent=(bool)row["process_present"];f.Input.ItemMasterPresent=(bool)row["master_present"];
            var before=JsonConvert.SerializeObject(f.Inventory);
            Need(f.Run((int)row["native"],row["arguments"].Values<uint>().ToArray())==(uint)row["result"],"Reward opcode gate differs: "+row);
            Need(f.Vm.UniqueRandom.HasOwner==(bool)row["unique_present"],"Reward opcode early-return owner differs.");
            Need(f.Vm.RegisteredAsyncCommands.Count==0 && f.Vm.PendingTicket==null,"A synchronous reward started UI/wait.");
            if((int)row["native"]!=319 || (uint)row["result"]!=1 || !(bool)row["process_present"] ||
                (int)row["replay"]!=0 || !(bool)row["master_present"] || (uint)row["arguments"][0]>=513)
                Need(JsonConvert.SerializeObject(f.Inventory)==before,"A query/gated reward changed inventory.");
            cases++;
        }
        private static void VerifyFriend(JToken row)
        {
            var month=(int)row["month"];
            //Raw0/FF have the same original winter branch as January; no raw
            //invalid calendar is manufactured in the production DateTime API.
            var f=new Fixture(new DateTime(2026,month>=1 && month<=12 ? month : 1,14,15,23,47));
            var pattern=(int)row["pattern"];
            for(var i=0;i<30;i++)
            {
                if(pattern==1) f.Owned(2,i);
                if(pattern==2 || pattern==3 && Array.IndexOf(LovePlusRewardItemRows.EventPriority,i)>=0 ||
                    pattern==4 && LovePlusRewardItemRows.EventKinds[i]!=26) f.AcquiredEventDate(i);
            }
            f.State.ReseedRandom((uint)row["seed"]);
            var before=JsonConvert.SerializeObject(f.Inventory);
            Need(f.Run(966)==(uint)row["result"],"Season/date/priority selection differs: "+row);
            Need(f.State.CaptureRandomState().SequenceEqual(row["rng_after"].Values<uint>()),"966 shared RNG advancement differs.");
            Need(JsonConvert.SerializeObject(f.Inventory)==before,"966 granted an item before913.");
            //The exact same category2 root is available before confession.
            f.Input.Inventory=null;f.State.ReseedRandom((uint)row["seed"]);
            Need(f.Run(966)==(uint)row["result"],"Friend reward borrowed or constructed a Lover gift bank.");cases++;
        }
        private static DateTime Clock(JToken row)
        {
            var c=row["clock"].Values<int>().ToArray();return new DateTime(c[0],c[1],c[2],c[3],c[4],c[5]);
        }
        private static void VerifyMe(JToken row)
        {
            var f=new Fixture(Clock(row));var category=(int)row["category"];var pattern=(int)row["pattern"];
            var pool=category==0 ? LovePlusRewardItemRows.CameraPool : category==1 ? LovePlusRewardItemRows.MediaPool : LovePlusRewardItemRows.CouponPool;
            for(var i=0;i<pool.Length;i++) if(pattern==1 || pattern==2 && i!=pool.Length-1 || pattern==3 && i%2!=0)f.Owned(category,pool[i]);
            f.Input.CategoryPresent=cat=>cat!=category || (bool)row["child_present"];
            var before=Fingerprint(f);
            Need(f.Run(1010,row["arguments"].Values<uint>().ToArray())==(uint)row["result"],"Bingo-for-player cyclic selection differs: "+row);
            Need(!f.Vm.UniqueRandom.HasOwner && Fingerprint(f)==before,"1010 changed inventory/RNG or retained its owner.");cases++;
        }
        private static void VerifyHer(JToken row)
        {
            var f=new Fixture(Clock(row));var pattern=(int)row["pattern"];var pool=LovePlusRewardItemRows.GirlPool;
            for(var i=0;i<pool.Length;i++)
            {
                f.Inventory.SetStatus((uint)pool[i],pattern==0 || pattern==1 && i==13 ? 0 : 30);
                if(pattern==3 || pattern==4 && i%2!=0 || pattern==5 && i!=13)f.Owned(6,pool[i]);
            }
            f.Input.ItemMasterPresent=(bool)row["master_present"];f.Input.CategoryPresent=_=>(bool)row["child_present"];
            var before=Fingerprint(f);
            Need(f.Run(1011)==(uint)row["result"],"Bingo-for-girl status/ownership preference differs: "+row);
            Need(!f.Vm.UniqueRandom.HasOwner && Fingerprint(f)==before,"1011 granted/statused an item or consumed shared RNG.");cases++;
        }
        private static void VerifyReceipt(JToken row)
        {
            var f=new Fixture();var item=(int)row["item"];f.Inventory.SetStatus((uint)item,(int)row["initial_status"]);
            f.Inventory.secondaryOwned[item]=(bool)row["secondary_owned"];
            Need(f.Run(319,(uint)item)==(uint)row["result"],"319 did not preserve arity.");
            Need(f.Inventory.TryReadPurchaseRecord(item,out var year,out var month,out var day) &&
                new[]{year,month,day}.SequenceEqual(row["receipt"]["date"].Values<byte>()),"319 compact acquisition date differs.");
            Need(f.Inventory.owned[item] && f.Inventory.status[item]==(byte)row["initial_status"] &&
                f.Inventory.IsGiftNew(item)==(bool)row["receipt"]["new"],"319 assigned purchase status or lost NEW.");
            Need(f.State.ReadBitFlag(0x04000699)==((bool)row["secondary_owned"] ? 0u : 1u),"319 secondary ownership notification differs.");cases++;
        }
        private static void VerifyCompanion(JToken row)
        {
            var f=new Fixture(replay:(byte)row["replay"]);var category=(int)row["category"];var item=(int)row["item"];
            //The native fixture executes receipt then status in the same owner.
            f.Run(913,(uint)item,(uint)category);
            var result=(int)row["native"]==913 ? 2u : f.Run(894,30,(uint)item,(uint)category);
            Need(result==(uint)row["result"],"913/894 original arity differs.");
            if((int)row["native"]==913)
            {
                var owned=category==6 ? f.Inventory.owned[item] : category==4 ? new LovePlusLoverCouponInventory(f.State).IsOwned(item) :
                    new LovePlusLoverSharedStock(f.State,f.Inventory).IsOwned(category,item);
                Need(owned==(bool)row["owned"],"913 actual acquire/replay gate differs.");
                if(category==4 && (int)row["replay"]!=1)
                    Need(new LovePlusLoverCouponInventory(f.State).TryReadCouponEffect(item-48,out var effect) && effect==5,"913 did not execute category4 virtual use.");
            }
            else if(category==6)Need(f.Inventory.status[item]==(byte)row["status"],"894 status/replay gate differs.");
            cases++;
        }
        private static void VerifyLifetime(JToken row)
        {
            var f=new Fixture();f.Vm.UniqueRandom.Initialize(3,new ScenarioUniqueRandom.Seed(DefaultClock,1,1));
            f.Vm.UniqueRandom.Next(9);f.Input.ItemMasterPresent=(bool)row["master_present"];
            Need(f.Run((int)row["native"],row["arguments"].Values<uint>().ToArray())==(uint)row["result"],"Reward unique replacement differs.");
            Need(f.Vm.UniqueRandom.HasOwner==(bool)row["unique_present"] && f.Vm.UniqueRandom.Next(13)==(uint)row["followup"],
                "1010 early retention/1011 cleanup broke the following unique-random consumer.");cases++;
        }
        private static void VerifyUnknownOwners()
        {
            var f=new Fixture();f.Input.ItemMasterPresent=null;Fault(f,1010,typeof(NotSupportedException),0);
            f.Input.ItemMasterPresent=true;f.Input.CategoryPresent=_=>null;Fault(f,966,typeof(NotSupportedException));
            f.Input.CategoryPresent=_=>false;Need(f.Run(966)==uint.MaxValue,"Observed missing category2 must returnFFFFFFFF.");
            f.Input.CategoryPresent=null;f.Input.Inventory=JsonConvert.DeserializeObject<LovePlusLoverItemInventory>("{}");
            f.Vm.UniqueRandom.Initialize(2,new ScenarioUniqueRandom.Seed(DefaultClock,1,1));
            var expected=new ScenarioUniqueRandom();expected.Initialize(2,new ScenarioUniqueRandom.Seed(DefaultClock,1,1));
            var before=Fingerprint(f);Fault(f,1011,typeof(NotSupportedException));
            Need(Fingerprint(f)==before && f.Vm.UniqueRandom.Next(13)==expected.Next(13),"Unknown inventory destroyed the previous random owner.");
            f.Input.Inventory=f.Inventory;f.Vm.UniqueRandomSeed=null;Fault(f,1010,typeof(NotSupportedException),0);
            f.Vm.UniqueRandomSeed=()=>new ScenarioUniqueRandom.Seed(DefaultClock,2,29);
            f.Vm.LoverScriptProcess=new LovePlusLoverScriptProcessState();Fault(f,319,typeof(InvalidOperationException),4);
            var foreign=new ScenarioRuntime(f.State,f.Commands);var status=foreign.Start(Body(Call(319,4)));
            Need(status==ScenarioRuntimeStatus.Faulted && foreign.Error is InvalidOperationException,"Foreign VM borrowed reward owner.");
            var g=new Fixture();Need(g.Run(894,30,436,0x106)==3 && g.Inventory.status[436]==0,"894 narrowed a full-width category switch.");
        }
        private static void VerifyTransactionAndSave()
        {
            var f=new Fixture();var live=f.Inventory;var session=new LovePlusLoverItemSession(live);
            LovePlusLoverItemSession.Attach(f.Vm,session);LovePlusLoverItemSession.Register(f.Commands);
            f.Input.Inventory=LovePlusLoverItemSession.BoundInventory(f.Vm);
            LovePlusRewardItemCommands.Configure(f.Commands,f.Vm,f.Input);
            Need(f.Vm.Start(Body(Call(913,25,1),Call(319,464),Call(894,30,464,6)))==ScenarioRuntimeStatus.Completed,"Actual receipt transaction body failed.");
            Need(!live.owned[464] && !live.mediaOwned[25],"Private reward inventory leaked before commit.");
            session.Commit(f.Vm);Need(live.owned[464] && live.status[464]==30 && live.mediaOwned[25],"Commit lost actual gift/media rewards.");
            var savedInventory=JsonConvert.DeserializeObject<LovePlusLoverItemInventory>(JsonConvert.SerializeObject(live));
            var savedState=ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(f.State.CaptureSnapshot())));
            Need(savedInventory.owned[464] && savedInventory.status[464]==30 && savedInventory.mediaOwned[25] &&
                new LovePlusLoverSharedStock(savedState,savedInventory).IsOwned(1,25),"JSON restore lost media/gift/date/stock roots.");
            var abort=new Fixture();var abortSession=new LovePlusLoverItemSession(abort.Inventory);LovePlusLoverItemSession.Attach(abort.Vm,abortSession);
            abort.Input.Inventory=abortSession.Inventory;LovePlusRewardItemCommands.Configure(abort.Commands,abort.Vm,abort.Input);
            abort.Run(319,4);Need(!abort.Inventory.owned[4] && abortSession.Inventory.owned[4],"Unpublished reward leaked from private session.");
            //Host rollback owns ScenarioGameState too; no command auto-saves it.
        }
        private static void VerifyClassification(JToken rows)
        {
            foreach(var row in rows)
            {
                var id=(uint)row["native"];
                Need((bool)(LovePlusLoverEventArchiveQueries.Records(id))==((uint)row["archive_query"]!=0),"Reward query archive classification differs.");
                Need((uint)row["immediate_wait"]==0 && (uint)row["asynchronous_registration"]==0,"A reward unexpectedly became UI/asynchronous.");
            }
        }
        private static string Fingerprint(Fixture f)=>JsonConvert.SerializeObject(f.State.CaptureSnapshot())+JsonConvert.SerializeObject(f.Input.Inventory);
        private static ScenarioObjectIr Body(params ScenarioOperation[] operations)=>new ScenarioObjectIr
        {
            entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},
            blocks=new[]{new ScenarioBasicBlock{label="main",operations=operations,
                state_out=new ScenarioBlockState {accumulator=new ScenarioExpression {kind="constant",value=0},
                    condition_flag=new ScenarioExpression {kind="constant",value=0}},terminator=new ScenarioTerminator
            {op="return",value=new ScenarioExpression{kind="constant",value=0}}}}
        };
        private static void Fault(Fixture f,int id,Type error,params uint[] args)
        {Need(f.Vm.Start(Body(Call(id,args)))==ScenarioRuntimeStatus.Faulted && error.IsInstanceOfType(f.Vm.Error),"Unsupported reward owner was silently accepted.");}
        private static void Need(bool condition,string message){checks++;if(!condition)throw new InvalidOperationException(message);}
    }
}
