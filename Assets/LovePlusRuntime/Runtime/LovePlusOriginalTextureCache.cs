using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace LovePlus.Models
{
    // Unity-thread owned, immutable TEXI only. TEXU/sampler uniforms and every
    // material remain instance-owned; replacements never modify these pixels.
    public sealed class LovePlusOriginalTextureCache : IDisposable
    {
        internal sealed class Entry
        {
            public string Key;
            public long Used, Bytes;
            public int Users;
            public bool Retired;
            public Task<Texture2D> Loading;
            public Texture2D Texture;
        }

        public sealed class Lease : IDisposable
        {
            private Entry entry;
            internal Lease(Entry entry) { this.entry = entry; }
            public Texture2D Texture => entry.Texture;
            public void Dispose()
            {
                if (entry == null) return;
                Release(entry);
                entry = null;
            }
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly long byteBudget;
        private long clock;
        private bool disposed;
        public long RetainedBytes => entries.Sum(value => value.Bytes);
        public int Count => entries.Count;

        // RGBA mip texels counted twice for readable CPU data and GPU storage.
        // Active leases can outlive eviction; the budget bounds retained data.
        public LovePlusOriginalTextureCache(long byteBudget = 32 * 1024 * 1024)
        {
            if (byteBudget < 0) throw new ArgumentOutOfRangeException(nameof(byteBudget));
            this.byteBudget = byteBudget;
            Application.lowMemory += Clear;
        }

        public async Task<Lease> AcquireAsync(string key, Func<Task<Texture2D>> load,
            CancellationToken token)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusOriginalTextureCache));
            token.ThrowIfCancellationRequested();
            var entry = entries.FirstOrDefault(value => value.Key == key);
            if (entry == null)
            {
                entry = new Entry { Key = key };
                entries.Add(entry);
                entry.Loading = LoadAsync(entry, load);
            }
            entry.Users++;
            entry.Used = ++clock;
            try
            {
                // One cancelled caller must not cancel a shared upload.
                await entry.Loading;
                while (entries.Count > 128 || RetainedBytes > byteBudget)
                    Retire(entries.OrderBy(value => value.Used).First());
                token.ThrowIfCancellationRequested();
                if (disposed) throw new ObjectDisposedException(nameof(LovePlusOriginalTextureCache));
                return new Lease(entry);
            }
            catch
            {
                if (entry.Loading.IsFaulted) Retire(entry);
                Release(entry);
                throw;
            }
        }

        private static async Task<Texture2D> LoadAsync(Entry entry, Func<Task<Texture2D>> load)
        {
            entry.Texture = await load();
            if (entry.Texture == null) throw new InvalidOperationException("Original texture upload returned null");
            entry.Texture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            entry.Bytes = 2L * entry.Texture.GetRawTextureData<byte>().Length;
            return entry.Texture;
        }

        private void Retire(Entry entry)
        {
            if (entry.Retired) return;
            entry.Retired = true;
            entries.Remove(entry);
            if (entry.Users == 0) Destroy(entry.Texture);
        }

        private static void Release(Entry entry)
        {
            entry.Users--;
            if (entry.Users == 0 && entry.Retired) Destroy(entry.Texture);
        }

        private static void Destroy(Texture2D texture)
        {
            if (texture == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }

        public void Clear()
        {
            foreach (var entry in entries.ToArray()) Retire(entry);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Application.lowMemory -= Clear;
            Clear();
        }
    }
}
