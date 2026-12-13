using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusProfileInputCapture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void CaptureMatrix(LovePlusDemoBootstrap host, EventSystem events, Canvas canvas)
        {
            LovePlusProfileInputArtAssets.Validate();
            T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(host);
            void Call(string name) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, null);
            var feedback = Environment.GetEnvironmentVariable("LOVEPLUS_PROFILE_FEEDBACK_OUTPUT");
            var failures = new List<string>();
            var output = Path.GetFullPath(feedback ?? "build/profile-input-redraw-20261117/captures");
            Directory.CreateDirectory(output);
            var safe = Get<RectTransform>("profileSafeRoot");
            var layout = Get<LovePlusProfileFormLayout>("profilePaperLayout");
            var controls = Get<Selectable[]>("profileFieldControls");
            var cameraObject = new GameObject("Profile UI Capture Camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << 31;
            var objects = canvas.GetComponentsInChildren<Transform>(true);
            var layers = objects.Select(item => item.gameObject.layer).ToArray();
            var oldMode = canvas.renderMode;
            var oldCamera = canvas.worldCamera;
            var oldPlane = canvas.planeDistance;
            var scaler = canvas.GetComponent<CanvasScaler>();
            var oldResolution = scaler.referenceResolution;
            var oldMatch = scaler.matchWidthOrHeight;
            var oldActive = RenderTexture.active;
            safe.GetComponent<LovePlusSafeArea>().enabled = false;
            try
            {
                foreach (var item in objects) item.gameObject.layer = 31;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                scaler.referenceResolution = new Vector2(240, 320);
                scaler.matchWidthOrHeight = 0;
                foreach (var size in new[] { new Vector2Int(720, 1280), new Vector2Int(1080, 2400),
                             new Vector2Int(1536, 2048), new Vector2Int(2208, 1840) })
                {
                    var target = new RenderTexture(size.x, size.y, 24);
                    var pixels = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
                    try
                    {
                        camera.targetTexture = target;
                        safe.anchorMin = new Vector2(0, 24f / size.y);
                        safe.anchorMax = new Vector2(1, 1 - 36f / size.y);
                        safe.offsetMin = safe.offsetMax = Vector2.zero;
                        scaler.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                        Canvas.ForceUpdateCanvases();
                        layout.Refresh();
                        Canvas.ForceUpdateCanvases();
                        foreach (var control in controls)
                        {
                            var corners = new Vector3[4];
                            ((RectTransform)control.transform).GetWorldCorners(corners);
                            foreach (var corner in corners) RequireInside(safe, corner, control.name);
                            var pointer = new PointerEventData(events)
                            {
                                position = RectTransformUtility.WorldToScreenPoint(camera, control.transform.position)
                            };
                            var hits = new List<RaycastResult>();
                            canvas.GetComponent<GraphicRaycaster>().Raycast(pointer, hits);
                            if (hits.Count == 0 || ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) != control.gameObject)
                                throw new InvalidOperationException("Profile input tap blocked: " + control.name);
                        }
                        typeof(LovePlusDemoBootstrap).GetField("selectedBirthMonth", Private).SetValue(host, 0);
                        typeof(LovePlusDemoBootstrap).GetField("selectedBirthDay", Private).SetValue(host, 0);
                        typeof(LovePlusDemoBootstrap).GetField("selectedBloodType", Private).SetValue(host, LovePlus.Scenario.LovePlusBloodType.Unknown);
                        typeof(LovePlusDemoBootstrap).GetField("selectedBirthplace", Private).SetValue(host, string.Empty);
                        Call("RefreshProfileChoiceValues");
                        var select = typeof(LovePlusDemoBootstrap).GetMethod("SetProfileEntryStep", Private);
                        select.Invoke(host, new[] { Enum.ToObject(select.GetParameters()[0].ParameterType, 0) });
                        Capture("blank");
                        if (feedback != null)
                        {
                            // Each viewport starts empty, then exercises real value edits and picker controls.
                            foreach (var input in controls.OfType<InputField>()) input.text = string.Empty;
                            Get<Text[]>("profileFieldTexts")[1].text = Get<Text[]>("profileFieldTexts")[3].text = string.Empty;
                            Call("RefreshProfileChoiceValues");
                            failures.AddRange(LovePlusProfileFeedbackChecks.Validate(host, canvas, events, label => Capture(label))
                                .Select(error => size.x + "x" + size.y + ": " + error));
                            Capture("feedback");
                        }
                        foreach (var control in controls.OfType<Button>())
                        {
                            control.onClick.Invoke();
                            Canvas.ForceUpdateCanvases();
                            var picker = (RectTransform)Get<GameObject>("profilePickerRoot").transform;
                            var corners = new Vector3[4];
                            picker.GetWorldCorners(corners);
                            foreach (var corner in corners) RequireInside(safe, corner, control.name + " picker");
                            // Newly populated picker graphics must join the isolated UI layer.
                            foreach (var item in picker.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = 31;
                            if (control.name == "出生地 Choice") Capture("birthplace");
                            Call("CloseProfilePicker");
                        }
                    }
                    finally
                    {
                        camera.targetTexture = null;
                        RenderTexture.active = oldActive;
                        UnityEngine.Object.DestroyImmediate(pixels);
                        UnityEngine.Object.DestroyImmediate(target);
                    }

                    void Capture(string label)
                    {
                        camera.Render();
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                        pixels.Apply();
                        File.WriteAllBytes(Path.Combine(output, size.x + "x" + size.y + "-" + label + ".png"), pixels.EncodeToPNG());
                    }
                }
                if (feedback != null)
                {
                    foreach (var input in controls.OfType<InputField>()) input.text = string.Empty;
                    Get<Text[]>("profileFieldTexts")[1].text = Get<Text[]>("profileFieldTexts")[3].text = string.Empty;
                    typeof(LovePlusDemoBootstrap).GetField("selectedBirthMonth", Private).SetValue(host, 0);
                    typeof(LovePlusDemoBootstrap).GetField("selectedBirthDay", Private).SetValue(host, 0);
                    typeof(LovePlusDemoBootstrap).GetField("selectedBloodType", Private).SetValue(host, LovePlus.Scenario.LovePlusBloodType.Unknown);
                    typeof(LovePlusDemoBootstrap).GetField("selectedBirthplace", Private).SetValue(host, string.Empty);
                    Call("RefreshProfileChoiceValues");
                    File.WriteAllText(Path.Combine(output, "feedback-report.json"),
                        Newtonsoft.Json.JsonConvert.SerializeObject(new { passed = failures.Count == 0, failures },
                            Newtonsoft.Json.Formatting.Indented));
                    if (failures.Count > 0) throw new InvalidOperationException(string.Join("; ", failures));
                    Debug.Log("LOVEPLUS_PROFILE_FEEDBACK_OK");
                }
                Debug.Log("LOVEPLUS_PROFILE_STATIONERY_OK: eight tap targets, common footer, four aspect ratios and bounded pickers");
            }
            finally
            {
                for (var index = 0; index < objects.Length; index++)
                    if (objects[index] != null) objects[index].gameObject.layer = layers[index];
                canvas.renderMode = oldMode;
                canvas.worldCamera = oldCamera;
                canvas.planeDistance = oldPlane;
                scaler.referenceResolution = oldResolution;
                scaler.matchWidthOrHeight = oldMatch;
                scaler.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                safe.GetComponent<LovePlusSafeArea>().enabled = true;
                RenderTexture.active = oldActive;
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        private static void RequireInside(RectTransform bounds, Vector3 point, string name)
        {
            var local = bounds.InverseTransformPoint(point);
            var rect = bounds.rect;
            if (local.x < rect.xMin - .1f || local.x > rect.xMax + .1f ||
                local.y < rect.yMin - .1f || local.y > rect.yMax + .1f)
                throw new InvalidOperationException("Profile UI outside safe area: " + name);
        }
    }
}
