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
            public bool SupportsTrilinearMip;
            public Task<Texture2D> Loading;
            public Texture2D Texture;
        }

        private static readonly object ActiveCachesLock = new object();
        private static readonly List<WeakReference<LovePlusOriginalTextureCache>> ActiveCaches =
            new List<WeakReference<LovePlusOriginalTextureCache>>();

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
            lock (ActiveCachesLock)
                ActiveCaches.Add(new WeakReference<LovePlusOriginalTextureCache>(this));
        }

        public static void SetSimplifiedMipFilterAll(bool simplified)
        {
            List<LovePlusOriginalTextureCache> snapshot;
            lock (ActiveCachesLock)
            {
                snapshot = new List<LovePlusOriginalTextureCache>(ActiveCaches.Count);
                for (var i = ActiveCaches.Count - 1; i >= 0; i--)
                {
                    if (ActiveCaches[i].TryGetTarget(out var cache) && !cache.disposed)
                        snapshot.Add(cache);
                    else
                        ActiveCaches.RemoveAt(i);
                }
            }
            var targetFilter = simplified ? FilterMode.Bilinear : FilterMode.Trilinear;
            for (var c = 0; c < snapshot.Count; c++)
            {
                var cacheEntries = snapshot[c].entries;
                for (var i = 0; i < cacheEntries.Count; i++)
                {
                    var entry = cacheEntries[i];
                    if (entry != null && entry.SupportsTrilinearMip && entry.Texture != null)
                        entry.Texture.filterMode = targetFilter;
                }
            }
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
            entry.SupportsTrilinearMip = entry.Texture.mipmapCount > 1 && entry.Texture.filterMode == FilterMode.Trilinear;
            if (entry.SupportsTrilinearMip && LovePlusNativeMaterialState.PreferSimplifiedHardwareMipFilter)
                entry.Texture.filterMode = FilterMode.Bilinear;
            entry.Bytes = EstimateTextureMemoryBytes(entry.Texture);
            return entry.Texture;
        }

        private static long EstimateTextureMemoryBytes(Texture2D texture)
        {
            if (texture == null) return 0L;
            var mipCount = Math.Max(1, texture.mipmapCount);
            var width = Math.Max(1, texture.width);
            var height = Math.Max(1, texture.height);
            var gpuBytes = 0L;
            for (var mip = 0; mip < mipCount; mip++)
            {
                var mipW = Math.Max(1, width >> mip);
                var mipH = Math.Max(1, height >> mip);
                gpuBytes += (long)mipW * mipH * 4L;
            }
            // Readable textures retain both CPU system-memory copy and GPU storage;
            // non-readable mobile textures retain only GPU storage.
            return texture.isReadable ? 2L * gpuBytes : gpuBytes;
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
