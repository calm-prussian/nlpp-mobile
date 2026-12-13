using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Retail319/966/1010/1011 and their actual receipt/status tail.
    /// ItemMaster shares stock with the current transaction. Selection never
    /// grants an item; the formal script's913 performs acquisition.</summary>
    public static class LovePlusRewardItemCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public byte Replay;
            public bool? ItemMasterPresent = true;
            //Omitted only for an observed successful48c090 construction: all
            //seven children exist. A host with unobserved children supplies
            //a callback returning null; false represents an observed absence.
            public Func<int, bool?> CategoryPresent;
            public LovePlusLoverItemInventory Inventory;
            public Func<DateTime?> Clock;
            public Action Validate;
        }
        private sealed class Binding
        {
            public ScenarioGameState State;
            public Inputs Input;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext DateStage;
            public LovePlusLoverScriptProcessState DateProcess;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> Bindings =
            new ConditionalWeakTable<ScenarioRuntime, Binding>();
        private static readonly int[] Capacities = {64,36,30,60,71,20,513};
        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            Bindings.Remove(runtime);
            Bindings.Add(runtime, new Binding { State = runtime.GameState, Input = inputs,
                Process = runtime.LoverScriptProcess, DateStage = runtime.LoverDateStageContext,
                DateProcess = runtime.LoverDateStageContext?.Process });
        }
        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            foreach (var id in new uint[] {319,966,1010,1011}) commands.Register(id, Execute, replace:true);
        }
        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Inputs inputs)
        {
            Bind(runtime, inputs);
            foreach (var id in new uint[] {319,966,1010,1011})
                Register(commands, runtime, id, Execute);
            commands.TryGetHandler(913, out var otherAcquisition);
            Register(commands, runtime, 913, c => Acquire(c, otherAcquisition));
            commands.TryGetHandler(894, out var otherStatus);
            Register(commands, runtime, 894, c => ChangeStatus(c, otherStatus));
        }
        private static void Register(NativeCommandRegistry commands, ScenarioRuntime runtime, uint id, NativeCommandHandler handler)
        {
            commands.Register(id, c =>
            {
                if (!ReferenceEquals(c.Runtime,runtime)) throw new InvalidOperationException("Reward items belong to another VM.");
                return handler(c);
            }, replace:true);
        }
        private static Inputs Read(NativeCommandContext c)
        {
            if (!Bindings.TryGetValue(c.Runtime,out var binding))
                throw new NotSupportedException("Reward items require the actual Process, ItemMaster and clock owner.");
            if (!ReferenceEquals(c.GameState,binding.State)) throw new InvalidOperationException("Reward stock belongs to another scene.");
            if (!ReferenceEquals(c.Runtime.LoverScriptProcess,binding.Process) ||
                !ReferenceEquals(c.Runtime.LoverDateStageContext,binding.DateStage) ||
                !ReferenceEquals(c.Runtime.LoverDateStageContext?.Process,binding.DateProcess) || binding.DateStage?.IsDisposed == true)
                throw new InvalidOperationException("The reward Process has retired or been replaced.");
            binding.Input.Validate?.Invoke(); return binding.Input;
        }
        private static bool Master(Inputs input) => input.ItemMasterPresent ??
            throw new NotSupportedException("The original ItemMaster presence is unobserved.");
        private static bool Child(Inputs input,int category) => input.CategoryPresent == null ||
            (input.CategoryPresent(category) ?? throw new NotSupportedException("The item category owner presence is unobserved."));
        private static DateTime Clock(Inputs input) => input.Clock?.Invoke() ??
            throw new NotSupportedException("The original captured Process clock is unavailable.");
        private static LovePlusLoverItemInventory Inventory(Inputs input) => input.Inventory ??
            throw new NotSupportedException("The actual category6/media inventory is unavailable.");
        private static void Receipt(NativeCommandContext c, Inputs input,int item)
        {
            var inventory=Inventory(input);
            if (!inventory.TryReadSecondaryOwned(item,out var given))
                throw new NotSupportedException("The original secondary gift ownership is unavailable.");
            var clock=Clock(input);
            inventory.RecordAcquisition(item,clock.Year,clock.Month,clock.Day);
            if (!given) c.GameState.WriteBitFlag(0x04000699,1);
        }
        public static ScenarioCommandResult Execute(NativeCommandContext c)
        {
            var id=c.Operation.function_id; var arity=(uint)c.Arguments.Count;
            //These arity gates precede every owner lookup in3f55cc.
            if (id==319 && arity!=1 || id==966 && arity!=0 || id==1010 && arity==0)
                return ScenarioCommandResult.Completed(arity);
            var input=Read(c);
            if (!input.ProcessPresent || (id==966 ? input.Replay==1 : input.Replay!=0))
                return ScenarioCommandResult.Completed(arity);
            if (id==319)
            {
                if (Master(input) && Child(input,6) && c.RequireLastArgument()<513)
                    Receipt(c,input,(int)c.RequireLastArgument());
                return ScenarioCommandResult.Completed(arity);
            }
            if (id==966)
            {
                if (!Master(input)) return ScenarioCommandResult.Completed(arity);
                if (!Child(input,2)) return ScenarioCommandResult.Completed(uint.MaxValue);
                return ScenarioCommandResult.Completed(SelectFriend(c.GameState,input,Clock(input).Month));
            }
            //3f2608 destroys the prior shared+17c owner before initializing a
            //fresh mode1 capacity1 history. No game RNG draw and no finally:
            //1010's absent-Master early return deliberately retains this owner.
            //Resolve imported/unknown inputs on a private transient owner first.
            //A rejected unsupported save must not destroy the previous owner.
            var seed=c.Runtime.UniqueRandomSeed ??
                throw new NotSupportedException("The original unique-random Process/Profile seed is unavailable.");
            var nextOwner=new ScenarioUniqueRandom(); nextOwner.Initialize(1,seed());
            if (id==1010 && !Master(input))
            {
                c.Runtime.UniqueRandom.ReplaceFrom(nextOwner);
                return ScenarioCommandResult.Completed(5);
            }
            var category=id==1011 ? 6 : (ushort)c.RequireLastArgument()==0 ? 0 : (ushort)c.RequireLastArgument()==1 ? 1 : 4;
            var pool=id==1011 ? LovePlusRewardItemRows.GirlPool : category==0 ? LovePlusRewardItemRows.CameraPool :
                category==1 ? LovePlusRewardItemRows.MediaPool : LovePlusRewardItemRows.CouponPool;
            var start=(int)nextOwner.Next((byte)pool.Length);
            var selected=pool[start];
            if ((id!=1011 || Master(input)) && Child(input,category))
            {
                if (id==1011)
                {
                    var inventory=Inventory(input); var found=false;
                    for(var n=0;n<pool.Length;n++)
                    {
                        var item=pool[(start+n)%pool.Length];
                        if (!inventory.TryReadStatus(item,out var status))
                            throw new NotSupportedException("The original gift status is unavailable.");
                        if(status==0) { selected=item; found=true; break; }
                    }
                    if(!found) selected=FirstUnowned(c.GameState,input,category,pool,start);
                }
                else selected=FirstUnowned(c.GameState,input,category,pool,start);
            }
            c.Runtime.UniqueRandom.Clear();
            return ScenarioCommandResult.Completed((uint)selected);
        }
        private static int FirstUnowned(ScenarioGameState state,Inputs input,int category,int[] pool,int start)
        {
            for(var n=0;n<pool.Length;n++)
            {
                var item=pool[(start+n)%pool.Length]; bool owned;
                if(category==6)
                {
                    if(!Inventory(input).TryReadOwned(item,out owned))
                        throw new NotSupportedException("The original gift ownership is unavailable.");
                }
                else owned=category==4 ? new LovePlusLoverCouponInventory(state).IsOwned(item) :
                    new LovePlusLoverSharedStock(state,input.Inventory).IsOwned(category,item);
                if(!owned) return item;
            }
            return pool[start];
        }
        private static uint SelectFriend(ScenarioGameState state,Inputs input,int month)
        {
            var seasonal=month>=3 && month<=5 ? 22 : month>=6 && month<=8 ? 23 : month>=9 && month<=11 ? 24 : 25;
            var all=new List<int>(); var fresh=new List<int>();
            var stock=new LovePlusLoverSharedStock(state,input.Inventory);
            for(var i=0;i<30;i++)
            {
                if(i==27 || LovePlusRewardItemRows.EventKinds[i]!=26 && LovePlusRewardItemRows.EventKinds[i]!=seasonal) continue;
                all.Add(i);
                if((stock.ReadRecord(2,i)&0xff00)==0) fresh.Add(i);
            }
            if(all.Count==0) return uint.MaxValue;
            var remaining=fresh.Count==0 ? all : fresh; var priority=new List<int>();
            foreach(var item in remaining) if(Array.IndexOf(LovePlusRewardItemRows.EventPriority,item)>=0) priority.Add(item);
            if(priority.Count==0) foreach(var item in remaining) if(LovePlusRewardItemRows.EventKinds[item]!=26) priority.Add(item);
            var pool=priority.Count==0 ? remaining : priority;
            return (uint)pool[(int)state.NextRandom((uint)pool.Count)];
        }
        private static ScenarioCommandResult Acquire(NativeCommandContext c,NativeCommandHandler other)
            => c.Arguments.Count < 2 ? ScenarioCommandResult.Completed((uint)c.Arguments.Count) :
                ExecuteAcquisition(c, Read(c), other);

        //Shared by the retail gift dispatcher; category3/5 have explicit
        //business tails instead of silently falling back to a saved tuple.
        public static ScenarioCommandResult ExecuteAcquisition(NativeCommandContext c, Inputs input,
            NativeCommandHandler other = null)
        {
            var arity=(uint)c.Arguments.Count;
            if(arity<2) return ScenarioCommandResult.Completed(arity);
            if(!input.ProcessPresent || input.Replay==1 || !Master(input)) return ScenarioCommandResult.Completed(arity);
            var category=(int)(c.RequireLastArgument()&255);
            if(category>=7) return ScenarioCommandResult.Completed(arity);
            var item=c.RequireArgument(c.Arguments.Count-2);
            if(item>=Capacities[category]) return ScenarioCommandResult.Completed(arity);
            if(!Child(input,category)) return ScenarioCommandResult.Completed(arity);
            if(category==0 || category==1 || category==2)
                new LovePlusLoverSharedStock(c.GameState,input.Inventory).Acquire(category,(int)item,Clock(input));
            else if(category==4) new LovePlusLoverCouponInventory(c.GameState).AcquireAndApply((int)item,Clock(input));
            else if(category==6) Receipt(c,input,(int)item);
            else
            {
                if(other==null) throw new NotSupportedException("The original receipt category requires its own owner.");
                other(c);
            }
            return ScenarioCommandResult.Completed(arity);
        }
        private static ScenarioCommandResult ChangeStatus(NativeCommandContext c,NativeCommandHandler other)
            => c.Arguments.Count < 3 ? ScenarioCommandResult.Completed((uint)c.Arguments.Count) :
                ExecuteChangeStatus(c, Read(c), other);

        public static ScenarioCommandResult ExecuteChangeStatus(NativeCommandContext c, Inputs input,
            NativeCommandHandler other = null)
        {
            var arity=(uint)c.Arguments.Count;
            if(arity<3) return ScenarioCommandResult.Completed(arity);
            if(!input.ProcessPresent || input.Replay!=0 || !Master(input)) return ScenarioCommandResult.Completed(arity);
            var category=c.RequireLastArgument(); //Full32-bit switch, NOT low byte.
            if(category!=3 && category!=6) return ScenarioCommandResult.Completed(arity);
            var item=unchecked((uint)(short)c.RequireArgument(c.Arguments.Count-2));
            if(category==6 && item>512) return ScenarioCommandResult.Completed(arity);
            if(!Child(input,(int)category)) return ScenarioCommandResult.Completed(arity);
            if(category==6) Inventory(input).SetStatus(item,
                (byte)c.RequireArgument(c.Arguments.Count-3));
            else
            {
                if(other==null) throw new NotSupportedException("Received gift status requires its own owner.");
                other(c);
            }
            return ScenarioCommandResult.Completed(arity);
        }
    }
}
