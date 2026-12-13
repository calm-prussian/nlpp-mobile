using System;
using System.Collections.Generic;
using LovePlus.Content;
using LovePlus.Models;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LovePlus.Demo
{
    // Native weather slot 6 (0x236f34 -> 0x730fb0 -> 0x71ae6c -> 0x66ffec):
    // attaches 8 rain-drip emitters to the open umbrella rib bones (0x1dd2..0x1dd9)
    // with capacity 99, rate 0.5/s per bone, velocity factor 0.8, size 0.75..1.5 cm,
    // gravity (0, -800, 0) cm/s^2, and floor cull at y <= 0 cm.
    public sealed class LovePlusSceneRainSplash : IDisposable
    {
        public const int Capacity = 99;
        public const float EmitRate = 0.5f;
        public const float EmitterVelocityScale = 0.8f;
        public const float SizeMinMeters = 0.0075f;
        public const float SizeMaxMeters = 0.015f;
        public const float GravityMetersPerSecondSquared = -8.0f;
        public const float FloorMeters = 0f;
        public const float MaxStepSeconds = 1f / 15f; // 0x71c7c8 = 0.0666667f

        // Native 0x7a2e60: 8 rib-tip BONE IDs shared by the 6 open umbrella models
        // (0x08c9, 0x08cc, 0x08cf, 0x0904, 0x0905, 0x0906).
        public static readonly int[] EmitterBoneIds =
        {
            0x1dd2, 0x1dd3, 0x1dd4, 0x1dd5, 0x1dd6, 0x1dd7, 0x1dd8, 0x1dd9
        };

        private struct Emitter
        {
            public Transform Bone;
            public Vector3 Position;
            public Vector3 PreviousPosition;
            public float SpawnRemaining;
            public bool Initialized;
        }

        private struct Drop
        {
            public Vector3 Position;
            public Vector3 PreviousPosition;
            public Vector3 Velocity;
            public float Size;
        }

        private readonly Transform coordinates;
        private readonly Camera camera;
        private readonly System.Random random = new System.Random(0x53504c36);
        private readonly List<LovePlusModelIdentity> identityScratch = new List<LovePlusModelIdentity>();
        private readonly List<Emitter> emitters = new List<Emitter>(EmitterBoneIds.Length);
        private readonly List<Drop> drops = new List<Drop>(Capacity);
        private readonly Vector3[] vertices = new Vector3[Capacity * 4];
        private readonly Vector2[] uvs = new Vector2[Capacity * 4];
        private readonly Color[] colors = new Color[Capacity * 4];
        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Material material;
        private LovePlusModelIdentity boundIdentity;
        private bool usingTestEmitters;
        private bool disposed;

        public int ActiveDropCount => drops.Count;
        public bool HasActiveEmitters => emitters.Count > 0;
        public bool IsVisible => root != null && root.activeInHierarchy;

        public LovePlusSceneRainSplash(Transform coordinates, Camera camera)
        {
            this.coordinates = coordinates;
            this.camera = camera;
            root = new GameObject("Original scene rain slot6", typeof(MeshFilter), typeof(MeshRenderer));
            root.layer = coordinates.gameObject.layer;
            mesh = new Mesh { name = "Original rain slot6 umbrella drips" };
            mesh.MarkDynamic();
            var indices = new int[Capacity * 6];
            for (var index = 0; index < Capacity; index++)
            {
                var vertex = index * 4;
                var triangle = index * 6;
                indices[triangle] = vertex;
                indices[triangle + 1] = vertex + 1;
                indices[triangle + 2] = vertex + 2;
                indices[triangle + 3] = vertex;
                indices[triangle + 4] = vertex + 2;
                indices[triangle + 5] = vertex + 3;
                uvs[vertex] = Vector2.zero;
                uvs[vertex + 1] = Vector2.right;
                uvs[vertex + 2] = Vector2.one;
                uvs[vertex + 3] = Vector2.up;
                var tint = new Color(.84f, .91f, .99f, .68f);
                for (var corner = 0; corner < 4; corner++) colors[vertex + corner] = tint;
            }
            mesh.vertices = vertices;
            mesh.triangles = indices;
            mesh.uv = uvs;
            mesh.colors = colors;
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit")
                ?? throw new InvalidOperationException("Missing CharacterUnlit shader for rain slot 6.");
            material = new Material(shader)
            {
                name = "Original scene rain slot6 procedural drips",
                renderQueue = (int)RenderQueue.Transparent + 99
            };
            material.SetFloat("_SceneRain", 1);
            material.SetFloat("_NativeZWrite", 0);
            material.SetFloat("_NativeZTest", (float)CompareFunction.LessEqual);
            material.SetFloat("_NativeSrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_NativeDstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_NativeSrcBlendAlpha", (float)BlendMode.Zero);
            material.SetFloat("_NativeDstBlendAlpha", (float)BlendMode.One);
            root.GetComponent<MeshRenderer>().sharedMaterial = material;
            root.SetActive(false);
        }

        public void BindEmittersForTest(IReadOnlyList<Transform> bones)
        {
            usingTestEmitters = bones != null && bones.Count > 0;
            boundIdentity = null;
            emitters.Clear();
            drops.Clear();
            if (!usingTestEmitters) return;
            var intervalMax = 1f / EmitRate;
            for (var index = 0; index < bones.Count; index++)
            {
                if (bones[index] == null) continue;
                emitters.Add(new Emitter
                {
                    Bone = bones[index],
                    SpawnRemaining = NextFloat() * intervalMax
                });
            }
        }

        public void Advance(float seconds, bool visible, float fade)
        {
            if (disposed) return;
            material.SetFloat("_FadeAmount", fade);
            if (!visible)
            {
                if (drops.Count > 0) drops.Clear();
                ResetEmitterHistory();
                root.SetActive(false);
                return;
            }

            EnsureEmitters();
            if (emitters.Count == 0 && drops.Count == 0)
            {
                root.SetActive(false);
                return;
            }

            var dt = Mathf.Clamp(seconds, 0f, MaxStepSeconds);
            if (dt > 0f)
            {
                UpdateEmitters(dt);
                UpdateDrops(dt);
            }

            if (drops.Count == 0)
            {
                root.SetActive(false);
                return;
            }

            RebuildMesh();
            root.transform.SetPositionAndRotation(coordinates.position, coordinates.rotation);
            root.transform.localScale = coordinates.lossyScale;
            root.SetActive(true);
        }

        private float NextFloat() => (float)random.NextDouble();

        private void ResetEmitterHistory()
        {
            for (var index = 0; index < emitters.Count; index++)
            {
                var emitter = emitters[index];
                emitter.Initialized = false;
                emitters[index] = emitter;
            }
        }

        private void EnsureEmitters()
        {
            if (usingTestEmitters) return;
            if (boundIdentity != null && boundIdentity.gameObject.activeInHierarchy && emitters.Count > 0)
            {
                var allValid = true;
                for (var index = 0; index < emitters.Count; index++)
                {
                    if (emitters[index].Bone != null && emitters[index].Bone.gameObject.activeInHierarchy) continue;
                    allValid = false;
                    break;
                }
                if (allValid) return;
            }

            boundIdentity = null;
            emitters.Clear();
            if (coordinates == null) return;

            identityScratch.Clear();
            coordinates.GetComponentsInChildren(false, identityScratch);
            var intervalMax = 1f / EmitRate;
            for (var i = 0; i < identityScratch.Count; i++)
            {
                var candidate = identityScratch[i];
                if (candidate == null || !candidate.gameObject.activeInHierarchy) continue;
                var bones = candidate.BoneTransforms();
                if (!bones.ContainsKey(EmitterBoneIds[0])) continue;
                for (var b = 0; b < EmitterBoneIds.Length; b++)
                {
                    if (!bones.TryGetValue(EmitterBoneIds[b], out var bone) || bone == null) continue;
                    emitters.Add(new Emitter
                    {
                        Bone = bone,
                        SpawnRemaining = NextFloat() * intervalMax
                    });
                }
                if (emitters.Count > 0)
                {
                    boundIdentity = candidate;
                    break;
                }
            }
            identityScratch.Clear();
        }

        private void UpdateEmitters(float dt)
        {
            var intervalMax = 1f / EmitRate;
            var inverseDt = 1f / dt;
            for (var index = 0; index < emitters.Count; index++)
            {
                var emitter = emitters[index];
                if (emitter.Bone == null || !emitter.Bone.gameObject.activeInHierarchy) continue;
                var localPos = coordinates.InverseTransformPoint(emitter.Bone.position);
                if (!emitter.Initialized)
                {
                    emitter.Position = localPos;
                    emitter.PreviousPosition = localPos;
                    emitter.Initialized = true;
                }
                else
                {
                    emitter.PreviousPosition = emitter.Position;
                    emitter.Position = localPos;
                }

                var emitterVelocity = (emitter.Position - emitter.PreviousPosition) * inverseDt;
                emitter.SpawnRemaining -= dt;
                while (emitter.SpawnRemaining < 0f)
                {
                    if (drops.Count < Capacity)
                    {
                        drops.Add(new Drop
                        {
                            Position = emitter.Position,
                            PreviousPosition = emitter.Position,
                            Velocity = emitterVelocity * EmitterVelocityScale,
                            Size = SizeMinMeters + (SizeMaxMeters - SizeMinMeters) * NextFloat()
                        });
                    }
                    emitter.SpawnRemaining += Mathf.Max(0.001f, NextFloat() * intervalMax);
                }
                emitters[index] = emitter;
            }
        }

        private void UpdateDrops(float dt)
        {
            var gravityStep = new Vector3(0f, GravityMetersPerSecondSquared * dt, 0f);
            for (var index = drops.Count - 1; index >= 0; index--)
            {
                var drop = drops[index];
                drop.PreviousPosition = drop.Position;
                drop.Velocity += gravityStep;
                drop.Position += drop.Velocity * dt;
                if (drop.Position.y <= FloorMeters)
                {
                    drops.RemoveAt(index);
                    continue;
                }
                drops[index] = drop;
            }
        }

        private void RebuildMesh()
        {
            var viewPos = camera != null
                ? coordinates.InverseTransformPoint(camera.transform.position)
                : Vector3.back;
            var fallbackRight = camera != null
                ? coordinates.InverseTransformDirection(camera.transform.right).normalized
                : Vector3.right;
            for (var index = 0; index < drops.Count; index++)
            {
                var drop = drops[index];
                var first = index * 4;
                var delta = drop.Position - drop.PreviousPosition;
                var length = delta.magnitude;
                Vector3 tail;
                Vector3 axis;
                if (length < drop.Size)
                {
                    axis = drop.Velocity.sqrMagnitude > 1e-6f ? drop.Velocity.normalized : Vector3.down;
                    tail = drop.Position - axis * drop.Size;
                }
                else
                {
                    axis = delta / length;
                    tail = drop.PreviousPosition;
                }

                var toCamera = viewPos - drop.Position;
                var side = Vector3.Cross(axis, toCamera);
                side = side.sqrMagnitude > 1e-8f ? side.normalized : fallbackRight;
                var halfWidth = drop.Size * 0.22f;
                var offset = side * halfWidth;

                vertices[first] = drop.Position - offset;
                vertices[first + 1] = drop.Position + offset;
                vertices[first + 2] = tail + offset;
                vertices[first + 3] = tail - offset;
            }

            Array.Clear(vertices, drops.Count * 4, vertices.Length - drops.Count * 4);
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            drops.Clear();
            emitters.Clear();
            boundIdentity = null;
            if (root != null)
            {
                root.SetActive(false);
                if (Application.isPlaying) Object.Destroy(root);
                else Object.DestroyImmediate(root);
            }
            if (mesh != null)
            {
                if (Application.isPlaying) Object.Destroy(mesh);
                else Object.DestroyImmediate(mesh);
            }
            if (material != null)
            {
                if (Application.isPlaying) Object.Destroy(material);
                else Object.DestroyImmediate(material);
            }
        }
    }
}
