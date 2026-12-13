using System;
using LovePlus.Content;
using LovePlus.Models;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LovePlus.Demo
{
    // Portable projection of native weather slot5's 200 rain particles. The
    // original rain texture is empty: its native shader generates the streaks.
    // Sampling belongs to presentation, never the scenario random stream.
    internal sealed class LovePlusSceneRain : IDisposable
    {
        private readonly Camera camera;
        private readonly System.Random random = new System.Random(0x5241494e);
        private readonly Vector4[] drops = new Vector4[LovePlusSceneWeatherRules.RainCapacity];
        private readonly Vector3[] vertices = new Vector3[LovePlusSceneWeatherRules.RainCapacity * 4];
        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Material material;
        private float drift;

        internal LovePlusSceneRain(Camera camera)
        {
            this.camera = camera;
            root = new GameObject("Original scene rain", typeof(MeshFilter), typeof(MeshRenderer));
            root.layer = camera.gameObject.layer;
            root.transform.SetParent(camera.transform, false);
            mesh = new Mesh { name = "Original rain capacity200 portable projection" }; mesh.MarkDynamic();
            var indices = new int[drops.Length * 6]; var uv = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            for (var i = 0; i < drops.Length; i++)
            {
                drops[i] = new Vector4(Next(), Next(), .65f + Next() * .45f, .018f + Next() * .017f);
                var p = i * 4; var t = i * 6;
                indices[t] = p; indices[t + 1] = p + 1; indices[t + 2] = p + 2;
                indices[t + 3] = p; indices[t + 4] = p + 2; indices[t + 5] = p + 3;
                uv[p] = Vector2.zero; uv[p + 1] = Vector2.right; uv[p + 2] = Vector2.one; uv[p + 3] = Vector2.up;
                var color = new Color(.83f, .90f, .98f, .55f + Next() * .20f);
                for (var corner = 0; corner < 4; corner++) colors[p + corner] = color;
            }
            mesh.vertices = vertices; mesh.triangles = indices; mesh.uv = uv; mesh.colors = colors;
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"))
                { name = "Original scene rain procedural streaks", renderQueue = (int)RenderQueue.Transparent + 100 };
            material.SetFloat("_SceneRain", 1); material.SetFloat("_NativeZWrite", 0);
            material.SetFloat("_NativeZTest", (float)CompareFunction.Always);
            material.SetFloat("_NativeSrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_NativeDstBlend", (float)BlendMode.OneMinusSrcAlpha);
            root.GetComponent<MeshRenderer>().sharedMaterial = material;
            Camera.onPreCull += BeforeCamera;
            root.SetActive(false);
        }
        private float Next() => (float)random.NextDouble();
        internal void Advance(float seconds, Vector3 wind, bool visible, float fade)
        {
            root.SetActive(visible);
            material.SetFloat("_FadeAmount", fade);
            if (!visible) return;
            drift = Mathf.Clamp(-wind.x * .004f, -.25f, .25f);
            seconds = Mathf.Min(Mathf.Max(seconds, 0), 1f / 15f);
            for (var i = 0; i < drops.Length; i++)
            {
                var drop = drops[i];
                drop.x = Mathf.Repeat(drop.x + drift * seconds, 1);
                drop.y -= drop.z * seconds;
                if (drop.y < -.05f) { drop.x = Next(); drop.y += 1.1f; }
                drops[i] = drop;
            }
        }
        private void BeforeCamera(Camera view)
        {
            if (view != camera || root == null || !root.activeInHierarchy) return;
            var distance = Mathf.Max(camera.nearClipPlane + .1f, 1);
            var height = camera.orthographic ? camera.orthographicSize * 2 :
                2 * distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
            var width = height * camera.aspect;
            // Three pixels at a 720px reference width. Scale with the viewport:
            // a fixed 1.3 physical pixels disappeared on high-density phones,
            // especially after the soft edge/tail and display resampling.
            var halfWidth = width * (1.5f / 720f);
            for (var i = 0; i < drops.Length; i++)
            {
                var drop = drops[i]; var p = i * 4;
                var x = (drop.x - .5f) * width; var y = (drop.y - .5f) * height;
                var length = drop.w * height; var dx = drift * length / Mathf.Max(.01f, drop.z);
                vertices[p] = new Vector3(x - halfWidth, y, distance);
                vertices[p + 1] = new Vector3(x + halfWidth, y, distance);
                vertices[p + 2] = new Vector3(x + halfWidth - dx, y + length, distance);
                vertices[p + 3] = new Vector3(x - halfWidth - dx, y + length, distance);
            }
            mesh.vertices = vertices; mesh.RecalculateBounds();
        }
        public void Dispose()
        {
            Camera.onPreCull -= BeforeCamera;
            if (root != null) { root.SetActive(false); Object.Destroy(root); }
            Object.Destroy(mesh); Object.Destroy(material);
        }
    }
}
