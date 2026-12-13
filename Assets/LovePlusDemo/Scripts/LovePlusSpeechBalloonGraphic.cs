using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Scalable original TownVoice balloon: rounded body and offset down tail.</summary>
    public sealed class LovePlusSpeechBalloonGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            var left = rect.xMin + 4; var right = rect.xMax - 2;
            var top = rect.yMax - 4; var bottom = rect.yMin + 22;
            var tailRight = Mathf.Clamp(rect.center.x - 21, left + 24, right - 4);
            var tailLeft = tailRight - 18;
            var tip = new Vector2(tailRight, rect.yMin + 4);
            const float radius = 4;
            var body = new List<Vector2>();
            void Corner(float x, float y, float from, float to)
            {
                for (var i = 0; i <= 12; i++)
                {
                    var angle = Mathf.Lerp(from, to, i / 12f) * Mathf.Deg2Rad;
                    body.Add(new Vector2(x + radius * Mathf.Cos(angle), y + radius * Mathf.Sin(angle)));
                }
            }
            Corner(right - radius, top - radius, 90, 0);
            Corner(right - radius, bottom + radius, 0, -90);
            Corner(left + radius, bottom + radius, -90, -180);
            Corner(left + radius, top - radius, 180, 90);
            var first = mesh.currentVertCount;
            mesh.AddVert(new Vector2((left + right) / 2, (top + bottom) / 2), color, Vector2.zero);
            foreach (var point in body) mesh.AddVert(point, color, Vector2.zero);
            for (var i = 0; i < body.Count; i++) mesh.AddTriangle(first, first + i + 1, first + (i + 1) % body.Count + 1);
            var tail = mesh.currentVertCount;
            foreach (var point in new[] { new Vector2(tailLeft, bottom), tip, new Vector2(tailRight, bottom) }) mesh.AddVert(point, color, Vector2.zero);
            mesh.AddTriangle(tail, tail + 1, tail + 2);
            var outline = new List<Vector2>();
            // Insert the tail into the bottom edge between its right/left corners.
            outline.AddRange(body.GetRange(0, 26));
            outline.Add(new Vector2(tailRight, bottom)); outline.Add(tip); outline.Add(new Vector2(tailLeft, bottom));
            outline.AddRange(body.GetRange(26, 26));
            var border = new Color32(186, 186, 186, 255);
            for (var i = 0; i < outline.Count; i++)
            {
                var a = outline[i]; var b = outline[(i + 1) % outline.Count];
                var d = (b - a).normalized; var n = new Vector2(-d.y, d.x);
                var start = mesh.currentVertCount;
                foreach (var point in new[] { a - n, a + n, b + n, b - n }) mesh.AddVert(point, border, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
            }
        }
    }
}
