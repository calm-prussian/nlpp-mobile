using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public interface ILovePlusNativeVoicePlayback
    {
        bool IsReady { get; }
        bool Acquire();
        void Release();
        long Start();
        bool IsPlaying(long handle);
        void SetVolume(long handle, float gain, short frames);
        void Stop(long handle);
        void Started(uint selector, short tag);
        void Finished(uint selector, short tag);
    }

    // 6da9b8 -> manager+44/+8, sixteen 38-byte records; 6d99e8 updates.
    public sealed class LovePlusNativeVoiceQueue
    {
        public const int Capacity = 16;
        public sealed class Slot
        {
            public short Tag { get; internal set; }
            public ushort Order { get; internal set; }
            public byte Volume { get; internal set; }
            public uint Selector { get; internal set; } = uint.MaxValue;
            public long Handle { get; internal set; } = -1;
            public long EnqueuedMilliseconds { get; internal set; }
            public long DelayMilliseconds { get; internal set; }
            public long StopAtMilliseconds { get; internal set; } = long.MaxValue;
            internal ILovePlusNativeVoicePlayback Playback;
            internal void Clear()
            {
                Tag = 0; Order = 0; Selector = uint.MaxValue; Handle = -1;
                EnqueuedMilliseconds = DelayMilliseconds = 0; StopAtMilliseconds = long.MaxValue; Playback = null;
                // Original clear does not write the volume byte.
            }
        }
        private readonly Slot[] slots = new Slot[Capacity];
        private int generation;
        public IReadOnlyList<Slot> Slots { get; }
        public bool StopEnabled { get; set; } = true;
        public bool LastUpdateHadActiveVoice { get; private set; }
        public LovePlusNativeVoiceQueue()
        {
            for (var i = 0; i < Capacity; i++) slots[i] = new Slot();
            Slots = Array.AsReadOnly(slots);
        }
        public bool IsBusy
        {
            get { foreach (var slot in slots) if (slot.Selector != uint.MaxValue) return true; return false; }
        }
        public static uint NormalizeVoiceId(uint selector) => selector != uint.MaxValue && (selector & 0xff000000) == 0x10000000
            ? unchecked(selector + 0xf0014b83) : selector;
        private Slot FirstFree()
        { foreach (var slot in slots) if (slot.Selector == uint.MaxValue) return slot; return null; }

        public long Enqueue(uint selector, uint delay, int volume, int tag, bool append, long now, ILovePlusNativeVoicePlayback playback)
        {
            if (selector == uint.MaxValue || playback == null) return -1;
            var epoch = generation;
            Slot chosen = null; ushort order = 0;
            for (var i = 0; i < Capacity; i++)
            {
                var slot = slots[i];
                if (slot.Selector == uint.MaxValue || slot.Tag != tag) continue;
                if (!append)
                {
                    for (var j = i; j < Capacity; j++)
                        if (slots[j].Selector != uint.MaxValue && slots[j].Tag == tag)
                        { StopSlot(slots[j], 100, now); if (generation != epoch) return -1; }
                    if (slot.Selector == uint.MaxValue) chosen = slot;
                    break;
                }
                if (order <= slot.Order) order = unchecked((ushort)(slot.Order + 1));
            }
            chosen = chosen ?? FirstFree();
            if (chosen == null) return -1; // Voice overflow drops; unlike general SE it does not start untracked.
            long handle = -1;
            if (order == 0 && unchecked((int)delay) <= 0 && playback.IsReady)
            {
                handle = playback.Start();
                if (generation != epoch || handle == -1) return -1;
                volume = Math.Max(0, Math.Min(127, volume));
                if (volume < 127) playback.SetVolume(handle, volume * .007874016f, 0);
                playback.Started(selector, unchecked((short)tag));
                if (generation != epoch) return -1;
            }
            if (!playback.Acquire() || generation != epoch) return -1;
            chosen.Tag = unchecked((short)tag); chosen.Order = order; chosen.Volume = unchecked((byte)volume);
            chosen.Selector = selector; chosen.Handle = handle; chosen.Playback = playback;
            chosen.EnqueuedMilliseconds = now; chosen.DelayMilliseconds = unchecked((int)delay); chosen.StopAtMilliseconds = long.MaxValue;
            return handle;
        }

        private void ClearSlot(Slot slot)
        {
            var epoch = generation; var playback = slot.Playback;
            playback.Finished(slot.Selector, slot.Tag);
            if (generation != epoch) return;
            playback.Release();
            if (generation == epoch) slot.Clear();
        }
        private void StopSlot(Slot slot, uint fade, long now)
        {
            if (slot.Selector == uint.MaxValue) return;
            if (slot.Handle == -1) { ClearSlot(slot); return; }
            var delay = Math.Max(0, unchecked((int)fade));
            var epoch = generation;
            slot.Playback.SetVolume(slot.Handle, 0, LovePlusNativeSoundEffectPool.FadeFrames((uint)delay));
            if (generation == epoch) slot.StopAtMilliseconds = unchecked(now + delay);
        }
        public void StopAll(uint fade, long now)
        {
            if (!StopEnabled) return;
            var epoch = generation;
            foreach (var slot in slots) { StopSlot(slot, fade, now); if (generation != epoch) return; }
        }
        public void Tick(long now)
        {
            LastUpdateHadActiveVoice = false;
            var epoch = generation; var playing = false; var cleared = false;
            foreach (var slot in slots)
            {
                if (slot.Handle == -1) continue;
                if (!slot.Playback.IsPlaying(slot.Handle)) { ClearSlot(slot); cleared = true; }
                else
                {
                    playing = true;
                    LastUpdateHadActiveVoice = true;
                    if (now >= slot.StopAtMilliseconds)
                    {
                        slot.Playback.Stop(slot.Handle);
                        if (epoch != generation) return;
                        slot.StopAtMilliseconds = long.MaxValue;
                    }
                }
                if (epoch != generation) return;
            }
            if (playing) return;
            Slot pending = null; ushort order = ushort.MaxValue;
            foreach (var slot in slots)
                if (slot.Selector != uint.MaxValue && slot.Handle == -1 && slot.Order < order)
                { pending = slot; order = slot.Order; }
            if (pending == null) return;
            if (cleared) pending.EnqueuedMilliseconds = now;
            if (now < unchecked(pending.EnqueuedMilliseconds + pending.DelayMilliseconds) || !pending.Playback.IsReady) return;
            var handle = pending.Playback.Start();
            if (epoch != generation || handle == -1) return;
            pending.Handle = handle;
            LastUpdateHadActiveVoice = true;
            var volume = unchecked((sbyte)pending.Volume);
            if (volume < 127) pending.Playback.SetVolume(handle, Math.Max(0, (int)volume) * .007874016f, 0);
            if (epoch != generation) return;
            pending.Playback.Started(pending.Selector, pending.Tag);
        }
        // Scene retirement drops records after the host retires every output,
        // including a driver start that failed to acquire a tracked record.
        public void Reset() { generation++; LastUpdateHadActiveVoice = false; foreach (var slot in slots) slot.Clear(); }
    }
}
