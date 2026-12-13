using System;
using LovePlus.Content;
using LovePlus.Models;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LovePlus.Demo
{
    // Native slot3 capacity and texture, with a mobile viewport projection.
    // Drift/sway/speed/size are adaptation, not recovered 3DS trajectories.
    internal sealed class LovePlusSceneSnow : IDisposable
    {
        private struct Flake { public float X, Y, Speed, Pixels, Phase; }
        private readonly Camera camera;
        private readonly System.Random random = new System.Random(0x534e4f57);
        private readonly Flake[] flakes = new Flake[LovePlusSceneSnowRules.Capacity];
        private readonly Vector3[] vertices = new Vector3[LovePlusSceneSnowRules.Capacity * 4];
        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Material material;
        private float elapsed;
        private bool disposed;

        internal LovePlusSceneSnow(Camera camera)
        {
            this.camera = camera;
            var texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/SceneEffects/snow");
            var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit");
            if (texture == null || shader == null) throw new InvalidOperationException("Missing original scene snow resources.");
            root = new GameObject("Original scene snow", typeof(MeshFilter), typeof(MeshRenderer));
            root.layer = camera.gameObject.layer;
            root.transform.SetParent(camera.transform, false);
            root.SetActive(false);
            mesh = new Mesh { name = "Original snow capacity100 portable projection" };
            mesh.MarkDynamic();
            var indices = new int[flakes.Length * 6];
            var uv = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            for (var i = 0; i < flakes.Length; i++)
            {
                var near = Next();
                flakes[i] = new Flake { X = Next(), Y = Next(), Speed = .035f + near * .055f,
                    Pixels = 6 + near * 7.5f, Phase = Next() * Mathf.PI * 2 };
                var p = i * 4; var t = i * 6;
                indices[t] = p; indices[t + 1] = p + 1; indices[t + 2] = p + 2;
                indices[t + 3] = p; indices[t + 4] = p + 2; indices[t + 5] = p + 3;
                uv[p] = Vector2.zero; uv[p + 1] = Vector2.right; uv[p + 2] = Vector2.one; uv[p + 3] = Vector2.up;
                var color = new Color(1, 1, 1, .65f + near * .3f);
                for (var corner = 0; corner < 4; corner++) colors[p + corner] = color;
            }
            mesh.vertices = vertices; mesh.triangles = indices; mesh.uv = uv; mesh.colors = colors;
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(shader) { name = "Original scene snow soft flakes", mainTexture = texture,
                renderQueue = (int)RenderQueue.Transparent + 100 };
            material.SetFloat("_SceneTexturedParticle", 1); material.SetFloat("_NativeZWrite", 0);
            material.SetFloat("_NativeZTest", (float)CompareFunction.Always);
            material.SetFloat("_NativeSrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_NativeDstBlend", (float)BlendMode.OneMinusSrcAlpha);
            // Snow composites over the scene without punching holes in an
            // offscreen camera's coverage, including at zero fade alpha.
            material.SetFloat("_NativeSrcBlendAlpha", (float)BlendMode.Zero);
            material.SetFloat("_NativeDstBlendAlpha", (float)BlendMode.One);
            root.GetComponent<MeshRenderer>().sharedMaterial = material;
            Camera.onPreCull += BeforeCamera;
        }

        private float Next() => (float)random.NextDouble();

        internal void Advance(float seconds, Vector3 wind, bool visible, float fade)
        {
            if (disposed) return;
            root.SetActive(visible);
            material.SetFloat("_FadeAmount", fade);
            if (!visible) return;
            seconds = Mathf.Clamp(seconds, 0, 1f / 15f);
            elapsed += seconds;
            var drift = Mathf.Clamp(-wind.x * .0015f, -.12f, .12f);
            for (var i = 0; i < flakes.Length; i++)
            {
                var flake = flakes[i];
                var sway = Mathf.Sin(elapsed * .8f + flake.Phase) * .008f;
                flake.X = Mathf.Repeat(flake.X + (drift + sway) * seconds, 1);
                flake.Y -= flake.Speed * seconds;
                if (flake.Y < -.02f) { flake.Y += 1.04f; flake.X = Next(); }
                flakes[i] = flake;
            }
        }

        private void BeforeCamera(Camera view)
        {
            if (disposed || view != camera || !root.activeInHierarchy) return;
            var distance = Mathf.Max(camera.nearClipPlane + .1f, 1);
            var height = camera.orthographic ? camera.orthographicSize * 2 :
                2 * distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
            var width = height * camera.aspect;
            for (var i = 0; i < flakes.Length; i++)
            {
                var flake = flakes[i]; var p = i * 4;
                var x = (flake.X - .5f) * width; var y = (flake.Y - .5f) * height;
                var half = width * (flake.Pixels / 1440f);
                vertices[p] = new Vector3(x - half, y - half, distance);
                vertices[p + 1] = new Vector3(x + half, y - half, distance);
                vertices[p + 2] = new Vector3(x + half, y + half, distance);
                vertices[p + 3] = new Vector3(x - half, y + half, distance);
            }
            mesh.vertices = vertices; mesh.RecalculateBounds();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Camera.onPreCull -= BeforeCamera;
            root.SetActive(false);
            Object.Destroy(root); Object.Destroy(mesh); Object.Destroy(material);
        }
    }
}
