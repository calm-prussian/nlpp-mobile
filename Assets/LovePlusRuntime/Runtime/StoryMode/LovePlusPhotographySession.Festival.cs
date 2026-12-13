using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusPhotographySession
    {
        // Global camera+78..98, distinct from persistent Player CameraWork.
        private LovePlusNativePhotographyPresentationState nativePhotographyState = new LovePlusNativePhotographyPresentationState();
        private int[] nativeCaptureSettings => nativePhotographyState.Settings;
        private bool nativeCaptureSettingsBound => nativePhotographyState.SettingsBound;
        private bool festivalSettings { get => nativePhotographyState.Festival ?? false; set => nativePhotographyState.Festival = value; }
        private bool[] nativeFilterAvailability { get => nativePhotographyState.Filters; set => nativePhotographyState.Filters = value; }
        public bool IsCreated => NativeGyroOwner != null && !NativeGyroOwner.IsDestroyed;
        public bool FestivalThreeDimensional { get => nativePhotographyState.ThreeDimensional ?? false; private set => nativePhotographyState.ThreeDimensional = value; }
        public bool ExitControlRestricted { get => nativePhotographyState.Restricted ?? false; private set => nativePhotographyState.Restricted = value; }
        public event Action PresentationControlsChanged;
        public int[] CaptureNativeSettings() => (int[])nativeCaptureSettings.Clone();
        public bool[] CaptureAvailableFilters()
        {
            if (nativeFilterAvailability != null) return (bool[])nativeFilterAvailability.Clone();
            var result = new bool[19]; result[0] = true;
            for (var item = 0; item < 18; item++) result[item + 1] = stock != null && stock.IsOwned(0, item);
            return result;
        }

        private void ReadWorkIntoCamera(bool resetSpecialBodies)
        {
            var descriptor = work.CaptureOriginalSettings();
            nativePhotographyState.WriteSetting(0, 1);
            if (resetSpecialBodies)
            {
                nativePhotographyState.WriteSetting(1, 0); nativePhotographyState.WriteSetting(2, 0); nativePhotographyState.WriteSetting(7, 0);
                for (var field = 4; field <= 8; field++)
                    if (unchecked((sbyte)descriptor[field]) > 0)
                        nativePhotographyState.WriteSetting(CameraSettingsIndex(field), unchecked((sbyte)descriptor[field]));
            }
            else
                for (var field = 4; field <= 8; field++)
                    nativePhotographyState.WriteSetting(CameraSettingsIndex(field), unchecked((sbyte)descriptor[field]));
            if (descriptor[9] == 1) nativePhotographyState.WriteSetting(7, unchecked((sbyte)descriptor[10]));
            else if (descriptor[9] == 2) nativePhotographyState.WriteSetting(2, unchecked((sbyte)descriptor[10]));
            else if (descriptor[9] == 3) nativePhotographyState.WriteSetting(1, unchecked((sbyte)descriptor[10]));
        }
        private static int CameraSettingsIndex(int descriptor) => descriptor == 4 ? 8 : descriptor == 5 ? 6 : descriptor - 3;
        private byte[] CaptureFeedbackSettings()
        {
            var result = work.CaptureOriginalSettings();
            if (!nativeCaptureSettingsBound) return result;
            for (var field = 4; field <= 8; field++) result[field] = unchecked((byte)nativeCaptureSettings[CameraSettingsIndex(field)]);
            return result;
        }

        // 4002f0 borrows the same8a825c and backs up remaining in Process+2a8.
        // Return the backup to the caller's actual Process owner, never the VM/save.
        public int BeginFestival(bool threeDimensional, uint girl)
        {
            Create();
            ReadWorkIntoCamera(true);
            var previous = Remaining;
            FestivalThreeDimensional = threeDimensional;
            festivalSettings = true;
            CaptureFilterItem = -1; storyFilter = -1;
            //400360 ->11a48c is memset(...,19,1), not a disable bank.
            nativeFilterAvailability = new bool[19];
            for (var index = 0; index < 19; index++) nativeFilterAvailability[index] = true;
            Capacity = Remaining = 1;
            nativePhotographyState.WriteSetting(0, 1);
            nativePhotographyState.WriteSetting(6, 4);
            sceneFilmInitialized = true;
            PresentationControlsChanged?.Invoke();
            return previous;
        }

        // Original1037 restores settings and film; it does not destroy camera.
        public void RestoreFestival(int savedRemaining)
        {
            if (!IsCreated) return;
            ReadWorkIntoCamera(false);
            festivalSettings = false;
            CaptureFilterItem = ReadCaptureFilter(); storyFilter = CaptureFilterItem;
            //1037 marks owned filters without clearing the existing bank.
            if (nativeFilterAvailability != null && stock != null)
                for (var item = 0; item < 18; item++)
                    if (stock.IsOwned(0, item)) nativeFilterAvailability[item + 1] = true;
            Capacity = Remaining = Math.Max(0, Math.Min(99, savedRemaining));
            sceneFilmInitialized = true;
            PresentationControlsChanged?.Invoke();
        }

        // 173ae4: this byte masks the existing Return control, not film spending.
        public void SetSpotPhotographEndless(bool enabled)
        {
            if (!IsCreated) return;
            ExitControlRestricted = enabled;
            if (enabled && Remaining == 0) Remaining = Math.Min(Capacity, 1);
            PresentationControlsChanged?.Invoke();
        }

        private void InitializeNativeSceneSettings()
        {
            //173d28/173d68 writes the descriptor fields even when zero, but
            //does not clear+40 or the previously available filter bank.
            ReadWorkIntoCamera(false);
            FestivalThreeDimensional = false; festivalSettings = false;
            CaptureFilterItem = ReadCaptureFilter(); storyFilter = CaptureFilterItem;
        }
    }
}
