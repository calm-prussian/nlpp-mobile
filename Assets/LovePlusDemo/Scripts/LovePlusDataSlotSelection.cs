using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Only the selected card's shared cyan outline pulses; its contents remain readable.</summary>
    [RequireComponent(typeof(LovePlusRoundedRectGraphic))]
    public sealed class LovePlusDataSlotSelection : MonoBehaviour
    {
        private bool selected;
        private float elapsed;
        private LovePlusRoundedRectGraphic graphic;
        public float Opacity { get; private set; }
        public bool Selected
        {
            get => selected;
            set
            {
                if (selected == value && graphic != null) return;
                selected = value;
                elapsed = 0;
                Refresh();
            }
        }
        private void Awake() => Refresh();
        private void Update()
        {
            if (!selected) return;
            elapsed += Time.unscaledDeltaTime;
            Refresh();
        }
        private void Refresh()
        {
            graphic ??= GetComponent<LovePlusRoundedRectGraphic>();
            Opacity = selected ? .25f + .75f * (.5f + .5f * Mathf.Cos(elapsed * Mathf.PI * 2 / 2.8f)) : 0;
            Color border = LovePlusTexturedButton.HighlightBorderColor;
            border.a = Opacity;
            graphic.ConfigureBorder(5, 1.6f, border, .4f);
        }
    }
}
