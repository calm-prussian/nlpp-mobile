using System;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Original MCB sphere/capsule geometry follows the active animated skeleton.
    /// Native 0x21ec44 transforms endpoints but not radius by each bone matrix;
    /// 0x21e3c0 selects the closest enabled positive ray hit.
    /// </summary>
    public sealed class LovePlusRenewalCollisionResolver
    {
        private readonly Transform presentationSpace;
        private readonly LovePlusRenewalCollisionShape[] shapes;
        private readonly Transform[] bones;
        private Probe[] debugProbes;

        private struct Probe
        {
            public byte Region;
            public Vector3 A, B;
            public float Radius;

            public void Test(Ray ray, ref float closest, ref byte region)
            {
                var distance = Intersect(ray, A, B, Radius);
                if (distance > 0 && distance < closest)
                {
                    closest = distance;
                    region = Region;
                }
            }
        }

        public LovePlusRenewalCollisionResolver(Transform activeVisual,
            Transform originalPresentationSpace, int girl)
        {
            if (activeVisual == null) throw new ArgumentNullException(nameof(activeVisual));
            presentationSpace = originalPresentationSpace != null ? originalPresentationSpace :
                throw new ArgumentNullException(nameof(originalPresentationSpace));
            shapes = LovePlusRenewalCollisionCatalog.ForGirl(girl);
            // Props have their own local bone_N names and may be parented to a
            // heroine bone. Only the exact active model's identity owns MCB bones.
            var identity = activeVisual.GetComponent<LovePlusModelIdentity>();
            if (identity == null || identity.BoneIds == null)
                throw new InvalidOperationException("Active collision model lacks original BONE identity.");
            var indexed = identity.BoneTransforms();
            bones = new Transform[shapes.Length];
            for (var index = 0; index < shapes.Length; index++)
            {
                var id = shapes[index].OriginalBoneId;
                if (!indexed.TryGetValue(id, out bones[index]))
                    throw new InvalidOperationException("Active collision model lacks original BONE ID: " + id);
            }
        }

        public bool IsSkeletonAlive
        {
            get
            {
                if (presentationSpace == null || bones == null) return false;
                for (var index = 0; index < bones.Length; index++)
                    if (bones[index] == null) return false;
                return true;
            }
        }

        public byte Resolve(Ray worldRay, LovePlusRenewalSkinshipStage stage)
        {
            var ray = InPresentationSpace(worldRay);
            var closest = float.PositiveInfinity;
            byte region = 0;
            for (var index = 0; index < shapes.Length; index++)
            {
                var shape = shapes[index];
                if (!LovePlusRenewalCollisionCatalog.IsEnabled(shape.Region, stage)) continue;
                ReadProbe(index).Test(ray, ref closest, ref region);
            }
            return region;
        }

        // Capacitive finger pads (~8-10 mm) are much wider than the 3DS stylus tip,
        // so taps aimed at the narrow lip capsule (region 3, radius 192-256) can
        // clip adjacent chin/nose/cheek volumes. When capacitiveMouthBias is enabled
        // (mobile-easy mode in Kiss stage), give region 3 a small finger-pad radius
        // priority margin while preserving exact native 0x21e3c0 hits when disabled.
        public const float CapacitiveMouthRadiusMultiplier = 1.85f;

        public byte ResolveForTouch(Ray worldRay, LovePlusRenewalSkinshipStage stage, bool capacitiveMouthBias)
        {
            var exact = Resolve(worldRay, stage);
            if (!capacitiveMouthBias || exact == 3 || exact == 4) return exact;
            if (!LovePlusRenewalCollisionCatalog.IsEnabled(3, stage)) return exact;
            var ray = InPresentationSpace(worldRay);
            for (var index = 0; index < shapes.Length; index++)
            {
                if (shapes[index].Region != 3) continue;
                var probe = ReadProbe(index);
                var distance = Intersect(ray, probe.A, probe.B, probe.Radius * CapacitiveMouthRadiusMultiplier);
                if (distance > 0f && !float.IsPositiveInfinity(distance))
                    return 3;
            }
            return exact;
        }

        public bool TryGetRegionWorldCenter(byte region, out Vector3 worldCenter)
        {
            worldCenter = Vector3.zero;
            if (!IsSkeletonAlive) return false;
            var sum = Vector3.zero;
            var count = 0;
            for (var index = 0; index < shapes.Length; index++)
            {
                if (shapes[index].Region != region) continue;
                var bone = bones[index];
                if (bone == null) continue;
                sum += bone.TransformPoint((shapes[index].A + shapes[index].B) * 0.5f);
                count++;
            }
            if (count == 0) return false;
            worldCenter = sum / count;
            return true;
        }

        public byte Resolve(Ray worldRay, Func<int, bool> enabledRegion)
        {
            if (enabledRegion == null) throw new ArgumentNullException(nameof(enabledRegion));
            // Removing the presentation transform keeps camera zoom/global scale
            // separate from native bone scaling, exactly as the imported model.
            var ray = InPresentationSpace(worldRay);
            var closest = float.PositiveInfinity;
            byte region = 0;
            for (var index = 0; index < shapes.Length; index++)
            {
                var shape = shapes[index];
                if (!enabledRegion(shape.Region)) continue;
                ReadProbe(index).Test(ray, ref closest, ref region);
            }
            return region;
        }

        private Ray InPresentationSpace(Ray worldRay) => new Ray(
            presentationSpace.InverseTransformPoint(worldRay.origin),
            presentationSpace.InverseTransformVector(worldRay.direction).normalized);

        private Probe ReadProbe(int index)
        {
            var shape = shapes[index];
            var bone = bones[index];
            if (bone == null) throw new InvalidOperationException("Active collision skeleton was replaced.");
            return new Probe
            {
                Region = shape.Region,
                A = presentationSpace.InverseTransformPoint(bone.TransformPoint(shape.A)),
                B = presentationSpace.InverseTransformPoint(bone.TransformPoint(shape.B)),
                Radius = shape.Radius,
            };
        }

        // Debug view only. Snapshot bone transforms once per image, then use
        // the same closest-positive hit as live input at each pixel centre.
        public void SampleDebugRegions(Camera camera, LovePlusRenewalSkinshipStage stage, int width, int height, byte[] regions)
        {
            debugProbes ??= new Probe[shapes.Length];
            var count = 0;
            for (var index = 0; index < shapes.Length; index++)
                if (LovePlusRenewalCollisionCatalog.IsEnabled(shapes[index].Region, stage))
                    debugProbes[count++] = ReadProbe(index);
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var ray = InPresentationSpace(camera.ViewportPointToRay(
                    new Vector3((x + .5f) / width, (y + .5f) / height, 0)));
                var closest = float.PositiveInfinity;
                byte region = 0;
                for (var index = 0; index < count; index++)
                    debugProbes[index].Test(ray, ref closest, ref region);
                regions[y * width + x] = region;
            }
        }

        public static float Intersect(Ray ray, Vector3 a, Vector3 b, float radius)
        {
            var axis = b - a;
            var length = axis.magnitude;
            if (length < 0.000001f)
                return (ray.origin - a).sqrMagnitude <= radius * radius ? 0 : Sphere(ray, a, radius, Vector3.zero, 0);
            var nearest = a + axis * Mathf.Clamp01(Vector3.Dot(ray.origin - a, axis) / axis.sqrMagnitude);
            // Native6b8290/6b8558 returns the ray origin for an inside hit;
            // native21e3c0 excludes this zero-distance candidate.
            if ((ray.origin - nearest).sqrMagnitude <= radius * radius) return 0;
            axis /= length;
            var relative = ray.origin - a;
            var direction = ray.direction.normalized;
            ray = new Ray(ray.origin, direction);
            var parallel = Vector3.Dot(direction, axis);
            var along = Vector3.Dot(relative, axis);
            var quadraticA = 1 - parallel * parallel;
            var quadraticB = Vector3.Dot(relative, direction) - along * parallel;
            var quadraticC = relative.sqrMagnitude - along * along - radius * radius;
            var closest = float.PositiveInfinity;
            var discriminant = quadraticB * quadraticB - quadraticA * quadraticC;
            if (quadraticA > 0.000001f && discriminant >= 0)
            {
                var root = Mathf.Sqrt(discriminant);
                for (var sign = -1; sign <= 1; sign += 2)
                {
                    var distance = (-quadraticB + sign * root) / quadraticA;
                    var position = along + distance * parallel;
                    if (distance > 0 && position >= 0 && position <= length)
                        closest = Mathf.Min(closest, distance);
                }
            }
            closest = Mathf.Min(closest, Sphere(ray, a, radius, -axis, 1));
            return Mathf.Min(closest, Sphere(ray, b, radius, axis, 1));
        }

        private static float Sphere(Ray ray, Vector3 center, float radius, Vector3 capAxis, int cap)
        {
            var direction = ray.direction.normalized;
            var relative = ray.origin - center;
            var projected = Vector3.Dot(relative, direction);
            var discriminant = projected * projected - relative.sqrMagnitude + radius * radius;
            if (discriminant < 0) return float.PositiveInfinity;
            var root = Mathf.Sqrt(discriminant);
            var closest = float.PositiveInfinity;
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var distance = -projected + sign * root;
                if (distance > 0 && (cap == 0 || Vector3.Dot(relative + direction * distance, capAxis) >= 0))
                    closest = Mathf.Min(closest, distance);
            }
            return closest;
        }
    }
}
