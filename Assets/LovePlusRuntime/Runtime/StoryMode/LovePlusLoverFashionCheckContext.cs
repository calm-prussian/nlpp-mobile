using System;

namespace LovePlus.Scenario
{
    /// <summary>Process+16c owns the child; 3a5304 publishes its independent
    /// global8bfa84 slot. The slot can belong to another actual Process.</summary>
    public sealed class LovePlusLoverFashionCheckContext : IDisposable
    {
        public sealed class Sources
        {
            public bool? PlayerPresent, HistoryPresent;
            public Func<uint, LovePlusLoverFashionCheckAppearance> CaptureAppearance;
            public Func<int, short?> ReadAbilityAxis;
            public Func<byte?> ReadReplay;
            public Func<LovePlusLoverDateStageRules.Clock?> ReadClock;
            public LovePlusLoverFashionHistory History;
            //Original allocator failure still reaches the physics tail. Null
            //uses normal managed allocation; false is explicit native failure.
            public Func<bool> AllocateChild;
            public Action ResetCharacterPhysics;
            public Action Validate;
        }

        private readonly Func<uint, LovePlusLoverFashionCheckAppearance> appearance;
        private readonly Func<int[]> currentGrades;
        private readonly Func<LovePlusLoverDateStageRules.Clock> clock;
        private readonly LovePlusLoverFashionHistory history;
        private readonly byte scriptReplay;
        private Sources sources;
        public static LovePlusLoverFashionCheckContext CurrentGlobalContext { get; private set; }
        public LovePlusLoverFashionCheckState Current { get; private set; }
        public uint? Girl { get; private set; }
        private LovePlusLoverFashionCheckAppearance capturedAppearance;

        public LovePlusLoverFashionCheckContext(Sources sources)
        { this.sources=sources??throw new ArgumentNullException(nameof(sources)); }

        //Independent component compatibility. Formal hosts rebind Sources to
        //their observed Player/Fashion/milestone/Process clock before use.
        public LovePlusLoverFashionCheckContext(Func<uint, LovePlusLoverFashionCheckAppearance> appearance,
            Func<int[]> currentGrades, Func<LovePlusLoverDateStageRules.Clock> clock,
            LovePlusLoverFashionHistory history = null, byte scriptReplay = 0)
        {
            this.appearance=appearance??throw new ArgumentNullException(nameof(appearance));
            this.currentGrades=currentGrades??throw new ArgumentNullException(nameof(currentGrades));
            this.clock=clock??throw new ArgumentNullException(nameof(clock));
            this.history=history;this.scriptReplay=scriptReplay;
        }

        public void RebindSources(Sources value)
        {
            if(value==null)throw new ArgumentNullException(nameof(value));
            if(Current!=null&&!ReferenceEquals(sources,value))
                throw new InvalidOperationException("A live FashionCheck cannot replace its captured Process sources.");
            value.Validate?.Invoke();sources=value;
        }
        private void Validate() => sources?.Validate?.Invoke();
        private static NotSupportedException Unknown(string field) =>
            new NotSupportedException("FashionCheck has no observed "+field+".");

