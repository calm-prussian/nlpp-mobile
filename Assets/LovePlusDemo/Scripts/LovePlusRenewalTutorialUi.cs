using System;
using System.Collections;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    // Native 5753f0/5752e0 graphics, with the two original screens translated
    // into the portrait HUD and heroine viewport. This view never handles input.
    public sealed class LovePlusRenewalTutorialUi : MonoBehaviour
    {
        private LovePlusRenewalTutorialUiState owner;
        private Canvas hostCanvas;
        private Func<int, Rect?> targetScreenBounds;
        private readonly Image[] arrows = new Image[3];
        private static readonly float[] NativeBaseX = { 108f, 108f, 84f };
        private static readonly float[] NativeBaseY = { 72f, 56f, -56f };
        public bool IsReady { get; private set; }
        public string LoadError { get; private set; }
        public bool Paused { get; set; }
        public event Action<int, bool> Presented;

        public void Initialize(LovePlusRenewalTutorialUiState state, Canvas canvas = null,
            Func<int, Rect?> resolveTargetScreenBounds = null)
        {
            owner = state ?? throw new ArgumentNullException(nameof(state));
            hostCanvas = canvas;
            targetScreenBounds = resolveTargetScreenBounds;
            var root = (RectTransform)transform;
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            owner.VisibilityChanged += SetVisible;
            StartCoroutine(Load());
        }

        private IEnumerator Load()
        {
            var request = LovePlusResources.LoadAsync<Sprite>("LovePlusDemo/UI/Renewal/T_Arrow");
            // Editor requests may already be ready. Do not add an artificial
            // frame delay before the script's following immediate command.
            if (!request.isDone) yield return request;
            if (owner == null || owner.IsDisposed) yield break;
            var sprite = request.asset as Sprite;
            if (sprite == null)
            {
                LoadError = "Original tutorial arrow 0x169f0001 is missing.";
                yield break;
            }
            for (var group = 0; group < arrows.Length; group++)
            {
                var item = new GameObject("Tutorial arrow " + group, typeof(RectTransform), typeof(LovePlusHighDefinitionUiImage));
                var rect = (RectTransform)item.transform;
                rect.SetParent(transform, false);
                rect.anchorMin = rect.anchorMax = group < 2 ? new Vector2(0f, 1f) : new Vector2(.5f, .5f);
                rect.sizeDelta = sprite.rect.size;
                arrows[group] = item.GetComponent<Image>();
                arrows[group].sprite = sprite;
                arrows[group].raycastTarget = false;
                item.SetActive(false);
            }
            owner.MarkReady();
            IsReady = true;
            PlaceArrows();
        }

        private void Update()
        {
            if (!IsReady || owner == null || owner.IsDisposed || Paused) return;
            // The original advances by one native update, including hidden
            // graphics. Keep the native phase increment rather than delta time.
            owner.Step();
            PlaceArrows();
        }

        private void PlaceArrows()
        {
            var root = (RectTransform)transform;
            var uiCamera = hostCanvas != null && hostCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? hostCanvas.worldCamera : null;
            for (var group = 0; group < arrows.Length; group++)
            {
                var point = owner.GetPosition(group);
                var rect = arrows[group].rectTransform;
                rect.localEulerAngles = new Vector3(0, 0,
                    owner.GetAngleRadians(group) * Mathf.Rad2Deg + 90);
                if (group < 2)
                {
                    // Group 0 points at the top-left skinship opportunity icon; group 1
                    // points at the top-left bystander attention (视线) icon. Keep the
                    // native diagonal floating delta while anchoring to the live portrait HUD.
                    var delta = new Vector2(-(point.Y - NativeBaseY[group]), point.X - NativeBaseX[group]);
                    var target = targetScreenBounds?.Invoke(group);
                    if (target.HasValue && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        root, new Vector2(target.Value.xMax, target.Value.yMin), uiCamera, out var localBottomRight))
                    {
                        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                        rect.anchoredPosition = localBottomRight + new Vector2(10f, -10f) + delta;
                    }
                    else
                    {
                        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
                        var fallback = group == 1 ? new Vector2(68f, -44f) : new Vector2(46f, -86f);
                        rect.anchoredPosition = fallback + delta;
                    }
                }
                else
                {
                    rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                    rect.anchoredPosition = new Vector2(-point.Y, point.X) + new Vector2(-111, -84);
                }
            }
        }

        private void SetVisible(int group, bool visible)
        {
            if (!IsReady || owner.IsDisposed) return;
            arrows[group].gameObject.SetActive(visible);
            Presented?.Invoke(group, visible);
        }

        private void OnDestroy()
        {
            if (owner != null) owner.VisibilityChanged -= SetVisible;
            owner = null;
        }
    }
}
