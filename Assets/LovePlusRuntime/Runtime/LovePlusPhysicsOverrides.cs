using System;

namespace LovePlus.Models
{
    // Only fields explicitly present in an original per-part YAML update are
    // written. Missing fields retain the preceding descriptor's owner values.
    [Serializable]
    public sealed class LovePlusPhysicsOverrides
    {
        public sealed class Bone
        {
            public float? recover, radius;
            public bool? @lock;
        }

        public sealed class Spring
        {
            public float? constant, damper, bind;
        }

        public sealed class Collider
        {
            public float? radius;
        }

        public float? gravity, attenuation;
        public Bone[] bone;
        public Spring[] spring;
        public Collider[] sphere, capsule;

        public void Apply(LovePlusPhysicsGroup destination)
        {
            if (gravity.HasValue) destination.gravity = gravity.Value;
            if (attenuation.HasValue) destination.attenuation = attenuation.Value;
            for (var index = 0; index < Math.Min(bone?.Length ?? 0, destination.bones.Length); index++)
            {
                var value = bone[index];
                var target = destination.bones[index];
                if (value.recover.HasValue) target.recover = value.recover.Value;
                if (value.radius.HasValue) target.radius = value.radius.Value;
                if (value.@lock.HasValue) target.@lock = value.@lock.Value;
            }
            for (var index = 0; index < Math.Min(spring?.Length ?? 0, destination.springs.Length); index++)
            {
                var value = spring[index];
                var target = destination.springs[index];
                if (value.constant.HasValue) target.constant = value.constant.Value;
                if (value.damper.HasValue) target.damper = value.damper.Value;
                if (value.bind.HasValue) target.bind = value.bind.Value;
            }
            // The native part-1 loader does not update shared colliders.
            if (destination.part == 1) return;
            ApplyColliders(destination.spheres, sphere);
            ApplyColliders(destination.capsules, capsule);
        }

        private static void ApplyColliders(LovePlusPhysicsCollider[] destination, Collider[] source)
        {
            for (var index = 0; index < Math.Min(source?.Length ?? 0, destination.Length); index++)
                if (source[index].radius.HasValue) destination[index].radius = source[index].radius.Value;
        }
    }
}
