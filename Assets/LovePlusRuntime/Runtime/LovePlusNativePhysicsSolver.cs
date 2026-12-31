using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    [Serializable]
    public sealed class LovePlusPhysicsBone
    {
        public int id;
        public float recover, radius;
        public bool @lock;
    }

    [Serializable]
    public sealed class LovePlusPhysicsSpring
    {
        public int a, b;
        public float constant, damper, bind;
    }

    [Serializable]
    public sealed class LovePlusPhysicsCollider
    {
        public int index, a, b;
        public float radius;
    }

    [Serializable]
    public sealed class LovePlusPhysicsGroup
    {
        public int part;
        public string source;
        public float attenuation, gravity;
        public LovePlusPhysicsBone[] bones;
        public LovePlusPhysicsSpring[] springs;
        public LovePlusPhysicsCollider[] spheres, capsules;

        public LovePlusPhysicsGroup Copy() => new LovePlusPhysicsGroup
        {
            part = part, source = source, attenuation = attenuation, gravity = gravity,
            bones = bones.Select(value => new LovePlusPhysicsBone
            { id = value.id, recover = value.recover, radius = value.radius, @lock = value.@lock }).ToArray(),
            springs = springs.Select(value => new LovePlusPhysicsSpring
            { a = value.a, b = value.b, constant = value.constant, damper = value.damper, bind = value.bind }).ToArray(),
            spheres = CopyColliders(spheres), capsules = CopyColliders(capsules)
        };

        private static LovePlusPhysicsCollider[] CopyColliders(LovePlusPhysicsCollider[] source) =>
            source.Select(value => new LovePlusPhysicsCollider
            { index = value.index, a = value.a, b = value.b, radius = value.radius }).ToArray();
    }

    /// <summary>Original 0x70ba40 / 0x70b528 solver, in native centimetres.</summary>
    public sealed class LovePlusNativePhysicsSolver
    {
        private readonly LovePlusPhysicsGroup group;
        private readonly Vector3[] previous, velocity, target;
        private readonly Vector3[] increment, acceleration;
        private readonly int[] springA, springB;
        private readonly float[] lengths;
        private Vector3[] spherePositions;
        private Vector3[][] capsulePositions;
        private Vector3[] sphereIncrement;
        private Vector3[][] capsuleIncrement;
        private float previousSubstepDt;
        public Vector3[] Positions { get; }
        public Vector3 PreviousPosition(int index) => previous[index];

        public LovePlusNativePhysicsSolver(LovePlusPhysicsGroup configuration, Vector3[] initialPositions)
        {
            group = configuration;
            Positions = (Vector3[])initialPositions.Clone();
            previous = (Vector3[])initialPositions.Clone();
            target = (Vector3[])initialPositions.Clone();
            velocity = new Vector3[Positions.Length];
            increment = new Vector3[Positions.Length];
            acceleration = new Vector3[Positions.Length];
            var ids = group.bones.Select((bone, index) => new { bone.id, index }).ToDictionary(row => row.id, row => row.index);
            springA = group.springs.Select(spring => ids[spring.a]).ToArray();
            springB = group.springs.Select(spring => ids[spring.b]).ToArray();
            lengths = group.springs.Select((spring, index) =>
                Vector3.Distance(Positions[springA[index]], Positions[springB[index]])).ToArray();
        }

        public void RecomputeRestLengths(Vector3[] referencePositions)
        {
            if (referencePositions == null || referencePositions.Length != Positions.Length)
                throw new ArgumentException("Reference positions must match particle count.", nameof(referencePositions));
            for (var index = 0; index < group.springs.Length; index++)
                lengths[index] = Vector3.Distance(referencePositions[springA[index]], referencePositions[springB[index]]);
        }

        // The controller has already performed 70bdc8's reference-relative
        // bone reconstruction. These are its resulting positions, not the
        // unmodified animation targets. Preserve binding spring rest lengths.
        public void ResetPose(Vector3[] animatedTargets, Vector3[] spheres, Vector3[][] capsules)
        {
            Array.Copy(animatedTargets, Positions, Positions.Length);
            Array.Copy(animatedTargets, previous, previous.Length);
            Array.Copy(animatedTargets, target, target.Length);
            Array.Clear(velocity, 0, velocity.Length);
            Array.Clear(increment, 0, increment.Length);
            Array.Clear(acceleration, 0, acceleration.Length);
            previousSubstepDt = 0f;
            SyncColliders(spheres, capsules);
        }

        // App pause/focus transitions and frame hitches keep the already-settled
        // gravity/collider equilibrium pose instead of snapping back to 70bdc8
        // bind pose, falling back to a full reset on large anchor/collider jumps,
        // collider penetration from unstepped limb sweeps, or inverted cloth chains.
        public bool TryFreezeMotion(Vector3[] animatedTargets, Vector3[] spheres, Vector3[][] capsules,
            float maxAnchorDeltaCm = 15f)
        {
            if (animatedTargets == null || animatedTargets.Length != Positions.Length) return false;
            var maxDeltaSq = maxAnchorDeltaCm * maxAnchorDeltaCm;
            for (var index = 0; index < Positions.Length; index++)
            {
                if (!group.bones[index].@lock) continue;
                if ((animatedTargets[index] - Positions[index]).sqrMagnitude > maxDeltaSq) return false;
            }
            if (spherePositions != null && spheres != null && spherePositions.Length == spheres.Length)
            {
                for (var i = 0; i < spheres.Length; i++)
                    if ((spheres[i] - spherePositions[i]).sqrMagnitude > maxDeltaSq) return false;
            }
            if (capsulePositions != null && capsules != null && capsulePositions.Length == capsules.Length)
            {
                for (var i = 0; i < capsules.Length; i++)
                {
                    if ((capsules[i][0] - capsulePositions[i][0]).sqrMagnitude > maxDeltaSq ||
                        (capsules[i][1] - capsulePositions[i][1]).sqrMagnitude > maxDeltaSq)
                        return false;
                }
            }

            var candidate = new Vector3[Positions.Length];
            var anchorDelta = Vector3.zero;
            for (var index = 0; index < Positions.Length; index++)
            {
                if (group.bones[index].@lock)
                {
                    anchorDelta = animatedTargets[index] - Positions[index];
                    candidate[index] = animatedTargets[index];
                }
                else
                {
                    candidate[index] = Positions[index] + anchorDelta;
                }
            }

            // Reject freeze if unstepped rotation/limb motion during a hitch caused
            // any cloth chain segment to invert or any unlocked particle to end up
            // inside a body collider (otherwise the next step can push it upward/over).
            for (var index = 0; index < candidate.Length; index++)
            {
                var bone = group.bones[index];
                if (bone.@lock) continue;
                if (group.part == 2 && index > 0)
                {
                    var fromAnimation = animatedTargets[index] - animatedTargets[index - 1];
                    var fromCandidate = candidate[index] - candidate[index - 1];
                    if (Vector3.Dot(fromAnimation, fromCandidate) <= 0f) return false;
                }
                if (bone.radius <= 0f) continue;
                if (spheres != null)
                {
                    for (var c = 0; c < spheres.Length; c++)
                    {
                        var total = bone.radius + group.spheres[c].radius;
                        if ((spheres[c] - candidate[index]).sqrMagnitude < total * total - 1e-3f)
                            return false;
                    }
                }
                if (capsules != null)
                {
                    for (var c = 0; c < capsules.Length; c++)
                    {
                        var a = capsules[c][0];
                        var b = capsules[c][1];
                        var ab = b - a;
                        var abSq = ab.sqrMagnitude;
                        var t = abSq > 1e-6f ? Mathf.Clamp01(Vector3.Dot(candidate[index] - a, ab) / abSq) : 0f;
                        var closest = a + ab * t;
                        var total = bone.radius + group.capsules[c].radius;
                        if ((closest - candidate[index]).sqrMagnitude < total * total - 1e-3f)
                            return false;
                    }
                }
            }

            Array.Copy(candidate, Positions, Positions.Length);
            Array.Copy(Positions, previous, previous.Length);
            Array.Copy(animatedTargets, target, target.Length);
            Array.Clear(velocity, 0, velocity.Length);
            Array.Clear(increment, 0, increment.Length);
            Array.Clear(acceleration, 0, acceleration.Length);
            previousSubstepDt = 0f;
            SyncColliders(spheres, capsules);
            return true;
        }

        private void SyncColliders(Vector3[] spheres, Vector3[][] capsules)
        {
            if (spherePositions == null)
            {
                spherePositions = new Vector3[spheres.Length];
                sphereIncrement = new Vector3[spheres.Length];
            }
            Array.Copy(spheres, spherePositions, spheres.Length);
            Array.Clear(sphereIncrement, 0, sphereIncrement.Length);
            if (capsulePositions == null)
            {
                capsulePositions = capsules.Select(pair => new Vector3[2]).ToArray();
                capsuleIncrement = capsules.Select(pair => new Vector3[2]).ToArray();
            }
            for (var index = 0; index < capsules.Length; index++)
            {
                Array.Copy(capsules[index], capsulePositions[index], 2);
                Array.Clear(capsuleIncrement[index], 0, 2);
            }
        }

        public void Advance(float seconds, Vector3[] animatedTargets, Vector3[] spheres,
            Vector3[][] capsules, int substeps, Vector3 externalAcceleration = default,
            bool enforcePostSpringCollision = false)
        {
            if (seconds <= 0 || substeps <= 0) return;
            if (spherePositions == null)
            {
                spherePositions = (Vector3[])spheres.Clone();
                sphereIncrement = new Vector3[spheres.Length];
            }
            if (capsulePositions == null)
            {
                capsulePositions = capsules.Select(pair => (Vector3[])pair.Clone()).ToArray();
                capsuleIncrement = capsules.Select(pair => new Vector3[2]).ToArray();
            }
            for (var index = 0; index < target.Length; index++)
                increment[index] = (animatedTargets[index] - target[index]) / substeps;
            for (var index = 0; index < spheres.Length; index++)
                sphereIncrement[index] = (spheres[index] - spherePositions[index]) / substeps;
            for (var index = 0; index < capsules.Length; index++)
            {
                capsuleIncrement[index][0] = (capsules[index][0] - capsulePositions[index][0]) / substeps;
                capsuleIncrement[index][1] = (capsules[index][1] - capsulePositions[index][1]) / substeps;
            }
            for (var step = 0; step < substeps; step++)
            {
                // 0x70ba40: targets, gravity/recovery, springs, then Verlet integration.
                for (var index = 0; index < Positions.Length; index++)
                {
                    target[index] += increment[index];
                    acceleration[index] = Vector3.zero;
                    if (group.bones[index].@lock) continue;
                    acceleration[index].y = -group.gravity * 980f;
                    // 0x70ba40 adds owner+0x24 after gravity, before recovery
                    // and springs. This is acceleration, not displacement or
                    // an impulse multiplied by the number of substeps.
                    acceleration[index] += externalAcceleration;
                    var delta = target[index] - Positions[index];
                    if (!Near(Positions[index], target[index]))
                    {
                        var length = delta.magnitude;
                        acceleration[index] += delta / length * (group.bones[index].recover * length);
                    }
                }
                for (var index = 0; index < group.springs.Length; index++)
                {
                    var a = springA[index];
                    var b = springB[index];
                    if (group.bones[a].@lock && group.bones[b].@lock) continue;
                    var delta = Positions[a] - Positions[b];
                    var squared = delta.sqrMagnitude;
                    var force = Vector3.zero;
                    if (squared - 0.01f >= 0)
                    {
                        var length = Mathf.Sqrt(squared);
                        var direction = delta / length;
                        force = direction * -(group.springs[index].constant * (length - lengths[index]) +
                            group.springs[index].damper * Vector3.Dot(velocity[a] - velocity[b], direction));
                    }
                    if (group.bones[a].@lock) acceleration[b] -= force * 2f;
                    else if (group.bones[b].@lock) acceleration[a] += force * 2f;
                    else
                    {
                        acceleration[a] += force;
                        acceleration[b] -= force;
                    }
                }
                var dt = seconds / substeps;
                var velocityScale = step == 0 && previousSubstepDt > 1e-6f && dt < previousSubstepDt * 0.99f
                    ? dt / previousSubstepDt
                    : 1f;
                for (var index = 0; index < Positions.Length; index++)
                {
                    var before = Positions[index];
                    Positions[index] = group.bones[index].@lock ? target[index] :
                        before + ((before - previous[index]) * velocityScale + acceleration[index] * (dt * dt)) * (1f - group.attenuation);
                    previous[index] = before;
                    // Original velocity is recorded BEFORE collisions/length constraints.
                    velocity[index] = Positions[index] - before;
                }
                // 0x70b528: interpolate colliders, resolve penetration, constrain lengths.
                for (var index = 0; index < spheres.Length; index++) spherePositions[index] += sphereIncrement[index];
                for (var index = 0; index < capsules.Length; index++)
                {
                    capsulePositions[index][0] += capsuleIncrement[index][0];
                    capsulePositions[index][1] += capsuleIncrement[index][1];
                }
                ResolveCollisions(spheres.Length, capsules.Length);
                for (var index = 0; index < group.springs.Length; index++)
                {
                    var a = springA[index];
                    var b = springB[index];
                    if (group.bones[a].@lock && group.bones[b].@lock) continue;
                    var blend = group.springs[index].bind;
                    if (group.bones[a].@lock || group.bones[b].@lock)
                    {
                        var free = group.bones[a].@lock ? b : a;
                        var fixedIndex = free == a ? b : a;
                        var delta = Positions[free] - Positions[fixedIndex];
                        var direction = delta.sqrMagnitude - 1e-6f > 0 ? delta / delta.magnitude : Vector3.forward;
                        Positions[free] = Positions[free] * (1f - blend) +
                            (Positions[fixedIndex] + direction * lengths[index]) * blend;
                    }
                    else
                    {
                        var delta = Positions[a] - Positions[b];
                        var direction = delta.sqrMagnitude - 1e-6f > 0 ? delta / delta.magnitude : Vector3.forward;
                        var center = (Positions[a] + Positions[b]) * 0.5f;
                        var offset = direction * (lengths[index] * 0.5f);
                        Positions[a] = Positions[a] * (1f - blend) + (center + offset) * blend;
                        Positions[b] = Positions[b] * (1f - blend) + (center - offset) * blend;
                    }
                }
                // Prevent spring distance bind constraints from pulling particles
                // back inside head/bust/leg colliders during live character playback.
                if (enforcePostSpringCollision)
                    ResolveCollisions(spheres.Length, capsules.Length);
            }
            previousSubstepDt = seconds / substeps;
        }

        private void ResolveCollisions(int sphereCount, int capsuleCount)
        {
            for (var index = 0; index < Positions.Length; index++)
            {
                var bone = group.bones[index];
                if (bone.@lock || bone.radius <= 0) continue;
                for (var collider = 0; collider < sphereCount; collider++)
                    Positions[index] = Sphere(Positions[index], spherePositions[collider], bone.radius, group.spheres[collider].radius);
                for (var collider = 0; collider < capsuleCount; collider++)
                    Positions[index] = Capsule(Positions[index], capsulePositions[collider][0], capsulePositions[collider][1],
                        bone.radius, group.capsules[collider].radius);
            }
        }

        private static bool Near(Vector3 a, Vector3 b)
        {
            const float epsilon = 1.1920929e-7f;
            return Mathf.Abs(a.x - b.x) <= (Mathf.Abs(a.x) + 1f + Mathf.Abs(b.x)) * epsilon &&
                Mathf.Abs(a.y - b.y) <= (Mathf.Abs(a.y) + 1f + Mathf.Abs(b.y)) * epsilon &&
                Mathf.Abs(a.z - b.z) <= (Mathf.Abs(a.z) + 1f + Mathf.Abs(b.z)) * epsilon;
        }

        private static Vector3 Sphere(Vector3 position, Vector3 center, float boneRadius, float colliderRadius)
        {
            var delta = center - position;
            var total = boneRadius + colliderRadius;
            if (total * total - delta.sqrMagnitude <= 0) return position;
            if (Near(position, center)) return center + Vector3.up * colliderRadius;
            var direction = delta / delta.magnitude;
            return center + direction * -colliderRadius + direction * -boneRadius;
        }

        private static Vector3 Capsule(Vector3 position, Vector3 a, Vector3 b, float boneRadius, float colliderRadius)
        {
            var segment = b - a;
            var closest = a;
            if (segment.sqrMagnitude - 1e-5f >= 0)
                closest += segment * Mathf.Clamp01(Vector3.Dot(segment, position - a) / segment.sqrMagnitude);
            Vector3 direction;
            float distance;
            if (!Near(position, closest))
            {
                var delta = position - closest;
                var length = delta.magnitude;
                if (length - (boneRadius + colliderRadius) > 0) return position;
                direction = delta / length;
                distance = boneRadius + colliderRadius - length;
            }
            else
            {
                direction = new Vector3(-segment.z, 0, segment.x);
                if (direction.x + direction.z == 0) direction = new Vector3(0, segment.z, -segment.y);
                direction /= direction.magnitude;
                distance = boneRadius + colliderRadius;
            }
            return (position - direction * boneRadius) + direction * (distance + boneRadius);
        }
    }
}
