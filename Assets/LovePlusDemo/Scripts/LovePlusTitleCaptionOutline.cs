using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

namespace LovePlus.Demo
{
    /// <summary>Title caption/menu outline measured in physical display pixels.</summary>
    [ExecuteAlways]
    public sealed class LovePlusTitleCaptionOutline : Outline
    {
        public float PixelWidth { get; set; } = 2f;

        protected override void OnEnable()
        {
            base.OnEnable();
            RefreshPixelWidth();
        }

        protected override void OnCanvasHierarchyChanged()
        {
            base.OnCanvasHierarchyChanged();
            RefreshPixelWidth();
        }

        private void LateUpdate() => RefreshPixelWidth();

        public void RefreshPixelWidth()
        {
            var canvas = graphic?.canvas?.rootCanvas;
            if (canvas == null) return;
            var rect = graphic.rectTransform;
            var x = canvas.transform.InverseTransformVector(rect.TransformVector(Vector3.right)).magnitude * canvas.scaleFactor;
            var y = canvas.transform.InverseTransformVector(rect.TransformVector(Vector3.up)).magnitude * canvas.scaleFactor;
            if (x > .0001f && y > .0001f) effectDistance = new Vector2(PixelWidth / x, -PixelWidth / y);
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if(PixelWidth<=3) {base.ModifyMesh(mesh);return;}
            if(!IsActive())return;
            // Four distant copies leave disconnected white shadows around thin
            // glyphs. Fill concentric rings while keeping the original ink last.
            var source=new List<UIVertex>();mesh.GetUIVertexStream(source);
            var vertices=new List<UIVertex>(source.Count*49);
            for(var ring=1;ring<=3;ring++)
            for(var step=0;step<16;step++)
            {
                var angle=step*Mathf.PI/8;
                var offset=new Vector3(effectDistance.x*Mathf.Cos(angle)*ring/3,
                    effectDistance.y*Mathf.Sin(angle)*ring/3,0);
                foreach(var original in source)
                {
                    var vertex=original;vertex.position+=offset;
                    Color32 tint=effectColor;
                    if(useGraphicAlpha)tint.a=(byte)(tint.a*original.color.a/255);
                    vertex.color=tint;vertices.Add(vertex);
                }
            }
            vertices.AddRange(source);mesh.Clear();mesh.AddUIVertexTriangleStream(vertices);
        }
    }
}
