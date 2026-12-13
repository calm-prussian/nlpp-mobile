using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Eight FashionCheck commands. Per-Process ownership and the
    /// app-global latest check are deliberately independent original pointers.</summary>
    public static class LovePlusFashionFeedbackCheckCommands
    {
        public sealed class Inputs
        {
            public bool? ProcessPresent;
            public object ProcessOwner;
            public LovePlusLoverFashionCheckContext Context;
            public Func<LovePlusLoverFashionCheckContext> CreateContext;
            public Action Validate;
        }
        private sealed class Owner
        {
            public LovePlusLoverFashionCheckContext Context;
            public Binding Active;
            public bool Retired;
        }
        private sealed class Binding
        {
            public ScenarioRuntime Runtime;
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public Owner Owner;
            public bool Retired;
        }
        private static readonly ConditionalWeakTable<object,Owner> owners=new();
        private static readonly ConditionalWeakTable<ScenarioRuntime,Binding> bindings=new();
        private static readonly uint[] ids={182,183,184,185,187,189,191,193};
        public static LovePlusLoverFashionCheckContext CurrentGlobalContext => LovePlusLoverFashionCheckContext.CurrentGlobalContext;

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if(commands==null)throw new ArgumentNullException(nameof(commands));
            foreach(var id in ids)commands.Register(id,Execute,replace:true);
        }
        public static void Bind(ScenarioRuntime runtime,Inputs input)
        {
            if(runtime==null||input==null)throw new ArgumentNullException();
            input.Validate?.Invoke();
            var binding=new Binding{Runtime=runtime,Input=input,State=runtime.GameState,
                Process=runtime.LoverScriptProcess??runtime.LoverDateStageContext?.Process,Stage=runtime.LoverDateStageContext};
            if(input.ProcessPresent==true)
            {
                var key=input.ProcessOwner??(object)binding.Process??throw Unknown("actual Process lifetime");
                var owner=owners.GetValue(key,_=>new Owner());
                if(owner.Retired)throw new InvalidOperationException("The FashionCheck Process has retired.");
                if(owner.Active!=null&&owner.Context?.Current!=null&&!ReferenceEquals(owner.Active.Runtime,runtime))
                    throw new InvalidOperationException("A live FashionCheck root must finish before another VM borrows its Process.");
                if(owner.Context?.Current==null&&input.Context==null)owner.Context=null;
                if(input.Context!=null)
                {
                    if(owner.Context?.Current!=null&&!ReferenceEquals(owner.Context,input.Context))
                        throw new InvalidOperationException("A live FashionCheck child cannot replace its wrapper.");
                    owner.Context=input.Context;
                }
                owner.Active=binding;binding.Owner=owner;
            }
            if(bindings.TryGetValue(runtime,out var prior))prior.Retired=true;
            bindings.Remove(runtime);bindings.Add(runtime,binding);
        }
        public static bool IsBound(ScenarioRuntime runtime)=>runtime!=null&&bindings.TryGetValue(runtime,out _);
        public static bool TryExecuteBound(NativeCommandContext command,out ScenarioCommandResult result)
        {
            if(!IsBound(command.Runtime)){result=default;return false;}
            result=Execute(command);return true;
        }
        private static bool Current(Binding binding)=>!binding.Retired&&
            ReferenceEquals(binding.State,binding.Runtime.GameState)&&
            ReferenceEquals(binding.Process,binding.Runtime.LoverScriptProcess??binding.Runtime.LoverDateStageContext?.Process)&&
            ReferenceEquals(binding.Stage,binding.Runtime.LoverDateStageContext)&&binding.Stage?.IsDisposed!=true&&
            binding.Process?.Kvs.IsDisposed!=true&&
            (binding.Owner==null||!binding.Owner.Retired&&ReferenceEquals(binding.Owner.Active,binding));
        private static Binding Read(ScenarioRuntime runtime)
        {
            if(!bindings.TryGetValue(runtime,out var binding))return null;
            if(!Current(binding))throw new InvalidOperationException("FashionCheck belongs to a retired or replaced Process/VM.");
            binding.Input.Validate?.Invoke();return binding;
        }
        public static LovePlusLoverFashionCheckContext CurrentForProcess(ScenarioRuntime runtime)=>Read(runtime)?.Owner?.Context;
        private static bool Absent(ScenarioRuntime runtime)=>runtime.LoverScriptProcess==null&&runtime.LoverDateStageContext==null&&
            !runtime.ScriptInputClock.HasValue&&!runtime.ScriptClockHour.HasValue;
        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            if(command==null)throw new ArgumentNullException(nameof(command));
            var id=unchecked((uint)command.Operation.function_id);var argc=(uint)command.Arguments.Count;
            if(Array.BinarySearch(ids,id)<0)throw new ArgumentOutOfRangeException(nameof(command));
            if(id==182&&argc==0||id==184&&argc==0)return ScenarioCommandResult.Completed(argc);
            var binding=Read(command.Runtime);
            //These six handlers never dereference the calling Process. A known
            //global check is sufficient even when Process is actually NULL.
            if(id!=182&&id!=189)return ExecuteGlobal(command);
            if(binding==null)
            {
                if(!Absent(command.Runtime))throw Unknown("Process binding");
                return ScenarioCommandResult.Completed(argc);
            }
            if(!(binding.Input.ProcessPresent??throw Unknown("Process presence")))return ScenarioCommandResult.Completed(argc);
            var owner=binding.Owner??throw Unknown("Process lifetime");
            if(id==189)
            {
                owner.Context?.End();return ScenarioCommandResult.Completed(argc);
            }
            if(owner.Context==null)
                owner.Context=binding.Input.Context??(binding.Input.CreateContext??throw Unknown("FashionCheck factory"))();
            return owner.Context==null?ScenarioCommandResult.Completed(argc):owner.Context.ExecuteCore(command);
        }
        public static ScenarioCommandResult ExecuteGlobal(NativeCommandContext command)
        {
            var check=CurrentGlobalContext;var argc=(uint)command.Arguments.Count;
            switch(command.Operation.function_id)
            {
                case 183:return ScenarioCommandResult.Completed(check?.ReadSelectableTypes()??0);
                case 184:if(argc!=0)check?.Consume(command.RequireLastArgument());return ScenarioCommandResult.Completed(argc);
                case 185:return ScenarioCommandResult.Completed(check?.ReadAppearanceFlag(0)??0);
                case 187:return ScenarioCommandResult.Completed(check?.ReadAppearanceFlag(4)??0);
                case 191:return ScenarioCommandResult.Completed(check?.ReadAppearanceFlag(1)??0);
                case 193:return ScenarioCommandResult.Completed(check?.ReadAppearanceFlag(2)??0);
                default:throw new ArgumentOutOfRangeException(nameof(command));
            }
        }
        //3f4180 does not clear a child; only actual stop/cleanup/root completion
        //does. Nested calls and async Resume never invoke this hook.
        public static void BeginAdmittedRoot(ScenarioRuntime runtime)
        {if(runtime==null)throw new ArgumentNullException(nameof(runtime));}
        public static void EndRoot(ScenarioRuntime runtime)
        {
            if(runtime==null||!bindings.TryGetValue(runtime,out var binding)||binding.Retired||binding.Owner==null||
                binding.Owner.Retired||!ReferenceEquals(binding.Owner.Active,binding))return;
            binding.Owner.Context?.End();binding.Owner.Context=null;
        }
        public static void AbortRoot(ScenarioRuntime runtime)
        {
            if(runtime==null||!bindings.TryGetValue(runtime,out var binding)||binding.Owner==null||
                binding.Owner.Retired||!ReferenceEquals(binding.Owner.Active,binding))return;
            binding.Owner.Context?.Abort();binding.Owner.Context=null;binding.Retired=true;
        }
        public static void Retire(ScenarioRuntime runtime)
        {
            if(runtime==null||!bindings.TryGetValue(runtime,out var binding))return;
            EndRoot(runtime);binding.Retired=true;
        }
        public static void RetireProcess(object processOwner)
        {
            if(processOwner==null||!owners.TryGetValue(processOwner,out var owner)||owner.Retired)return;
            owner.Context?.End();owner.Context=null;owner.Retired=true;
        }
        private static NotSupportedException Unknown(string field)=>new("FashionCheck commands have no observed "+field+".");
    }
}
