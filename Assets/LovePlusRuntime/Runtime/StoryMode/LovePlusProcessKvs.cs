using System;
using System.Collections;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>ScriptProcess+18c: original sixteen key/value/dirty slots.
    /// This table belongs to the process, never to the saved native-value bank.</summary>
    public sealed class LovePlusProcessKvs : IReadOnlyDictionary<uint, uint>, IDisposable
    {
        public const int Capacity = 16;
        public const uint WaitSelectorHash = 0x9b758429;
        private readonly uint[] keys = new uint[Capacity], values = new uint[Capacity];
        private readonly byte[] dirty = new byte[Capacity];
        public bool IsDisposed { get; private set; }

        public LovePlusProcessKvs() { Array.Fill(dirty, (byte)1); }

        private void RequireAlive()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(LovePlusProcessKvs));
        }

        private int Find(uint key)
        {
            RequireAlive();
            for (var i = 0; i < Capacity; i++) if (keys[i] == key) return i;
            return -1;
        }

        //6d6094 preserves an existing value. A full table silently refuses a
        //new key; zero is the original empty-slot sentinel, including on reads.
        public bool Register(uint key)
        {
            var index = Find(key);
            if (index < 0)
            {
                index = Find(0);
                if (index < 0) return false;
                keys[index] = key; values[index] = 0;
            }
            dirty[index] = 1;
            return true;
        }

        //6d5fb8 only publishes to an already registered key, even for value0.
        public bool Publish(uint key, uint value)
        {
            var index = Find(key);
            if (index < 0) return false;
            values[index] = value; dirty[index] = 0;
            return true;
        }

        //6d6140 clears key/value without changing the dirty byte.
        public bool Remove(uint key)
        {
            var index = Find(key);
            if (index < 0) return false;
            keys[index] = values[index] = 0;
            return true;
        }

        public bool TryRead(uint key, out uint value)
        {
            var index = Find(key);
            value = index < 0 ? 0 : values[index];
            return index >= 0;
        }

        public bool TryReadPending(uint key, out bool pending)
        {
            var index = Find(key);
            pending = index >= 0 && dirty[index] != 0;
            return index >= 0;
        }

        public uint Read(uint key) { TryRead(key, out var value); return value; }
        public void SelectWaitKey(uint key)
        {
            Register(WaitSelectorHash);
            Publish(WaitSelectorHash, key);
        }

        public bool IsSelectedRequestPending =>
            TryReadPending(Read(WaitSelectorHash), out var pending) && pending;

        public bool ContainsKey(uint key) => Find(key) >= 0;
        public bool TryGetValue(uint key, out uint value) => TryRead(key, out value);
        public uint this[uint key] => Read(key);
        public int Count
        {
            get { RequireAlive(); var count = 0; foreach (var key in keys) if (key != 0) count++; return count; }
        }
        public IEnumerable<uint> Keys
        {
            get { RequireAlive(); foreach (var key in keys) if (key != 0) yield return key; }
        }
        public IEnumerable<uint> Values
        {
            get { RequireAlive(); for (var i = 0; i < Capacity; i++) if (keys[i] != 0) yield return values[i]; }
        }
        public IEnumerator<KeyValuePair<uint, uint>> GetEnumerator()
        {
            RequireAlive();
            for (var i = 0; i < Capacity; i++) if (keys[i] != 0) yield return new KeyValuePair<uint, uint>(keys[i], values[i]);
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void Dispose()
        {
            if (IsDisposed) return;
            Array.Clear(keys, 0, Capacity); Array.Clear(values, 0, Capacity); Array.Clear(dirty, 0, Capacity);
            IsDisposed = true;
        }
    }
}
