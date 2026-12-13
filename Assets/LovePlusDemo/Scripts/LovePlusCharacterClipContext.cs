using System;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo
{
    // Explicit ordinary scenario-camera binding. Free orthographic inspection
    // cameras and unrelated models must not inherit a stale scenario selector.
    public sealed class LovePlusCharacterClipContext : MonoBehaviour
    {
        private Transform coordinateRoot;
        private Func<int> selector;
        public float RadiusCentimeters { get; set; }
        public bool UseHorizontalReference { get; private set; }
        public bool SpecialPhotographyProjection { get; private set; }
        public bool RequiresModelReference => !UseHorizontalReference;
        internal void SetNativeHorizontalReference(bool value) => UseHorizontalReference = value;
        internal void SetSpecialPhotographyProjection(bool value) => SpecialPhotographyProjection = value;

        public void Initialize(Transform root, Func<int> currentSelector)
        {
            coordinateRoot = root != null ? root : throw new ArgumentNullException(nameof(root));
            selector = currentSelector ?? throw new ArgumentNullException(nameof(currentSelector));
            RadiusCentimeters = LovePlusNativeCharacterCamera.DefaultRadiusCentimeters;
        }

        public bool Applies(Camera camera, Transform model) => enabled && coordinateRoot != null &&
            !camera.orthographic && (model == coordinateRoot || model.IsChildOf(coordinateRoot));

        public void Evaluate(Camera camera, Vector3 referenceWorld, out Vector4 range, out Vector4 plane)
            => Evaluate(camera, (Vector3?)referenceWorld, out range, out plane);

        public void Evaluate(Camera camera, Vector3? referenceWorld, out Vector4 range, out Vector4 plane)
        {
            var inverse = coordinateRoot.worldToLocalMatrix;
            var origin = inverse.MultiplyPoint3x4(camera.transform.position) * 100f;
            Vector3? reference = referenceWorld.HasValue ? inverse.MultiplyPoint3x4(referenceWorld.Value) * 100f : (Vector3?)null;
            var direction = inverse.MultiplyVector(camera.transform.forward).normalized;
            var normal = inverse.transpose.MultiplyVector(direction) * 100f;
            var offset = Vector3.Dot(direction, inverse.MultiplyPoint3x4(Vector3.zero) * 100f - origin);
            plane = new Vector4(normal.x, normal.y, normal.z, offset);
            var resolved = LovePlusNativeCharacterCamera.Resolve(origin, reference, RadiusCentimeters, selector(),
                UseHorizontalReference, SpecialPhotographyProjection);
            range = new Vector4(resolved.x, resolved.y, 1, 0);
        }
    }
}
