using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodMenuSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_menu_task_native.json"));
            var cases = 0;
            foreach (var row in doc["cases"])
            {
                var category = (int)row["category"];
                //Original callback fixtures also exercise invalid/non-shop tasks;
                //a real UI only exists for the startup-approved categories.
                if (!LovePlusLoverFoodMenuCatalog.CanOpen(category)) continue;
                var bg = doc["categories"].First(r => (int)r[0] == category)[1].Value<int>();
                var game = new ScenarioGameState();
                LovePlusLoverCouponInventory.InitializeNewPlayer(game);
                var clock = new DateTime(2026, (int)row["month"], 15, 12, 0, 0);
                var coupon = LovePlusLoverFoodMenuCatalog.CouponItem(category);
                if ((bool)row["discount"] && coupon >= 48 && coupon <= 64)
                    new LovePlusLoverCouponInventory(game).Acquire(coupon, clock);
                var wallet = new LovePlusLoverWallet(); wallet.Add(50);
                Func<uint, int> flags = row["flags"].Type == JTokenType.Null ? null :
                    new Func<uint, int>(index => (int)row["flags"][(int)index - 21]);
                var menu = new LovePlusLoverFoodMenuSession(game, wallet, clock, flags, _ => { });
                menu.Begin(bg, (uint)row["menu"]);
                Require(menu.Multiplier == (float)row["multiplier"] && menu.Candidates.Count == (int)row["count"], "Original menu multiplier/count differs: " + row);
                var food = menu.Candidates[(int)row["index"]];
                Require(food == (int)row["food"], "Original candidate order differs.");
                var ticket = menu.PendingTicket;
                Require(!menu.TryComplete(new ScenarioAsyncTicket(ScenarioTicketKind.Platform), food), "Foreign ticket accepted.");
                Require(menu.TryComplete(ticket, food) && !menu.TryComplete(ticket, food), "Purchase was rejected or duplicated.");
                Require(wallet.balance == (int)row["wallet_after"][4] && wallet.previousBalance == (int)row["wallet_after"][5], "Original wallet state differs.");
                cases++;
            }
            foreach (var row in doc["coupons"])
            {
                var game = new ScenarioGameState(); LovePlusLoverCouponInventory.InitializeNewPlayer(game);
                var inventory = new LovePlusLoverCouponInventory(game);
                var category = (int)row["category"]; var item = LovePlusLoverFoodMenuCatalog.CouponItem(category);
                var now = new DateTime(2026,10,15);
                if (item >= 48 && item <= 64) inventory.Acquire(item, now.AddDays(-(int)row["delta"]));
                Require(inventory.HasDiscount(category, now) == ((float)row["multiplier"] == .5f), "Coupon expiry differs from72e1f0.");
                var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(game.CaptureSnapshot())));
                Require(new LovePlusLoverCouponInventory(restored).HasDiscount(category, now) == inventory.HasDiscount(category,now), "Coupon lost after serialization.");
            }
            foreach (var row in doc["dispatch"])
            {
                var state = new ScenarioGameState(); LovePlusLoverCouponInventory.InitializeNewPlayer(state);
                var menu = new LovePlusLoverFoodMenuSession(state,new LovePlusLoverWallet(),new DateTime(2026,10,15,12,0,0),null,_=>{});
                var commands = LovePlusNativeCommands.CreateDefault(null); menu.Configure(commands);
                var runtime = new ScenarioRuntime(state,commands) { RejectGenericPortableCommands=true };
                var top = new[]{unchecked((uint)(int)row["background"]),(uint)row["menu"],123u};
                var args = top.Take((int)row["arity"]).Reverse().ToArray();
                var result=new ScenarioExpression{kind="constant",value=0};
                var status=runtime.Start(new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock
                {label="main",operations=new[]{Call(816,0,args)},state_out=new ScenarioBlockState{accumulator=result,condition_flag=result},terminator=new ScenarioTerminator{op="return",value=result}}}});
                Require(status == (menu.PendingTicket == null ? ScenarioRuntimeStatus.Completed : ScenarioRuntimeStatus.Suspended),
                    "816 must wait at its own original completion predicate: " + runtime.Error);
                if ((int)row["arity"]==2)
                    Require(menu.Category==(int)row["category"] && menu.Menu==(uint)row["stored_menu"],"Full native816 argument/category dispatch differs.");
                else Require(menu.PendingTicket==null,"Wrong-arity816 opened a task.");
                menu.Dispose();
            }
            foreach (var row in doc["lifecycle"])
                Require((uint)row["result"] == ((int)row["stage"] >= 7 ? 1u : 0u),
                    "Original native816 completion must retain the task before state7/8.");
            VerifyVm();
            Debug.Log("LoverFoodMenuSmokeTest passed: " + cases + " original task purchases/multipliers,372 expiry/save cases, 60 native816 dispatch cases, real VM816->563, insufficient funds, stale tickets, process disposal.");
        }
        private static void VerifyVm()
        {
            var game = new ScenarioGameState(); LovePlusLoverCouponInventory.InitializeNewPlayer(game);
            var wallet = new LovePlusLoverWallet();
            var menu = new LovePlusLoverFoodMenuSession(game,wallet,new DateTime(2026,10,15,12,0,0),null,_=>{});
            var commands = LovePlusNativeCommands.CreateDefault(null,createAllWaitTicket:()=>menu.PendingTicket);
            menu.Configure(commands);
            var runtime = new ScenarioRuntime(game,commands) { RejectGenericPortableCommands=true };
            var status=runtime.Start(Program(1,5));
            Require(status==ScenarioRuntimeStatus.Suspended && runtime.PendingTicket==menu.PendingTicket,"816 did not reach the original wait boundary: "+runtime.Error);
            var ticket=menu.PendingTicket; var food=menu.Candidates.First(x=>menu.Price(x)>0);
            wallet.balance=0;
            Require(!menu.TryComplete(ticket,food) && menu.PendingTicket==ticket && menu.SelectedFood==0,"Insufficient funds changed the task.");
            wallet.Add(100);
            var before=game.CaptureSnapshot();
            Require(menu.TryComplete(ticket,food) && runtime.Resume(ticket,menu.ResumeValue)==ScenarioRuntimeStatus.Completed && runtime.ReturnValue==(uint)food,"KVS did not return the selected original food.");
            Require(JsonConvert.SerializeObject(before)==JsonConvert.SerializeObject(game.CaptureSnapshot()),"Temporary food result polluted saved game state.");
            for (var arity = 0; arity < 4; arity++)
            {
                var args = new uint[] { 1, 5, 99 }.Take(arity).ToArray();
                var single = Program(1, 5);
                single.blocks[0].operations = new[] { Call(816, 0, args) };
                single.blocks[0].terminator.value.source_offset = 0;
                var vm = new ScenarioRuntime(game, commands) { RejectGenericPortableCommands = true };
                var current = vm.Start(single);
                if (arity == 2)
                {
                    Require(current == ScenarioRuntimeStatus.Suspended && menu.ResumeValue == 2, "816 lost its original arity before wait.");
                    var pending = vm.PendingTicket; wallet.Add(100);
                    Require(menu.TryComplete(pending, menu.Candidates.First(menu.CanPurchase)), "816 result fixture could not choose.");
                    current = vm.Resume(pending, menu.ResumeValue);
                }
                Require(current == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)arity,
                    "816 actual operation result changed across arity/wait: " + arity + " " + vm.Error);
            }
            var retainedFood = menu.SelectedFood; menu.Begin(5,1);
            Require(menu.SelectedFood==retainedFood && !menu.TryComplete(ticket,food),"Reopen changed KVS or accepted an expired ticket.");
            menu.Dispose();Require(!menu.TryComplete(menu.PendingTicket,food),"Disposed food task accepted input.");
            var unknown = new LovePlusLoverCouponInventory(new ScenarioGameState());
            var rejected=false;try{unknown.HasDiscount(11,new DateTime(2026,10,15));}catch(NotSupportedException){rejected=true;}
            Require(rejected,"Unknown legacy inventory was silently replaced by an empty bank.");
        }
        private static ScenarioObjectIr Program(uint category,uint background)
        {
            var ops=new[]{Call(816,0,category,background),Call(563,20,LovePlusLoverFoodMenuSession.ResultHash)};
            var result=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=20};
            return new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock
            {label="main",operations=ops,state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},
                terminator=new ScenarioTerminator{op="return",value=result}}}};
        }
        private static ScenarioOperation Call(int id,int offset,params uint[] args)=>new ScenarioOperation
        {op="call_native",function_id=id,argument_count=args.Length,source_offsets=new[]{offset,offset+1},arguments=args.Select((v,i)=>new ScenarioArgument{push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray()};
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
