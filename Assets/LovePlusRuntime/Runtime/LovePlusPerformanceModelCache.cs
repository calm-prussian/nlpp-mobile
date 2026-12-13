using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    // Unity-thread owned. Keep decoded meshes/clips, never mutable scene objects.
    // Leases also protect a visible model while its cache entry is evicted.
    public sealed class LovePlusPerformanceModelCache : IDisposable
    {
        internal sealed class Entry
        {
            public string Path;
            public string Key;
            public long SourceBytes;
            public long Length;
            public long Modified;
            public long Used;
            public int Users;
            public bool Retired;
            public GltfImport Importer;
            public JObject Identity;
            public Task Loading;
        }

        public sealed class Lease : IDisposable
        {
            private Entry entry;
            internal Lease(Entry entry) { this.entry = entry; }
            public GltfImport Importer => entry.Importer;
            public JObject Identity => entry.Identity;
            public void Dispose()
            {
                if (entry == null) return;
                Release(entry);
                entry = null;
            }
        }

        private readonly int capacity;
        private readonly long sourceByteBudget;
        private readonly List<Entry> entries = new List<Entry>();
        private long clock;
        private bool disposed;

        public LovePlusPerformanceModelCache(int capacity = 3, long sourceByteBudget = long.MaxValue)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            if (sourceByteBudget < 0) throw new ArgumentOutOfRangeException(nameof(sourceByteBudget));
            this.capacity = capacity;
            this.sourceByteBudget = sourceByteBudget;
            Application.lowMemory += Clear;
        }

        public Task<Lease> AcquireAsync(string path, CancellationToken cancellationToken,
            IDeferAgent deferAgent = null) =>
            AcquireAsync(path, "file", new FileInfo(path).Length, DecodeAsync, cancellationToken, deferAgent);

        public Task<Lease> AcquireAsync(LovePlusModelDebugAsset asset, CancellationToken cancellationToken,
            IDeferAgent deferAgent = null, byte[] preparedModelBytes = null)
        {
            if (asset == null || !asset.IsAvailable) throw new InvalidDataException("Verified model content is required.");
            return AcquireAsync(asset.ModelFile.FullPath,
                $"component:{asset.Entry.id}:{asset.Entry.store_offset}:{asset.Entry.store_length}",
                asset.Entry.store_length > 0 ? asset.Entry.store_length : new FileInfo(asset.ModelFile.FullPath).Length,
                async entry =>
                {
                    var bytes = preparedModelBytes ?? await Task.Run(asset.ReadModelBytes);
                    var prepared = await LovePlusModelIdentity.PrepareAlongsideAsync(() =>
                    {
                        using (var stream = new MemoryStream(bytes, false)) return LovePlusModelIdentity.ReadDocument(stream);
                    }, () => entry.Importer.LoadGltfBinary(bytes, null, Settings(), CancellationToken.None), CancellationToken.None);
                    if (!prepared.Decoded) throw new InvalidDataException("glTFast could not decode " + asset.Entry.id);
                    entry.Identity = prepared.Document;
                }, cancellationToken, deferAgent);
        }

        private async Task<Lease> AcquireAsync(string path, string key, long sourceBytes,
            Func<Entry, Task> decode, CancellationToken cancellationToken, IDeferAgent deferAgent)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusPerformanceModelCache));
            cancellationToken.ThrowIfCancellationRequested();
            var file = new FileInfo(path);
            var entry = entries.FirstOrDefault(value => value.Path == file.FullName && value.Key == key);
            if (entry != null && (entry.Length != file.Length || entry.Modified != file.LastWriteTimeUtc.Ticks))
            {
                Retire(entry);
                entry = null;
            }
            if (entry == null)
            {
                LovePlusModelSkinning.PrepareImport();
                entry = new Entry
                {
                    Path = file.FullName, Length = file.Length, Modified = file.LastWriteTimeUtc.Ticks,
                    Key = key, SourceBytes = sourceBytes,
                    Importer = new GltfImport(deferAgent: deferAgent,
                        materialGenerator: new LovePlusModelMaterialGenerator())
                };
                entries.Add(entry);
                entry.Loading = decode(entry);
            }
            entry.Users++;
            entry.Used = ++clock;
            while (entries.Count > capacity || entries.Sum(value => value.SourceBytes) > sourceByteBudget)
                Retire(entries.OrderBy(value => value.Used).First());
            try
            {
                // A cancelled caller cannot cancel another caller's shared decode.
                // Join it before releasing ownership, including on shutdown.
                await entry.Loading;
                cancellationToken.ThrowIfCancellationRequested();
                if (disposed) throw new ObjectDisposedException(nameof(LovePlusPerformanceModelCache));
                return new Lease(entry);
            }
            catch
            {
                if (entry.Loading.IsFaulted) Retire(entry);
                Release(entry);
                throw;
            }
        }

        private static ImportSettings Settings() => new ImportSettings
        {
                AnimationMethod = AnimationMethod.Legacy,
                GenerateMipMaps = false,
                AnisotropicFilterLevel = 1,
                NodeNameMethod = NameImportMethod.Original
        };

        private static async Task DecodeAsync(Entry entry)
        {
            var prepared = await LovePlusModelIdentity.PrepareAlongsideAsync(() =>
            {
                using (var stream = File.OpenRead(entry.Path)) return LovePlusModelIdentity.ReadDocument(stream);
            }, () => entry.Importer.LoadFile(entry.Path, null, Settings(), CancellationToken.None),
                CancellationToken.None);
            if (!prepared.Decoded) throw new InvalidDataException("glTFast could not decode " + entry.Path);
            entry.Identity = prepared.Document;
        }

        private void Retire(Entry entry)
        {
            if (entry.Retired) return;
            entries.Remove(entry);
            entry.Retired = true;
            if (entry.Users == 0) entry.Importer.Dispose();
        }

        private static void Release(Entry entry)
        {
            entry.Users--;
            if (entry.Users == 0 && entry.Retired) entry.Importer.Dispose();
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
