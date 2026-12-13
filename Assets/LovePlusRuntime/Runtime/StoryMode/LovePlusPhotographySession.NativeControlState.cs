using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusNativeCameraUiInputOwner
    {
        // 724ed4 reads CameraUI+60 -> UI+7c, independently of input Mode+4.
        // The portrait presenter reports the established categories at actual
        // UI boundaries. Idle0/1/2 and closing8 all map to category1.
        private uint controlCategory;
        private bool controlCloseRequested;
        internal byte ScriptControlRequest { get; private set; }
        public uint OriginalControlCategory => IsDestroyed ? 0u : controlCategory;

        internal void RequestScriptPreparation()
        {
            if (!IsDestroyed && OriginalControlCategory < 3) ScriptControlRequest = 2;
        }

        internal void RequestScriptClose()
        {
            if (IsDestroyed) return;
            if (OriginalControlCategory >= 3) ScriptControlRequest = 3;
            else if (ScriptControlRequest == 2) ScriptControlRequest = 0;
        }

        internal void ObserveControlViewReady(byte inputMode)
        {
            if (IsDestroyed) throw new ObjectDisposedException(nameof(LovePlusNativeCameraUiInputOwner));
            // The real rendered ordinary view has completed the request2
            // standby path, then171fb0's raw3 -> raw4 for input modes3/4.
            controlCategory = inputMode is 3 or 4 ? 4u : 1u;
            controlCloseRequested = false;
            if (ScriptControlRequest == 2) ScriptControlRequest = 0;
        }

        internal void ObserveControlViewClosed()
        {
            if (IsDestroyed) return;
            if (ScriptControlRequest == 3)
            {
                CloseView();
                controlCloseRequested = true;
                ScriptControlRequest = 0;
            }
            //171fb0 raw4 returns raw3 when input returns0/1/2/6.
            if (controlCategory == 4 && Mode is not (3 or 4)) controlCategory = 3;
        }

        internal bool PrepareControlForFreeTime()
        {
            if (OriginalControlCategory < 3) return true;
            //174674 requests close3,171fb0 supplies target2 and changes the
            //already hidden ordinary view from standby3 into closing8.
            controlCloseRequested = true;
            return false;
        }

        internal void AdvanceControlPresentation()
        {
            if (!controlCloseRequested || IsDestroyed) return;
            if (controlCategory == 3)
            {
                controlCategory = 1;
                // The original closing8 step0 has already hidden the view
                // and writes input Mode0 before its remaining hide delay.
                SetMode(0);
                controlCloseRequested = false;
            }
        }

        internal void RetireControlRecord()
        {
            controlCategory = 0;
            controlCloseRequested = false;
            ScriptControlRequest = 0;
        }
    }

    public sealed partial class LovePlusPhotographySession
    {
        public bool BlocksScriptTouch => NativeGyroOwner?.OriginalControlCategory >= 4;

        public bool PrepareForFreeTime() => NativeGyroOwner?.PrepareControlForFreeTime() ?? true;

        public bool CanOfferFreeTimeSpecialAction
        {
            get
            {
                var camera = NativeGyroOwner;
                if (camera == null || camera.IsDestroyed || camera.OriginalControlCategory > 2) return false;
                if (!nativePhotographyState.Remaining.HasValue)
                    throw new NotSupportedException("The actual global CameraUI film remainder is unavailable.");
                return nativePhotographyState.Remaining.Value > 0;
            }
        }

        private void ObserveNativeControlViewReady() => NativeGyroOwner?.ObserveControlViewReady(
            IsStoryView ? NativeGyroOwner.Mode : (byte)0);

        private void ObserveNativeControlViewClosed() => NativeGyroOwner?.ObserveControlViewClosed();
    }
}
