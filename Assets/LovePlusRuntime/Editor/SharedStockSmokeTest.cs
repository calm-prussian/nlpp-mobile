#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class SharedStockSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath,"..")));
            Debug.Log("LOVEPLUS_SHARED_STOCK_SMOKE_PASS");
        }
        public static void RunAll(string root)
        {
            var data=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/shared_stock_native.json")));
            foreach (var row in data["rows"])
            {
                var state=new ScenarioGameState();var inventory=LovePlusLoverItemInventory.CreateNew();
                LovePlusLoverSharedStock.InitializeNewPlayer(state);var stock=new LovePlusLoverSharedStock(state,inventory);
                var category=(int)row["category"];var item=(int)row["item"];
                if ((bool)row["previous"])
                {
                    stock.Acquire(category,item,new DateTime(2004,1,2));
                    var key=LovePlusLoverSharedStock.KnownKey+0x100+(uint)(category*0x100+item);
                    state.WriteNativeValue(key,state.ReadNativeValue(key)&~0x2000000u);
                }
                stock.Acquire(category,item,new DateTime(2026,10,25));
                CheckRecord(stock.ReadRecord(category,item),row,"",stock.CountOwned(category));
                stock.Remove(category,item);CheckRecord(stock.ReadRecord(category,item),row,"removed_",0);
                var saved=new LovePlusLoverSharedStock(ScenarioGameState.FromSnapshot(state.CaptureSnapshot()),inventory.Copy());
                Need(saved.ReadRecord(category,item)==stock.ReadRecord(category,item),"Stock save/copy changed a native record.");
            }
            foreach (var row in data["queries"])
            {
                var state=new ScenarioGameState();var inventory=LovePlusLoverItemInventory.CreateNew();
                LovePlusLoverSharedStock.InitializeNewPlayer(state);var stock=new LovePlusLoverSharedStock(state,inventory);
                for(var category=0;category<2;category++)for(var item=0;item<Math.Min((int)row["owned"],LovePlusLoverSharedStock.Capacity(category));item++)
                    stock.Acquire(category,item,new DateTime(2026,10,25));
                var commands=LovePlusNativeCommands.CreateDefault(null);LovePlusLoverShopSession.Register(commands);
                var vm=new ScenarioRuntime(state,commands);var shop=new LovePlusLoverShopSession(inventory,new DateTime(2026,10,25),0,_=>3,20,1,_=>true,_=>{},stock);
                LovePlusLoverShopSession.Attach(vm,shop);
                var actual=LoverDateScriptSmokeTest.Execute(vm,LoverDateScriptSmokeTest.Call(891,(uint)row["shop"]));
                Need(actual==(uint)row["result"],"Original891 stock capacity differs: "+row);
            }
            foreach(var shopId in new[]{0,3,20}) VerifyPurchase(shopId);
            var legacy=new LovePlusLoverSharedStock(new ScenarioGameState(),LovePlusLoverItemInventory.CreateNew());
            Need(!legacy.IsKnown,"Legacy stock was fabricated.");Reject(()=>legacy.CountOwned(0));
        }
        private static void VerifyPurchase(int shopId)
        {
            var live=new ScenarioGameState();LovePlusLoverSharedStock.InitializeNewPlayer(live);
            var inventory=LovePlusLoverItemInventory.CreateNew();var wallet=LovePlusLoverWallet.CreateNew();
            wallet.Add(10000); //Explicit saved-work fixture: fund every original catalogue price.
            var transaction=new LovePlusLoverShopTransaction(live,inventory,wallet);
            var stock=new LovePlusLoverSharedStock(transaction.State,transaction.Inventory);
            var commands=LovePlusNativeCommands.CreateDefault(null);LovePlusLoverShopSession.Register(commands);
            var vm=new ScenarioRuntime(transaction.State,commands);vm.RejectGenericPortableCommands=true;
            var opened=false;var shop=new LovePlusLoverShopSession(transaction.Inventory,new DateTime(2026,10,25,shopId == 20 ? 12 : 15,0,0),0,_=>3,20,1,transaction.Wallet.TrySpend,_=>opened=true,stock);
            LovePlusLoverShopSession.Attach(vm,shop);
            var value=new ScenarioExpression{kind="constant",value=0};
            var program=new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock
            {label="main",operations=new[]{LoverDateScriptSmokeTest.Call(908,(uint)shopId)},state_out=new ScenarioBlockState{accumulator=value,condition_flag=value},terminator=new ScenarioTerminator{op="return",value=value}}}};
            vm.Start(program);Need(opened&&shop.IsPending&&vm.PendingTicket==shop.Ticket,"Shop did not wait for its real task ticket.");
            var category=shopId==0?1:shopId==3?0:2;
            var index=Enumerable.Range(0,shop.Offers.Count).First(i=>shop.Offers[i].Category==category);
            var item=shop.Offers[index].ItemId;var price=shop.Price(index);var before=wallet.balance;var ticket=shop.Ticket;
            Need(shop.Purchase(index)&&stock.IsOwned(category,item),"Original stock purchase failed: shop="+shopId+", item="+item+", price="+price+", balance="+transaction.Wallet.balance);
            Need(wallet.balance==before&&!new LovePlusLoverSharedStock(live,inventory).IsOwned(category,item),"Purchase leaked before END.");
            Need(vm.Resume(ticket,0)==ScenarioRuntimeStatus.Completed,"Original shop continuation failed.");
            transaction.Commit(vm);Need(wallet.balance==before-price&&new LovePlusLoverSharedStock(live,inventory).IsOwned(category,item),"Stock or wallet failed publication.");
            Need(LoverDateScriptSmokeTest.Execute(vm,LoverDateScriptSmokeTest.Call(909))==(uint)category&&
                LoverDateScriptSmokeTest.Execute(vm,LoverDateScriptSmokeTest.Call(910))==(uint)item,"Native shop result pair differs.");
        }
        private static void CheckRecord(uint record,JToken row,string prefix,int count)
        {
            var date=row[prefix+"date"];
            Need(((record>>24)&1)==(uint)row[prefix+"owned"]&&((record>>25)&1)==(uint)row[prefix+"new"]&&
                (record&255)==(uint)date[0]&&((record>>8)&255)==(uint)date[1]&&((record>>16)&255)==(uint)date[2],"Native stock record differs: "+row);
            if(prefix.Length==0)Need(count==(int)row["count"],"Native stock count differs.");
        }
        private static void Reject(Action action){try{action();}catch(NotSupportedException){return;}throw new Exception("Unknown legacy stock accepted.");}
        private static void Need(bool ok,string detail){if(!ok)throw new InvalidOperationException(detail);}
    }
}
#endif
