using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Models
{
    // Shared immutable controller-reference meshes keyed by (donor sourceMesh, bindposes),
    // avoiding duplicate full-mesh Instantiate clones across outfit/scene re-publications.
    public sealed class LovePlusControllerSkinMesh : MonoBehaviour
    {
        private const int MaxSharedEntries = 96;

        private sealed class SharedControllerMesh
        {
            public Mesh SourceMesh;
            public Matrix4x4[] Bindposes;
            public int BindposesHash;
            public Mesh BoundMesh;
            public int ActiveUsers;
            public long LastUsed;
            public bool Retired;
        }

        private static readonly List<SharedControllerMesh> SharedEntries = new List<SharedControllerMesh>();
        private static long sharedClock;

        public static int CachedSharedMeshCount
        {
            get
            {
                PruneDeadSharedEntries();
                return SharedEntries.Count;
            }
        }

        public static void ClearSharedCache()
        {
            for (var i = SharedEntries.Count - 1; i >= 0; i--)
            {
                var entry = SharedEntries[i];
                entry.Retired = true;
                SharedEntries.RemoveAt(i);
                if (entry.ActiveUsers <= 0)
                    DestroyMesh(entry.BoundMesh);
            }
        }

        private static void PruneDeadSharedEntries()
        {
            for (var i = SharedEntries.Count - 1; i >= 0; i--)
            {
                var entry = SharedEntries[i];
                if (entry.ActiveUsers <= 0 && (entry.SourceMesh == null || entry.BoundMesh == null))
                {
                    entry.Retired = true;
                    SharedEntries.RemoveAt(i);
                    DestroyMesh(entry.BoundMesh);
                }
            }
        }

        private static void TrimSharedCache()
        {
            PruneDeadSharedEntries();
            while (SharedEntries.Count > MaxSharedEntries)
            {
                var victimIndex = -1;
                var oldest = long.MaxValue;
                for (var i = 0; i < SharedEntries.Count; i++)
                {
                    var cand = SharedEntries[i];
                    if (cand.ActiveUsers <= 0 && cand.LastUsed < oldest)
                    {
                        oldest = cand.LastUsed;
                        victimIndex = i;
                    }
                }
                if (victimIndex < 0) break;
                var victim = SharedEntries[victimIndex];
                victim.Retired = true;
                SharedEntries.RemoveAt(victimIndex);
                DestroyMesh(victim.BoundMesh);
            }
        }

        private static int HashBindposes(Matrix4x4[] values)
        {
            unchecked
            {
                var hash = values.Length * 397;
                for (var i = 0; i < values.Length; i++)
                {
                    var m = values[i];
                    hash = (hash * 31) ^ m.m00.GetHashCode();
                    hash = (hash * 31) ^ m.m03.GetHashCode();
                    hash = (hash * 31) ^ m.m11.GetHashCode();
                    hash = (hash * 31) ^ m.m13.GetHashCode();
                    hash = (hash * 31) ^ m.m22.GetHashCode();
                    hash = (hash * 31) ^ m.m23.GetHashCode();
                }
                return hash;
            }
        }

        private static bool BindposesEqual(Matrix4x4[] left, Matrix4x4[] right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null || left.Length != right.Length) return false;
            for (var i = 0; i < left.Length; i++)
                if (left[i] != right[i]) return false;
            return true;
        }

        private static void DestroyMesh(Mesh mesh)
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }

        private Mesh ownedMesh;
        private SharedControllerMesh sharedEntry;
        private Mesh sourceMesh;
        public bool HasControllerReference => ownedMesh != null;
        internal Mesh SourceMesh => sourceMesh;
        internal bool OwnsMesh(Mesh mesh) => ownedMesh != null && ownedMesh == mesh;
        internal Transform[] SourceBones { get; private set; }
        internal Transform SourceRoot { get; private set; }
        internal Matrix4x4[] SourceBindposes => sourceMesh.bindposes;

        internal static LovePlusControllerSkinMesh CaptureSource(SkinnedMeshRenderer renderer)
        {
            var owner = renderer.GetComponent<LovePlusControllerSkinMesh>() ??
                renderer.gameObject.AddComponent<LovePlusControllerSkinMesh>();
            if (owner.SourceBones == null)
            {
                // A published renderer can later hold affine proxies and an
                // expanded lighting mesh. Keep the original donor inputs.
                owner.SourceBones = renderer.bones;
                owner.SourceRoot = renderer.rootBone;
                owner.sourceMesh = renderer.sharedMesh;
            }
            return owner;
        }

        public static void Bind(SkinnedMeshRenderer renderer, Matrix4x4[] inverseReferences)
        {
            if (renderer == null || renderer.sharedMesh == null)
                throw new ArgumentException("A loaded skinned mesh is required.", nameof(renderer));
            if (inverseReferences == null || inverseReferences.Length != renderer.bones.Length)
                throw new ArgumentException("Controller palette size must match the skin.", nameof(inverseReferences));
            var owner = CaptureSource(renderer);
            var hash = HashBindposes(inverseReferences);

            if (owner.sharedEntry != null &&
                owner.sharedEntry.SourceMesh == owner.sourceMesh &&
                owner.sharedEntry.BindposesHash == hash &&
                owner.sharedEntry.BoundMesh != null &&
                BindposesEqual(owner.sharedEntry.Bindposes, inverseReferences))
            {
                owner.sharedEntry.LastUsed = ++sharedClock;
                owner.ownedMesh = owner.sharedEntry.BoundMesh;
                renderer.sharedMesh = owner.ownedMesh;
                return;
            }

            owner.ReleaseSharedEntry();
            PruneDeadSharedEntries();

            SharedControllerMesh match = null;
            for (var i = 0; i < SharedEntries.Count; i++)
            {
                var cand = SharedEntries[i];
                if (!cand.Retired &&
                    cand.SourceMesh == owner.sourceMesh &&
                    cand.BindposesHash == hash &&
                    cand.BoundMesh != null &&
                    BindposesEqual(cand.Bindposes, inverseReferences))
                {
                    match = cand;
                    break;
                }
            }

            if (match == null)
            {
                var cloned = Instantiate(owner.sourceMesh);
                cloned.name = owner.sourceMesh.name + " (controller reference)";
                var bindCopy = (Matrix4x4[])inverseReferences.Clone();
                cloned.bindposes = bindCopy;
                match = new SharedControllerMesh
                {
                    SourceMesh = owner.sourceMesh,
                    Bindposes = bindCopy,
                    BindposesHash = hash,
                    BoundMesh = cloned,
                };
                SharedEntries.Add(match);
            }

            match.ActiveUsers++;
            match.LastUsed = ++sharedClock;
            owner.sharedEntry = match;
            owner.ownedMesh = match.BoundMesh;
            renderer.sharedMesh = owner.ownedMesh;
            TrimSharedCache();
        }

        private void ReleaseSharedEntry()
        {
            if (sharedEntry == null) return;
            var entry = sharedEntry;
            sharedEntry = null;
            ownedMesh = null;
            entry.ActiveUsers = Math.Max(0, entry.ActiveUsers - 1);
            if (entry.ActiveUsers == 0 && (entry.Retired || entry.SourceMesh == null))
            {
                entry.Retired = true;
                SharedEntries.Remove(entry);
                DestroyMesh(entry.BoundMesh);
            }
            TrimSharedCache();
        }

        private void OnDestroy()
        {
            ReleaseSharedEntry();
        }
    }
}
