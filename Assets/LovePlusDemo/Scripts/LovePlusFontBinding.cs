using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>One binding per Text, including pooled and temporarily inactive pages.</summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Text))]
    public sealed class LovePlusFontBinding : MonoBehaviour
    {
        [SerializeField] private LovePlusFontRole role;
        private Text target;
        private Font fallback;

        public void Initialize(Text text, LovePlusFontRole fontRole, Font originalFont)
        {
            target = text;
            role = fontRole;
            fallback = originalFont;
            Refresh();
        }

        private void OnEnable()
        {
            LovePlusFonts.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => LovePlusFonts.Changed -= Refresh;

        private void Refresh()
        {
            if (target == null) target = GetComponent<Text>();
            var font = LovePlusFonts.Current(role) ?? fallback;
            if (target != null && font != null && target.font != font) target.font = font;
        }
    }
}
