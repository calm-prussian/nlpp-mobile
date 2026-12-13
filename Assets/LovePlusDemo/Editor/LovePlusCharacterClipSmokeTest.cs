using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCharacterClipSmokeTest
    {
        public static void VerifyPublication(GameObject coordinateRoot, LovePlusExternalModelCommandSession session)
        {
            var owner = session.PublishedDrawOwners[0].Transform;
            var identity = owner.GetComponent<LovePlusModelIdentity>();
            if (identity == null) throw new InvalidOperationException("Published main owner has no BONE identity.");
            var reference = identity.BoneTransforms()[LovePlusNativeCharacterCamera.ReferenceBoneId];
            var matrices = LovePlusNativeBoneMatrices.Bind(owner.gameObject);
            var original = matrices.World(reference);
            var materials = session.PublishedDrawOwners.SelectMany(item => item.Renderers)
                .Select(renderer => renderer.sharedMaterial).Distinct().ToArray();
            var previousClips = materials.ToDictionary(material => material, material =>
                (material.GetVector("_NativeCharacterClipRange"), material.GetVector("_NativeCharacterClipPlane")));
            var camera = new GameObject("Live character reference clipping").AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = coordinateRoot.transform.TransformPoint(new Vector3(3, 2, 4));
            camera.transform.LookAt(coordinateRoot.transform.TransformPoint(Vector3.up));
            camera.nearClipPlane = .2f;
            camera.farClipPlane = 1;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            var target = new RenderTexture(64, 64, 24);
            var pixels = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var previousTarget = RenderTexture.active;
            camera.targetTexture = target;
            var selector = 0;
            camera.gameObject.AddComponent<LovePlusCharacterClipContext>().Initialize(coordinateRoot.transform, () => selector);
            var unrelated = new Material(Shader.Find("LovePlus/Character Unlit Cutout"));
            unrelated.SetVector("_NativeCharacterClipRange", new Vector4(7, 8, 0, 0));
            var checks = 0;
            var active = true;
            var observed = Vector4.zero;
            void Require(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException("Published character clipping: " + message);
            }
            void Restored()
            {
                Require(camera.GetCommandBuffers(UnityEngine.Rendering.CameraEvent.BeforeForwardAlpha).Length == 0,
                    "scene9 depth boundary leaked after its camera render");
                Require(camera.nearClipPlane == .2f && camera.farClipPlane == 1, "camera envelope leaked");
                Require(previousClips.All(pair => pair.Key.GetVector("_NativeCharacterClipRange") == pair.Value.Item1 &&
                    pair.Key.GetVector("_NativeCharacterClipPlane") == pair.Value.Item2), "material planes leaked");
                if (active)
                {
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 64, 64), 0, 0); pixels.Apply();
                    RenderTexture.active = previousTarget;
                    Require(pixels.GetPixels32().Any(pixel => pixel.a != 0),
                        "camera properties updated but no actual character pixels survived");
                }
            }
            Camera.CameraCallback inspect = current =>
            {
                if (current != camera) return;
                if (!active) { Restored(); checks++; return; }
                observed = materials[0].GetVector("_NativeCharacterClipRange");
                Require(observed.z == 1 && materials.All(material => material.GetVector("_NativeCharacterClipRange") == observed),
                    "main owner and attachments do not share native character clipping");
                var referenceWorld = owner.localToWorldMatrix * LovePlusNativeBoneMatrices.Unity(matrices.World(reference));
                var expected = LovePlusNativeCharacterCamera.Resolve(
                    coordinateRoot.transform.InverseTransformPoint(camera.transform.position) * 100,
                    coordinateRoot.transform.InverseTransformPoint(referenceWorld.GetColumn(3)) * 100,
                    LovePlusNativeCharacterCamera.DefaultRadiusCentimeters, selector);
                Require(Mathf.Abs(observed.x - expected.x) < .0001f && Mathf.Abs(observed.y - expected.y) < .0001f,
                    "live original BONE matrix was not used");
                Require(camera.farClipPlane > 1, "broad raster envelope clipped the native character range");
                Require(unrelated.GetVector("_NativeCharacterClipRange") == new Vector4(7, 8, 0, 0), "unrelated material changed");
                checks++;
            };
            try
            {
                session.BindCharacterCamera(camera);
                Camera.onPreRender += inspect;
                camera.Render(); Restored();
                var first = observed;
                var changed = original;
                changed.m03 += 25;
                matrices.SetWorld(reference, changed, true);
                camera.Render(); Restored();
                Require(observed != first, "reference motion did not update the next draw");
                selector = 10;
                camera.Render(); Restored();
                Camera.onPreRender -= inspect;
                VerifySceneDepthBoundary(camera, target, session.PublishedDrawOwners.SelectMany(value => value.Renderers).ToArray());
                Camera.onPreRender += inspect;
                active = false;
                session.BindCharacterCamera(null);
                camera.Render(); Restored();
                Require(checks == 4, "not all production camera callbacks succeeded");
                Debug.Log("LOVEPLUS_CHARACTER_CLIP_PUBLICATION_OK: 4 live reference/selector/restore checks");
            }
            finally
            {
                Camera.onPreRender -= inspect;
                session.BindCharacterCamera(null);
                matrices.SetWorld(reference, original, true);
                matrices.Publish();
                camera.targetTexture = null;
                RenderTexture.active = previousTarget;
                target.Release();
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(unrelated);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
        }

        private static void VerifySceneDepthBoundary(Camera camera, RenderTexture target, Renderer[] actualOwners)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var material = new Material(Shader.Find("LovePlus/Character Unlit Cutout"));
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            var hidden = UnityEngine.Object.FindObjectsOfType<Renderer>().Where(value => value.gameObject.activeInHierarchy &&
                value.enabled && !value.forceRenderingOff && !actualOwners.Contains(value) && value.gameObject != quad).ToArray();
            Color32[] Sample()
            {
                camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                return pixels.GetPixels32();
            }
            try
            {
                foreach (var renderer in hidden) renderer.forceRenderingOff = true;
                quad.SetActive(false);
                var before = Sample();
                material.SetColor("_Color", Color.red); material.SetFloat("_NativeCull", 0);
                material.SetFloat("_NativeAlphaTest", 0); material.SetFloat("_NativeZWrite", 1); material.renderQueue = 2000;
                quad.GetComponent<Renderer>().sharedMaterial = material;
                quad.transform.position = camera.transform.position + camera.transform.forward * .3f;
                quad.transform.rotation = camera.transform.rotation;
                quad.transform.localScale = Vector3.one * 2;
                quad.SetActive(true);
                //Negative control: retain the same actual clip/order/material
                //callbacks, but deliberately omit this camera's depth boundary.
                void SuppressDepth(Camera current)
                { if (current == camera) current.RemoveCommandBuffers(UnityEngine.Rendering.CameraEvent.BeforeForwardAlpha); }
                Color32[] withoutBoundary;
                Camera.onPreRender += SuppressDepth;
                try { withoutBoundary = Sample(); }
                finally { Camera.onPreRender -= SuppressDepth; }
                var after = Sample();
                var covered = 0; var occluded = 0;
                for (var i = 0; i < before.Length; i++)
                {
                    if (before[i].a < 250) continue;
                    covered++;
                    if (Math.Abs(before[i].r - withoutBoundary[i].r) > 1 || Math.Abs(before[i].g - withoutBoundary[i].g) > 1 ||
                        Math.Abs(before[i].b - withoutBoundary[i].b) > 1) occluded++;
                    if (Math.Abs(before[i].r - after[i].r) > 1 || Math.Abs(before[i].g - after[i].g) > 1 || Math.Abs(before[i].b - after[i].b) > 1)
                        throw new InvalidOperationException("Scene8 foreground depth occluded an actual opaque scene9 character pixel.");
                }
                if (covered < 10 || occluded < 10) throw new InvalidOperationException("Scene9 depth fixture lacks actual opaque or negative-control occluded pixels.");
                var enabled = actualOwners.Select(value => value.enabled).ToArray();
                var mask = camera.cullingMask;
                var expectBoundary = true;
                var boundaryMismatch = false;
                void InspectBoundary(Camera current)
                {
                    if (current == camera && (current.GetCommandBuffers(UnityEngine.Rendering.CameraEvent.BeforeForwardAlpha).Length != 0) != expectBoundary)
                        boundaryMismatch = true;
                }
                try
                {
                    foreach (var renderer in actualOwners) renderer.enabled = false;
                    Camera.onPreRender += InspectBoundary;
                    camera.Render();
                    expectBoundary = false; camera.cullingMask = 0;
                    camera.Render();
                }
                finally
                {
                    Camera.onPreRender -= InspectBoundary; camera.cullingMask = mask;
                    for (var i = 0; i < actualOwners.Length; i++) actualOwners[i].enabled = enabled[i];
                }
                if (boundaryMismatch) throw new InvalidOperationException("Hidden scene9 owner or explicit mask-zero pass has the wrong depth boundary.");
                Debug.Log("LOVEPLUS_CHARACTER_SCENE9_DEPTH_OK opaque=" + covered + " negative=" + occluded);
            }
            finally
            {
                foreach (var renderer in hidden) if (renderer != null) renderer.forceRenderingOff = false;
                RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(quad);
                UnityEngine.Object.DestroyImmediate(material); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("build/native-draw-order/character-camera.json"));
            var count = 0;
            Vector3 Vector(JToken row) => new Vector3((float)row[0], (float)row[1], (float)row[2]);
            foreach (var row in document["cases"])
            {
                Vector3? reference = row["reference"].Type == JTokenType.Null ? (Vector3?)null : Vector(row["reference"]);
                var actual = LovePlusNativeCharacterCamera.Resolve(Vector(row["position"]), reference,
                    (float)row["radius"], (int)row["selector"]);
                if (Mathf.Abs(actual.x - (float)row["expected"]["near"]) > .0001f ||
                    Mathf.Abs(actual.y - (float)row["expected"]["far"]) > .0001f)
                    throw new InvalidOperationException("Character clip range differs from original ARM execution.");
                count++;
            }
            Debug.Log("LOVEPLUS_CHARACTER_CLIP_RANGE_OK: " + count);
            var camera = new GameObject("Character clip regression camera").AddComponent<Camera>();
            var target = new RenderTexture(3, 3, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(3, 3, TextureFormat.RGBAFloat, false, true);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var previous = RenderTexture.active;
            Material material = null;
            var layout = new GameObject("Character clip display coordinate regression");
            try
            {
                var context = camera.gameObject.AddComponent<LovePlusCharacterClipContext>();
                context.Initialize(layout.transform, () => 0);
                var planeChecks = 0;
                foreach (var scale in new[] { .75f, 1.55f, 2.5f })
                foreach (var angle in new[] { 0f, 90f, 180f })
                {
                    layout.transform.SetPositionAndRotation(new Vector3(3, -4, 5), Quaternion.Euler(0, angle, 0));
                    layout.transform.localScale = Vector3.one * scale;
                    var position = new Vector3(3, 2, 4);
                    var direction = new Vector3(-3, -1, -4).normalized;
                    var reference = new Vector3(0, 1, 0);
                    camera.transform.position = layout.transform.TransformPoint(position);
                    camera.transform.rotation = layout.transform.rotation * Quaternion.LookRotation(direction);
                    context.Evaluate(camera, layout.transform.TransformPoint(reference), out var range, out var plane);
                    var expected = LovePlusNativeCharacterCamera.Resolve(position * 100, reference * 100,
                        LovePlusNativeCharacterCamera.DefaultRadiusCentimeters, 0);
                    var point = new Vector3(.2f, 1.3f, -.4f);
                    var world = layout.transform.TransformPoint(point);
                    var actualDepth = Vector4.Dot(plane, new Vector4(world.x, world.y, world.z, 1));
                    if (Mathf.Abs(actualDepth - Vector3.Dot(point - position, direction) * 100) > .001f ||
                        Mathf.Abs(range.x - expected.x) > .001f || Mathf.Abs(range.y - expected.y) > .001f)
                        throw new InvalidOperationException("Display translation/rotation/scale changed native clipping units.");
                    planeChecks++;
                }
                Debug.Log("LOVEPLUS_CHARACTER_CLIP_COORDINATES_OK: " + planeChecks);
                camera.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 1;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 20;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.cullingMask = 1 << 31;
                camera.targetTexture = target;
                quad.layer = 31;
                var checks = 0;
                foreach (var shader in LovePlusNativeFragmentValidation.ProductionShaders)
                {
                    material = new Material(Shader.Find(shader));
                    quad.GetComponent<Renderer>().sharedMaterial = material;
                    material.SetVector("_NativeCharacterClipPlane", new Vector4(0, 0, 100, 0));
                    foreach (var enabled in new[] { false, true })
                    foreach (var depth in new[] { .5f, 1f, 1.5f, 2f, 2.5f })
                    {
                        quad.transform.position = Vector3.forward * depth;
                        material.SetVector("_NativeCharacterClipRange", new Vector4(100, 200, enabled ? 1 : 0, 0));
                        camera.Render();
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, 3, 3), 0, 0); pixels.Apply();
                        var visible = pixels.GetPixel(1, 1).a > .5f;
                        if (visible != (!enabled || depth >= 1 && depth <= 2))
                            throw new InvalidOperationException($"Production character clipping: {shader}, enabled={enabled}, depth={depth}, visible={visible}");
                        checks++;
                    }
                    UnityEngine.Object.DestroyImmediate(material);
                    material = null;
                }
                Debug.Log("LOVEPLUS_CHARACTER_CLIP_GPU_OK: " + checks);
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { material, pixels, target, quad, camera.gameObject, layout })
                    if (value != null) UnityEngine.Object.DestroyImmediate(value);
            }
        }
    }
}
