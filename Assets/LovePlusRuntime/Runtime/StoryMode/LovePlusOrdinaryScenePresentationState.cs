using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Original StudioModelManager (23178c) presentation selectors and four
    /// scene slots. Slots are not four simultaneously rendered viewports.
    /// Presentation resources and renderer ownership remain with the host.
    /// </summary>
    public sealed class LovePlusOrdinaryScenePresentationState
    {
        private readonly byte[] modes = { 3, 3, 3, 3 };
        private readonly byte[] flags = new byte[4];
        private readonly byte[] savedModes = { 3, 3, 3, 3 };
        private readonly byte[] savedFlags = new byte[4];

        public short CameraSelector { get; set; }
        public int MotionSelector { get; set; }
        //23178c:+74 starts-1.230e24 stores the native33 raw girl directly;
        //it is independent of the renderer's converted presentation axis.
        public int CurrentCharacterAxis { get; private set; } = -1;
        public void ObserveCharacterAxis(uint raw)
        {
            if (raw < 3) CurrentCharacterAxis = (int)raw;
        }
        public byte ActiveIndex { get; private set; } = 1;
        public byte RenderStatus { get; private set; }
        public bool HasBackup { get; private set; }
        public short SavedCameraSelector { get; private set; } = -1;
        public int SavedMotionSelector { get; private set; }
        public byte GetMode(int index) => modes[index];
        public byte GetFlag(int index) => flags[index];
        public byte GetSavedMode(int index) => savedModes[index];
        public byte GetSavedFlag(int index) => savedFlags[index];

        //230f78: even selecting the current slot requests a render update.
        public void Select(byte index)
        {
            ActiveIndex = index;
            Invalidate();
        }

        //231678: call after the host has successfully applied the presentation.
        public void CompleteRender() => RenderStatus = 1;

        //230b80: slots 0/2 force flag1 for mode2. Compare the original signed
        //flag before truncating its new value; 255 and -1 differ at this boundary.
        public void SetSlot(uint index, uint mode, uint flag)
        {
            if (index >= 4 || mode >= 5) return;
            if ((index == 0 || index == 2) && mode == 2) flag = 1;
            var changed = ActiveIndex == index &&
                (modes[index] != mode || unchecked((uint)(sbyte)flags[index]) != flag);
            modes[index] = (byte)mode;
            flags[index] = unchecked((byte)flag);
            if (changed) Invalidate();
        }

        //230f04: broadcasts without the single-slot mode2 flag override.
        public void SetAll(uint mode, uint flag)
        {
            if (mode >= 5) return;
            if (ActiveIndex >= 4)
                throw new InvalidOperationException("Studio mode broadcast requires an original scene slot (0..3).");
            var changed = modes[ActiveIndex] != mode ||
                (sbyte)flags[ActiveIndex] != unchecked((int)flag);
            for (var index = 0; index < 4; index++)
            {
                modes[index] = (byte)mode;
                flags[index] = unchecked((byte)flag);
            }
            if (changed) Invalidate();
        }

        //230690: a second backup replaces the single slot, despite returning false.
        public bool Backup()
        {
            var first = !HasBackup;
            HasBackup = true;
            SavedCameraSelector = CameraSelector;
            SavedMotionSelector = MotionSelector;
            Array.Copy(modes, savedModes, 4);
            Array.Copy(flags, savedFlags, 4);
            return first;
        }

        //2309f4: only motion is narrowed here; the active slot is never restored.
        public bool Restore()
        {
            if (!HasBackup) return false;
            CameraSelector = SavedCameraSelector;
            MotionSelector = unchecked((short)SavedMotionSelector);
            HasBackup = false;
            var changed = false;
            for (var index = 0; index < 4; index++)
            {
                changed |= modes[index] != savedModes[index] || flags[index] != savedFlags[index];
                modes[index] = savedModes[index];
                flags[index] = savedFlags[index];
            }
            if (changed) Invalidate();
            return true;
        }

        //3f70a0 passes duration only with one argument;22d7a4 normalizes negatives.
        public static uint RestoreDuration(IReadOnlyList<uint> arguments)
        {
            if (arguments == null) throw new ArgumentNullException(nameof(arguments));
            if (arguments.Count != 1) return 0;
            return unchecked((int)arguments[0]) < 0 ? 4000u : arguments[0];
        }

        public void Change3DMode(bool enabled)
        {
            SetAll(enabled ? 3u : 2u, 1);
            if (!enabled) SetSlot(1, 4, 0);
        }

        private void Invalidate()
        {
            if (RenderStatus > 0 && RenderStatus < 3) RenderStatus = 2;
        }
    }
}
