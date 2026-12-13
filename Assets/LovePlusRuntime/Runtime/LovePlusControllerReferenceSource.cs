using System;
using System.Collections.Generic;
using System.IO;
using GLTFast;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    // Immutable converted-GLB input to the original slot-zero publication rule.
    // These are exporter references, not a reconstruction of native BONE math.
    internal sealed class LovePlusControllerReferenceSource
    {
        private const int BoneCount = 254;
        private const int MaximumNodeCount = 4096;

        public string SourceId { get; }
        public IReadOnlyList<Bone> Bones { get; }

        internal sealed class Bone
        {
            public string Name { get; }
            public string ParentName { get; }
            public int Id { get; }
            public Vector3 Position { get; }
            public Quaternion Rotation { get; }
            public Vector3 Scale { get; }
            public Matrix4x4 InverseReference { get; }

            internal Bone(string name, string parentName, int id, Vector3 position,
                Quaternion rotation, Vector3 scale, Matrix4x4 inverseReference)
            {
                Name = name;
                ParentName = parentName;
                Id = id;
                Position = position;
                Rotation = rotation;
                Scale = scale;
                InverseReference = inverseReference;
            }
        }

        private LovePlusControllerReferenceSource(string sourceId, Bone[] bones)
        {
            if (string.IsNullOrWhiteSpace(sourceId))
                throw new ArgumentException("A controller source identity is required.", nameof(sourceId));
            ValidateBones(bones);
            SourceId = sourceId;
            Bones = Array.AsReadOnly((Bone[])bones.Clone());
        }

        public static LovePlusControllerReferenceSource FromLease(
            string sourceId, LovePlusPerformanceModelCache.Lease lease)
        {
            if (lease == null) throw new ArgumentNullException(nameof(lease));
            if (string.IsNullOrWhiteSpace(sourceId))
                throw new ArgumentException("A controller source identity is required.", nameof(sourceId));
            var importer = lease.Importer;
            var root = importer?.GetSourceRoot();
            var identity = lease.Identity;
            if (root?.Nodes == null || root.Nodes.Count == 0 || root.Nodes.Count > MaximumNodeCount ||
                identity?["nodes"] is not JArray identityNodes || identityNodes.Count != root.Nodes.Count)
                throw new InvalidDataException("Missing or inconsistent controller source nodes.");
            var ids = ReadIds(identity);
            var count = root.Nodes.Count;
            var parents = new int[count];
            var local = new Matrix4x4[count];
            var positions = new Vector3[count];
            var rotations = new Quaternion[count];
            var scales = new Vector3[count];
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var index = 0; index < count; index++) parents[index] = -1;
            for (var index = 0; index < count; index++)
            {
                var node = importer.GetSourceNode(index);
                if (node == null) throw new InvalidDataException("Missing controller source node.");
                node.GetTransform(out positions[index], out rotations[index], out scales[index]);
                local[index] = Matrix4x4.TRS(positions[index], rotations[index], scales[index]);
                RequireMatrix(local[index]);
                if (ids.ContainsKey(node.name ?? string.Empty))
                {
                    if (!indices.TryAdd(node.name, index) ||
                        (string)identityNodes[index]["name"] != node.name ||
                        (int?)identityNodes[index]["extras"]?["globalBoneId"] != ids[node.name])
                        throw new InvalidDataException("Ambiguous controller source bone node.");
                }
                foreach (var childValue in node.children ?? Array.Empty<uint>())
                {
                    if (childValue >= count || childValue == index || parents[(int)childValue] != -1)
                        throw new InvalidDataException("Invalid controller source parent.");
                    parents[(int)childValue] = index;
                }
            }
            if (indices.Count != BoneCount)
                throw new InvalidDataException("Incomplete controller source hierarchy.");
            var worlds = new Matrix4x4[count];
            var visit = new byte[count];
            Matrix4x4 World(int index)
            {
                if (visit[index] == 1) throw new InvalidDataException("Cyclic controller source hierarchy.");
                if (visit[index] == 2) return worlds[index];
                visit[index] = 1;
                worlds[index] = parents[index] < 0 ? local[index] : World(parents[index]) * local[index];
                RequireMatrix(worlds[index]);
                visit[index] = 2;
                return worlds[index];
            }
            for (var index = 0; index < count; index++) World(index);
            var references = new Dictionary<string, Matrix4x4>(StringComparer.Ordinal);
            for (var index = 0; index < count; index++)
            {
                var node = importer.GetSourceNode(index);
                if (node.skin < 0) continue;
                if (node.mesh < 0 || root.Skins == null || node.skin >= root.Skins.Count)
                    throw new InvalidDataException("Invalid controller source skin owner.");
                var skin = root.Skins[node.skin];
                if (skin == null || skin.inverseBindMatrices < 0 || root.Accessors == null ||
                    skin.inverseBindMatrices >= root.Accessors.Count || skin.joints == null)
                    throw new InvalidDataException("Controller source lacks an original inverse palette.");
                var palette = importer.GetBindPoses(node.skin);
                if (palette == null || palette.Length != skin.joints.Length)
                    throw new InvalidDataException("Inconsistent controller source palette length.");
                var toOwner = worlds[index].inverse;
                RequireMatrix(toOwner);
                for (var joint = 0; joint < skin.joints.Length; joint++)
                {
                    var jointIndex = skin.joints[joint];
                    if (jointIndex >= count)
                        throw new InvalidDataException("Invalid controller source joint.");
                    var name = importer.GetSourceNode((int)jointIndex).name;
                    if (name == null || !indices.TryGetValue(name, out var expectedIndex) || expectedIndex != jointIndex)
                        throw new InvalidDataException("Skin joint lacks its original BONE identity.");
                    AddReference(references, name, palette[joint] * toOwner);
                }
            }
            var bones = new Bone[BoneCount];
            for (var slot = 0; slot < BoneCount; slot++)
            {
                var name = "bone_" + slot;
                var index = indices[name];
                var parent = parents[index];
                var parentName = parent < 0 ? null : importer.GetSourceNode(parent).name;
                if (parentName == null || !ids.ContainsKey(parentName))
                {
                    // The fixed source hierarchy has an owner-space root. Do
                    // not discard a transformed non-BONE wrapper silently.
                    if (parent >= 0 && !Equivalent(worlds[parent], Matrix4x4.identity))
                        throw new InvalidDataException("Transformed controller root wrapper is unsupported.");
                    parentName = null;
                }
                if (!references.TryGetValue(name, out var inverse))
                    throw new InvalidDataException("Incomplete controller inverse reference: " + name);
                bones[slot] = new Bone(name, parentName, ids[name], positions[index],
                    rotations[index], scales[index], inverse);
            }
            return new LovePlusControllerReferenceSource(sourceId, bones);
        }

        public static LovePlusControllerReferenceSource FromModel(LovePlusLoadedDebugModel hair)
        {
            if (hair == null) throw new ArgumentNullException(nameof(hair));
            var container = hair.Container;
            var identity = container.GetComponent<LovePlusModelIdentity>();
            if (identity == null) throw new InvalidDataException("Missing controller model identity.");
            var ids = ReadIds(identity.Document);
            var transforms = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var transform in container.GetComponentsInChildren<Transform>(true))
            {
                if (!ids.ContainsKey(transform.name) ||
                    transform.GetComponentInParent<LovePlusModelIdentity>(true) != identity) continue;
                if (!transforms.TryAdd(transform.name, transform))
                    throw new InvalidDataException("Ambiguous controller model bone.");
            }
            if (transforms.Count != BoneCount)
                throw new InvalidDataException("Incomplete controller model hierarchy.");
            var references = new Dictionary<string, Matrix4x4>(StringComparer.Ordinal);
            foreach (var renderer in container.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.GetComponentInParent<LovePlusModelIdentity>(true) != identity) continue;
                if (renderer.sharedMesh == null)
                    throw new InvalidDataException("Controller model skin lacks its mesh.");
                var original = LovePlusControllerSkinMesh.CaptureSource(renderer);
                var sourceBones = original.SourceBones;
                var palette = original.SourceBindposes;
                if (sourceBones == null || palette == null || sourceBones.Length != palette.Length)
                    throw new InvalidDataException("Inconsistent controller model palette length.");
                var toOwner = renderer.transform.worldToLocalMatrix * container.transform.localToWorldMatrix;
                RequireMatrix(toOwner);
                for (var index = 0; index < sourceBones.Length; index++)
                {
                    var bone = sourceBones[index];
                    if (bone == null || !transforms.TryGetValue(bone.name, out var expected) || expected != bone)
                        throw new InvalidDataException("Controller skin lacks its original source bone.");
                    AddReference(references, bone.name, palette[index] * toOwner);
                }
            }
            var bones = new Bone[BoneCount];
            for (var slot = 0; slot < BoneCount; slot++)
            {
                var name = "bone_" + slot;
                var transform = transforms[name];
                var parentName = transform.parent == null ? null : transform.parent.name;
                if (parentName == null || !transforms.TryGetValue(parentName, out var parent) || parent != transform.parent)
                {
                    var wrapper = transform.parent == null ? container.transform.worldToLocalMatrix :
                        container.transform.worldToLocalMatrix * transform.parent.localToWorldMatrix;
                    RequireMatrix(wrapper);
                    if (!Equivalent(wrapper, Matrix4x4.identity))
                        throw new InvalidDataException("Transformed controller model root wrapper is unsupported.");
                    parentName = null;
                }
                if (!references.TryGetValue(name, out var inverse))
                    throw new InvalidDataException("Incomplete controller model inverse reference: " + name);
                var pose = hair.ControllerReference(transform);
                bones[slot] = new Bone(name, parentName, ids[name], pose.Position, pose.Rotation, pose.Scale, inverse);
            }
            return new LovePlusControllerReferenceSource(hair.Asset.Entry.id, bones);
        }

        private static Dictionary<string, int> ReadIds(JObject identity)
        {
            if (identity == null) throw new InvalidDataException("Missing controller source identity.");
            var ids = LovePlusModelIdentity.ReadBoneIds(identity);
            if (ids.Count != BoneCount)
                throw new InvalidDataException("A complete 254-slot controller source is required.");
            for (var slot = 0; slot < BoneCount; slot++)
                if (!ids.ContainsKey("bone_" + slot))
                    throw new InvalidDataException("Missing controller source slot " + slot);
            return ids;
        }

        private static void AddReference(Dictionary<string, Matrix4x4> references, string name, Matrix4x4 matrix)
        {
            RequireMatrix(matrix);
            if (references.TryGetValue(name, out var previous) && !Equivalent(previous, matrix))
                throw new InvalidDataException("Conflicting controller inverse references: " + name);
            references[name] = matrix;
        }

        private static void ValidateBones(Bone[] bones)
        {
            if (bones.Length != BoneCount) throw new InvalidDataException("Incomplete controller snapshot.");
            var byName = new Dictionary<string, Bone>(StringComparer.Ordinal);
            var ids = new HashSet<int>();
            foreach (var bone in bones)
            {
                if (bone == null || !byName.TryAdd(bone.Name, bone) || !ids.Add(bone.Id))
                    throw new InvalidDataException("Ambiguous controller snapshot identity.");
                RequireMatrix(Matrix4x4.TRS(bone.Position, bone.Rotation, bone.Scale));
                RequireMatrix(bone.InverseReference);
            }
            if (bones[0].ParentName != null) throw new InvalidDataException("Controller slot zero must be the root.");
            foreach (var bone in bones)
            {
                var current = bone;
                var visited = new HashSet<string>(StringComparer.Ordinal);
                while (current.ParentName != null)
                {
                    if (!visited.Add(current.Name) || !byName.TryGetValue(current.ParentName, out current))
                        throw new InvalidDataException("Invalid controller snapshot ancestry.");
                }
                if (current != bones[0]) throw new InvalidDataException("Disconnected controller snapshot root.");
            }
        }

        private static void RequireMatrix(Matrix4x4 matrix)
        {
            for (var index = 0; index < 16; index++)
                if (float.IsNaN(matrix[index]) || float.IsInfinity(matrix[index]))
                    throw new InvalidDataException("Non-finite controller reference.");
            var determinant = matrix.determinant;
            if (determinant == 0f || float.IsNaN(determinant) || float.IsInfinity(determinant))
                throw new InvalidDataException("Singular controller reference.");
        }

        private static bool Equivalent(Matrix4x4 first, Matrix4x4 second)
        {
            for (var index = 0; index < 16; index++)
                if (Mathf.Abs(first[index] - second[index]) > 0.00001f) return false;
            return true;
        }
    }
}
