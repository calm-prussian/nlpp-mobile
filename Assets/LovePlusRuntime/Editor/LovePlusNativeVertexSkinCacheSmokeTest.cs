using System;
using LovePlus.Models;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LovePlus.Runtime.Editor
{
    public static class LovePlusNativeVertexSkinCacheSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LovePlusNativeVertexSkin.ClearCache();
            var root = new GameObject("NativeVertexSkinCacheSmoke");
            var boneObj = new GameObject("Bone0");
            boneObj.transform.SetParent(root.transform, false);
            var sourceMesh = CreateReadableSkinnedTriangle("source_part");
            try
            {
                var bindposes = new[] { Matrix4x4.Translate(new Vector3(0.1f, 0.2f, 0.3f)) };
                Mesh firstExpanded = null;

                // Simulate repeated character/outfit loads where LovePlusControllerSkinMesh
                // instantiates a fresh ownedMesh clone per renderer.
                for (var round = 0; round < 5; round++)
                {
                    var holder = new GameObject("Holder_" + round);
                    holder.transform.SetParent(root.transform, false);
                    var smr = holder.AddComponent<SkinnedMeshRenderer>();
                    smr.bones = new[] { boneObj.transform };
                    smr.rootBone = boneObj.transform;
                    smr.sharedMesh = sourceMesh;
                    LovePlusControllerSkinMesh.Bind(smr, bindposes);

                    using (var skin = new LovePlusNativeVertexSkin(smr))
                    {
                        if (firstExpanded == null) firstExpanded = smr.sharedMesh;
                        else if (!ReferenceEquals(smr.sharedMesh, firstExpanded))
                            throw new InvalidOperationException("Controller-cloned skin missed LovePlusNativeVertexSkin cache.");
                        if (LovePlusNativeVertexSkin.CachedEntryCount != 1)
                            throw new InvalidOperationException("Expected exactly 1 cached expanded mesh, found " + LovePlusNativeVertexSkin.CachedEntryCount);
                    }
                    Object.DestroyImmediate(holder);
                }

                // Different bindposes on the same source mesh must not alias stale matrices.
                var altBindposes = new[] { Matrix4x4.Translate(new Vector3(0.5f, 0.0f, 0.0f)) };
                var altHolder = new GameObject("Holder_Alt");
                altHolder.transform.SetParent(root.transform, false);
                var altSmr = altHolder.AddComponent<SkinnedMeshRenderer>();
                altSmr.bones = new[] { boneObj.transform };
                altSmr.rootBone = boneObj.transform;
                altSmr.sharedMesh = sourceMesh;
                LovePlusControllerSkinMesh.Bind(altSmr, altBindposes);
                using (var altSkin = new LovePlusNativeVertexSkin(altSmr))
                {
                    if (ReferenceEquals(altSmr.sharedMesh, firstExpanded))
                        throw new InvalidOperationException("Distinct bindposes aliased the same expanded mesh.");
                    if (LovePlusNativeVertexSkin.CachedEntryCount != 2)
                        throw new InvalidOperationException("Expected 2 cached expanded meshes for distinct bindposes.");
                }
                Object.DestroyImmediate(altHolder);

                // Destroying sourceMesh must allow dead entries to be pruned and destroyed.
                Object.DestroyImmediate(sourceMesh);
                sourceMesh = null;
                if (LovePlusNativeVertexSkin.CachedEntryCount != 0)
                    throw new InvalidOperationException("Dead sourceMesh entries were not pruned: " + LovePlusNativeVertexSkin.CachedEntryCount);
                if (firstExpanded != null)
                    throw new InvalidOperationException("Pruned expanded mesh was not destroyed.");

                // Exceeding cache capacity (64) must evict and destroy oldest unused entries.
                var extraSources = new Mesh[70];
                try
                {
                    for (var i = 0; i < extraSources.Length; i++)
                    {
                        extraSources[i] = CreateReadableSkinnedTriangle("extra_" + i);
                        var h = new GameObject("Extra_" + i);
                        h.transform.SetParent(root.transform, false);
                        var r = h.AddComponent<SkinnedMeshRenderer>();
                        r.bones = new[] { boneObj.transform };
                        r.rootBone = boneObj.transform;
                        r.sharedMesh = extraSources[i];
                        using (new LovePlusNativeVertexSkin(r)) { }
                        Object.DestroyImmediate(h);
                    }
                    if (LovePlusNativeVertexSkin.CachedEntryCount > 64)
                        throw new InvalidOperationException("Cache exceeded max capacity 64: " + LovePlusNativeVertexSkin.CachedEntryCount);
                }
                finally
                {
                    foreach (var m in extraSources)
                        if (m != null) Object.DestroyImmediate(m);
                }

                LovePlusNativeVertexSkin.ClearCache();
                if (LovePlusNativeVertexSkin.CachedEntryCount != 0 || LovePlusNativeVertexSkin.CachedBytes != 0)
                    throw new InvalidOperationException("ClearCache left entries behind.");

                Debug.Log("LOVEPLUS_NATIVE_VERTEX_SKIN_CACHE_OK");
            }
            finally
            {
                LovePlusNativeVertexSkin.ClearCache();
                if (sourceMesh != null) Object.DestroyImmediate(sourceMesh);
                Object.DestroyImmediate(root);
            }
        }

        private static Mesh CreateReadableSkinnedTriangle(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
            mesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up };
            mesh.boneWeights = new[]
            {
                new BoneWeight { boneIndex0 = 0, weight0 = 1f },
                new BoneWeight { boneIndex0 = 0, weight0 = 1f },
                new BoneWeight { boneIndex0 = 0, weight0 = 1f },
            };
            mesh.bindposes = new[] { Matrix4x4.identity };
            mesh.SetIndices(new[] { 0, 1, 2 }, MeshTopology.Triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
