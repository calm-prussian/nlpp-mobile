using System;

namespace LovePlus.Scenario
{
    /// <summary>App HardwarePosition LCD observation,6bbf18/6bb8a4/6bb940.
    /// Values are native logical display positions, never Unity width/height.</summary>
    public sealed class LovePlusHardwarePositionState
    {
        public byte DefaultLcd { get; private set; } = 1;
        public byte OverrideLcd { get; private set; } = 1;
        public byte OverrideEnabled { get; private set; }
        public bool IsKnown { get; private set; } = true;
        public byte Current
        {
            get
            {
                if(!IsKnown)throw new NotSupportedException("The actual HardwarePosition owner is unavailable.");
                return OverrideEnabled!=0 && OverrideLcd!=4 ? OverrideLcd : DefaultLcd;
            }
        }
        public event Action<byte> Changed;
        public void Initialize()
        {
            //6bb8a4 allocates listener storage and ends with DefaultLCD0.
            //The portrait port keeps this observed native initialized position;
            //it does not infer a display from aspect ratio or device gyro.
            IsKnown=true;DefaultLcd=0;Changed?.Invoke(Current);
        }
        public void ObserveDefault(byte value)
        {RequireKnown();DefaultLcd=value;Changed?.Invoke(Current);}
        public void SetOverride(byte enabled,byte value,bool notify=true)
        {
            RequireKnown();OverrideEnabled=enabled;OverrideLcd=enabled==0?(byte)4:value;
            //6bbb14 writes silently;6bbc14 also notifies registered children.
            if(notify)Changed?.Invoke(Current);
        }
        public void Invalidate(){IsKnown=false;}
        private void RequireKnown(){if(!IsKnown)throw new NotSupportedException("HardwarePosition has retired.");}
    }
    public readonly struct LovePlusStaffRollLcdObservation
    {
        public readonly bool OwnerPresent;
        public readonly byte? ChildLcd;
        public LovePlusStaffRollLcdObservation(bool present,byte? childLcd=null)
        {OwnerPresent=present;ChildLcd=childLcd;}
    }
}
