using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // Original 6ef3c4 owns ten physical script contexts. Local bytes are not
    // call-frame values: 6f0048 restores the route/IP, never a local snapshot.
    internal sealed class ScenarioLocalContext
    {
        private readonly byte[] storage = new byte[ScenarioLocalContextLimits.LocalStorageBytes];
        private readonly HashSet<int> observedSlots = new HashSet<int>();
        internal ScenarioObjectIr Object { get; private set; }

        internal void Bind(ScenarioObjectIr value)
        {
            Object = value;
            observedSlots.Clear();
            // 6ee404/6ec684 do not zero physical local bytes on replacement.
        }

        internal uint Read(int slot)
        {
            observedSlots.Add(slot);
            var descriptor = Descriptor(slot, false);
            var kind = descriptor.descriptor_type >> 4;
            var width = descriptor.descriptor_type & 15;
            if (kind == 2) return 0;
            if (kind == 8)
                return (storage[Offset(descriptor, 1)] & (1 << width)) != 0 ? 1u : 0u;
            if (kind != 4 || (width != 1 && width != 2 && width != 4)) return 0;
            var offset = Offset(descriptor, width);
            uint result = 0;
            for (var index = 0; index < width; index++) result = (result << 8) | storage[offset + index];
            return result;
        }

        internal void Write(int slot, uint value)
        {
            observedSlots.Add(slot);
            var descriptor = Descriptor(slot, true);
            var kind = descriptor.descriptor_type >> 4;
            var width = descriptor.descriptor_type & 15;
            if (kind == 8)
            {
                var offset = Offset(descriptor, 1);
                var mask = 1 << width;
                storage[offset] = (byte)(value == 0 ? storage[offset] & ~mask : storage[offset] | mask);
            }
            else if (kind == 4 && (width == 1 || width == 2 || width == 4))
            {
                var offset = Offset(descriptor, width);
                for (var index = width - 1; index >= 0; index--)
                {
                    storage[offset + index] = (byte)value;
                    value >>= 8;
                }
            }
        }

        internal Dictionary<int, uint> Capture()
        {
            var result = new Dictionary<int, uint>();
            foreach (var slot in new List<int>(observedSlots)) result.Add(slot, Read(slot));
            return result;
        }

        private ScenarioLocalDescriptor Descriptor(int slot, bool write)
        {
            if (slot < 0) throw new IndexOutOfRangeException("Negative local slot.");
            var locals = Object?.local_descriptors ?? Array.Empty<ScenarioLocalDescriptor>();
            var auxiliary = Object?.auxiliary_descriptors ?? Array.Empty<ScenarioLocalDescriptor>();
            if (locals.Length == 0 && auxiliary.Length == 0)
            {
                // Hand-built IR fixtures predate descriptor fields. Production
                // SOB2 exports carry the actual tables, never this fallback.
                return new ScenarioLocalDescriptor { descriptor_type = 0x44, value = checked((uint)slot * 4) };
            }
            // 42 reads context+24; 45 writes context+28. With no auxiliary
            // descriptors both pointers address the same local table.
            if (!write && slot < auxiliary.Length) return auxiliary[slot];
            var index = write ? slot : slot - auxiliary.Length;
            if (index < 0 || index >= locals.Length)
                throw new IndexOutOfRangeException("Local slot is outside the original SOB2 descriptor table.");
            return locals[index];
        }

        private static int Offset(ScenarioLocalDescriptor descriptor, int width)
        {
            if (descriptor.value > ScenarioLocalContextLimits.LocalStorageBytes - width)
                throw new IndexOutOfRangeException("SOB2 descriptor exceeds native local storage.");
            return (int)descriptor.value;
        }
    }
}
