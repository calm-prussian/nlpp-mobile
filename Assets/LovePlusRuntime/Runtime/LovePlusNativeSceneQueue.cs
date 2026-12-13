using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Models
{
    /// <summary>
    /// 0x6a4fb0 / 0x690380 / 0x690494 / 0x69040c. Inputs belong to one
    /// already selected native pass. Does not infer a pass or camera from Unity.
    /// Geometry/world matrices must have been updated before this evaluation.
    /// Updates reports admitted update points; arbitrary native virtual update
    /// functions are not executed by this queue core.
    /// </summary>
    public static class LovePlusNativeSceneQueue
    {
        public sealed class Owner
        {
            public int Parent = -1;
            public uint State = 3;
            public bool Eligible = true;
            public bool CameraPriority;
            public float Priority;
            public Vector3 WorldPosition;
            public Vector4 LocalTint = Vector4.one;
            public Vector4 EffectiveTint = Vector4.one;
        }

        public readonly struct Visit
        {
            public readonly int Bucket;
            public readonly int Owner;
            public Visit(int bucket, int owner) { Bucket = bucket; Owner = owner; }
        }

        public sealed class Result
        {
            public int[] Linked { get; internal set; }
            // -1 denotes the actual no-op root, not an absent draw to remove
            // before sorting. Equal-key sorting is intentionally unstable.
            public int[] Sorted { get; internal set; }
            public int[] Updates { get; internal set; }
            public int[] Callbacks { get; internal set; }
        }

        public static Result Evaluate(IReadOnlyList<Owner> owners, IReadOnlyList<Visit> visits,
            Vector3 cameraPosition, bool uiCamera, int rootCount = 10, float rootPriority = 0)
        {
            if (owners == null || visits == null) throw new ArgumentNullException();
            if (rootCount < 1 || rootCount > 10 || owners.Count >= 4096)
                throw new ArgumentOutOfRangeException(nameof(rootCount), "Native queue capacity exceeded.");
            var children = new List<int>[owners.Count];
            for (var i = 0; i < owners.Count; i++) children[i] = new List<int>();
            for (var i = 0; i < owners.Count; i++)
            {
                var owner = owners[i] ?? throw new ArgumentException("Null native owner.");
                if (owner.Parent < -1 || owner.Parent >= i)
                    throw new ArgumentException("Native parents must precede their children.");
                if (owner.Parent >= 0) children[owner.Parent].Add(i);
            }
            foreach (var visit in visits)
                if (visit.Bucket < 0 || visit.Bucket >= rootCount || visit.Owner < 0 || visit.Owner >= owners.Count)
                    throw new ArgumentException("Invalid native pass visit.");
            var buckets = new List<int>[rootCount];
            for (var i = 0; i < rootCount; i++) buckets[i] = new List<int>();
            var updates = new List<int>();
            var callbacks = new List<int>();
            var count = rootCount;
            void Traverse(int index, int bucket)
            {
                var owner = owners[index];
                if ((owner.State & 3) != 3) return;
                updates.Add(index);
                if (owner.Parent >= 0)
                    owner.EffectiveTint = Vector4.Scale(owner.LocalTint, owners[owner.Parent].EffectiveTint);
                foreach (var child in children[index]) Traverse(child, bucket);
                if (!owner.Eligible) return; // Does not suppress its children.
                if (++count >= 4096)
                    throw new InvalidOperationException("Native queue is full; refusing to overrun its sentinel.");
                buckets[bucket].Add(index);
            }
            foreach (var visit in visits) Traverse(visit.Owner, visit.Bucket);
            var linked = new List<int>(count);
            foreach (var bucket in buckets)
            {
                linked.Add(-1);
                for (var i = bucket.Count - 1; i >= 0; i--) linked.Add(bucket[i]);
            }
            var priorities = new float[linked.Count];
            for (var i = 0; i < linked.Count; i++)
            {
                var index = linked[i];
                if (index < 0) { priorities[i] = rootPriority; continue; }
                var owner = owners[index];
                if (owner.CameraPriority)
                {
                    // 0x741528 or 0x741684 -> 0x7406ec, NOT camera-space Z.
                    var delta = owner.WorldPosition - cameraPosition;
                    owner.Priority = uiCamera ? owner.WorldPosition.z :
                        -((delta.x * delta.x + delta.y * delta.y) + delta.z * delta.z);
                    callbacks.Add(index);
                }
                priorities[i] = owner.Priority;
            }
            var order = LovePlusNativeSceneSort.Order(priorities);
            var sorted = new int[order.Length];
            for (var i = 0; i < order.Length; i++) sorted[i] = linked[order[i]];
            return new Result { Linked = linked.ToArray(), Sorted = sorted,
                Updates = updates.ToArray(), Callbacks = callbacks.ToArray() };
        }
    }
}
