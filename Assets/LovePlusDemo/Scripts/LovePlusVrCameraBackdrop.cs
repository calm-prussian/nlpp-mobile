using System;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>
    /// Renders a full-frustum live WebCamTexture (or fallback slate color) inside the
    /// world camera's Background queue so the 3D heroine and her native cmd 0x39 depth
    /// outline composite seamlessly on top of the real-world camera feed in both live
    /// display and offscreen high-resolution RenderTexture captures.
    /// </summary>
    public sealed class LovePlusVrCameraBackdrop : IDisposable
    {
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color FallbackColor = new Color(0.08f, 0.09f, 0.11f, 1f);

        private Camera targetCamera;
        private GameObject quadObject;
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Mesh quadMesh;
        private Material backdropMaterial;
        private Texture activeTexture;
        private int sourceRotationCw;
        private bool sourceVerticallyMirrored;
        private bool sourceHorizontallyMirrored;
        private float cameraFocalZoom = 1f;
        private bool callbacksSubscribed;
        private bool disposed;

        private readonly Vector3[] vertices = new Vector3[4];
        private readonly Vector2[] uvs = new Vector2[4];

        public bool IsActive => !disposed && quadObject != null && quadObject.activeSelf;
        public float CameraFocalZoom => cameraFocalZoom;

        public LovePlusVrCameraBackdrop(Camera camera)
        {
            targetCamera = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            BuildQuad();
            Camera.onPreCull += HandlePreCull;
            callbacksSubscribed = true;
        }

        public void SetCameraFeed(
            Texture texture,
            int rotationAngleCw,
            bool verticallyMirrored,
            bool horizontallyMirrored)
        {
            if (disposed) return;
            activeTexture = texture;
            sourceRotationCw = NormalizeRotationAngle(rotationAngleCw);
            sourceVerticallyMirrored = verticallyMirrored;
            sourceHorizontallyMirrored = horizontallyMirrored;
            SyncMaterialTexture();
            if (targetCamera != null)
                UpdateQuadForCamera(targetCamera);
        }

        public void ClearCameraFeed()
        {
            if (disposed) return;
            activeTexture = null;
            sourceRotationCw = 0;
            sourceVerticallyMirrored = false;
            sourceHorizontallyMirrored = false;
            SyncMaterialTexture();
            if (targetCamera != null)
                UpdateQuadForCamera(targetCamera);
        }

        public void SetCameraFocalZoom(float focalZoom)
        {
            if (disposed) return;
            cameraFocalZoom = Mathf.Clamp(focalZoom, 1f, 8f);
            if (targetCamera != null)
                UpdateQuadForCamera(targetCamera);
        }

        public void SetVisible(bool visible)
        {
            if (disposed || quadObject == null) return;
            quadObject.SetActive(visible);
        }

        public static int NormalizeRotationAngle(int rawAngle)
        {
            var norm = ((rawAngle % 360) + 360) % 360;
            if (norm >= 45 && norm < 135) return 90;
            if (norm >= 135 && norm < 225) return 180;
            if (norm >= 225 && norm < 315) return 270;
            return 0;
        }

        /// <summary>
        /// Computes 4 aspect-fill texture UVs for screen corners
        /// [BottomLeft (0,0), BottomRight (1,0), TopRight (1,1), TopLeft (0,1)],
        /// matching Unity WebCamTexture's rotationAngleCw, videoVerticallyMirrored,
        /// and optional front-facing horizontal mirror.
        /// </summary>
        public static Vector2[] ComputeBackdropCornerUvs(
            float targetAspect,
            int texWidth,
            int texHeight,
            int rotationAngleCw,
            bool verticallyMirrored,
            bool horizontallyMirrored,
            float focalZoom = 1f)
        {
            var result = new Vector2[4];
            ComputeBackdropCornerUvsNonAlloc(
                targetAspect, texWidth, texHeight, rotationAngleCw,
                verticallyMirrored, horizontallyMirrored, result, focalZoom);
            return result;
        }

        public static void ComputeBackdropCornerUvsNonAlloc(
            float targetAspect,
            int texWidth,
            int texHeight,
            int rotationAngleCw,
            bool verticallyMirrored,
            bool horizontallyMirrored,
            Vector2[] destination,
            float focalZoom = 1f)
        {
            if (destination == null || destination.Length < 4)
                throw new ArgumentException("Destination UV buffer requires at least 4 entries.", nameof(destination));

            var angle = NormalizeRotationAngle(rotationAngleCw);
            var safeAspect = targetAspect > 1e-4f ? targetAspect : 9f / 16f;
            var safeW = Math.Max(1, texWidth);
            var safeH = Math.Max(1, texHeight);
            var rotated90 = angle == 90 || angle == 270;
            var dispW = rotated90 ? safeH : safeW;
            var dispH = rotated90 ? safeW : safeH;
            var dispAspect = (float)dispW / dispH;

            // Aspect-fill crop in upright display space so there are zero black bars,
            // then apply optional camera focal zoom magnification around center.
            float visibleFracX;
            float visibleFracY;
            if (dispAspect >= safeAspect)
            {
                visibleFracX = safeAspect / dispAspect;
                visibleFracY = 1f;
            }
            else
            {
                visibleFracX = 1f;
                visibleFracY = dispAspect / safeAspect;
            }
            var safeZoom = Mathf.Clamp(focalZoom, 1f, 8f);
            visibleFracX /= safeZoom;
            visibleFracY /= safeZoom;

            destination[0] = MapScreenCornerToSourceUv(0f, 0f, visibleFracX, visibleFracY, angle, verticallyMirrored, horizontallyMirrored);
            destination[1] = MapScreenCornerToSourceUv(1f, 0f, visibleFracX, visibleFracY, angle, verticallyMirrored, horizontallyMirrored);
            destination[2] = MapScreenCornerToSourceUv(1f, 1f, visibleFracX, visibleFracY, angle, verticallyMirrored, horizontallyMirrored);
            destination[3] = MapScreenCornerToSourceUv(0f, 1f, visibleFracX, visibleFracY, angle, verticallyMirrored, horizontallyMirrored);
        }

        private static Vector2 MapScreenCornerToSourceUv(
            float sx,
            float sy,
            float visibleFracX,
            float visibleFracY,
            int angleCw,
            bool verticallyMirrored,
            bool horizontallyMirrored)
        {
            var dx = 0.5f + (sx - 0.5f) * visibleFracX;
            var dy = 0.5f + (sy - 0.5f) * visibleFracY;
            if (horizontallyMirrored)
                dx = 1f - dx;

            float su;
            float svPrime;
            switch (angleCw)
            {
                case 90:
                    su = 1f - dy;
                    svPrime = dx;
                    break;
                case 180:
                    su = 1f - dx;
                    svPrime = 1f - dy;
                    break;
                case 270:
                    su = dy;
                    svPrime = 1f - dx;
                    break;
                default:
                    su = dx;
                    svPrime = dy;
                    break;
            }

            var sv = verticallyMirrored ? (1f - svPrime) : svPrime;
            return new Vector2(su, sv);
        }

        private void BuildQuad()
        {
            var shader = Resources.Load<Shader>("VrCameraBackdrop") ??
                         Shader.Find("LovePlusDemo/Shaders/VrCameraBackdrop") ??
                         Shader.Find("Unlit/Texture") ??
                         Shader.Find("Sprites/Default");
            backdropMaterial = new Material(shader)
            {
                name = "LovePlus VR Camera Backdrop Material",
                hideFlags = HideFlags.HideAndDontSave,
                renderQueue = (int)UnityEngine.Rendering.RenderQueue.Background,
            };

            quadMesh = new Mesh
            {
                name = "LovePlus VR Camera Backdrop Quad",
                hideFlags = HideFlags.HideAndDontSave,
            };
            quadMesh.MarkDynamic();
            vertices[0] = new Vector3(-1f, -1f, 0f);
            vertices[1] = new Vector3(1f, -1f, 0f);
            vertices[2] = new Vector3(1f, 1f, 0f);
            vertices[3] = new Vector3(-1f, 1f, 0f);
            uvs[0] = new Vector2(0f, 0f);
            uvs[1] = new Vector2(1f, 0f);
            uvs[2] = new Vector2(1f, 1f);
            uvs[3] = new Vector2(0f, 1f);
            quadMesh.vertices = vertices;
            quadMesh.uv = uvs;
            quadMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            quadMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);

            quadObject = new GameObject("LovePlus VR Camera Backdrop", typeof(MeshFilter), typeof(MeshRenderer));
            quadObject.transform.SetParent(targetCamera.transform, false);
            quadObject.transform.localPosition = new Vector3(0f, 0f, 12f);
            quadObject.transform.localRotation = Quaternion.identity;
            quadObject.transform.localScale = Vector3.one;

            meshFilter = quadObject.GetComponent<MeshFilter>();
            meshFilter.sharedMesh = quadMesh;
            meshRenderer = quadObject.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = backdropMaterial;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            meshRenderer.sortingOrder = -200;

            SyncMaterialTexture();
            UpdateQuadForCamera(targetCamera);
        }

        private void SyncMaterialTexture()
        {
            if (backdropMaterial == null) return;
            var hasFeed = activeTexture != null && activeTexture.width > 16 && activeTexture.height > 16;
            backdropMaterial.SetTexture(MainTexId, hasFeed ? activeTexture : Texture2D.whiteTexture);
            backdropMaterial.SetColor(ColorId, hasFeed ? Color.white : FallbackColor);
        }

        private void HandlePreCull(Camera current)
        {
            if (disposed || current == null || !ReferenceEquals(current, targetCamera))
                return;
            if (quadObject == null || !quadObject.activeInHierarchy)
                return;
            SyncMaterialTexture();
            UpdateQuadForCamera(current);
        }

        public static float ComputeViewportAspect(int width, int height, float fallbackAspect)
        {
            if (width > 0 && height > 0)
            {
                var aspect = (float)width / height;
                if (aspect > 1e-4f) return aspect;
            }
            return fallbackAspect > 1e-4f ? fallbackAspect : (9f / 16f);
        }

        public static float ResolveCameraAspect(Camera cam)
        {
            if (cam == null) return 9f / 16f;
            if (cam.targetTexture != null && cam.targetTexture.width > 0 && cam.targetTexture.height > 0)
                return ComputeViewportAspect(cam.targetTexture.width, cam.targetTexture.height, cam.aspect);
            return ComputeViewportAspect(cam.pixelWidth, cam.pixelHeight, cam.aspect);
        }

        private void UpdateQuadForCamera(Camera cam)
        {
            if (cam == null || quadObject == null || quadMesh == null) return;

            var near = Mathf.Max(0.05f, cam.nearClipPlane);
            var far = Mathf.Max(near + 1f, cam.farClipPlane);
            var dist = Mathf.Clamp(far * 0.75f, near + 0.5f, far - 0.5f);

            var aspect = ResolveCameraAspect(cam);

            float halfHeight;
            if (cam.orthographic)
            {
                halfHeight = cam.orthographicSize * 1.01f;
            }
            else
            {
                halfHeight = dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.01f;
            }
            var halfWidth = halfHeight * aspect;

            quadObject.transform.localPosition = new Vector3(0f, 0f, dist);
            quadObject.transform.localRotation = Quaternion.identity;
            quadObject.transform.localScale = Vector3.one;

            vertices[0] = new Vector3(-halfWidth, -halfHeight, 0f);
            vertices[1] = new Vector3(halfWidth, -halfHeight, 0f);
            vertices[2] = new Vector3(halfWidth, halfHeight, 0f);
            vertices[3] = new Vector3(-halfWidth, halfHeight, 0f);
            quadMesh.vertices = vertices;

            var texW = activeTexture != null && activeTexture.width > 16 ? activeTexture.width : 16;
            var texH = activeTexture != null && activeTexture.height > 16 ? activeTexture.height : 16;
            if (activeTexture != null && activeTexture.width > 16 && activeTexture.height > 16)
            {
                ComputeBackdropCornerUvsNonAlloc(
                    aspect, texW, texH, sourceRotationCw,
                    sourceVerticallyMirrored, sourceHorizontallyMirrored, uvs, cameraFocalZoom);
            }
            else
            {
                uvs[0] = new Vector2(0f, 0f);
                uvs[1] = new Vector2(1f, 0f);
                uvs[2] = new Vector2(1f, 1f);
                uvs[3] = new Vector2(0f, 1f);
            }
            quadMesh.uv = uvs;
            quadMesh.bounds = new Bounds(Vector3.zero, new Vector3(halfWidth * 2.2f, halfHeight * 2.2f, 1f));
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (callbacksSubscribed)
            {
                Camera.onPreCull -= HandlePreCull;
                callbacksSubscribed = false;
            }
            if (quadObject != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(quadObject);
                else UnityEngine.Object.DestroyImmediate(quadObject);
                quadObject = null;
            }
            if (quadMesh != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(quadMesh);
                else UnityEngine.Object.DestroyImmediate(quadMesh);
                quadMesh = null;
            }
            if (backdropMaterial != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(backdropMaterial);
                else UnityEngine.Object.DestroyImmediate(backdropMaterial);
                backdropMaterial = null;
            }
            targetCamera = null;
            activeTexture = null;
        }
    }
}
