using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class RoomAuxiliaryPresentationSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            try
            {
                await Verify();
                Debug.Log("LOVEPLUS_ROOM_AUXILIARY_GRAPHICS_PASS: nine original scene9 sources and texture variants, ordered actual materials, two route clones, palette, original visibility and disposal. Diagnostic framing only; not a complete photography frame.");
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        private static async Task Verify()
        {
            var output = Path.GetFullPath("build/room-auxiliary-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            var scan = LovePlusExternalContentScanner.ScanFast(Path.GetFullPath("build/LovePlusContentFull/v1"));
            var root = new GameObject("Auxiliary source diagnostic");
            root.transform.localScale = new Vector3(1.25f, .75f, 1.1f);
            var main = new GameObject("Borrowed main transform");
            main.transform.SetParent(root.transform, false);
            main.transform.localPosition = new Vector3(.1f, .2f, -.1f);
            main.transform.localRotation = Quaternion.Euler(0, 12, 0);
            main.transform.localScale = Vector3.one * .01f;
            var cameraObject = new GameObject("Scene9 auxiliary diagnostic camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.cullingMask = 1 << 29;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.25f, .3f, .35f, 1);
            camera.nearClipPlane = .001f;
            camera.farClipPlane = 100;
            camera.orthographic = true;
            camera.aspect = 1;
            var target = new RenderTexture(512, 512, 24);
            camera.targetTexture = target;
            var owner = new LovePlusRoomAuxiliaryState();
            var presentation = new LovePlusRoomAuxiliaryPresentation(owner, root.transform, 29,
                scan, new UninterruptedDeferAgent());
            try
            {
                for (var scene = 0; scene < 9; scene++)
                {
                    owner.SetMode(4);
                    var palette = LovePlusRoomAuxiliaryData.Palette(new DateTime(2026, 10, 25, 17, 0, 0), 0);
                    await presentation.LoadAsync(scene, main.transform, palette);
                    Need(presentation.IsReady && presentation.OrderedDraws(0).Count == 0 &&
                        presentation.OrderedDraws(1).Count == 0, "Fresh mode4 clone was shown prematurely.");
                    var initialCopy = presentation.OwnerTransform(1).localToWorldMatrix;
                    for (var element = 0; element < 16; element++)
                        Need(Math.Abs(initialCopy[element] - main.transform.localToWorldMatrix[element]) < .00001f,
                            "Original clone constructor did not copy the main affine matrix.");
                    owner.SetScreenVisible(0, 0);
                    owner.SetMode(1);
                    var draws = presentation.OrderedDraws(1);
                    // Original SMES registrations, not the number of material symbols.
                    var expected = scene < 3 ? 7 : scene < 6 ? 6 : 8;
                    Need(presentation.OrderedDraws(0).Count == 0 && draws.Count == expected,
                        "Original route visibility/draw multiplicity differs: scene=" + scene + " actual=" + draws.Count + " expected=" + expected);
                    Need(draws.All(value => value.gameObject.layer == 29 && value.sharedMaterials.Length == 1 &&
                        value.sharedMaterial.GetTag("LovePlusSourceModel", false, "") == LovePlusRoomAuxiliaryData.Sources[scene].Model),
                        "Original auxiliary mesh/material identity was replaced.");
                    var constants = LovePlusRoomAuxiliaryData.Constants[palette];
                    foreach (var renderer in draws)
                    {
                        var actual = renderer.sharedMaterial.GetVectorArray("_NativeTevConstants");
                        for (var index = 0; index < 3; index++)
                            Need(Vector4.Distance(actual[index], new Vector4(constants[index][0], constants[index][1],
                                constants[index][2], constants[index][3]) / 255f) < .00001f,
                                "Original room material palette was not applied.");
                    }
                    var bounds = draws[0].bounds;
                    foreach (var renderer in draws.Skip(1)) bounds.Encapsulate(renderer.bounds);
                    camera.transform.position = bounds.center + new Vector3(0, 0, -Math.Max(1, bounds.extents.magnitude * 3));
                    camera.transform.LookAt(bounds.center);
                    camera.orthographicSize = Math.Max(.01f, Math.Max(bounds.extents.x, bounds.extents.y) * 1.1f);
                    Capture(camera, target, Path.Combine(output, "scene-" + scene + ".png"));
                    var borrowed = presentation.OwnerTransform(1);
                    Need(!borrowed.IsChildOf(root.transform), "Scene9 clone inherited the hidden scene8 hierarchy.");
                    var copied = borrowed.localToWorldMatrix;
                    Need(LovePlusRoomCameraPlacementData.TryGet(scene, 1, out var nativePosition, out _),
                        "Original mode1 placement is missing.");
                    var nativeMatrix = LovePlusRoomCameraPlacementData.NativeMatrices[scene / 3 * 4 + 1];
                    var localMatrix = Matrix4x4.identity;
                    for (var row = 0; row < 3; row++)
                    for (var column = 0; column < 4; column++)
                        localMatrix[row, column] = nativeMatrix[row * 4 + column] * (row == 0 ? -1 : 1) *
                            (column == 0 ? -1 : 1) * (column == 3 ? .01f : 1f);
                    var original = root.transform.localToWorldMatrix * localMatrix;
                    for (var element = 0; element < 16; element++)
                        Need(Math.Abs(copied[element] - original[element]) < .00001f,
                            "Original camera mode did not independently write the auxiliary rotation/translation matrix.");
                    main.transform.localPosition += Vector3.right;
                    var frozen = presentation.OwnerTransform(1).localToWorldMatrix;
                    for (var element = 0; element < 16; element++)
                        Need(Math.Abs(frozen[element] - original[element]) < .00001f,
                            "Moving the main photography model incorrectly moved independent auxiliary.");
                    main.transform.localPosition -= Vector3.right;
                    owner.SetScreenVisible(1, 0);
                    Need(presentation.OrderedDraws(1).Count == 0 && !borrowed.gameObject.activeSelf,
                        "Photography exit screen flag did not hide actual auxiliary.");
                    owner.SetScreenVisible(1, 1);
                    Need(presentation.OrderedDraws(1).Count == expected, "Photography entry did not restore original screen flag.");
                    root.SetActive(false);
                    owner.SetBackgroundVisible(0);
                    // 1d0100 constructor intentionally ignores +98, unlike the
                    // later 1d0448 setter. A hidden scene8 parent cannot override it.
                    await presentation.LoadAsync(scene, main.transform, palette);
                    Need(presentation.OrderedDraws(1).Count == expected &&
                        presentation.OwnerTransform(1).gameObject.activeInHierarchy,
                        "Original constructor visibility was suppressed by main background active state.");
                    owner.SetScreenVisible(1, 1);
                    Need(presentation.OrderedDraws(1).Count == 0,
                        "Later screen setter ignored the original +98 gate.");
                    owner.SetBackgroundVisible(1);
                    Need(presentation.OrderedDraws(1).Count == expected &&
                        presentation.OwnerTransform(1).gameObject.activeInHierarchy,
                        "Independent scene9 last-writer visibility was lost.");
                    root.SetActive(true);
                    presentation.Clear();
                    Need(!presentation.IsReady && presentation.OrderedDraws(1).Count == 0 &&
                        presentation.OwnerTransform(1) == null, "Released auxiliary retained scene9 draws.");
                }
                // Unity unloads independent scene roots in unspecified order.
                await presentation.LoadAsync(0, main.transform, 0);
                UnityEngine.Object.DestroyImmediate(presentation.OwnerTransform(1).root.gameObject);
                presentation.Dispose();
                presentation.Dispose();
                File.WriteAllText(Path.Combine(output, "report.json"), "{\"passed\":true,\"cases\":9,\"scope\":\"original auxiliary resources/materials/visibility and scene-unload disposal; diagnostic camera, not original full frame\"}");
            }
            finally
            {
                presentation.Dispose();
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void Capture(Camera camera, RenderTexture target, string path)
        {
            camera.Render();
            var previous = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                var values = pixels.GetPixels32();
                var background = values[0];
                Need(values.Count(value => Math.Abs(value.r - background.r) + Math.Abs(value.g - background.g) +
                    Math.Abs(value.b - background.b) > 8) > 50, "Original auxiliary rendered no diagnostic pixels.");
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