        public void Start(uint girl)
        {
            Validate();End();
            if(sources==null)
            {
                var selected=girl<3?appearance(girl):null;
                var grades=currentGrades();
                var created=new LovePlusLoverFashionCheckState(null,null,0u);
                created.Initialize(grades,grades==null?(short?)null:selected?.Field58,
                    selected==null?(Func<uint>)(()=>0):()=>selected.Flags70,appearancePresent:selected!=null);
                capturedAppearance=selected;Current=created;Girl=girl;CurrentGlobalContext=this;
                return;
            }
            if(sources.AllocateChild?.Invoke()!=false)
            {
                //Actual3a5304 publishes zero-mask child before423c28 or
                //3a51c4 reads any optional Player fields.
                Current=new LovePlusLoverFashionCheckState(null,null,0u);
                Girl=girl;CurrentGlobalContext=this;
                capturedAppearance=girl<3?
                    (sources.CaptureAppearance??throw Unknown("actual Fashion manager"))(girl):null;
                int[] grades=null;
                if(sources.PlayerPresent??throw Unknown("Player presence"))
                {
                    grades=new int[4];
                    for(var axis=0;axis<4;axis++)
                    {
                        var raw=sources.ReadAbilityAxis?.Invoke(axis)??throw Unknown("signed16 Player ability axis "+axis);
                        grades[axis]=LovePlusAbilityDisplay.GetHeartCount(raw);
                    }
                }
                Current.Initialize(grades,grades==null?(short?)null:capturedAppearance?.Field58,
                    capturedAppearance==null?(Func<uint>)(()=>0):()=>capturedAppearance.Flags70,
                    appearancePresent:capturedAppearance!=null);
            }
            //3f1c78 reaches this after allocation failure as well. The actual
            //host resolves NULL/unknown Scene+6c/Process+170/model/group2.
            (sources.ResetCharacterPhysics??throw Unknown("character physics owner"))();
        }

        //Parent cleanup is safe after the VM guard retires. Readers below must
        //remain tied to this original Process, never to a new current scene.
        public void End()
        {
            if(Current==null)return;
            if(Current.WasConsumed)
            {
                var replay=sources==null?scriptReplay:sources.ReadReplay?.Invoke()??throw Unknown("Process replay byte");
                if(replay==0)
                {
                    var present=sources==null?history!=null:sources.HistoryPresent??throw Unknown("milestone owner presence");
                    if(present)
                    {
                        var target=sources==null?history:sources.History??throw Unknown("milestone category4");
                        var timestamp=sources==null?clock():sources.ReadClock?.Invoke()??throw Unknown("Process clock");
                        target.Append(timestamp);
                    }
                }
            }
            //3a5344 clears the singleton unconditionally even when a newer
            //Process has published another child. No-child End does nothing.
            CurrentGlobalContext=null;Current=null;Girl=null;capturedAppearance=null;
        }
        //Recovery only after a reported unsupported/unknown source fault.
        //Do not guess a timestamp or retry a partially failing normal flush.
        public void Abort()
        {
            if(Current==null)return;
            CurrentGlobalContext=null;Current=null;Girl=null;capturedAppearance=null;
        }
        public void Dispose()=>End();

        public uint ReadSelectableTypes(){Validate();return Current?.SelectableTypes??0u;}
        public void Consume(uint mask){Validate();Current?.Consume(mask);}
        public uint ReadAppearanceFlag(int bit){Validate();return Current?.ReadAppearanceFlag(bit)??0u;}

        //196/197 use the same globally captured record, with live fields.
        public uint ReadAccessoryPosition()
        {Validate();return LovePlusFashionAccessoryCommands.AccessoryPosition(capturedAppearance?.Field58??(short)-1);}
        public uint ReadAccessoryAppeal()
        {
            Validate();if(capturedAppearance==null||capturedAppearance.Field58==-1)return 2;
            var flags=capturedAppearance.Flags70;
            return(flags&64)!=0?1u:(flags&32)!=0?0u:2u;
        }

        public ScenarioCommandResult ExecuteCore(NativeCommandContext command)
        {
            var argc=(uint)command.Arguments.Count;
            switch(command.Operation.function_id)
            {
                case 182:if(argc!=0)Start(command.RequireLastArgument());return ScenarioCommandResult.Completed(argc);
                case 189:Validate();End();return ScenarioCommandResult.Completed(argc);
                default:return LovePlusFashionFeedbackCheckCommands.ExecuteGlobal(command);
            }
        }
        public void Configure(NativeCommandRegistry commands)
        {
            if(commands==null)throw new ArgumentNullException(nameof(commands));
            foreach(var native in new uint[]{182,183,184,185,187,189,191,193})
                commands.Register(native,command=>LovePlusFashionFeedbackCheckCommands.TryExecuteBound(command,out var result)?
                    result:ExecuteCore(command),replace:true);
        }
    }
}
