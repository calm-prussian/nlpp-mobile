using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    internal sealed class LovePlusSubtitleText : Text
    {
        private const string CursorSuffix = "\u00a0<size=12>▼</size>";
        private int visibleCharacterCount;
        private bool cursorVisible;
        private float lastCursorOffset = float.NaN;
        private bool isolatedSubCanvasChecked;

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!isolatedSubCanvasChecked && Application.isPlaying)
            {
                isolatedSubCanvasChecked = true;
                if (GetComponent<Canvas>() == null)
                    gameObject.AddComponent<Canvas>();
            }
        }

        internal void BeginLine(string content)
        {
            visibleCharacterCount = 0;
            cursorVisible = false;
            lastCursorOffset = float.NaN;
            text = content + CursorSuffix;
            SetVerticesDirty();
        }

        internal void RevealCharacters(int count)
        {
            if (visibleCharacterCount == count) return;
            visibleCharacterCount = count;
            SetVerticesDirty();
        }

        internal void CompleteLine()
        {
            cursorVisible = true;
            lastCursorOffset = QuantizedCursorOffset();
            SetVerticesDirty();
        }

        internal void ClearLine()
        {
            visibleCharacterCount = 0;
            cursorVisible = false;
            lastCursorOffset = float.NaN;
            text = string.Empty;
        }

        private static float QuantizedCursorOffset() =>
            Mathf.Round(LovePlusNextIndicatorAnimator.VerticalOffset * 12f) / 12f;

        private void Update()
        {
            if (!cursorVisible) return;
            var nextOffset = QuantizedCursorOffset();
            if (Mathf.Approximately(nextOffset, lastCursorOffset)) return;
            lastCursorOffset = nextOffset;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            base.OnPopulateMesh(vertices);
            var cursorVertex = Mathf.Max(0, vertices.currentVertCount - 4);
            var firstVertex = cursorVisible ? cursorVertex :
                Mathf.Min(visibleCharacterCount * 4, cursorVertex);
            var offset = cursorVisible ? (float.IsNaN(lastCursorOffset) ? QuantizedCursorOffset() : lastCursorOffset) : 0f;
            var vertex = new UIVertex();
            // Keep all characters and the cursor in the layout. Reveal only their
            // geometry so centering and wrapping never depend on the typing progress.
            for (var index = firstVertex; index < vertices.currentVertCount; index++)
            {
                vertices.PopulateUIVertex(ref vertex, index);
                if (cursorVisible) vertex.position.y += offset;
                else vertex.color.a = 0;
                vertices.SetUIVertex(vertex, index);
            }
        }
    }
}
