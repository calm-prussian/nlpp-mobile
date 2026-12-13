using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// The original "UP ▲▲▲" / "DOWN ▼▼▼" ability marker. The art is the
    /// spot-select status set from Package_04065/map_layout (red triangles and
    /// the thin UP/DOWN plate); pane names, offsets and sizes come from that
    /// package's Lyt_B_M_Spot_Win02, which uses the same layout as
    /// Pts_Status_Up.bclyt, so the looping wave (three arrows bobbing 10 frames
    /// apart while the plate pulses colour) from Pts_Status_Up_Tag_Act01 plays
    /// verbatim. Panes keep their original 3DS units because the act animates
    /// in those units — shrink the whole marker with the root localScale.
    /// </summary>
    public sealed class LovePlusScheduleUpIndicator : MonoBehaviour
    {
        private const string EditorPackagePath = "Package_05245/ScdStatus/anim";
        private const string ExternalRelativeRoot = "ui/schedule/animations";
        private const string ResourceRoot = "LovePlusDemo/UI/Schedule/";

        // The act drives only the arrows' Y (bobbing between 4 and 6), so the
        // plate is parked on that same line and the arrows are spread to its
        // right to read as one "UP ▲▲▲" row.
        private static readonly Vector2[] ArrowOffsets =
        {
            new Vector2(5f, 4f), new Vector2(12f, 4f), new Vector2(19f, 4f)
        };
        private static readonly Vector2 PlateOffset = new Vector2(-15f, 5f);

        private readonly LovePlusBclanPanePlayer player = new LovePlusBclanPanePlayer();
        private bool increasing = true;
        private bool built;
        private bool playing;

        public void SetDirection(bool increase)
        {
            if (built && increase == increasing)
            {
                return;
            }
            increasing = increase;
            if (built)
            {
                foreach (Transform child in transform)
                {
                    Destroy(child.gameObject);
                }
                built = false;
            }
            Build();
        }

        private void Build()
        {
            var arrowSprite = LovePlus.Content.LovePlusResources.Load<Sprite>(
                ResourceRoot + (increasing
                    ? "B_M_Spot_Sel_Status_Arrow_U"
                    : "B_M_Spot_Sel_Status_Arrow_D"));
            for (var index = 0; index < ArrowOffsets.Length; index++)
            {
                var arrow = CreatePane(
                    $"Pic_Arrow{index + 1:00}",
                    arrowSprite,
                    ArrowOffsets[index],
                    new Vector2(10f, 8f));
                player.RegisterPane(arrow.name, (RectTransform)arrow.transform, arrow);
            }
            var plate = CreateLabel(
                increasing ? "Pic_Up" : "Pic_Dw",
                increasing ? "UP" : "DOWN",
                PlateOffset,
                new Vector2(32f, 14f));
            player.RegisterPane(plate.name, (RectTransform)plate.transform, null);

            playing = player.Play(
                LovePlusBclanPanePlayer.LoadAct(
                    EditorPackagePath,
                    ExternalRelativeRoot,
                    increasing
                        ? "Pts_Status_Up_Tag_Act01.bclan.json"
                        : "Pts_Status_Down_Tag_Act01.bclan.json"),
                holdLast: true);
            built = true;
        }

        private Image CreatePane(string name, Sprite sprite, Vector2 position, Vector2 size)
        {
            var pane = new GameObject(name, typeof(RectTransform));
            pane.transform.SetParent(transform, false);
            var rect = (RectTransform)pane.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = pane.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private Text CreateLabel(
            string name,
            string value,
            Vector2 position,
            Vector2 size)
        {
            var pane = new GameObject(name, typeof(RectTransform));
            pane.transform.SetParent(transform, false);
            var rect = (RectTransform)pane.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var text = pane.AddComponent<Text>();
            LovePlusFonts.Bind(text);
            text.text = value;
            text.fontSize = 8;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var outline = pane.AddComponent<Outline>();
            outline.effectColor = new Color(0.20f, 0.22f, 0.22f, 0.95f);
            outline.effectDistance = new Vector2(1f, -1f);
            outline.useGraphicAlpha = true;
            return text;
        }

        private void Update()
        {
            if (playing)
            {
                player.Advance(Time.unscaledDeltaTime);
            }
        }
    }
}
