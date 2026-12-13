using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>578f54/5792f0 transient legacy Renewal resources, not touch enablement.</summary>
    public sealed class LovePlusRenewalResourceSession : IDisposable
    {
        public interface IHost
        {
            bool IsEffectGroupLoaded(int group);
            void LoadEffectGroup(int group);
            void ReleaseEffectGroup(int group);
            void ReleaseEffectHandle(short handle);
            void RequestSsb(uint resource, Action<byte[]> completed);
            void ReleaseSsb(uint resource);
        }

        public readonly struct RelationshipInput
        {
            public readonly int Girl;
            public readonly uint CharacterType;
            public RelationshipInput(int girl, uint characterType) { Girl = girl; CharacterType = characterType; }
        }

        private static readonly int[] Groups = { 12, 14, 13 };
        private readonly IHost host;
        private readonly Func<RelationshipInput?> readRelationship;
        private readonly Action captureBackground;
        private readonly bool hasSsbOwner;
        private readonly short[] handles = { -1, -1 };
        private bool disposed;
        public int ReferenceCount { get; private set; }
        //3ec80c(native875)->57922c/560f1c: command completion, not228.
        public bool IsReady
        {
            get
            {
                foreach (var group in Groups) if (!host.IsEffectGroupLoaded(group)) return false;
                return !hasSsbOwner || Ssb.Ready;
            }
        }
        public LovePlusRenewalSsbResource Ssb { get; }

        public LovePlusRenewalResourceSession(IHost host, Func<RelationshipInput?> readRelationship,
            Action captureBackground, bool hasSsbOwner = true)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            this.readRelationship = readRelationship ?? throw new ArgumentNullException(nameof(readRelationship));
            this.captureBackground = captureBackground;
            this.hasSsbOwner = hasSsbOwner;
            Ssb = new LovePlusRenewalSsbResource(host);
        }

        public uint Acquire()
        {
            ThrowIfDisposed();
            var priorCount = ReferenceCount;
            var newlyLoaded = 0;
            var freshSsb = hasSsbOwner && !Ssb.Pending && !Ssb.Ready;
            try
            {
                if (priorCount == 0)
                    for (var slot = 0; slot < Groups.Length; slot++)
                    {
                        var group = Groups[slot];
                        if (host.IsEffectGroupLoaded(group)) continue;
                        host.LoadEffectGroup(group);
                        newlyLoaded |= 1 << slot;
                    }
                ReferenceCount = unchecked(priorCount + 1);
                if (hasSsbOwner)
                {
                    var relationship = readRelationship();
                    // 5595b4 / 558764 read 0 when the attached Relationship is absent.
                    Ssb.Request(relationship?.Girl ?? 0, relationship?.CharacterType ?? 0);
                }
                captureBackground?.Invoke();
                return 1;
            }
            catch
            {
                // A missing Unity asset must not leak this acquisition or poison a retry.
                ReferenceCount = priorCount;
                if (freshSsb) Ssb.Release();
                for (var slot = 0; slot < Groups.Length; slot++)
                    if ((newlyLoaded & 1 << slot) != 0) host.ReleaseEffectGroup(Groups[slot]);
                throw;
            }
        }

        public uint Release()
        {
            ThrowIfDisposed();
            if (hasSsbOwner) Ssb.Release();
            ReferenceCount = ReferenceCount < 1 ? 0 : ReferenceCount - 1;
            if (ReferenceCount == 0)
            {
                ReleaseEffectHandles();
                foreach (var group in Groups) if (host.IsEffectGroupLoaded(group)) host.ReleaseEffectGroup(group);
            }
            return 1;
        }

        internal bool CanCreateWhiteout => ReferenceCount > 0 && handles[1] == -1 && host.IsEffectGroupLoaded(13);

        internal void ReleaseEffectHandles()
        {
            for (var slot = 0; slot < handles.Length; slot++)
            {
                if (handles[slot] == -1) continue;
                host.ReleaseEffectHandle(handles[slot]);
                handles[slot] = -1;
            }
        }

        public void SetEffectHandle(int slot, short handle)
        {
            ThrowIfDisposed();
            if (slot < 0 || slot >= handles.Length) throw new ArgumentOutOfRangeException(nameof(slot));
            handles[slot] = handle;
        }
        private void ThrowIfDisposed() { if (disposed) throw new ObjectDisposedException(nameof(LovePlusRenewalResourceSession)); }
        public void Dispose()
        {
            if (disposed) return;
            //57adc4 only enters the group-release block for a positive count.
            if (ReferenceCount > 0) { ReferenceCount = 0; Release(); }
            else if (hasSsbOwner) Ssb.Release();
            disposed = true;
        }
    }
}
