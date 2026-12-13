using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Read-only ItemHome foodset, rendered into an isolated UI texture. Never owns game state.</summary>
    public sealed class LovePlusInventoryFoodPreview : MonoBehaviour, IDisposable
    {
        private CancellationTokenSource cancellation = new CancellationTokenSource();
        private LovePlusLoverFoodPresenter presenter;
        private LovePlusLoverFoodManagerState manager;
        private GameObject stage;
        private Camera camera;
        private RenderTexture output;
        private RawImage image;
        private Text status;
        private bool disposed, ready;

        public async void Initialize(LovePlusLoverItemInventory inventory, uint girl, uint food,
            LovePlusContentScanResult scan, IDeferAgent defer, Font font)
        {
            var token = cancellation.Token;
            try
            {
                image = gameObject.AddComponent<RawImage>(); image.raycastTarget = false;
                var textRect = LovePlusPhotoAlbumView.Rect("Food Preview Status", transform, Vector2.zero, new Vector2(190, 24));
                status = textRect.gameObject.AddComponent<Text>(); LovePlusFonts.Bind(status, font);
                status.text = "载入中…"; status.fontSize = 10; status.color = Color.gray; status.alignment = TextAnchor.MiddleCenter; status.raycastTarget = false;
                if (food >= 630) throw new NotSupportedException("Original ItemHome food preview accepts IDs below630.");
                stage = new GameObject("ItemHome food preview stage") { layer = 31 };
                stage.transform.position = new Vector3(0, -20000, 0);
                presenter = new LovePlusLoverFoodPresenter(stage.transform, scan, defer);
                // Dedicated presentation owner: no live VM, inventory writes, or scene completion signals.
                manager = new LovePlusLoverFoodManagerState(inventory, girl, _ => { }, _ => { }, () => { });
                manager.BeginInitialize();
                await presenter.InitializeAsync(manager, manager.PendingTicket); token.ThrowIfCancellationRequested();
                manager.BeginFoodset(food, 1);
                await presenter.ShowFoodsetAsync(manager, manager.PendingTicket); token.ThrowIfCancellationRequested();
                CreateCamera();
                var renderers = stage.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
                if (renderers.Length == 0) throw new InvalidOperationException("料理没有可显示的模型。");
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                // Portrait adaptation: keep the actual dish parts and proportions, fit the UI image area.
                camera.transform.rotation = Quaternion.Euler(24, 0, 0);
                var radius = Mathf.Max(.05f, bounds.extents.magnitude);
                camera.transform.position = bounds.center - camera.transform.forward * (radius * 4 + 1);
                var rotated = bounds.extents;
                var projectedHeight = Mathf.Abs(camera.transform.up.y) * rotated.y + Mathf.Abs(camera.transform.up.z) * rotated.z;
                camera.orthographicSize = Mathf.Max(projectedHeight, bounds.extents.x / camera.aspect) * 1.18f;
                camera.farClipPlane = radius * 10 + 10;
                foreach (var animation in stage.GetComponentsInChildren<Animation>())
                    if (animation.clip != null) animation.Play(); // Only an actual authored model clip.
                if (manager.Dishes.Any(d => d.IsVisible && LovePlusInventoryDetailRules.HasFoodSteam(d.Element)))
                {
                    // 266448 ->718158 is conditional on the actual element's steam flag.
                    var steam = LovePlusPhotoAlbumView.Rect("Original Food Steam", transform, Vector2.zero, ((RectTransform)transform).sizeDelta);
                    steam.gameObject.AddComponent<LovePlusInventoryFoodSteam>().raycastTarget = false;
                }
                status.gameObject.SetActive(false); ready = true;
                camera.Render();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested && !disposed)
                {
                    Debug.LogWarning("LOVEPLUS_INVENTORY_FOOD_PREVIEW: " + food + ": " + error);
                    if (status != null) status.text = "料理图片暂不可用";
                    ReleaseStage();
                }
            }
        }
        private void CreateCamera()
        {
            var cameraRoot = new GameObject("ItemHome food camera"); cameraRoot.transform.SetParent(stage.transform, false);
            camera = cameraRoot.AddComponent<Camera>(); camera.enabled = false;
            camera.orthographic = true; camera.aspect = 200f / 92; camera.nearClipPlane = .01f;
            camera.cullingMask = 1 << 31; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
            camera.allowHDR = false; camera.allowMSAA = false;
            output = new RenderTexture(800, 368, 24, RenderTextureFormat.ARGB32) { name = "Inventory food image" };
            output.Create(); camera.targetTexture = output; image.texture = output;
        }
        private void LateUpdate() { if (ready && camera != null) camera.Render(); }
        private void ReleaseStage()
        {
            ready = false; if (image != null) image.texture = null;
            presenter?.Dispose(); presenter = null; manager?.Dispose(); manager = null;
            if (camera != null) camera.targetTexture = null;
            if (output != null) { output.Release(); Remove(output); output = null; }
            if (stage != null) { stage.SetActive(false); Remove(stage); stage = null; } camera = null;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; cancellation.Cancel(); ReleaseStage(); cancellation.Dispose();
        }
        private static void Remove(UnityEngine.Object value) { if (Application.isPlaying) Destroy(value); else DestroyImmediate(value); }
        private void OnDisable() => Dispose();
        private void OnDestroy() => Dispose();
    }

    /// <summary>Mobile steam effect, enabled only by the original food element metadata.</summary>
    public sealed class LovePlusInventoryFoodSteam : MaskableGraphic
    {
        private void Update() => SetVerticesDirty();
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var rect = rectTransform.rect;
            for (var plume = 0; plume < 3; plume++)
            {
                var phase = Mathf.Repeat(Time.unscaledTime / 3.4f + plume / 3f, 1);
                var alpha = Mathf.Sin(phase * Mathf.PI) * .24f;
                for (var step = 0; step < 14; step++)
                {
                    var t = step / 14f; var y = rect.height * (.03f + phase * .18f + t * .2f);
                    var x = (plume - 1) * rect.width * .085f + Mathf.Sin(t * 5 + phase * 4 + plume) * 2.3f;
                    var tint = new Color(.72f, .72f, .72f, alpha * (1 - t));
                    LovePlusRoundedMesh.Fill(mesh, new Rect(x, y, 1.2f + t, 2.2f), .6f, tint, .9f);
                }
            }
        }
    }
}
