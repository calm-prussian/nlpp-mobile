using System;
using System.Collections.Generic;
using LovePlus.Content;
using LovePlus.Models;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LovePlus.Demo
{
    // Background manager effect slots 0, 1, 2, 4 and 7. Positions and the projector
    // share the actor's native centimeter basis, independent of viewport crop.
    internal sealed class LovePlusSceneWeatherEffects : IDisposable
    {
        private const int ParticleCapacity = 100;
        private static readonly int Receiver = Shader.PropertyToID("_NativeSunbeamsReceiver");
        private static readonly int Projection = Shader.PropertyToID("_NativeSunbeamsProjection");
        private static readonly int Sunbeams = Shader.PropertyToID("_NativeSunbeams");
        private readonly Transform coordinates;
        private readonly System.Random random = new System.Random();
        private readonly List<Particle> particles = new List<Particle>(ParticleCapacity);
        private readonly List<Renderer> actorRenderers = new List<Renderer>();
        private readonly HashSet<Renderer> projected = new HashSet<Renderer>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly Vector3[] positions = new Vector3[ParticleCapacity * 4];
        private readonly Vector2[] uvs = new Vector2[ParticleCapacity * 4];
        private readonly Color[] colors = new Color[ParticleCapacity * 4];
        private Mesh mesh;
        private Material particleMaterial;
        private GameObject particleRoot;
        private ParticleEffect effect;
        private bool sunbeams;
        private float spawnRemaining;
        private float plantElapsed;
        private (float[] geometry, float[][] airflow, float gravity) plant;
        private float angle;
        private readonly Camera camera;
        private LovePlusSceneRain rain;
        private LovePlusSceneRainSplash rainSplash;
        private bool raining;
        private LovePlusSceneSnow snow;
        private bool snowing;

        private enum ParticleEffect { None, CherryBlossoms, RedLeaves, GinkgoLeaves, Fireflies }

        private struct Particle
        {
            public Vector3 Position, Velocity;
            public PlantVertex A, B, C;
            public int Tile;
            public float Life, InitialLife, PulseDuration, DrawSize;
        }

        private struct PlantVertex
        {
            public Vector3 Position, Previous, DragNormal;
            public float Weight, NormalDrag, TangentDrag;

            public void Step(Vector3 right, Vector3 up, Vector3 forward, Vector3 airStep, Vector3 gravityStep)
            {
                var velocity = Position - Previous;
                var relative = velocity - airStep;
                var normal = right * DragNormal.x + up * DragNormal.y + forward * DragNormal.z;
                var normalMotion = Vector3.Dot(relative, normal) * normal;
                Previous = Position;
                Position += velocity - NormalDrag * normalMotion - TangentDrag * (relative - normalMotion) + gravityStep;
            }
        }

        internal LovePlusSceneWeatherEffects(Transform coordinates, Camera camera)
        { this.coordinates = coordinates; this.camera = camera; }

        internal void Select(uint background, int weather)
        {
            effect = LovePlusNativeSceneObjects.HasCherryBlossoms(background, weather) ? ParticleEffect.CherryBlossoms :
                LovePlusNativeSceneObjects.HasRedLeaves(background, weather) ? ParticleEffect.RedLeaves :
                LovePlusNativeSceneObjects.HasGinkgoLeaves(background, weather) ? ParticleEffect.GinkgoLeaves :
                LovePlusNativeSceneObjects.HasFireflies(background) ? ParticleEffect.Fireflies : ParticleEffect.None;
            plant = effect switch
            {
                ParticleEffect.CherryBlossoms => (LovePlusNativeSceneObjects.CherryBlossomGeometry,
                    LovePlusNativeSceneObjects.CherryBlossomAirflow, LovePlusNativeSceneObjects.CherryBlossomGravity),
                ParticleEffect.RedLeaves => (LovePlusNativeSceneObjects.RedLeafGeometry,
                    LovePlusNativeSceneObjects.RedLeafAirflow, LovePlusNativeSceneObjects.RedLeafGravity),
                ParticleEffect.GinkgoLeaves => (LovePlusNativeSceneObjects.GinkgoGeometry,
                    LovePlusNativeSceneObjects.GinkgoAirflow, LovePlusNativeSceneObjects.GinkgoGravity),
                _ => default
            };
            sunbeams = LovePlusNativeSceneObjects.HasSunbeams(background, weather);
            raining = LovePlusSceneWeatherRules.HasRain(checked((int)background), (uint)weather);
            if (raining && rain == null) rain = new LovePlusSceneRain(camera);
            if (raining && rainSplash == null) rainSplash = new LovePlusSceneRainSplash(coordinates, camera);
            rain?.Advance(0, Vector3.zero, raining, 0);
            rainSplash?.Advance(0, raining, 0);
            snowing = LovePlusSceneSnowRules.HasSnow(checked((int)background), (uint)weather);
            if (!snowing) { snow?.Dispose(); snow = null; }
            if (snowing && snow == null) snow = new LovePlusSceneSnow(camera);
            snow?.Advance(0, Vector3.zero, snowing, 0);
            particles.Clear();
            spawnRemaining = 0;
            plantElapsed = 0;
            if (particleRoot != null) particleRoot.SetActive(false);
            if (effect != ParticleEffect.None)
            {
                if (mesh == null) CreateParticles();
                var (name, texture) = effect switch
                {
                    ParticleEffect.CherryBlossoms => ("Original cherry blossoms", "cherry_blossom"),
                    ParticleEffect.GinkgoLeaves => ("Original ginkgo leaves", "ginkgo"),
                    ParticleEffect.Fireflies => ("Original scene fireflies", "rgb8_firefly"),
                    _ => ("Original red leaves", "red_leaves")
                };
                particleRoot.name = name;
                particleMaterial.mainTexture = LoadTexture(texture);
                var additive = effect == ParticleEffect.Fireflies;
                particleMaterial.SetFloat("_SceneTexturedParticle", additive ? 1 : 0);
                particleMaterial.SetFloat("_NativeDstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            }
            if (sunbeams)
                Shader.SetGlobalTexture(Sunbeams, LoadTexture("sunbeams"));
            else
                ClearProjection();
        }

        internal void Advance(float seconds, Vector3 wind, bool visible, Color fade, float fadeAmount)
        {
            rain?.Advance(seconds, wind, raining && visible, fadeAmount);
            rainSplash?.Advance(seconds, raining && visible, fadeAmount);
            snow?.Advance(seconds, wind, snowing && visible, fadeAmount);
            if (effect != ParticleEffect.None)
            {
                particleRoot.SetActive(visible);
                if (visible) AdvanceParticles(Mathf.Min(seconds, 1f / 15f), wind, fade, fadeAmount);
            }
            if (sunbeams && visible) AdvanceProjection(seconds);
            else if (projected.Count > 0) ClearProjection();
        }

        internal void SetVisible(bool visible, float fadeAmount)
        {
            rain?.Advance(0, Vector3.zero, raining && visible, fadeAmount);
            rainSplash?.Advance(0, raining && visible, fadeAmount);
            snow?.Advance(0, Vector3.zero, snowing && visible, fadeAmount);
            if (particleRoot != null) particleRoot.SetActive(effect != ParticleEffect.None && visible);
            if (!visible) ClearProjection();
        }

        private static Texture2D LoadTexture(string name) =>
            LovePlusResources.Load<Texture2D>("LovePlusDemo/SceneEffects/" + name)
                ?? throw new InvalidOperationException("Missing original scene texture: " + name);

        private void CreateParticles()
        {
            particleRoot = new GameObject("Original background particles", typeof(MeshFilter), typeof(MeshRenderer));
            particleRoot.layer = coordinates.gameObject.layer;
            mesh = new Mesh { name = "Original background particles batch" };
            mesh.MarkDynamic();
            var indices = new int[ParticleCapacity * 6];
            for (var index = 0; index < ParticleCapacity; index++)
            {
                var vertex = index * 4;
                var triangle = index * 6;
                indices[triangle] = vertex;
                indices[triangle + 1] = vertex + 1;
                indices[triangle + 2] = vertex + 2;
                indices[triangle + 3] = vertex;
                indices[triangle + 4] = vertex + 2;
                indices[triangle + 5] = vertex + 3;
            }
            mesh.vertices = positions;
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            particleRoot.GetComponent<MeshFilter>().sharedMesh = mesh;
            particleMaterial = new Material(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"))
            {
                renderQueue = (int)RenderQueue.Transparent
            };
            particleMaterial.SetFloat("_NativeZWrite", 0);
            particleMaterial.SetFloat("_NativeSrcBlend", (float)BlendMode.SrcAlpha);
            particleMaterial.SetFloat("_NativeSrcBlendAlpha", (float)BlendMode.Zero);
            particleMaterial.SetFloat("_NativeDstBlendAlpha", (float)BlendMode.One);
            particleRoot.GetComponent<MeshRenderer>().sharedMaterial = particleMaterial;
        }

        private float Range(float min, float max) => min + (max - min) * (float)random.NextDouble();

        private void AdvanceParticles(float seconds, Vector3 wind, Color fade, float fadeAmount)
        {
            var firefly = effect == ParticleEffect.Fireflies;
            if (firefly) AdvanceFireflies(seconds);
            else AdvancePlants(seconds, wind);

            var singleTile = firefly || effect == ParticleEffect.CherryBlossoms;
            var billboarding = firefly ? Quaternion.Inverse(coordinates.rotation) * camera.transform.rotation : Quaternion.identity;
            for (var index = 0; index < particles.Count; index++)
            {
                var particle = particles[index];
                var first = index * 4;
                var center = particle.Position;
                Vector3 right, up;
                if (firefly)
                {
                    var age = particle.InitialLife - particle.Life;
                    var opacity = Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / particle.InitialLife)) *
                        (.5f + .5f * Mathf.Sin(age * 2 * Mathf.PI / particle.PulseDuration));
                    var size = LovePlusNativeSceneObjects.FireflySize;
                    right = billboarding * Vector3.right * size;
                    up = billboarding * Vector3.up * size;
                    center.x = -center.x;
                    for (var corner = 0; corner < 4; corner++) colors[first + corner] = new Color(1, 1, 1, opacity);
                }
                else
                {
                    GetPlantAxes(particle, out right, out up);
                    right *= particle.DrawSize / plant.geometry[3];
                    up *= particle.DrawSize / plant.geometry[4];
                    center += up * (plant.geometry[2] - .5f);
                    center.x = -center.x;
                    right.x = -right.x;
                    up.x = -up.x;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    var x = corner == 0 || corner == 3 ? 0 : 1;
                    var y = corner < 2 ? 0 : 1;
                    positions[first + corner] = (center + right * (x - .5f) + up * (y - .5f)) * .01f;
                    uvs[first + corner] = singleTile ? new Vector2(x, y) :
                        new Vector2((x + particle.Tile % 2) * .5f, (y + particle.Tile / 2) * .5f);
                }
            }
            Array.Clear(positions, particles.Count * 4, positions.Length - particles.Count * 4);
            mesh.vertices = positions;
            mesh.uv = uvs;
            if (firefly) mesh.colors = colors;
            mesh.RecalculateBounds();
            particleRoot.transform.SetPositionAndRotation(coordinates.position, coordinates.rotation);
            particleRoot.transform.localScale = coordinates.lossyScale;
            particleMaterial.SetColor("_FadeColor", fade);
            particleMaterial.SetFloat("_FadeAmount", fadeAmount);
        }

        private void AdvanceFireflies(float seconds)
        {
            var box = LovePlusNativeSceneObjects.FireflyBox;
            var lifetime = LovePlusNativeSceneObjects.FireflyLifetime;
            var speed = LovePlusNativeSceneObjects.FireflySpeed;
            spawnRemaining -= seconds;
            while (spawnRemaining < 0)
            {
                spawnRemaining += Mathf.Max(.001f, Range(0, 2));
                if (particles.Count >= ParticleCapacity) continue;
                var duration = Range(lifetime[0], lifetime[1]);
                var position = new Vector3(Range(box[0], box[3]), Range(box[1], box[4]), Range(box[2], box[5]));
                var direction = new Vector3(Range(-1, 1), Range(-1, 1), Range(-1, 1)).normalized;
                particles.Add(new Particle
                {
                    Position = position,
                    Velocity = direction * Range(speed[0], speed[1]),
                    Life = duration,
                    InitialLife = duration,
                    PulseDuration = Mathf.Max(.03f, Range(0, LovePlusNativeSceneObjects.FireflyPulse))
                });
            }
            for (var index = particles.Count - 1; index >= 0; index--)
            {
                var leaf = particles[index];
                leaf.Life -= seconds;
                if (leaf.Life <= 0)
                {
                    particles.RemoveAt(index);
                    continue;
                }
                leaf.Position += leaf.Velocity * seconds;
                for (var axis = 0; axis < 3; axis++)
                    leaf.Position[axis] = box[axis] + Mathf.Repeat(leaf.Position[axis] - box[axis], box[axis + 3] - box[axis]);
                particles[index] = leaf;
            }
        }

        private void AdvancePlants(float seconds, Vector3 wind)
        {
            // 0x74331c emits from the top plane. 0x73c0d4 advances a
            // constrained triangle at 60 Hz, with drag in each vertex's local direction.
            const float step = LovePlusNativeSceneObjects.PlantParticleStep;
            var box = LovePlusNativeSceneObjects.RedLeafBox;
            var airStep = wind * step;
            var gravityStep = Vector3.down * (plant.gravity * step * step);
            var width = plant.geometry[3];
            var height = plant.geometry[4];
            var side = Mathf.Sqrt(width * width * .25f + height * height);
            plantElapsed += seconds;
            while (plantElapsed >= step)
            {
                plantElapsed -= step;
                spawnRemaining -= step;
                while (spawnRemaining < 0)
                {
                    spawnRemaining += Mathf.Max(.001f, Range(0, 1));
                    if (particles.Count < ParticleCapacity) particles.Add(SpawnPlant(box));
                }
                for (var index = particles.Count - 1; index >= 0; index--)
                {
                    var particle = particles[index];
                    GetPlantAxes(particle, out var right, out var up);
                    right /= width;
                    up /= height;
                    var forward = Vector3.Cross(right, up);
                    particle.A.Step(right, up, forward, airStep, gravityStep);
                    particle.B.Step(right, up, forward, airStep, gravityStep);
                    particle.C.Step(right, up, forward, airStep, gravityStep);
                    ConstrainEdge(ref particle.A, ref particle.B, side);
                    ConstrainEdge(ref particle.B, ref particle.C, side);
                    ConstrainEdge(ref particle.C, ref particle.A, width);
                    particle.Position = (particle.A.Position * particle.A.Weight + particle.B.Position * particle.B.Weight +
                        particle.C.Position * particle.C.Weight) / (particle.A.Weight + particle.B.Weight + particle.C.Weight);
                    if (particle.Position.y <= box[1])
                    {
                        particles.RemoveAt(index);
                        continue;
                    }
                    // Native wraps the horizontal center, shifting both integration
                    // samples so crossing the boundary does not create an impulse.
                    var x = particle.Position.x;
                    if (x < box[0] || x > box[3])
                    {
                        particle.Position.x = box[0] + Mathf.Repeat(x - box[0], box[3] - box[0]);
                        var offset = particle.Position.x - x;
                        particle.A.Position.x += offset; particle.A.Previous.x += offset;
                        particle.B.Position.x += offset; particle.B.Previous.x += offset;
                        particle.C.Position.x += offset; particle.C.Previous.x += offset;
                    }
                    particles[index] = particle;
                }
            }
        }

        private Particle SpawnPlant(float[] box)
        {
            var center = new Vector3(Range(box[0], box[3]), box[4], Range(box[2], box[5]));
            // Uniform quaternion, as in 0x71ccc0.
            var sample = Range(0, 1);
            var a = Range(0, 2 * Mathf.PI);
            var b = Range(0, 2 * Mathf.PI);
            var low = Mathf.Sqrt(1 - sample);
            var high = Mathf.Sqrt(sample);
            var rotation = new Quaternion(low * Mathf.Sin(a), low * Mathf.Cos(a), high * Mathf.Sin(b), high * Mathf.Cos(b));
            var width = plant.geometry[3];
            var height = plant.geometry[4];
            return new Particle
            {
                Position = center,
                DrawSize = Range(plant.geometry[0], plant.geometry[1]),
                Tile = effect == ParticleEffect.CherryBlossoms ? 0 : random.Next(4),
                A = SpawnPlantVertex(center + rotation * new Vector3(-width / 2, height / 3, 0), plant.airflow[0]),
                B = SpawnPlantVertex(center + rotation * new Vector3(0, -2 * height / 3, 0), plant.airflow[1]),
                C = SpawnPlantVertex(center + rotation * new Vector3(width / 2, height / 3, 0), plant.airflow[2])
            };
        }

        private PlantVertex SpawnPlantVertex(Vector3 position, float[] airflow)
        {
            var axis = new Vector3(airflow[0], airflow[1], airflow[2]);
            var axial = Range(Mathf.Cos(airflow[3]), 1f);
            var radial = Mathf.Sqrt(1f - axial * axial);
            var angle = Range(0, 2 * Mathf.PI);
            var sample = new Vector3(radial * Mathf.Cos(angle), axial, radial * Mathf.Sin(angle));
            return new PlantVertex
            {
                Position = position,
                Previous = position,
                DragNormal = Quaternion.FromToRotation(Vector3.up, axis) * sample,
                Weight = airflow[4],
                NormalDrag = airflow[5],
                TangentDrag = airflow[6]
            };
        }

        private static void ConstrainEdge(ref PlantVertex a, ref PlantVertex b, float length)
        {
            var edge = b.Position - a.Position;
            var distance = edge.magnitude;
            if (distance < .00001f) return;
            var correction = edge * ((distance - length) / ((a.Weight + b.Weight) * distance));
            a.Position += correction * b.Weight;
            b.Position -= correction * a.Weight;
        }

        private static void GetPlantAxes(Particle particle, out Vector3 right, out Vector3 up)
        {
            right = particle.C.Position - particle.A.Position;
            up = (particle.A.Position + particle.C.Position) * .5f - particle.B.Position;
        }

        private void AdvanceProjection(float seconds)
        {
            // 236be4 -> 5b910c -> 6ae43c. 1e-2 model scale is undone
            // before applying the original ±50 cm orthographic bounds.
            var direction = LovePlusNativeSceneObjects.SunbeamDirection;
            var backwards = -new Vector3(direction[0], direction[1], direction[2]).normalized;
            var right = Vector3.Cross(Vector3.up, backwards).normalized;
            var up = Vector3.Cross(backwards, right);
            angle = Mathf.Repeat(angle + 2 * Mathf.PI * LovePlusNativeSceneObjects.SunbeamCyclesPerSecond * seconds, 2 * Mathf.PI);
            var halfWidth = 50f - LovePlusNativeSceneObjects.SunbeamPulse * (1f + Mathf.Cos(angle));
            var center = new Vector3(0, 80, 0);
            var matrix = Matrix4x4.identity;
            matrix.SetRow(0, new Vector4(right.x, right.y, right.z, halfWidth - Vector3.Dot(right, center)) / (2 * halfWidth));
            matrix.SetRow(1, new Vector4(-up.x, -up.y, -up.z, halfWidth + Vector3.Dot(up, center)) / (2 * halfWidth));
            Shader.SetGlobalMatrix(Projection, matrix * Matrix4x4.Scale(new Vector3(-100, 100, 100)) * coordinates.worldToLocalMatrix);

            coordinates.GetComponentsInChildren(false, actorRenderers);
            foreach (var renderer in actorRenderers)
            {
                if (projected.Contains(renderer)) continue;
                var material = renderer.sharedMaterial;
                if (material == null || !material.HasProperty(Receiver) ||
                    material.GetTag("LovePlusComplexModel", false, "").Length == 0) continue;
                SetReceiver(renderer, 1);
                projected.Add(renderer);
            }
        }

        private void SetReceiver(Renderer renderer, float value)
        {
            if (renderer == null) return;
            renderer.GetPropertyBlock(block);
            block.SetFloat(Receiver, value);
            renderer.SetPropertyBlock(block);
        }

        private void ClearProjection()
        {
            foreach (var renderer in projected) SetReceiver(renderer, 0);
            projected.Clear();
        }

        public void Dispose()
        {
            rain?.Dispose(); rain = null;
            rainSplash?.Dispose(); rainSplash = null;
            snow?.Dispose(); snow = null;
            ClearProjection();
            Destroy(particleRoot);
            Destroy(particleMaterial);
            Destroy(mesh);
        }

        private static void Destroy(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }
    }
}
