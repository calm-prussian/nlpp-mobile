using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>744480/2667c4: character world times the current original bone
    /// matrix. Two transforms preserve affine scale/shear without changing the actor.</summary>
    [DefaultExecutionOrder(12010)]
    public sealed class LovePlusFoodBoneAttachment : MonoBehaviour
    {
        private Func<GameObject> actor;
        private uint boneId;
        private GameObject host;
        private Dictionary<int, Transform> bones;
        private LovePlusNativeBoneMatrices matrices;
        private Transform outer, inner, model;

        public void Bind(Transform model, Func<GameObject> actor, uint boneId)
        {
            this.model = model; this.actor = actor; this.boneId = boneId;
            outer = transform;
            if (inner == null) inner = new GameObject("Original bone affine right factor").transform;
            inner.SetParent(outer, false);
            model.SetParent(inner, false);
            model.localPosition = Vector3.zero; model.localRotation = Quaternion.identity; model.localScale = Vector3.one;
            Sample();
        }

        public void Sample()
        {
            var current = actor?.Invoke();
            if (current == null) throw new InvalidOperationException("Temporary food requires its actual character skeleton.");
            if (host != current)
            {
                host = current;
                var identity = host.GetComponent<LovePlusModelIdentity>();
                if (identity == null) throw new InvalidDataException("Character has no original BONE identity.");
                bones = identity.BoneTransforms();
                matrices = LovePlusNativeBoneMatrices.Bind(host);
            }
            if (!bones.TryGetValue(unchecked((int)boneId), out var bone))
                throw new InvalidDataException("Character lacks food attachment BONE token: " + boneId);
            var world = host.transform.localToWorldMatrix * LovePlusNativeBoneMatrices.Unity(matrices.World(bone));
            var local = outer.parent != null ? outer.parent.worldToLocalMatrix * world : world;
            LovePlusNativeBoneMatrices.Factor(local, out var position, out var left, out var scale, out var right);
            outer.localPosition = position; outer.localRotation = left; outer.localScale = scale;
            inner.localPosition = Vector3.zero; inner.localRotation = right; inner.localScale = Vector3.one;
        }

        private void LateUpdate()
        {
            if (model != null && model.gameObject.activeInHierarchy) Sample();
        }
    }
}
