using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverSkinshipHost
    {
        public bool? NativeFeedbackVisible { get; private set; }
        public event Action<bool> NativeFeedbackVisibilityChanged;
        public event Action<bool> NativeHeartBowlVisibilityChanged;

        public uint SetNativeFeedbackVisibility(bool visible)
        {
            ThrowIfDisposed();
            NativeFeedbackVisible = visible;
            //Repeated commands still reset/create or destroy the same native
            //feedback groups; do not turn this into a change-only callback.
            NativeFeedbackVisibilityChanged?.Invoke(visible);
            return 1;
        }

        //1172 ->57ac80/55a554. This is a presentation command; it does not
        //change Hearts, scores, input/results, clocks or persistent state.
        public uint SetNativeHeartBowlVisibility(bool visible)
        {
            ThrowIfDisposed();
            NativeHeartBowlVisibilityChanged?.Invoke(visible);
            return 1;
        }
    }
}
