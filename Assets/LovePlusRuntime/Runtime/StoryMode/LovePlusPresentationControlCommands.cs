using System;
using System.Runtime.CompilerServices;
using System.Text;

namespace LovePlus.Scenario
{
    public static class LovePlusPresentationControlCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent=true;
            public bool? MessagePresent;
            public LovePlusMessageControlState Message;
            public LovePlusHardwarePositionState HardwarePosition;
            public Func<LovePlusStaffRollLcdObservation> StaffRoll;
            public bool? TextPresent;
            public Action<int,string> SetText;
            public Func<ushort,int,string> ResolveText;
            //Optional explicit native absent+544 observation. Existing complete
            //downloaded data is the normal present owner; legacy data stays unknown.
            public bool HeadCountDataPresent=true;
            public Action Validate;
        }
        private sealed class Binding
        {
            public ScenarioGameState State;public Inputs Input;
            public LovePlusLoverScriptProcessState Process,DateProcess;
            public LovePlusLoverDateStageContext DateStage;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime,Binding> Bindings=new ConditionalWeakTable<ScenarioRuntime,Binding>();
        public static void Bind(ScenarioRuntime runtime,Inputs input)
        {
            if(runtime==null||input==null)throw new ArgumentNullException();
            Bindings.Remove(runtime);Bindings.Add(runtime,new Binding {State=runtime.GameState,Input=input,
                Process=runtime.LoverScriptProcess,DateStage=runtime.LoverDateStageContext,DateProcess=runtime.LoverDateStageContext?.Process});
        }
        public static void ConfigureDefault(NativeCommandRegistry commands)
        {foreach(var id in new uint[]{520,1057,1077})commands.Register(id,Execute,replace:true);}
        public static void Configure(NativeCommandRegistry commands,ScenarioRuntime runtime,Inputs input)
        {
            Bind(runtime,input);
            foreach(var id in new uint[]{520,1057,1077})commands.Register(id,c=>
            {
                if(!ReferenceEquals(c.Runtime,runtime))throw new InvalidOperationException("Presentation control belongs to another VM.");
                return Execute(c);
            },replace:true);
        }
        private static Inputs Read(NativeCommandContext c)
        {
            if(!Bindings.TryGetValue(c.Runtime,out var b))throw new NotSupportedException("Presentation control needs the actual Message/LCD/text owners.");
            if(!ReferenceEquals(c.GameState,b.State)||!ReferenceEquals(c.Runtime.LoverScriptProcess,b.Process)||
                !ReferenceEquals(c.Runtime.LoverDateStageContext,b.DateStage)||!ReferenceEquals(c.Runtime.LoverDateStageContext?.Process,b.DateProcess)||
                b.DateStage?.IsDisposed==true)throw new InvalidOperationException("The presentation Process has retired or been replaced.");
            b.Input.Validate?.Invoke();return b.Input;
        }
        public static ScenarioCommandResult Execute(NativeCommandContext c)
        {
            var id=c.Operation.function_id;var arity=(uint)c.Arguments.Count;
            if((id==520||id==1077)&&arity==0)return ScenarioCommandResult.Completed(arity);
            var input=Read(c);
            if(id==520)
            {
                if(!input.ProcessPresent)return ScenarioCommandResult.Completed(arity);
                if(!input.MessagePresent.HasValue)throw new NotSupportedException("TalkWindow presence has not been observed.");
                if(input.MessagePresent.Value)(input.Message??throw new NotSupportedException("TalkWindow control is unavailable."))
                    .SetSkipEnabled(c.RequireLastArgument()!=0);
            }
            else if(id==1057)
            {
                var current=(input.HardwarePosition??throw new NotSupportedException("Actual global HardwarePosition is unavailable.")).Current;
                var result=current==1?1u:0u;
                if(input.ProcessPresent)
                {
                    if(input.StaffRoll==null)throw new NotSupportedException("The current Process credits owner has not been observed.");
                    var staff=input.StaffRoll();
                    if(staff.OwnerPresent)result=!staff.ChildLcd.HasValue||staff.ChildLcd.Value!=0&&staff.ChildLcd.Value!=2 ? 1u:0u;
                }
                return ScenarioCommandResult.Completed(result);
            }
            else if(id==1077)
            {
                if(!input.ProcessPresent)return ScenarioCommandResult.Completed(arity);
                if(!LovePlusGirlsRoomQueryCommands.TryReadMapForCommand(c,out var map))return ScenarioCommandResult.Completed(arity);
                var selector=c.RequireLastArgument();
                if(selector<65||selector>70)return ScenarioCommandResult.Completed(arity);
                var spot=new[]{201,203,204,306,402,403}[(int)selector-65];
                byte count=0;
                if(input.HeadCountDataPresent&&!new LovePlusDownloadedSpotEventState(map).TryReadHeadCount(spot,out count))
                    throw new NotSupportedException("The original downloaded head-count source is unavailable in this save.");
                if(!input.TextPresent.HasValue)throw new NotSupportedException("The shared native text owner presence is unobserved.");
                if(input.TextPresent.Value)
                {
                    if(input.SetText==null||input.ResolveText==null)throw new NotSupportedException("The actual head-count text consumer is unavailable.");
                    input.SetText(32,FormatHeadCount(count,input.ResolveText));
                }
            }
            else throw new ArgumentOutOfRangeException(nameof(c));
            return ScenarioCommandResult.Completed(arity);
        }
        public static string FormatHeadCount(int count,Func<ushort,int,string> text)
        {
            if(text==null)throw new ArgumentNullException(nameof(text));
            if(count>100000)count=99999;
            if(count<1)return text(0x100,0);
            var result=new StringBuilder();
            if(count>9)
            {
                var started=false;
                foreach(var divisor in new[]{10000,1000,100,10})
                {
                    var digit=count/divisor%10;
                    if(digit!=0||started){started=true;result.Append(text(0x100,digit));}
                }
                result.Append(text(0x100,30));
            }
            if(count%10!=0){result.Append(text(0x100,count%10));result.Append(text(0x100,29));}
            //3e8ba0's fixed output buffer appends at most29 native bytes. For
            //a raw byte headcount, the original localized table fits this bank.
            return result.ToString();
        }
    }
}
