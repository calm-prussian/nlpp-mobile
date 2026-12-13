using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Shared native-texture/HD circle arrow. Callers own navigation.</summary>
    public sealed class LovePlusUiNavigationArrow : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private RawImage original;
        private LovePlusGalleryArrowGraphic highDefinition;
        private Texture2D off;
        private Texture2D on;
        private Button button;
        private bool pressed;

        public static Button Create(Transform parent, string name, Vector2 position, bool right, Action activate)
            => Create(parent, name, position, right, null, null, activate);

        public static Button Create(Transform parent, string name, Vector2 position, bool right,
            string offPath, string onPath, Action activate)
        {
            var root = LovePlusOriginalWebUi.Rect(name, parent, position, new Vector2(28, 28));
            var owner = root.gameObject.AddComponent<LovePlusUiNavigationArrow>();
            owner.original = LovePlusOriginalWebUi.Rect("Original", root, Vector2.zero, root.sizeDelta)
                .gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            owner.original.raycastTarget = false;
            owner.off = string.IsNullOrEmpty(offPath) ? null : LovePlusResources.Load<Texture2D>(offPath);
            owner.on = string.IsNullOrEmpty(onPath) ? null : LovePlusResources.Load<Texture2D>(onPath);
            owner.highDefinition = LovePlusOriginalWebUi.Rect("HD", root, Vector2.zero, root.sizeDelta)
                .gameObject.AddComponent<LovePlusGalleryArrowGraphic>();
            owner.highDefinition.Configure(right); owner.highDefinition.raycastTarget = false;
            var hit = root.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            owner.button = root.gameObject.AddComponent<Button>();
            owner.button.transition = Selectable.Transition.None;
            owner.button.onClick.AddListener(() => activate?.Invoke());
            owner.Refresh(); return owner.button;
        }
        public void OnPointerDown(PointerEventData data) { pressed = button != null && button.IsInteractable(); Refresh(); }
        public void OnPointerUp(PointerEventData data) { pressed = false; Refresh(); }
        public void OnPointerExit(PointerEventData data) { pressed = false; Refresh(); }
        private void OnEnable() { LovePlusHighDefinitionUi.Changed += Refresh; Refresh(); }
        private void OnDisable() { LovePlusHighDefinitionUi.Changed -= Refresh; pressed = false; }
        private void Refresh()
        {
            if (original == null || highDefinition == null) return;
            var hd = LovePlusHighDefinitionUi.Enabled || off == null;
            original.gameObject.SetActive(!hd); highDefinition.gameObject.SetActive(hd);
            original.texture = pressed && on != null ? on : off;
            highDefinition.color = pressed ? new Color(.65f, .88f, .94f) : Color.white;
        }
    }
}
