using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>TalkWindow+dc3 and the current message's+d38 automatic timer.
    /// Independent of forced AUTO(+dc1), visibility(+dc4) and player preference.</summary>
    public sealed class LovePlusMessageControlState : IDisposable
    {
        private static readonly ConditionalWeakTable<object,LovePlusMessageControlState> Owners=new ConditionalWeakTable<object,LovePlusMessageControlState>();
        public static LovePlusMessageControlState ForProcess(object process)
        {
            if(process==null)throw new ArgumentNullException(nameof(process));
            return Owners.GetValue(process,_=>new LovePlusMessageControlState());
        }
        public byte SkipByte { get; private set; } = 1; //23f944
        public bool SkipEnabled => SkipByte!=0;
        public bool IsRetired { get; private set; }
        public ulong AutomaticNanoseconds { get; private set; }
        public event Action Changed;
        public void SetSkipEnabled(bool value)
        {
            RequireAlive(); var raw=value?(byte)1:(byte)0;
            if(SkipByte==raw)return;SkipByte=raw;Changed?.Invoke();
        }
        public void BeginLine() { RequireAlive(); AutomaticNanoseconds=0; }
        //23b404: only complete text and an idle voice add time. Forced AUTO
        //(519/1056) and520(false) share this real message counter. The player's
        //presentation AUTO preference remains independent of those switches.
        public bool TickAutomatic(ulong deltaNanoseconds,bool textComplete,bool voiceBusy,bool manualAuto,bool forcedAuto)
        {
            RequireAlive();
            if(!textComplete) return false;
            if((!SkipEnabled||manualAuto||forcedAuto)&&!voiceBusy)
                AutomaticNanoseconds=unchecked(AutomaticNanoseconds+deltaNanoseconds);
            return (!SkipEnabled||manualAuto||forcedAuto)&&!voiceBusy && AutomaticNanoseconds>=1000000000UL;
        }
        private void RequireAlive()
        {if(IsRetired)throw new ObjectDisposedException(nameof(LovePlusMessageControlState));}
        public void Dispose(){if(IsRetired)return;IsRetired=true;Changed?.Invoke();Changed=null;}
    }
}
