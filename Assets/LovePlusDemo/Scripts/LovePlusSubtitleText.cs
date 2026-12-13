using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    internal sealed class LovePlusSubtitleText : Text
    {
        private const string CursorSuffix = "\u00a0<size=12>▼</size>";
        private int visibleCharacterCount;
        private bool cursorVisible;

        internal void BeginLine(string content)
        {
            visibleCharacterCount = 0;
            cursorVisible = false;
            text = content + CursorSuffix;
            SetVerticesDirty();
        }

        internal void RevealCharacters(int count)
        {
            visibleCharacterCount = count;
            SetVerticesDirty();
        }

        internal void CompleteLine()
        {
            cursorVisible = true;
            SetVerticesDirty();
        }

        internal void ClearLine()
        {
            visibleCharacterCount = 0;
            cursorVisible = false;
            text = string.Empty;
        }

        private void Update()
        {
            if (cursorVisible) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            base.OnPopulateMesh(vertices);
            var cursorVertex = Mathf.Max(0, vertices.currentVertCount - 4);
            var firstVertex = cursorVisible ? cursorVertex :
                Mathf.Min(visibleCharacterCount * 4, cursorVertex);
            var offset = cursorVisible ? LovePlusNextIndicatorAnimator.VerticalOffset : 0f;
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
