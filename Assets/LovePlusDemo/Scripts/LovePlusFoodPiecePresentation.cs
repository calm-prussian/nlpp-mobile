using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>267514 updates piece translation separately from its own
    /// orientation, then writes the original five-node noodle chain.</summary>
    [DefaultExecutionOrder(12020)]
    public sealed class LovePlusFoodPiecePresentation : MonoBehaviour
    {
        private LovePlusLoverFoodManagerState owner;
        private Transform attachment;
        private Vector3 offset;
        private LovePlusNativeBoneMatrices matrices;
        private readonly List<Transform> chain = new List<Transform>();

        public void Bind(LovePlusLoverFoodManagerState owner, Transform attachment, Vector3 offset)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            this.attachment = attachment;
            this.offset = offset;
            var identity = GetComponent<LovePlusModelIdentity>();
            if (identity == null) throw new InvalidDataException("Food piece has no original BONE identity.");
            var bones = identity.BoneTransforms();
            foreach (var token in LovePlusLoverFoodManagerState.PieceChainTokens)
                if (bones.TryGetValue((int)token, out var bone)) chain.Add(bone);
            matrices = LovePlusNativeBoneMatrices.Bind(gameObject);
        }

        public void Sample()
        {
            if (owner == null || !owner.PieceVisible || owner.PieceType != 1 || attachment == null || chain.Count <= 1) return;
            transform.position = attachment.TransformPoint(offset);
            //The original build's8929c8 is initialized to1 and has no writer.
            //Node zero is deliberately untouched; accumulation starts at identity.
            var local = Matrix4x4.Translate(new Vector3(0, -owner.PieceLength / (chain.Count - 1), 0));
            var world = Matrix4x4.identity;
            for (var i = 1; i < chain.Count; i++)
            {
                matrices.SetLocal(chain[i], local);
                world *= local;
                matrices.SetWorld(chain[i], world, false);
            }
            matrices.Publish();
        }

        private void LateUpdate() => Sample();
    }
}
