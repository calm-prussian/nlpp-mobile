using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    public static class LovePlusPhotographySceneMerge
    {
        // Character owners keep their existing tree/visit order. The auxiliary
        // is an independent root. Without its historical insertion rank, only
        // an order identical for every possible rank is safe to publish.
        public static bool TryResolve(IReadOnlyList<LovePlusNativeSceneQueue.Owner> characterOwners,
            IReadOnlyList<LovePlusNativeSceneQueue.Visit> characterRootVisits,
            LovePlusNativeSceneQueue.Owner auxiliary, Vector3 cameraPosition,
            out int[] order, out int[][] candidates, int auxiliaryBucket = 0,
            int rootCount = 10, float rootPriority = 0)
        {
            if (characterOwners == null || characterRootVisits == null || auxiliary == null)
                throw new ArgumentNullException();
            if (auxiliary.Parent != -1)
                throw new ArgumentException("The original room auxiliary is an independent scene9 root.");
            if (characterRootVisits.Any(visit => visit.Owner < 0 || visit.Owner >= characterOwners.Count ||
                characterOwners[visit.Owner].Parent != -1))
                throw new ArgumentException("Scene9 root visits must reference real character roots.");
            candidates = new int[characterRootVisits.Count + 1][];
            var auxiliaryIndex = characterOwners.Count;
            for (var position = 0; position <= characterRootVisits.Count; position++)
            {
                var owners = characterOwners.Select(Clone).Concat(new[] { Clone(auxiliary) }).ToArray();
                var visits = characterRootVisits.ToList();
                visits.Insert(position, new LovePlusNativeSceneQueue.Visit(auxiliaryBucket, auxiliaryIndex));
                candidates[position] = LovePlusNativeSceneQueue.Evaluate(owners, visits, cameraPosition,
                    false, rootCount, rootPriority).Sorted.Where(index => index >= 0).ToArray();
            }
            var first = candidates[0];
            if (candidates.Skip(1).Any(candidate => !candidate.SequenceEqual(first)))
            {
                order = Array.Empty<int>();
                return false;
            }
            order = (int[])candidates[0].Clone();
            return true;
        }

        private static LovePlusNativeSceneQueue.Owner Clone(LovePlusNativeSceneQueue.Owner owner)
        {
            if (owner == null) throw new ArgumentException("Missing original scene9 owner.");
            return new LovePlusNativeSceneQueue.Owner
            {
                Parent = owner.Parent, State = owner.State, Eligible = owner.Eligible,
                CameraPriority = owner.CameraPriority, Priority = owner.Priority,
                WorldPosition = owner.WorldPosition, LocalTint = owner.LocalTint,
                EffectiveTint = owner.EffectiveTint
            };
        }
    }
}
