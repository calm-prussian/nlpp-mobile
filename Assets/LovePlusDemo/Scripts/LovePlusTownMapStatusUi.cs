using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>One shared original/HD status visual, controlled by the global UI setting.</summary>
    public sealed class LovePlusTownMapStatusUi : MonoBehaviour
    {
        private GameObject original;
        private GameObject highDefinition;
        private const string Art = "LovePlusDemo/UI/TownMap/B_M_Spot_Sel_Status_";
        private static readonly string[] Names = { "Sn", "Kw", "Mv", "Cm" };
        private static readonly string[] Captions = { "感性", "知识", "运动", "魅力" };

        public static void CreateRecommendedAbility(Transform parent, Font font, Vector2 position, int ability)
        {
            CreateForPlayerAbility(parent, font, position, ability, 0);
        }

        public static void CreateForPlayerAbility(Transform parent, Font font, Vector2 position, int ability, int delta)
        {
            // Player ability order is Mv, Kw, Sn, Cm; the map's status art is Sn, Kw, Mv, Cm.
            Create(parent, font, position, ability == 0 ? 2 : ability == 2 ? 0 : ability, delta);
        }

        public static void Create(Transform parent, Font font, Vector2 position, int attribute, int delta)
        {
            var root = Rect("Place Attribute " + Names[attribute], parent, position, new Vector2(32, 56));
            var owner = root.gameObject.AddComponent<LovePlusTownMapStatusUi>();
            var source = Rect("Original", root, Vector2.zero, root.sizeDelta);
            owner.original = source.gameObject;
            Picture(source, Names[attribute], new Vector2(0, 6), new Vector2(32, 32));
            if (delta != 0) Picture(source, delta > 0 ? "Up" : "Down", new Vector2(0, 32), new Vector2(30, 12));
            for (var i = 0; i < Mathf.Abs(delta); i++)
                Picture(source, "Arrow_" + (delta > 0 ? "U" : "D"), new Vector2(-7 + i * 7, 42), new Vector2(7, 7));
            var hd = Rect("HD", root, Vector2.zero, root.sizeDelta);
            owner.highDefinition = hd.gameObject;
            var frame = Rect("Attribute Frame", hd, new Vector2(0, 6), new Vector2(32, 32))
                .gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            frame.ConfigureBorder(4, 1.2f, new Color32(147, 147, 147, 255));
            frame.color = Color.white; frame.raycastTarget = false;
            Graphic(hd, "Attribute Symbol", attribute, new Vector2(0, 12), new Vector2(19, 17));
            Text(hd, "Attribute Caption", Captions[attribute], font, new Vector2(0, -2), new Vector2(29, 13), 9);
            if (delta != 0)
                Text(hd, "Effect Caption", delta > 0 ? "U P" : "DOWN", font,
                    new Vector2(0, 30), new Vector2(32, 10), delta > 0 ? 8 : 7).fontStyle = FontStyle.Bold;
            var count = Mathf.Abs(delta);
            for (var i = 0; i < count; i++)
                Graphic(hd, "Effect Arrow", delta > 0 ? 4 : 5,
                    new Vector2((i - (count - 1) / 2f) * 7, 39), new Vector2(6, 6));
            owner.Refresh();
        }

        internal static LovePlusTownMapStatusGraphic Graphic(Transform parent, string name, int kind, Vector2 position, Vector2 size)
        {
            var graphic = Rect(name, parent, position, size).gameObject.AddComponent<LovePlusTownMapStatusGraphic>();
            graphic.raycastTarget = false; graphic.Configure(kind);
            return graphic;
        }
        private static void Picture(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var image = Rect(name, parent, position, size).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            image.texture = LovePlusResources.Load<Texture2D>(Art + name); image.raycastTarget = false;
        }
        private static Text Text(Transform parent, string name, string value, Font font, Vector2 position, Vector2 size, int fontSize)
        {
            var text = Rect(name, parent, position, size).gameObject.AddComponent<Text>();
            text.text = value; LovePlusFonts.Bind(text, font); text.fontSize = fontSize; text.color = Color.black;
            text.alignment = TextAnchor.MiddleCenter; text.alignByGeometry = true;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false; return text;
        }
        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
            => LovePlusOriginalWebUi.Rect(name, parent, position, size);
        private void OnEnable() { LovePlusHighDefinitionUi.Changed += Refresh; Refresh(); }
        private void OnDisable() => LovePlusHighDefinitionUi.Changed -= Refresh;
        private void Refresh()
        {
            if (original != null) original.SetActive(!LovePlusHighDefinitionUi.Enabled);
            if (highDefinition != null) highDefinition.SetActive(LovePlusHighDefinitionUi.Enabled);
        }
    }
}
