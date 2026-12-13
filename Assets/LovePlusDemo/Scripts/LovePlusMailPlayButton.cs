using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Original play control with resolution-independent HD artwork under the shared UI switch.</summary>
    [ExecuteAlways]
    public sealed class LovePlusMailPlayButton : MonoBehaviour
    {
        private GameObject original;
        private GameObject highDefinition;

        public static Button Create(Transform parent, Vector2 position, Font fallbackFont, Action onClick)
        {
            var root = Rect("Pts_BtnPlay", parent, position, new Vector2(86, 26));
            var owner = root.gameObject.AddComponent<LovePlusMailPlayButton>();
            var source = Rect("Pic_BtnPlay", root, Vector2.zero, root.sizeDelta).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            source.texture = LovePlus.Content.LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Mail/C_Btn_Play_Off");
            source.raycastTarget = false;
            owner.original = source.gameObject;
            var hd = Rect("HD Play", root, Vector2.zero, root.sizeDelta);
            owner.highDefinition = hd.gameObject;
            var shadow = Rounded("Shadow", hd, new Vector2(0, -.8f), root.sizeDelta);
            shadow.Configure(4); shadow.color = new Color(0, 0, 0, .12f);
            var face = Rounded("Face", hd, Vector2.zero, root.sizeDelta);
            face.ConfigureBorder(4, 1.8f, new Color32(186, 186, 186, 255)); face.color = Color.white;
            Plus(new Vector2(3, 6), 4, new Color(.58f, .85f, .88f, .55f));
            Plus(new Vector2(29, -5), 5, new Color(.46f, .78f, .84f, .35f));
            Plus(new Vector2(-1, -7), 3, new Color(.68f, .71f, .72f, .35f));
            var font = LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/LovePlusMailSC-Regular") ?? fallbackFont;
            var triangle = Rect("Play Triangle", hd, new Vector2(-27, 0), new Vector2(14, 18))
                .gameObject.AddComponent<LovePlusPlayTriangleGraphic>();
            triangle.color = new Color32(39, 43, 44, 255); triangle.raycastTarget = false;
            Label("Play Label", "播 放", new Vector2(11, 0), new Vector2(54, 24), 14);
            var touch = Rect("Touch", root, Vector2.zero, root.sizeDelta).gameObject.AddComponent<Image>();
            touch.color = new Color(1, 1, 1, .001f);
            var button = touch.gameObject.AddComponent<Button>();
            button.targetGraphic = touch;
            button.onClick.AddListener(() => onClick());
            owner.Refresh();
            return button;

            void Plus(Vector2 center, float size, Color color)
            {
                var horizontal = Rect("Pattern Horizontal", hd, center, new Vector2(size, .7f)).gameObject.AddComponent<Image>();
                horizontal.color = color; horizontal.raycastTarget = false;
                var vertical = Rect("Pattern Vertical", hd, center, new Vector2(.7f, size)).gameObject.AddComponent<Image>();
                vertical.color = color; vertical.raycastTarget = false;
            }
            void Label(string name, string value, Vector2 center, Vector2 size, int fontSize)
            {
                var text = Rect(name, hd, center, size).gameObject.AddComponent<Text>();
                LovePlusFonts.Bind(text, font); text.fontSize = fontSize; text.text = value;
                text.color = new Color32(39, 43, 44, 255);
                text.alignment = TextAnchor.MiddleCenter; text.alignByGeometry = true;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.raycastTarget = false;
            }
        }

        private void OnEnable()
        {
            LovePlusHighDefinitionUi.Changed += Refresh;
            Refresh();
        }
        private void OnDisable() => LovePlusHighDefinitionUi.Changed -= Refresh;
        private void Refresh()
        {
            if (original != null) original.SetActive(!LovePlusHighDefinitionUi.Enabled);
            if (highDefinition != null) highDefinition.SetActive(LovePlusHighDefinitionUi.Enabled);
        }
        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var root = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false); root.anchoredPosition = position; root.sizeDelta = size;
            return root;
        }
        private static LovePlusRoundedRectGraphic Rounded(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var root = Rect(name, parent, position, size);
            root.gameObject.AddComponent<CanvasRenderer>();
            var graphic = root.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            graphic.raycastTarget = false;
            return graphic;
        }
    }
}
