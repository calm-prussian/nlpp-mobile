using System;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>173918/173b28 request bytes and22dd98/22d598's two
    /// logical camera channels. Physical hardware is a separate producer.</summary>
    public sealed class LovePlusNativeGyroInputState : IScenarioGyroInputSource
    {
        private readonly IScenarioGyroInputSource hardware;
        private readonly Func<Quaternion?> attitude;
        private readonly bool[] channels = new bool[2];
        private readonly Quaternion?[] reference = new Quaternion?[2];
        private object activeScope;
        private object presentationScope;
        private Action<byte> onModeChanged;
        private Action onPresentationDestroyed;
        public byte? PresentationMode { get; private set; }
        public bool CameraControlEnabled { get; private set; }
        public bool ViewInputActive { get; private set; }
        public bool PresentationRefreshRequested { get; private set; }
        public byte FirstRequest { get; private set; }
        public byte SecondRequest { get; private set; }
        public byte Depth { get; private set; }
        public bool AnytimeOverrideActive { get; private set; }
        private Quaternion? anytimeReference;
        public bool ChannelEnabled(int channel) => channels[channel];

        public LovePlusNativeGyroInputState(IScenarioGyroInputSource hardware, Func<Quaternion?> attitude = null)
        { this.hardware = hardware; this.attitude = attitude; }

        //This is the real presentation owner's observed +4 byte, not Lover/
        //Friend mode. Null is the original absence of8a825c.
        public void SetPresentationMode(byte? mode) => PresentationMode = mode;

        //170e94 runs before the actual CameraUI+4 write. This adjusts the
        //two request banks' input depth when standby/viewfinder modes change;
        //it does not consume the camera's existing opening RNG a second time.
        public void TransitionPresentationMode(byte mode)
        {
            var before=PresentationMode ?? 0;
            var first=FirstRequest!=0;var second=SecondRequest!=0;
            void PushCount(int count){while(count-->0)Push();}
            void PopCount(int count){while(count-->0)Pop();}
            void Standby(){CameraControlEnabled=false;ViewInputActive=false;}
            void View(){CameraControlEnabled=hardware!=null;ViewInputActive=true;}
            void Refresh(){PresentationRefreshRequested=true;}
            if((before==0||before==5||before==6)&&mode==1)
            {Standby();if(first)Push();Refresh();}
            else if(before==1&&mode==2){Standby();if(first)Push();}
            else if(before==2&&mode==1){Standby();if(first)Pop();}
            else if(before==1&&mode==3||before==2&&mode==4)
            {
                View();if(first!=second){if(second)PushCount(before==2?2:1);else PopCount(before==2?2:1);}Refresh();
            }
            else if(before==3&&mode==1||before==4&&mode==2)
            {
                Standby();if(first!=second){if(first)PushCount(before==4?2:1);else PopCount(before==4?2:1);}Refresh();
            }
            else if(before==3&&mode==4){View();if(second)Push();}
            else if(before==4&&mode==3){View();if(second)Pop();}
            else if((before==1||before==2||before==3||before==4)&&(mode==5||mode==6))
            {
                Standby();
                if(before<=2){if(first)PopCount(before==2?2:1);}
                else if(second)PopCount(before==4?2:1);
                Refresh();
            }
            PresentationMode=mode;
            hardware?.SetEnabled(channels[0]||channels[1]||AnytimeOverrideActive);
        }

        public void ObservePresentation(object scope, byte? mode)
        {
            if (!ReferenceEquals(scope, presentationScope))
            {
                if (presentationScope is LovePlusNativeCameraUiInputOwner previous)
                {
                    previous.ModeChanged -= onModeChanged;
                    previous.Destroyed -= onPresentationDestroyed;
                }
                onModeChanged = null;
                onPresentationDestroyed = null;
                // 41049c and 1741cc only create/retire CameraUI. The global
                // InputManager channels, depth and calibration survive both.
                // Explicit mode changes still follow 170e94.
                presentationScope = scope;
                PresentationMode = mode.HasValue ? (byte?)0 : null;
                FirstRequest = SecondRequest = 0;
                AnytimeOverrideActive = false;
                anytimeReference = null;
                activeScope = null;
                PresentationRefreshRequested = false;
                if (scope is LovePlusNativeCameraUiInputOwner cameraUi)
                {
                    onModeChanged = value =>
                    {
                        if (ReferenceEquals(cameraUi, presentationScope))
                            ObservePresentation(cameraUi, value);
                    };
                    onPresentationDestroyed = () => RetirePresentation(cameraUi);
                    cameraUi.ModeChanged += onModeChanged;
                    cameraUi.Destroyed += onPresentationDestroyed;
                }
            }
            if (mode.HasValue && PresentationMode != mode) TransitionPresentationMode(mode.Value);
            else if (!mode.HasValue) PresentationMode = null;
        }

        public void RetirePresentation(object scope)
        {
            if (ReferenceEquals(scope, presentationScope)) ObservePresentation(null, null);
        }
        public bool Enabled => PresentationMode == 1 || PresentationMode == 2 ? FirstRequest != 0 :
            PresentationMode == 3 || PresentationMode == 4 ? SecondRequest != 0 : channels[0] || channels[1];

        private void Enable(int channel, bool reset)
        {
            if (hardware == null || channels[channel]) return;
            channels[channel] = true;
            if (reset) reference[channel] = attitude?.Invoke();
        }
        private void Disable(int channel) { if (hardware != null) channels[channel] = false; }
        private void Push()
        {
            if (hardware == null || Depth == 2) return;
            if (Depth == 0) { Depth = 1; Enable(0, true); }
            else { Depth = 2; Disable(0); Enable(1, true); }
        }
        private void Pop()
        {
            if (hardware == null) return;
            if (Depth == 1) { Depth = 0; Disable(0); }
            else if (Depth == 2) { Depth = 1; Disable(1); Enable(0, false); }
        }
        public void SetEnabled(bool enabled)
        {
            if (PresentationMode == 1 || PresentationMode == 2)
            {
                if (enabled && FirstRequest == 0)
                { if (PresentationMode == 2) Push(); Push(); }
                else if (!enabled && FirstRequest != 0)
                { if (PresentationMode == 2) Pop(); Pop(); }
                FirstRequest = enabled ? (byte)1 : (byte)0;
            }
            else if (PresentationMode == 3 || PresentationMode == 4)
            {
                if (enabled && SecondRequest == 0)
                { if (PresentationMode == 4) Push(); Push(); }
                else if (!enabled && SecondRequest != 0)
                { if (PresentationMode == 4) Pop(); Pop(); }
                SecondRequest = enabled ? (byte)1 : (byte)0;
            }
            else if (enabled) Enable(0, true);
            else { Disable(1); Disable(0); }
            hardware?.SetEnabled(channels[0] || channels[1] || AnytimeOverrideActive);
        }

        // Mobile [L] Anytime Gyro (0x22d3ac / 0x16fb58 PAD_L 0x200): recalibrates
        // current attitude on activation and releases cleanly when toggled off.
        public void SetAnytimeOverride(bool enabled)
        {
            if (AnytimeOverrideActive == enabled) return;
            AnytimeOverrideActive = enabled;
            anytimeReference = enabled ? attitude?.Invoke() : null;
            hardware?.SetEnabled(channels[0] || channels[1] || AnytimeOverrideActive);
        }

        public IScenarioGyroInputSource ForScope(object scope, Func<bool> isAlive = null)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            return new Scoped(this, scope, isAlive);
        }
        public void ReleaseScope(object scope)
        {
            if (!ReferenceEquals(scope, activeScope)) return;
            channels[0] = channels[1] = false; Depth = FirstRequest = SecondRequest = 0;
            AnytimeOverrideActive = false; anytimeReference = null;
            activeScope = null; hardware?.SetEnabled(false);
        }
        public bool TryReadDelta(out Quaternion delta)
        {
            delta = Quaternion.identity;
            var channel = channels[1] ? 1 : 0;
            if (channels[channel])
            {
                var sample = attitude?.Invoke();
                if (!sample.HasValue) return false;
                if (!reference[channel].HasValue) reference[channel] = sample;
                delta = Quaternion.Inverse(reference[channel].Value) * sample.Value;
                return true;
            }
            if (!AnytimeOverrideActive) return false;
            var overrideSample = attitude?.Invoke();
            if (!overrideSample.HasValue) return false;
            if (!anytimeReference.HasValue) anytimeReference = overrideSample;
            delta = Quaternion.Inverse(anytimeReference.Value) * overrideSample.Value;
            return true;
        }

        private sealed class Scoped : IScenarioGyroInputSource
        {
            private readonly LovePlusNativeGyroInputState owner;
            private readonly object scope;
            private readonly Func<bool> isAlive;
            public Scoped(LovePlusNativeGyroInputState owner, object scope, Func<bool> isAlive)
            { this.owner = owner; this.scope = scope; this.isAlive = isAlive; }
            private void RequireAlive()
            {
                if (isAlive?.Invoke() == false) throw new InvalidOperationException("The gyro script input owner has retired.");
            }
            public bool Enabled { get { RequireAlive(); return owner.Enabled; } }
            public void SetEnabled(bool enabled)
            {
                RequireAlive();
                if (enabled) owner.activeScope = scope;
                else if (owner.activeScope != null && !ReferenceEquals(owner.activeScope, scope))
                    throw new InvalidOperationException("An old gyro scene cannot stop the current input owner.");
                owner.SetEnabled(enabled);
            }
        }
    }
}
