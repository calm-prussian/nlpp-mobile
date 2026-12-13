using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public interface ILovePlusNativeSoundEffectPlayback
    {
        long Start(short fadeFrames);
        bool IsPlaying(long handle);
        void Stop(long handle, short fadeFrames);
        void SetVolume(long handle, float gain, short fadeFrames);
    }

    // 6db4b4/6db598/6db2cc share the manager's sixteen +388 records.
    // Sound handles and the monotonic millisecond clock belong to the host.
    public sealed class LovePlusNativeSoundEffectPool
    {
        public const int Capacity = 16;
        public sealed class Slot
        {
            public uint Selector { get; internal set; } = uint.MaxValue;
            public byte State { get; internal set; }
            public short FadeFrames { get; internal set; }
            public long Handle { get; internal set; } = -1;
            public long DeadlineMilliseconds { get; internal set; }
            internal ILovePlusNativeSoundEffectPlayback Playback;
            internal void Clear()
            {
                Selector = uint.MaxValue; State = 0; Handle = -1;
                DeadlineMilliseconds = 0; Playback = null;
                // Native clear does not write the old +0a fade word.
            }
        }

        private readonly Slot[] slots = new Slot[Capacity];
        public IReadOnlyList<Slot> Slots { get; }
        public LovePlusNativeSoundEffectPool()
        {
            for (var index = 0; index < Capacity; index++) slots[index] = new Slot();
            Slots = Array.AsReadOnly(slots);
        }
        public bool IsBusy
        {
            get { foreach (var slot in slots) if (slot.State == 1 || slot.State == 4) return true; return false; }
        }

        public static short FadeFrames(uint rawMilliseconds)
        {
            var frames = unchecked((int)rawMilliseconds * 60 + 999) / 1000;
            return (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, frames));
        }

        public long Play(uint selector, uint fade, uint delay, long now, ILovePlusNativeSoundEffectPlayback playback)
        {
            if (playback == null) return -1;
            var frames = FadeFrames(fade);
            foreach (var slot in slots)
            {
                if (slot.State != 0) continue;
                slot.Selector = selector; slot.Playback = playback; slot.FadeFrames = frames;
                slot.DeadlineMilliseconds = unchecked(now + (int)delay);
                if (unchecked((int)delay) > 0) slot.State = 4;
                else
                {
                    slot.State = 1;
                    var handle = playback.Start(frames);
                    if (ReferenceEquals(slot.Playback, playback) && slot.State == 1) slot.Handle = handle;
                    return handle;
                }
                return slot.Handle;
            }
            // Original overflow still plays, immediately, without a tracked
            // record. It neither steals a slot nor adds another wait owner.
            return playback.Start(frames);
        }

        public long PlayEnvironment(uint selector, uint fade, long now, ILovePlusNativeSoundEffectPlayback playback)
        {
            if (playback == null) return -1;
            Slot first = null;
            foreach (var slot in slots)
            {
                if (slot.State == 2)
                {
                    if (slot.Selector == selector) return slot.Handle;
                    slot.Playback.Stop(slot.Handle, 12);
                    slot.Clear();
                }
                if (first == null && slot.State == 0) first = slot;
            }
            return StartSpecial(first, 2, selector, FadeFrames(fade), now, playback);
        }

        public long PlayFootsteps(uint option, long now, ILovePlusNativeSoundEffectPlayback playback)
        {
            var selector = FootstepSelector(option);
            if (selector == uint.MaxValue) { StopFootsteps(200); return -1; }
            if (playback == null) return -1;
            Slot first = null;
            foreach (var slot in slots)
            {
                var replaced = slot.State == 3;
                if (replaced) { slot.Playback.Stop(slot.Handle, 12); slot.Clear(); }
                if (first == null && slot.State == 0) first = slot;
                if (replaced) break;
            }
            return StartSpecial(first, 3, selector, 0, now, playback);
        }

        public static uint FootstepSelector(uint option)
        {
            switch (option & 255)
            {
                case 0: return 0x01000357;
                case 1: return 0x01000355;
                case 2: return 0x01000356;
                default: return uint.MaxValue;
            }
        }

        private static long StartSpecial(Slot slot, byte state, uint selector, short frames, long now,
            ILovePlusNativeSoundEffectPlayback playback)
        {
            if (slot == null) return playback.Start(frames);
            slot.State = state; slot.Selector = selector; slot.Playback = playback;
            var handle = playback.Start(frames);
            if (ReferenceEquals(slot.Playback, playback) && slot.State == state)
            { slot.Handle = handle; slot.FadeFrames = frames; slot.DeadlineMilliseconds = now; }
            return handle;
        }

        public void Stop(uint selector, uint fade)
        {
            foreach (var slot in slots)
            {
                if (slot.Selector != selector) continue;
                if (slot.State == 4) { slot.Clear(); return; }
                if (slot.State == 1) { slot.Playback.Stop(slot.Handle, FadeFrames(fade)); return; }
            }
        }

        public void StopEnvironment(uint fade)
        {
            foreach (var slot in slots)
                if (slot.State == 2) { slot.Playback.Stop(slot.Handle, FadeFrames(fade)); slot.Clear(); }
        }

        public void StopFootsteps(uint fade)
        {
            foreach (var slot in slots)
                if (slot.State == 3) { slot.Playback.Stop(slot.Handle, FadeFrames(fade)); slot.Clear(); return; }
        }

        public void SetEnvironmentVolume(float gain, short frames)
        {
            foreach (var slot in slots)
                if (slot.State == 2 || slot.State == 3)
                    slot.Playback.SetVolume(slot.Handle, gain, frames);
        }

        public void Tick(long now)
        {
            foreach (var slot in slots)
            {
                if (slot.State == 1 || slot.State == 2)
                {
                    if (!slot.Playback.IsPlaying(slot.Handle)) slot.Clear();
                }
                else if (slot.State == 4 && now >= slot.DeadlineMilliseconds)
                {
                    slot.State = 1;
                    var playback = slot.Playback;
                    var handle = playback.Start(slot.FadeFrames);
                    if (ReferenceEquals(slot.Playback, playback) && slot.State == 1) slot.Handle = handle;
                }
            }
        }

        // Caller retires all output handles, including untracked overflow,
        // before clearing records at an explicit scene boundary.
        public void Reset() { foreach (var slot in slots) slot.Clear(); }
    }
}
