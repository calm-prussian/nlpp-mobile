using System;
using UnityEngine;

namespace LovePlus.Models
{
    // A component-local clone: cached glTF geometry must remain immutable when
    // the same donor is attached to independent character controllers.
    public sealed class LovePlusControllerSkinMesh : MonoBehaviour
    {
        private Mesh ownedMesh;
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
            if (owner.ownedMesh == null)
            {
                owner.ownedMesh = Instantiate(owner.sourceMesh);
                owner.ownedMesh.name = owner.sourceMesh.name + " (controller reference)";
            }
            owner.ownedMesh.bindposes = inverseReferences;
            renderer.sharedMesh = owner.ownedMesh;
        }

        private void OnDestroy()
        {
            if (ownedMesh == null) return;
            if (Application.isPlaying) Destroy(ownedMesh);
            else DestroyImmediate(ownedMesh);
        }
    }
}
