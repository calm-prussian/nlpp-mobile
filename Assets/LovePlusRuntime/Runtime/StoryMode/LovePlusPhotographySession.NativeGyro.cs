namespace LovePlus.Scenario
{
    /// <summary>The input portion of globalCameraUI8a825c. It is borrowed by
    /// different ScriptProcess/film sessions, not owned by one of them.</summary>
    public sealed partial class LovePlusNativeCameraUiInputOwner
    {
        private object currentBorrower;
        public byte Mode { get; private set; }
        public bool IsDestroyed { get; private set; }
        internal LovePlusNativePhotographyPresentationState Photography { get; } = new LovePlusNativePhotographyPresentationState();
        public event System.Action Destroyed;
        internal event System.Action<byte> ModeChanged;
        internal void Borrow(object borrower)
        {
            if(IsDestroyed)throw new System.ObjectDisposedException(nameof(LovePlusNativeCameraUiInputOwner));
            currentBorrower=borrower;
        }
        internal void Retire(object borrower)
        {
            if (IsDestroyed || !ReferenceEquals(currentBorrower, borrower)) return;
            //1741cc retires CameraUI without an input-mode transition.
            RetireControlRecord();
            Photography.ClearProbability();
            Mode = 6;
            IsDestroyed = true;
            currentBorrower = null;
            Destroyed?.Invoke();
            Destroyed = null;
            ModeChanged = null;
        }
        private void SetMode(byte mode)
        {
            if (IsDestroyed || Mode == mode) return;
            Mode = mode;
            ModeChanged?.Invoke(mode);
        }

        internal void AdvanceIdle(bool busy, bool lButtonActive = false)
        {
            if (busy) return;
            if (Mode == 0) SetMode(1);
            else if (Mode == 1 && lButtonActive) SetMode(2);
            else if (Mode == 2 && !lButtonActive) SetMode(1);
        }

        internal void EnterView()
        {
            if (Mode == 0) SetMode(1);
            if (Mode == 1) SetMode(3);
            else if (Mode == 2) SetMode(4);
        }

        internal void CloseView()
        {
            if (Mode == 3) SetMode(1);
            else if (Mode == 4) SetMode(2);
        }
    }

    public sealed partial class LovePlusPhotographySession
    {
        //Original CameraUI8a825c+4, independent of its film/CameraWork bytes.
        //Absent read-only archive scenes never callCreateNativeGyroOwner.
        public LovePlusNativeCameraUiInputOwner NativeGyroOwner { get; private set; }
        public byte? NativeGyroMode => NativeGyroOwner?.Mode;
        private bool nativeInputOwnerAdopted;
        private System.Func<LovePlusNativeCameraUiInputOwner> globalCameraOwner;
        public void BindGlobalCameraOwner(System.Func<LovePlusNativeCameraUiInputOwner> borrow)
        {
            globalCameraOwner = borrow ?? throw new System.ArgumentNullException(nameof(borrow));
            if (NativeGyroOwner != null) BindNativeGyroOwner(globalCameraOwner());
        }
        public void BindNativeGyroOwner(LovePlusNativeCameraUiInputOwner owner)
        {
            if(owner==null)throw new System.ArgumentNullException(nameof(owner));
            if(ReferenceEquals(owner,NativeGyroOwner)){owner.Borrow(this);return;}
            //An initial scene-local placeholder may already have prepared its
            //view before the first host frame. Adopting the actual global
            //owner is not an active owner replacement.
            if(nativeInputOwnerAdopted&&(taskExists||IsStoryView))
                throw new System.InvalidOperationException("Cannot replace an active camera input owner.");
            NativeGyroOwner=owner;
            if (!nativeInputOwnerAdopted) nativePhotographyState.ApplyWritesTo(owner.Photography);
            nativePhotographyState = owner.Photography;
            exists = true;
            NativeGyroOwner.Borrow(this);
            nativeInputOwnerAdopted=true;
            if(IsStoryView)NativeGyroOwner.EnterView();
            PresentationControlsChanged?.Invoke();
        }
        private void CreateNativeGyroOwner()
        {
            if(NativeGyroOwner!=null)return;
            if (globalCameraOwner != null) { BindNativeGyroOwner(globalCameraOwner()); return; }
            NativeGyroOwner=new LovePlusNativeCameraUiInputOwner(); //174824 constructor.
            nativePhotographyState.ApplyWritesTo(NativeGyroOwner.Photography);
            nativePhotographyState = NativeGyroOwner.Photography;
            NativeGyroOwner.Borrow(this);
        }
        public void RetireNativeGyroOwner()
        {
            var owner=NativeGyroOwner;NativeGyroOwner=null;
            exists=false;
            HasEventPhotographView=false;
            ClearEventPhotographBuffer();
            owner?.Retire(this);
        }
        public void AdvanceNativeGyroIdle(bool lButtonActive = false)
        {
            // 16fb58 normal CameraUI standby tick; PAD_L (0x200) toggles Mode 1 <-> 2.
            NativeGyroOwner?.AdvanceIdle(taskExists||IsStoryView, lButtonActive);
            NativeGyroOwner?.AdvanceControlPresentation();
        }
        private void EnterNativeGyroView()
        {
            NativeGyroOwner?.EnterView();
        }
        private void CloseNativeGyroView()
        {
            NativeGyroOwner?.CloseView();
        }
    }
}
