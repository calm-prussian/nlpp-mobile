using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo.Editor
{
    // Editor-only submission diagnostics, not a production scheduler or an
    // original-frame pixel comparison. The synthetic quad experiments below
    // disable depth; the published-model capture retains source STAT state.
    public static class LovePlusCompositeQueueProbe
    {
        public static void VerifyProductionLifecycle(LovePlusExternalModelCommandSession session)
        {
            var owners = session.PublishedDrawOwners;
            var renderers = owners.SelectMany(owner => owner.Renderers).ToArray();
            var orders = renderers.ToDictionary(renderer => renderer, renderer => renderer.sortingOrder);
            var layers = renderers.ToDictionary(renderer => renderer, renderer => renderer.sortingLayerID);
            var materials = renderers.Select(renderer => renderer.sharedMaterial).Distinct().ToArray();
            var queues = materials.ToDictionary(material => material, material => material.renderQueue);
            var statePrefixes = new[] { "_NativeAlpha", "_NativeCull", "_NativeZ", "_NativeColorMask",
                "_NativeSrcBlend", "_NativeDstBlend", "_NativeBlend", "_NativeStencil" };
            var states = materials.ToDictionary(material => material, material =>
                Enumerable.Range(0, material.shader.GetPropertyCount()).Select(material.shader.GetPropertyName)
                    .Where(name => statePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
                    .ToDictionary(name => name, name => material.GetFloat(name)));
            var selected = new GameObject("Scoped character lifecycle camera").AddComponent<Camera>();
            var other = new GameObject("Unrelated lifecycle camera").AddComponent<Camera>();
            selected.enabled = other.enabled = false;
            var target = new RenderTexture(16, 16, 24);
            selected.targetTexture = other.targetTexture = target;
            var submission = new LovePlusCharacterDrawSubmission();
            Camera bound = selected;
            var live = true;
            var checks = 0;
            void Require(bool value, string reason)
            {
                if (!value) throw new InvalidOperationException("Character lifecycle: " + reason);
            }
            void CheckState()
            {
                Require(states.All(pair => pair.Value.All(state => pair.Key.GetFloat(state.Key) == state.Value)),
                    "source depth/blend/stencil/alpha state changed");
            }
            void CheckRestored()
            {
                CheckState();
                Require(orders.All(pair => pair.Key.sortingOrder == pair.Value) &&
                    layers.All(pair => pair.Key.sortingLayerID == pair.Value) &&
                    queues.All(pair => pair.Key.renderQueue == pair.Value), "render state was not restored");
            }
            // Camera.Render invokes the actual production callbacks. Inspect
            // between pre-cull and post-render, not the sorting helper alone.
            Camera.CameraCallback inspect = current =>
            {
                if (current != selected && current != other) return;
                CheckState();
                if (current != bound || !live) CheckRestored();
                else
                {
                    Require(submission.PreparedDrawCount == renderers.Length, "missing prepared draw");
                    Require(renderers.Select(renderer => renderer.sortingOrder).OrderBy(value => value)
                        .SequenceEqual(Enumerable.Range(1, renderers.Length)), "non-unique draw order");
                    Require(materials.All(material => material.renderQueue == (int)RenderQueue.Transparent),
                        "native order is still split into Unity queue classes");
                }
                checks++;
            };
            try
            {
                submission.Publish(owners);
                submission.BindCamera(selected);
                Camera.onPreRender += inspect;
                other.Render(); CheckRestored();
                selected.Render(); CheckRestored();
                var rejected = false;
                try { submission.Publish(owners.Concat(owners).ToArray()); }
                catch (System.IO.InvalidDataException) { rejected = true; }
                Require(rejected, "duplicate-owner publication was accepted");
                selected.Render(); CheckRestored();
                bound = other;
                submission.BindCamera(other);
                selected.Render(); CheckRestored();
                other.Render(); CheckRestored();
                live = false;
                submission.Clear();
                other.Render(); CheckRestored();
                Require(submission.PreparedDrawCount == 0 && submission.LastOwnerOrder.Length == 0,
                    "clear retained publication");
                submission.Publish(owners);
                submission.Dispose();
                other.Render(); CheckRestored();
                Require(checks == 7, "camera callback checks were not executed");
                Debug.Log("LOVEPLUS_CHARACTER_SUBMISSION_LIFECYCLE_OK: camera-checks=" + checks);
            }
            finally
            {
                Camera.onPreRender -= inspect;
                submission.Dispose();
                selected.targetTexture = other.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(selected.gameObject);
                UnityEngine.Object.DestroyImmediate(other.gameObject);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        public static async System.Threading.Tasks.Task CapturePublishedSubmission(GameObject root,
            LovePlusExternalModelCommandSession session, bool candidateOrder = false,
            bool reverseTags = false, string captureName = "", JToken ownerQueueFixture = null,
            bool productionOrder = false, bool cameraFromOtherSide = false)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var utility = typeof(UnityEditor.Editor).Assembly.GetType(
                "UnityEditorInternal.FrameDebuggerInternal.FrameDebuggerUtility", true);
            object Call(string name, params object[] args) => utility.GetMethod(name, flags).Invoke(null, args);
            if (!(bool)utility.GetProperty("locallySupported", flags).GetValue(null))
                throw new InvalidOperationException("The current renderer cannot capture a local frame debugger trace.");
            var cameraObject = new GameObject("Actual composite submission camera");
            var camera = cameraObject.AddComponent<Camera>();
            var wasPaused = UnityEditor.EditorApplication.isPaused;
            UnityEditor.EditorWindow debugger = null;
            var savedProperties = new Dictionary<Renderer, MaterialPropertyBlock>();
            var savedOrders = new Dictionary<Renderer, int>();
            var savedQueues = new Dictionary<Material, int>();
            var savedLayers = new Dictionary<GameObject, int>();
            Camera.CameraCallback tagDraws = null;
            try
            {
                var renderers = root.GetComponentsInChildren<Renderer>().Where(value => value.enabled).ToArray();
                if (renderers.Length == 0) throw new InvalidOperationException("No published renderers to capture.");
                var owners = session.PublishedDrawOwners;
                var rendererOwners = new Dictionary<Renderer, int>();
                for (var owner = 0; owner < owners.Count; owner++)
                    foreach (var renderer in owners[owner].Renderers) rendererOwners.Add(renderer, owner);
                if (!new HashSet<Renderer>(rendererOwners.Keys).SetEquals(renderers))
                    throw new InvalidOperationException("Published owner graph differs from the visible renderer set.");
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * 1.1f;
                camera.transform.position = bounds.center + (cameraFromOtherSide ? Vector3.forward : Vector3.back) * (bounds.size.magnitude + 1);
                camera.transform.LookAt(bounds.center);
                camera.farClipPlane = bounds.size.magnitude * 4 + 10;
                var ownerOrder = new[] { 0 };
                if (productionOrder)
                {
                    if (candidateOrder || ownerQueueFixture != null)
                        throw new InvalidOperationException("Production capture must not apply an editor ordering override.");
                    ownerOrder = LovePlusCharacterDrawSubmission.ResolveOwnerOrder(owners, camera.transform.position);
                    session.BindCharacterCamera(camera);
                }
                else if (ownerQueueFixture == null)
                {
                    if (owners.Count != 1) throw new InvalidOperationException("Multiple owners require explicit verified pass inputs.");
                }
                else
                {
                    Vector3 Position(JToken value) => new Vector3((float)value[0], (float)value[1], (float)value[2]);
                    var queueOwners = ownerQueueFixture["nodes"].Select(node => new LovePlusNativeSceneQueue.Owner
                    {
                        Parent = node["parent"].Type == JTokenType.Null ? -1 : (int)node["parent"],
                        State = (uint)node["state"], Eligible = (bool)node["eligible"],
                        CameraPriority = (bool)node["callback"], Priority = (float)node["priority"],
                        WorldPosition = Position(node["world_position"])
                    }).ToArray();
                    if (queueOwners.Length != owners.Count || queueOwners.Where((owner, index) => owner.Parent != owners[index].Parent).Any())
                        throw new InvalidOperationException("Controlled pass fixture does not describe the published owner tree.");
                    var visits = ownerQueueFixture["visits"].Select(visit => new LovePlusNativeSceneQueue.Visit((int)visit[0], (int)visit[1])).ToArray();
                    var queue = LovePlusNativeSceneQueue.Evaluate(queueOwners, visits,
                        Position(ownerQueueFixture["camera"]), (bool)ownerQueueFixture["ui"]);
                    if (!queue.Sorted.SequenceEqual(ownerQueueFixture["expected"]["draws"].ToObject<int[]>()))
                        throw new InvalidOperationException("Controlled pass order differs from original ARM queue execution.");
                    ownerOrder = queue.Sorted.Where(owner => owner >= 0).ToArray();
                }
                var nativeDraws = ownerOrder.SelectMany(owner =>
                    LovePlusNativeLighting.ResolveCompositeDrawOrder(owners[owner].Models).Select(draw =>
                        new { Owner = owner, draw.Model, draw.Mesh, draw.MaterialSlot })).ToArray();
                // Repeated resources at different host nodes are separate draw
                // identities. Resource/mesh/material alone would collapse them.
                var nativeKeys = nativeDraws.Select(draw => $"{draw.Owner}/{draw.Model}/{draw.Mesh}/{draw.MaterialSlot}").ToArray();
                string Key(Renderer renderer)
                {
                    if (renderer.sharedMaterials.Length != 1 ||
                        !LovePlusLoadedDebugModel.TryParseSourcePrimitiveIndex(renderer.name, out var mesh))
                        throw new InvalidOperationException("Submission test requires a verified one-primitive renderer.");
                    var material = renderer.sharedMaterial;
                    return $"{rendererOwners[renderer]}/{material.GetTag("LovePlusSourceModel", false)}/{mesh}/{material.GetTag("LovePlusSourceMaterial", false)}";
                }
                if (renderers.Length != nativeKeys.Length || !new HashSet<string>(renderers.Select(Key)).SetEquals(nativeKeys))
                    throw new InvalidOperationException("Published renderer set differs from the original composite; cannot assume a complete owner.");
                if (candidateOrder)
                    foreach (var renderer in renderers)
                    {
                        savedOrders.Add(renderer, renderer.sortingOrder);
                        renderer.sortingOrder = Array.IndexOf(nativeKeys, Key(renderer)) + 1;
                        foreach (var material in renderer.sharedMaterials)
                        {
                            if (!savedQueues.ContainsKey(material)) savedQueues.Add(material, material.renderQueue);
                            // Editor experiment: explicitly supplied complete
                            // owners in one pass; source STAT stays intact.
                            material.renderQueue = (int)RenderQueue.Transparent;
                        }
                    }
                foreach (var renderer in renderers)
                {
                    if (!savedLayers.ContainsKey(renderer.gameObject)) savedLayers.Add(renderer.gameObject, renderer.gameObject.layer);
                    renderer.gameObject.layer = 31;
                }
                int Tag(int index) => reverseTags ? renderers.Length - index : index + 1;
                int Index(float tag) => reverseTags ? renderers.Length - (int)tag : (int)tag - 1;
                camera.cullingMask = 1 << 31;
                if (productionOrder && !reverseTags)
                {
                    var target = new RenderTexture(768, 1024, 24);
                    var pixels = new Texture2D(768, 1024, TextureFormat.RGB24, false);
                    var previous = RenderTexture.active;
                    var oldClear = camera.clearFlags;
                    var oldColor = camera.backgroundColor;
                    try
                    {
                        foreach (var matrices in root.GetComponentsInChildren<LovePlusNativeBoneMatrices>(true)) matrices.Publish();
                        camera.targetTexture = target;
                        camera.clearFlags = CameraClearFlags.SolidColor;
                        camera.backgroundColor = new Color(.76f, .93f, .92f);
                        System.IO.Directory.CreateDirectory("build/native-draw-order");
                        foreach (var enabledOrder in new[] { false, true })
                        {
                            session.BindCharacterCamera(enabledOrder ? camera : null);
                            camera.Render();
                            RenderTexture.active = target;
                            pixels.ReadPixels(new Rect(0, 0, 768, 1024), 0, 0);
                            pixels.Apply();
                            System.IO.File.WriteAllBytes("build/native-draw-order/character" + captureName +
                                (enabledOrder ? "-production.png" : "-baseline.png"), pixels.EncodeToPNG());
                        }
                    }
                    finally
                    {
                        session.BindCharacterCamera(camera);
                        RenderTexture.active = previous;
                        camera.targetTexture = null;
                        camera.clearFlags = oldClear;
                        camera.backgroundColor = oldColor;
                        target.Release();
                        UnityEngine.Object.DestroyImmediate(target);
                        UnityEngine.Object.DestroyImmediate(pixels);
                    }
                }
                var gameView = UnityEditor.EditorWindow.GetWindow(typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView", true));
                gameView.Show();
                gameView.Focus();
                var debuggerType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.FrameDebuggerWindow", true);
                debugger = (UnityEditor.EditorWindow)ScriptableObject.CreateInstance(debuggerType);
                debugger.ShowUtility();
                // Tag at submission, after native skin's LateUpdate writes.
                // Wait for a real tagged frame before freezing the debugger.
                for (var index = 0; index < renderers.Length; index++)
                {
                    var original = new MaterialPropertyBlock();
                    renderers[index].GetPropertyBlock(original);
                    if (original.GetFloat("_NativeVertexPath") == 0)
                        throw new InvalidOperationException("Capture requires a prepared native vertex renderer.");
                    savedProperties.Add(renderers[index], original);
                }
                tagDraws = current =>
                {
                    if (current != camera) return;
                    for (var index = 0; index < renderers.Length; index++)
                    {
                        var tagged = new MaterialPropertyBlock();
                        renderers[index].GetPropertyBlock(tagged);
                        tagged.SetFloat("_NativeVertexPath", Tag(index));
                        renderers[index].SetPropertyBlock(tagged);
                    }
                };
                Camera.onPreRender += tagDraws;
                var startFrame = Time.frameCount;
                var completion = new System.Threading.Tasks.TaskCompletionSource<JArray>();
                var deadline = UnityEditor.EditorApplication.timeSinceStartup + 20;
                var enabled = false;
                Array events = null;
                var rows = new JArray();
                var selected = -1;
                var dataType = typeof(UnityEditor.Editor).Assembly.GetType(
                    "UnityEditorInternal.FrameDebuggerInternal.FrameDebuggerEventData", true);
                UnityEditor.EditorApplication.CallbackFunction poll = null;
                poll = () =>
                {
                    try
                    {
                        if (UnityEditor.EditorApplication.timeSinceStartup >= deadline)
                            throw new TimeoutException("Frame debugger did not supply every selected event.");
                        if (!enabled)
                        {
                            if (Time.frameCount <= startFrame + 1) return;
                            debuggerType.GetMethod("EnableFrameDebugger", BindingFlags.Instance | BindingFlags.NonPublic)
                                .Invoke(debugger, null);
                            enabled = true;
                        }
                        debugger.Repaint();
                        if (events == null)
                        {
                            var captured = (Array)Call("GetFrameEvents");
                            if (captured.Length == 0) return;
                            events = captured;
                        }
                        if (rows.Count < events.Length)
                        {
                            if (selected != rows.Count)
                            {
                                selected = rows.Count;
                                utility.GetProperty("limit", flags).SetValue(null, selected + 1);
                                typeof(UnityEditor.EditorApplication).GetMethod("SetSceneRepaintDirty", flags).Invoke(null, null);
                                return;
                            }
                            var data = Activator.CreateInstance(dataType);
                            if (!(bool)Call("GetFrameEventData", selected, data)) return;
                            object Field(string name) => dataType.GetField(name).GetValue(data);
                            var value = (UnityEngine.Object)Call("GetFrameEventObject", selected);
                            var component = UnityEditor.EditorUtility.InstanceIDToObject((int)Field("m_ComponentInstanceID"));
                            var renderer = component as Renderer ?? (component as GameObject)?.GetComponent<Renderer>();
                            var shaderInfo = Field("m_ShaderInfo");
                            var floats = (Array)shaderInfo.GetType().GetField("m_Floats").GetValue(shaderInfo);
                            var drawTag = 0f;
                            foreach (var scalar in floats ?? Array.Empty<object>())
                                if ((string)scalar.GetType().GetField("m_Name").GetValue(scalar) == "_NativeVertexPath")
                                    drawTag = (float)scalar.GetType().GetField("m_Value").GetValue(scalar);
                            if (drawTag >= 1 && drawTag <= renderers.Length && drawTag == Mathf.Floor(drawTag))
                                renderer = renderers[Index(drawTag)];
                            var mesh = (Mesh)Field("m_Mesh");
                            var item = events.GetValue(selected);
                            rows.Add(new JObject { ["type"] = item.GetType().GetField("m_Type").GetValue(item).ToString(),
                                ["object"] = value == null ? null : value.name,
                                ["info"] = (string)Call("GetFrameEventInfoName", selected),
                                ["renderer"] = renderer == null ? null : renderer.name,
                                ["mesh"] = mesh == null ? null : mesh.name,
                                ["subset"] = (int)Field("m_MeshSubset"),
                                ["drawTag"] = drawTag,
                                ["shader"] = (string)Field("m_OriginalShaderName"),
                                ["materials"] = renderer == null ? null : new JArray(renderer.sharedMaterials.Select(material =>
                                    new JObject { ["model"] = material.GetTag("LovePlusSourceModel", false),
                                        ["slot"] = material.GetTag("LovePlusSourceMaterial", false), ["queue"] = material.renderQueue })) });
                            return;
                        }
                        UnityEditor.EditorApplication.update -= poll;
                        UnityEditor.EditorApplication.isPaused = wasPaused;
                        completion.SetResult(rows);
                    }
                    catch (Exception exception)
                    {
                        UnityEditor.EditorApplication.update -= poll;
                        UnityEditor.EditorApplication.isPaused = wasPaused;
                        completion.SetException(exception);
                    }
                };
                UnityEditor.EditorApplication.update += poll;
                await completion.Task;
                var actualKeys = rows.Where(row => (float)row["drawTag"] > 0)
                    .Select(row => Key(renderers[Index((float)row["drawTag"])])).ToArray();
                var matched = actualKeys.SequenceEqual(nativeKeys);
                var output = new JObject { ["events"] = rows, ["nativeDraws"] = JArray.FromObject(nativeDraws),
                    ["actualKeys"] = new JArray(actualKeys), ["nativeOrderMatched"] = matched,
                    ["editorCandidateOrder"] = candidateOrder, ["reverseTags"] = reverseTags,
                    ["productionCharacterOrder"] = productionOrder, ["cameraPosition"] = JArray.FromObject(new[] { camera.transform.position.x, camera.transform.position.y, camera.transform.position.z }),
                    ["ownerInputs"] = JArray.FromObject(owners.Select(owner => new { parent = owner.Parent,
                        position = new[] { owner.Transform.position.x, owner.Transform.position.y, owner.Transform.position.z } })),
                    ["ownerModels"] = JArray.FromObject(owners.Select(owner => owner.Models)),
                    ["lightingBindings"] = JArray.FromObject(owners.Select(owner => owner.Renderers
                        .Select(renderer => renderer.sharedMaterial).Distinct().Select(material => new {
                            model = material.GetTag("LovePlusSourceModel", false),
                            slot = int.Parse(material.GetTag("LovePlusSourceMaterial", false)),
                            inheritance = material.GetTag("LovePlusLightingInheritance", false, "")
                        }).Where(binding => binding.inheritance.Length != 0))),
                    ["ownerOrder"] = new JArray(ownerOrder), ["controlledPassInputs"] = ownerQueueFixture?.DeepClone(),
                    ["originalFrameCompared"] = false };
                System.IO.Directory.CreateDirectory("build/native-draw-order");
                System.IO.File.WriteAllText("build/native-draw-order/unity-published-submission" +
                    (productionOrder ? "-production" : candidateOrder ? "-candidate" : "-baseline") + captureName +
                    (reverseTags ? "-reverse-tags" : "") + ".json", output.ToString());
                Debug.Log("LOVEPLUS_PUBLISHED_SUBMISSION_CAPTURE: events=" + events.Length);
                if (rows.Where(row => (float)row["drawTag"] > 0).Select(row => (float)row["drawTag"]).Distinct().Count() != renderers.Length)
                    throw new InvalidOperationException("Draw labels did not cover every published renderer uniquely.");
                if (!matched) throw new InvalidOperationException("Actual Unity mesh submission does not follow original composite order.");
            }
            finally
            {
                if (productionOrder) session.BindCharacterCamera(null);
                Call("SetEnabled", false, (int)Call("GetRemotePlayerGUID"));
                if (debugger != null) debugger.Close();
                UnityEditor.EditorApplication.isPaused = wasPaused;
                if (tagDraws != null) Camera.onPreRender -= tagDraws;
                foreach (var pair in savedProperties)
                    if (pair.Key != null) pair.Key.SetPropertyBlock(pair.Value);
                foreach (var pair in savedOrders)
                    if (pair.Key != null) pair.Key.sortingOrder = pair.Value;
                foreach (var pair in savedQueues)
                    if (pair.Key != null) pair.Key.renderQueue = pair.Value;
                foreach (var pair in savedLayers)
                    if (pair.Key != null) pair.Key.layer = pair.Value;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        public static void RunFromCommandLine()
        {
            var database = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState").text)["render_states"];
            var slots = database["models"]["Package_00239/m_00_000"];
            var registers = new[] {
                database["states"][(int)slots[0]]["registers"].ToObject<Dictionary<int, uint>>(),
                database["states"][(int)slots[1]]["registers"].ToObject<Dictionary<int, uint>>() };
            foreach (var grouped in new[] { false, true })
            foreach (var explicitOrder in new[] { false, true })
            foreach (var unifiedQueue in new[] { false, true })
                Check(registers, grouped, explicitOrder, unifiedQueue);
            foreach (var grouped in new[] { false, true })
                CheckGroupBoundary(registers, grouped);
        }

        private static void CheckGroupBoundary(Dictionary<int, uint>[] states, bool grouped)
        {
            var root = new GameObject("Group boundary experiment");
            var cameraObject = new GameObject("Group boundary camera");
            var camera = cameraObject.AddComponent<Camera>();
            var objects = new List<UnityEngine.Object> { root, cameraObject };
            var previous = RenderTexture.active;
            var target = new RenderTexture(4, 4, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            objects.Add(target);
            objects.Add(pixels);
            try
            {
                if (grouped) root.AddComponent<SortingGroup>().sortingOrder = 1;
                for (var index = 0; index < 2; index++)
                {
                    var texture = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
                    texture.SetPixel(0, 0, index == 0 ? Color.red : Color.blue);
                    texture.Apply();
                    objects.Add(texture);
                    var material = new Material(Shader.Find("LovePlus/Character Unlit Cutout"));
                    objects.Add(material);
                    material.mainTexture = texture;
                    LovePlusNativeMaterialState.ApplyRenderRegisters(material, states[index]);
                    material.SetFloat("_NativeZTest", (int)CompareFunction.Always);
                    material.SetFloat("_NativeZWrite", 0);
                    material.SetFloat("_NativeCull", (int)CullMode.Off);
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    objects.Add(quad);
                    if (index == 1) quad.transform.SetParent(root.transform, false);
                    quad.layer = 31;
                    quad.GetComponent<Renderer>().sharedMaterial = material;
                }
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.green;
                camera.orthographic = true;
                camera.orthographicSize = .5f;
                camera.transform.position = new Vector3(0, 0, -2);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
                pixels.Apply();
                Debug.Log($"LOVEPLUS_COMPOSITE_GROUP_BOUNDARY: grouped={grouped}, pixel={pixels.GetPixel(2, 2)}");
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                for (var index = objects.Count - 1; index >= 0; index--)
                    UnityEngine.Object.DestroyImmediate(objects[index]);
            }
        }

        private static void Check(Dictionary<int, uint>[] states, bool grouped, bool explicitOrder, bool unifiedQueue)
        {
            var objects = new List<UnityEngine.Object>();
            var previous = RenderTexture.active;
            var root = new GameObject("Native order experiment");
            objects.Add(root);
            if (grouped) root.AddComponent<SortingGroup>();
            var cameraObject = new GameObject("Native order experiment camera");
            objects.Add(cameraObject);
            var camera = cameraObject.AddComponent<Camera>();
            var target = new RenderTexture(4, 4, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            objects.Add(target);
            var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            objects.Add(pixels);
            try
            {
                for (var index = 0; index < 2; index++)
                {
                    var texture = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
                    texture.SetPixel(0, 0, index == 0 ? Color.red : Color.blue);
                    texture.Apply();
                    objects.Add(texture);
                    var material = new Material(Shader.Find("LovePlus/Character Unlit Cutout"));
                    objects.Add(material);
                    material.mainTexture = texture;
                    LovePlusNativeMaterialState.ApplyRenderRegisters(material, states[index]);
                    material.SetFloat("_NativeZTest", (int)CompareFunction.Always);
                    material.SetFloat("_NativeZWrite", 0);
                    material.SetFloat("_NativeCull", (int)CullMode.Off);
                    if (unifiedQueue) material.renderQueue = (int)RenderQueue.Geometry;
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    objects.Add(quad);
                    quad.transform.SetParent(root.transform, false);
                    quad.layer = 31;
                    var renderer = quad.GetComponent<Renderer>();
                    renderer.sharedMaterial = material;
                    renderer.sortingOrder = explicitOrder ? index : 0;
                }
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.green;
                camera.orthographic = true;
                camera.orthographicSize = .5f;
                camera.transform.position = new Vector3(0, 0, -2);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
                pixels.Apply();
                var actual = pixels.GetPixel(2, 2);
                Debug.Log($"LOVEPLUS_COMPOSITE_QUEUE_PROBE: grouped={grouped}, explicitOrder={explicitOrder}, unifiedQueue={unifiedQueue}, pixel={actual}");
                if (explicitOrder && unifiedQueue && (actual.b < .99f || actual.r > .01f))
                    throw new InvalidOperationException("Explicit composite ordering experiment did not preserve the final blue draw.");
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                for (var index = objects.Count - 1; index >= 0; index--)
                    UnityEngine.Object.DestroyImmediate(objects[index]);
            }
        }
    }
}
