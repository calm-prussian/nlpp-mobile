using System;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Page-owned original item artwork; retired loads cannot update another page.</summary>
    public sealed class LovePlusInventoryArtwork : MonoBehaviour
    {
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private Texture2D texture;
        public bool IsReady { get; private set; }
        public async void Load(string key)
        {
            if (string.IsNullOrEmpty(key)) { IsReady = true; return; }
            var token = cancellation.Token;
            try
            {
                var root = LovePlusResources.RomRoot ?? LovePlusExternalContentRoot.DefaultPath;
                var bytes = await Task.Run(() => LovePlusInventoryPanelUi.ReadPicture(root, key), token);
                token.ThrowIfCancellationRequested();
                if (this == null || !gameObject.activeInHierarchy) return;
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(bytes, true)) throw new InvalidOperationException("Invalid item picture: " + key);
                texture.name = key; texture.wrapMode = TextureWrapMode.Clamp; texture.filterMode = FilterMode.Bilinear;
                var node = new GameObject("Image", typeof(RectTransform)); node.transform.SetParent(transform, false);
                var image = node.AddComponent<RawImage>(); image.texture = texture; image.raycastTarget = false;
                var fitter = node.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fitter.aspectRatio = (float)texture.width / texture.height;
                IsReady = true;
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (!token.IsCancellationRequested) Debug.LogError("LOVEPLUS_SHOP_ARTWORK: " + key + ": " + error.Message); }
        }
        private void OnDestroy()
        {
            cancellation.Cancel(); cancellation.Dispose();
            if (texture != null) { if (Application.isPlaying) Destroy(texture); else DestroyImmediate(texture); }
        }
    }
}
