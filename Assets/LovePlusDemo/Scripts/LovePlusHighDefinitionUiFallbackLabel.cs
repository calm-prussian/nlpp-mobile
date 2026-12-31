using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Retains live lettering for the original artwork when no HD
    /// image supplies its own text. Uses the same resolver as the image.</summary>
    [ExecuteAlways]
    public sealed class LovePlusHighDefinitionUiFallbackLabel : MonoBehaviour
    {
        private Image source;
        private Text label;

        public void Initialize(Image image, Text fallback)
        {
            source = image;
            label = fallback;
            if (isActiveAndEnabled)
                Refresh();
        }

        private void OnEnable()
        {
            LovePlusHighDefinitionUi.Changed += Refresh;
            Refresh();
        }
        private void OnDisable() => LovePlusHighDefinitionUi.Changed -= Refresh;

        private void Refresh()
        {
            if (label != null)
                label.enabled = source == null || source.sprite == null ||
                    LovePlusHighDefinitionUi.Resolve(source.sprite.texture) == null;
        }
    }
}
