using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    public static class LovePlusNativeCharacterCamera
    {
        private sealed class Policy
        {
            public string code_sha256;
            public int reference_bone_id;
            public float radius_cm, minimum_near_cm, unbound_far_cm, near_cap_cm;
            public int[] near_cap_selectors;
        }

        private static Policy policy;
        private static Policy Data
        {
            get
            {
                if (policy != null) return policy;
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeCharacterCamera");
                var parsed = asset == null ? null : JsonConvert.DeserializeObject<Policy>(asset.text);
                if (parsed == null || parsed.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                    parsed.near_cap_selectors == null || parsed.radius_cm <= 0 || parsed.minimum_near_cm <= 0)
                    throw new InvalidOperationException("Verified original character camera policy is missing.");
                return policy = parsed;
            }
        }

        public static int ReferenceBoneId => Data.reference_bone_id;
        public static float DefaultRadiusCentimeters => Data.radius_cm;

        // Original 0x163578..0x16360c, AFTER resolving the current model
        // reference. This is not the broad scene camera's constructor range.
        public static Vector2 Resolve(Vector3 camera, Vector3? reference, float radius, int selector)
            => Resolve(camera, reference, radius, selector, false);

        //163398..1633c4: child+278 overrides the model/BONE query even when
        //there is no model. It is a command-owned byte, not model visibility.
        public static Vector2 Resolve(Vector3 camera, Vector3? reference, float radius, int selector, bool horizontalReference)
            => Resolve(camera, reference, radius, selector, horizontalReference, false);

        //Task88's actual non-8/9 pose scope sets binding+94 (181ee4),
        //selecting164488 rather than162934. Its+278 reference is world zero,
        //its unbound result is0/0, and it has no ordinary selector near cap.
        public static Vector2 Resolve(Vector3 camera, Vector3? reference, float radius, int selector,
            bool tableReference, bool specialPhotography)
        {
            if (tableReference) reference = specialPhotography ? Vector3.zero : new Vector3(0, camera.y, 0);
            if (!Finite(camera) || reference.HasValue && !Finite(reference.Value) ||
                float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0)
                throw new ArgumentException("Invalid character camera inputs.");
            if (!reference.HasValue) return specialPhotography ? Vector2.zero : new Vector2(Data.minimum_near_cm, Data.unbound_far_cm);
            var delta = reference.Value - camera;
            var distance = Mathf.Sqrt(delta.x * delta.x + delta.y * delta.y + delta.z * delta.z);
            var near = Mathf.Max(Data.minimum_near_cm, distance - radius);
            if (!specialPhotography && Data.near_cap_selectors.Contains(selector)) near = Mathf.Min(near, Data.near_cap_cm);
            return new Vector2(near, distance + radius);
        }

        private static bool Finite(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) &&
            !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
    }
}
